/* Runtime functions of the tcs VM (CALLR). A C implementation of the TinySystem
   surface (il-spec §13), with the same semantics as the tcs2c runtime. String
   conversion and number parsing, math functions, and UTF-8 call the same C code
   in runtime/fmt, runtime/math, and runtime/utf8. See TvmIntrinsic in
   tcsvm_internal.h for the kind characters of arguments and return values. */
#include "tcsvm_internal.h"

#include "../tcs-runtime/fmt/tcs_fmt.h"
#include "../tcs-runtime/math/tcs_math.h"
#include "../tcs-runtime/sort/tcs_sort.h"
#include "../tcs-runtime/utf8/tcs_utf8.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define S(slot) ((TvmString *)(slot).p)
#define SDATA(s) ((const unsigned char *)STR_DATA(s))

static TvmStatus oom(TvmVm *vm) { return tvm_fault(vm, TCS_FAULT_ALLOCATION); }

static TvmStatus ret_str(TvmVm *vm, TvmSlot *rets, const char *data,
                         size_t len) {
  TvmString *s = tvm_str_new(vm, data, len);
  if (!s)
    return oom(vm);
  rets[0].p = s;
  return TVM_OK;
}

#define NONNULL_ARG(p)                                                         \
  if (!(p))                                                                    \
  return tvm_fault(vm, TCS_FAULT_NULL)

/* ---- String conversion ---- */

/* Precision of a format such as "G" or "E2" (a letter + a precision of up to 9
 * digits). -1 if none, -2 if malformed */
static int32_t format_precision(const TvmString *spec, const char *letters) {
  if (!spec || spec->len < 1 || spec->len > 10 ||
      !strchr(letters, STR_DATA(spec)[0]))
    return -2;
  int32_t precision = -1;
  for (int32_t i = 1; i < spec->len; i++) {
    char c = STR_DATA(spec)[i];
    if (c < '0' || c > '9')
      return -2;
    precision = (precision < 0 ? 0 : precision * 10) + (c - '0');
  }
  return precision;
}

static TvmStatus fmt_float(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  int32_t p = format_precision(S(a[1]), "GgEeFfNnRr");
  if (p == -2)
    return tvm_fault(vm, TCS_FAULT_NUMBER_FORMAT_SPECIFIER);
  char spec = STR_DATA(S(a[1]))[0];
  if (spec == 'R' || spec == 'r') {
    spec = spec == 'R' ? 'G' : 'g';
    p = -1;
  }
  char *out = (char *)malloc(TCS_FORMAT_F32_SPEC_MAX(spec, p));
  if (!out)
    return oom(vm);
  size_t n = tcs_format_f32_spec(a[0].f, spec, p, out);
  TvmStatus st = ret_str(vm, r, out, n);
  free(out);
  return st;
}

static TvmStatus fmt_int(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  int32_t p = format_precision(S(a[1]), "GgEeFfNnDdXxRr");
  if (p == -2)
    return tvm_fault(vm, TCS_FAULT_NUMBER_FORMAT_SPECIFIER);
  char spec = STR_DATA(S(a[1]))[0];
  if (spec == 'R' || spec == 'r') {
    spec = 'G';
    p = -1;
  }
  char *out = (char *)malloc(TCS_FORMAT_I32_SPEC_MAX(p));
  if (!out)
    return oom(vm);
  size_t n = tcs_format_i32_spec(a[0].i, spec, p, out);
  TvmStatus st = ret_str(vm, r, out, n);
  free(out);
  return st;
}

/* One conversion of IL string.format (the emitter splits off the format
 * literals and calls it; runtime/fmt/printf.c) */
static TvmStatus printf_one(TvmVm *vm, TvmSlot *r, const TvmString *spec,
                            int kind, int32_t i, float f, const TvmString *s) {
  size_t slen = s ? (size_t)s->len : 0;
  const char *data = s ? STR_DATA(s) : "";
  TcsFault error = TCS_FAULT_FORMAT;
  /* Gets the length of the result, then writes into an out of that size */
  long n = tcs_printf_one(STR_DATA(spec), (size_t)spec->len, kind, i, f, data,
                          slen, NULL, 0, &error);
  if (n < 0)
    return tvm_fault(vm, error);
  char *out = (char *)malloc((size_t)n + 1);
  if (!out)
    return oom(vm);
  tcs_printf_one(STR_DATA(spec), (size_t)spec->len, kind, i, f, data, slen, out,
                 (size_t)n + 1, &error);
  TvmStatus st = ret_str(vm, r, out, (size_t)n);
  free(out);
  return st;
}

static TvmStatus fmt_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return printf_one(vm, r, S(a[1]), TCS_PRINTF_I32, a[0].i, 0, NULL);
}

static TvmStatus fmt_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return printf_one(vm, r, S(a[1]), TCS_PRINTF_F32, 0, a[0].f, NULL);
}

static TvmStatus fmt_s(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  static const TvmString empty = {0};
  return printf_one(vm, r, S(a[1]), TCS_PRINTF_STR, 0, 0,
                    S(a[0]) ? S(a[0]) : &empty);
}

/* Enum to string (String.FormatEnum in il-spec §13). type is the type table
   index of the enum. tcs_enum_names (runtime/model) picks the members, and
   their names are string constants (enum_names in tcsvm_load.c), so a single
   name is returned without allocating. A value no name can express is a number
 */
enum { ENUM_FORMAT_G = 0, ENUM_FORMAT_F = 1, ENUM_FORMAT_D = 2 };

/* string.Join with the joining of runtime/fmt (tcs_join_*); text gives the
   text of an element. The result is built outside the heap first: text reads
   heap objects, and making the string may move them */
static TvmStatus join_text(TvmVm *vm, const char *sep, size_t seplen,
                           size_t count, TcsJoinText text, void *ctx,
                           TvmString **out) {
  size_t total;
  if (!tcs_join_length(seplen, count, text, ctx, &total))
    return tvm_fault(vm, TCS_FAULT_STRING_LENGTH_OVERFLOW);
  char *joined = (char *)malloc(total + 1);
  if (!joined)
    return oom(vm);
  tcs_join_write(sep, seplen, count, text, ctx, joined);
  *out = tvm_str_new(vm, joined, total);
  free(joined);
  return *out ? TVM_OK : oom(vm);
}

/* The number for an enum value that no name can represent. A uint enum is
   written as unsigned */
static size_t enum_number_text(int32_t v, const TcsEnum *e,
                               char out[TCS_FORMAT_I32_MAX]) {
  return (e->flags & TCS_ENUM_UNSIGNED) ? tcs_format_u32((uint32_t)v, out)
                                        : tcs_format_i32(v, out);
}

/* The members of a combination (tcs_enum_names gave more than one) */
typedef struct EnumCombination {
  TvmString **names;
  const uint32_t *found;
} EnumCombination;

static size_t enum_combination_text(void *ctx, size_t index, char *scratch,
                                    const char **text) {
  const EnumCombination *c = (const EnumCombination *)ctx;
  const TvmString *name = c->names[c->found[index]];
  (void)scratch;
  *text = STR_DATA(name);
  return (size_t)name->len;
}

static bool enum_type_ok(const TvmVm *vm, int32_t type) {
  return type >= 0 && (uint32_t)type < vm->ntypes &&
         vm->types[type].tkind == TVM_T_ENUM;
}

static TvmStatus enum_to_string(TvmVm *vm, int32_t v, int32_t type,
                                int32_t format, TvmString **out) {
  if (!enum_type_ok(vm, type))
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  TcsEnum *e = &vm->types[type].members;
  TvmString **names = vm->consts + vm->enum_names[type];
  uint32_t found[TCS_ENUM_MAX_NAMES];
  uint32_t n = format == ENUM_FORMAT_D
                   ? 0
                   : tcs_enum_names(e, v, format == ENUM_FORMAT_F, found);
  if (n == 1) {
    *out = names[found[0]];
    return TVM_OK;
  }
  if (n == 0) {
    char number[TCS_FORMAT_I32_MAX];
    *out = tvm_str_new(vm, number, enum_number_text(v, e, number));
    return *out ? TVM_OK : oom(vm);
  }
  EnumCombination combination = {names, found};
  return join_text(vm, ", ", 2, n, enum_combination_text, &combination, out);
}

static TvmStatus fmt_enum(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmString *s = NULL;
  TvmStatus st = enum_to_string(vm, a[0].i, a[1].i, a[2].i, &s);
  if (st == TVM_OK)
    r[0].p = s;
  return st;
}

/* ---- string ---- */

static TvmStatus str_trim(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  size_t from, to;
  tcs_utf8_trim(SDATA(s), (size_t)s->len, &from, &to);
  return ret_str(vm, r, STR_DATA(s) + from, to - from);
}

static const char *find_bytes(const char *h, size_t hl, const char *n,
                              size_t nl) {
  if (nl == 0)
    return h;
  for (size_t i = 0; i + nl <= hl; i++)
    if (memcmp(h + i, n, nl) == 0)
      return h + i;
  return NULL;
}

static TvmStatus str_replace(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]), *old = S(a[1]), *nw = S(a[2]);
  NONNULL_ARG(s && old);
  if (old->len == 0)
    return tvm_fault(vm, TCS_FAULT_EMPTY_OLD_VALUE);
  size_t nl = nw ? (size_t)nw->len : 0;
  /* Counts the length, then writes */
  size_t total = 0;
  const char *p = STR_DATA(s), *end = p + s->len;
  for (;;) {
    const char *hit =
        find_bytes(p, (size_t)(end - p), STR_DATA(old), (size_t)old->len);
    if (!hit) {
      total += (size_t)(end - p);
      break;
    }
    total += (size_t)(hit - p) + nl;
    p = hit + old->len;
  }
  char *out = (char *)malloc(total + 1);
  if (!out)
    return oom(vm);
  size_t at = 0;
  p = STR_DATA(s);
  for (;;) {
    const char *hit =
        find_bytes(p, (size_t)(end - p), STR_DATA(old), (size_t)old->len);
    if (!hit) {
      memcpy(out + at, p, (size_t)(end - p));
      at += (size_t)(end - p);
      break;
    }
    memcpy(out + at, p, (size_t)(hit - p));
    at += (size_t)(hit - p);
    if (nl)
      memcpy(out + at, STR_DATA(nw), nl);
    at += nl;
    p = hit + old->len;
  }
  TvmStatus st = ret_str(vm, r, out, at);
  free(out);
  return st;
}

static TvmStatus str_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]), *sub = S(a[1]);
  NONNULL_ARG(s && sub);
  r[0].i = find_bytes(STR_DATA(s), (size_t)s->len, STR_DATA(sub),
                      (size_t)sub->len) != NULL;
  return TVM_OK;
}

static TvmStatus str_starts(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]), *p = S(a[1]);
  NONNULL_ARG(s && p);
  r[0].i =
      p->len <= s->len && memcmp(STR_DATA(s), STR_DATA(p), (size_t)p->len) == 0;
  return TVM_OK;
}

static TvmStatus str_ends(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]), *p = S(a[1]);
  NONNULL_ARG(s && p);
  r[0].i = p->len <= s->len && memcmp(STR_DATA(s) + s->len - p->len,
                                      STR_DATA(p), (size_t)p->len) == 0;
  return TVM_OK;
}

static TvmStatus str_empty(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = !a[0].p || S(a[0])->len == 0;
  return TVM_OK;
}

/* .NET ordinal (UTF-16 code unit order). It differs from UTF-8 byte order only
   between U+10000 and above and U+E000-U+FFFF (same as the tcs2c runtime) */
static int compare_utf16(const unsigned char *a, size_t la,
                         const unsigned char *b, size_t lb) {
  size_t n = la < lb ? la : lb;
  for (size_t i = 0; i < n; i++) {
    if (a[i] == b[i])
      continue;
    if (a[i] >= 0xF0 && a[i] <= 0xF4 && b[i] >= 0xEE && b[i] <= 0xEF)
      return -1;
    if (b[i] >= 0xF0 && b[i] <= 0xF4 && a[i] >= 0xEE && a[i] <= 0xEF)
      return 1;
    return a[i] < b[i] ? -1 : 1;
  }
  return la < lb ? -1 : la > lb ? 1 : 0;
}

int tvm_str_compare(const TvmString *a, const TvmString *b) {
  if (!a)
    return b ? -1 : 0;
  if (!b)
    return 1;
  return compare_utf16(SDATA(a), (size_t)a->len, SDATA(b), (size_t)b->len);
}

static TvmStatus str_compare(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = tvm_str_compare(S(a[0]), S(a[1]));
  return TVM_OK;
}

/* Element of a List<string>. A null element is an empty string */
static size_t join_string_text(void *ctx, size_t index, char *scratch,
                               const char **text) {
  const TvmString *s = ((const TvmString *const *)ctx)[index];
  (void)scratch;
  *text = s ? STR_DATA(s) : NULL;
  return s ? (size_t)s->len : 0;
}

/* string.Join. A null separator is an empty string */
static TvmStatus join_list(TvmVm *vm, TvmSlot *a, TvmSlot *r, TcsJoinText text,
                           void *ctx) {
  const TvmString *sep = S(a[0]);
  const TvmList *l = (const TvmList *)a[1].p;
  TvmString *s = NULL;
  TvmStatus st =
      join_text(vm, sep ? STR_DATA(sep) : NULL, sep ? (size_t)sep->len : 0,
                (size_t)l->count, text, ctx, &s);
  if (st == TVM_OK)
    r[0].p = s;
  return st;
}

/* String.JoinString: the elements of a List<string> */
static TvmStatus str_joinstrings(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[1].p;
  NONNULL_ARG(l);
  if (TVM_TYPE(l)->elem_kind != TVM_K_REF ||
      TVM_TYPE(l)->elem_type != vm->string_type)
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  return join_list(vm, a, r, join_string_text, l->data);
}

/* String.JoinInt / JoinFloat / JoinBool / JoinChar: the elements are values of
   the kind a[2] (TCS_VALUE_*), stringified as in concatenation */
static TvmStatus str_joinvalues(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[1].p;
  NONNULL_ARG(l);
  /* The kind the module gives has to be the storage of the elements */
  int stored = a[2].i == TCS_VALUE_F32    ? TVM_K_F32
               : a[2].i == TCS_VALUE_BOOL ? TVM_K_BOOL
                                          : TVM_K_I32;
  if (a[2].i < TCS_VALUE_I32 || a[2].i > TCS_VALUE_CHAR ||
      TVM_TYPE(l)->elem_kind != stored)
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  TcsJoinValues values = {a[2].i, l->data};
  return join_list(vm, a, r, tcs_join_value_text, &values);
}

static bool list_push_str(TvmVm *vm, TvmList *l, const char *p, size_t n) {
  TvmString *s = tvm_str_new(vm, p, n);
  if (!s || (l->count == l->cap && !tvm_list_grow(vm, l)))
    return false;
  ((TvmString **)l->data)[l->count++] = s;
  return true;
}

/* Split(sep): a[0] is the empty List<string> the results are added to (created
 * by the caller). If sep is empty, the original string alone */
static TvmStatus str_split(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TvmList *l = (TvmList *)a[0].p;
  const TvmString *s = S(a[1]), *sep = S(a[2]);
  NONNULL_ARG(s);
  const char *p = STR_DATA(s), *end = p + s->len;
  if (!sep || sep->len == 0)
    return list_push_str(vm, l, p, (size_t)s->len) ? TVM_OK : oom(vm);
  for (;;) {
    const char *hit =
        find_bytes(p, (size_t)(end - p), STR_DATA(sep), (size_t)sep->len);
    if (!hit)
      return list_push_str(vm, l, p, (size_t)(end - p)) ? TVM_OK : oom(vm);
    if (!list_push_str(vm, l, p, (size_t)(hit - p)))
      return oom(vm);
    p = hit + sep->len;
  }
}

/* Split without arguments: splits on whitespace (char.IsWhiteSpace) */
static TvmStatus str_split_ws(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TvmList *l = (TvmList *)a[0].p;
  const TvmString *s = S(a[1]);
  NONNULL_ARG(s);
  size_t pos = 0, start, stop;
  while (
      tcs_utf8_find_white_space(SDATA(s), (size_t)s->len, pos, &start, &stop)) {
    if (!list_push_str(vm, l, STR_DATA(s) + pos, start - pos))
      return oom(vm);
    pos = stop;
  }
  return list_push_str(vm, l, STR_DATA(s) + pos, (size_t)s->len - pos)
             ? TVM_OK
             : oom(vm);
}

static TvmStatus str_upper(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  TvmString *o = tvm_str_new(vm, STR_DATA(s), (size_t)s->len);
  if (!o)
    return oom(vm);
  for (int32_t i = 0; i < o->len; i++) {
    char c = STR_DATA(o)[i];
    if (c >= 'a' && c <= 'z')
      STR_DATA(o)[i] = (char)(c - 32);
  }
  r[0].p = o;
  return TVM_OK;
}

static TvmStatus str_lower(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  TvmString *o = tvm_str_new(vm, STR_DATA(s), (size_t)s->len);
  if (!o)
    return oom(vm);
  for (int32_t i = 0; i < o->len; i++) {
    char c = STR_DATA(o)[i];
    if (c >= 'A' && c <= 'Z')
      STR_DATA(o)[i] = (char)(c + 32);
  }
  r[0].p = o;
  return TVM_OK;
}

static TvmStatus str_bytelen(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  r[0].i = S(a[0])->len;
  return TVM_OK;
}

/* int.Parse / float.Parse / TryParse: the parsing in runtime/fmt. A null string
 * fails */
static int parse_int(const TvmString *s, int32_t *out) {
  return s != NULL && tcs_parse_i32(STR_DATA(s), (size_t)s->len, out);
}

static int parse_float(const TvmString *s, float *out) {
  return s != NULL && tcs_parse_f32(STR_DATA(s), (size_t)s->len, out);
}

static TvmStatus int_parse(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  if (!parse_int(S(a[0]), &r[0].i))
    return tvm_fault(vm, TCS_FAULT_NUMBER_FORMAT);
  return TVM_OK;
}

static TvmStatus int_tryparse(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = parse_int(S(a[0]), &r[1].i);
  if (!r[0].i)
    r[1].i = 0;
  return TVM_OK;
}

static TvmStatus float_parse(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  if (!parse_float(S(a[0]), &r[0].f))
    return tvm_fault(vm, TCS_FAULT_NUMBER_FORMAT);
  return TVM_OK;
}

static TvmStatus float_tryparse(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = parse_float(S(a[0]), &r[1].f);
  if (!r[0].i)
    r[1].f = 0.0f;
  return TVM_OK;
}

static TvmStatus io_write(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  (void)r;
  const TvmString *s = S(a[0]);
  if (s) {
    fwrite(STR_DATA(s), 1, (size_t)s->len, stdout);
    /* Console.Write also flushes once a line is complete (outputs line by line,
     * like Console.WriteLine) */
    if (memchr(STR_DATA(s), '\n', (size_t)s->len))
      fflush(stdout);
  }
  return TVM_OK;
}

/* Environment.GetEnvironmentVariable: null for a missing name */
static TvmStatus os_getenv(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  char name[256];
  if ((size_t)s->len >= sizeof name || memchr(STR_DATA(s), 0, (size_t)s->len)) {
    r[0].p = NULL;
    return TVM_OK;
  }
  memcpy(name, STR_DATA(s), (size_t)s->len);
  name[s->len] = 0;
  const char *v = getenv(name);
  if (!v) {
    r[0].p = NULL;
    return TVM_OK;
  }
  TvmString *o = tvm_str_new(vm, v, strlen(v));
  if (!o)
    return oom(vm);
  r[0].p = o;
  return TVM_OK;
}

/* ---- char / UTF-8 (TinySystem.Text, runtime/utf8) ---- */

static TvmStatus char_cast(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  if ((uint32_t)a[0].i > 255)
    return tvm_fault(vm, TCS_FAULT_CHAR_RANGE);
  r[0].i = a[0].i;
  return TVM_OK;
}

static size_t utf8_encode(uint32_t c, char *out) {
  if (c < 0x80) {
    out[0] = (char)c;
    return 1;
  }
  if (c < 0x800) {
    out[0] = (char)(0xC0 | (c >> 6));
    out[1] = (char)(0x80 | (c & 0x3F));
    return 2;
  }
  if (c < 0x10000) {
    out[0] = (char)(0xE0 | (c >> 12));
    out[1] = (char)(0x80 | ((c >> 6) & 0x3F));
    out[2] = (char)(0x80 | (c & 0x3F));
    return 3;
  }
  out[0] = (char)(0xF0 | (c >> 18));
  out[1] = (char)(0x80 | ((c >> 12) & 0x3F));
  out[2] = (char)(0x80 | ((c >> 6) & 0x3F));
  out[3] = (char)(0x80 | (c & 0x3F));
  return 4;
}

static TvmStatus char_from_utf32(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  int32_t c = a[0].i;
  if (c < 0 || c > 0x10FFFF || (c >= 0xD800 && c <= 0xDFFF))
    return tvm_fault(vm, TCS_FAULT_UNICODE_SCALAR);
  char buf[4];
  return ret_str(vm, r, buf, utf8_encode((uint32_t)c, buf));
}

static TvmStatus rune_count(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  r[0].i = tcs_utf8_rune_count(SDATA(s), (size_t)s->len);
  return TVM_OK;
}

static TvmStatus rune_substring(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  size_t from, to;
  if (!tcs_utf8_rune_range(SDATA(s), (size_t)s->len, a[1].i, a[2].i, &from,
                           &to))
    return tvm_fault(vm, TCS_FAULT_RUNE_SUBSTRING);
  return ret_str(vm, r, STR_DATA(s) + from, to - from);
}

/* foreach (var r in s.EnumerateRunes()): a = (s, position) → (next position,
 * rune) */
static TvmStatus rune_next(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  NONNULL_ARG(s);
  uint32_t rune;
  size_t at = (size_t)a[1].i;
  at += tcs_utf8_decode(SDATA(s) + at, (size_t)s->len - at, &rune);
  r[0].i = (int32_t)at;
  r[1].i = (int32_t)rune;
  return TVM_OK;
}

/* Utf8Bytes is the value (s, o, Length). At is a byte (out of range faults) */
static TvmStatus u8_at(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  if ((uint32_t)a[3].i >= (uint32_t)a[2].i)
    return tvm_fault(vm, TCS_FAULT_BOUNDS);
  r[0].i = (uint8_t)STR_DATA(S(a[0]))[a[1].i + a[3].i];
  return TVM_OK;
}

static TvmStatus u8_slice(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  int32_t len = a[2].i, start = a[3].i, count = a[4].i;
  if (start < 0 || count < 0 || start > len || count > len - start)
    return tvm_fault(vm, TCS_FAULT_UTF8_BYTES_SLICE);
  r[0] = a[0];
  r[1].i = a[1].i + start;
  r[2].i = count;
  return TVM_OK;
}

static TvmStatus u8_tostring(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const unsigned char *p = SDATA(S(a[0])) + a[1].i;
  size_t n = (size_t)a[2].i;
  size_t out_len = tcs_utf8_scrub_length(p, n);
  TvmString *s = tvm_str_new(vm, NULL, 0);
  if (out_len) {
    char *buf = (char *)malloc(out_len);
    if (!buf)
      return oom(vm);
    tcs_utf8_scrub(p, n, (unsigned char *)buf);
    s = tvm_str_new(vm, buf, out_len);
    free(buf);
  }
  if (!s)
    return oom(vm);
  r[0].p = s;
  return TVM_OK;
}

/* ---- Math (il-spec §13: transcendental functions use runtime/math, the rest
 * are determined by IEEE-754) ---- */

/* The members of Math are runtime/math/tcs_math.c. One that checks its
 * arguments returns false with the kind of fault */
static TvmStatus m_min_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_math_min_f32(a[0].f, a[1].f);
  return TVM_OK;
}

static TvmStatus m_max_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_math_max_f32(a[0].f, a[1].f);
  return TVM_OK;
}

static TvmStatus m_min_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = tcs_math_min_i32(a[0].i, a[1].i);
  return TVM_OK;
}

static TvmStatus m_max_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = tcs_math_max_i32(a[0].i, a[1].i);
  return TVM_OK;
}

static TvmStatus m_abs_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsFault fault;
  return tcs_math_abs_i32(a[0].i, &r[0].i, &fault) ? TVM_OK
                                                   : tvm_fault(vm, fault);
}

static TvmStatus m_abs_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = fabsf(a[0].f);
  return TVM_OK;
}

static TvmStatus m_sign_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].i = tcs_math_sign_i32(a[0].i);
  return TVM_OK;
}

static TvmStatus m_sign_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsFault fault;
  return tcs_math_sign_f32(a[0].f, &r[0].i, &fault) ? TVM_OK
                                                    : tvm_fault(vm, fault);
}

static TvmStatus m_clamp_i(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsFault fault;
  return tcs_math_clamp_i32(a[0].i, a[1].i, a[2].i, &r[0].i, &fault)
             ? TVM_OK
             : tvm_fault(vm, fault);
}

static TvmStatus m_clamp_f(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsFault fault;
  return tcs_math_clamp_f32(a[0].f, a[1].f, a[2].f, &r[0].f, &fault)
             ? TVM_OK
             : tvm_fault(vm, fault);
}

#define UNARY_F(fname, expr)                                                   \
  static TvmStatus fname(TvmVm *vm, TvmSlot *a, TvmSlot *r) {                  \
    (void)vm;                                                                  \
    float x = a[0].f;                                                          \
    r[0].f = (expr);                                                           \
    return TVM_OK;                                                             \
  }
UNARY_F(m_floor, floorf(x))
UNARY_F(m_ceil, ceilf(x))
UNARY_F(m_sqrt, sqrtf(x))
UNARY_F(m_sin, tcs_sinf(x))
UNARY_F(m_cos, tcs_cosf(x))
UNARY_F(m_tan, tcs_tanf(x))
UNARY_F(m_exp, tcs_expf(x))
UNARY_F(m_log, tcs_logf(x))

static TvmStatus m_atan2(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_atan2f(a[0].f, a[1].f);
  return TVM_OK;
}

static TvmStatus m_pow(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_math_pow(a[0].f, a[1].f);
  return TVM_OK;
}

static TvmStatus m_logb(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_math_log(a[0].f, a[1].f);
  return TVM_OK;
}

static TvmStatus m_round(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)vm;
  r[0].f = tcs_math_round(a[0].f);
  return TVM_OK;
}

static TvmStatus m_round2(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsFault fault;
  return tcs_math_round_digits(a[0].f, a[1].i, &r[0].f, &fault)
             ? TVM_OK
             : tvm_fault(vm, fault);
}

/* ---- List ---- */

static TvmStatus list_getrange(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[0].p;
  NONNULL_ARG(l);
  int32_t index = a[1].i, count = a[2].i;
  if (index < 0 || count < 0 || count > l->count - index)
    return tvm_fault(vm, TCS_FAULT_LIST_RANGE);
  TvmList *out = tvm_list_new(vm, TVM_TYPE(l));
  if (!out)
    return oom(vm);
  while (out->cap < count)
    if (!tvm_list_grow(vm, out))
      return oom(vm);
  if (count)
    memcpy(out->data, l->data + (size_t)index * TVM_TYPE(l)->elem_size,
           (size_t)count * TVM_TYPE(l)->elem_size);
  out->count = count;
  r[0].p = out;
  return TVM_OK;
}

static TvmStatus list_copy(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[0].p;
  NONNULL_ARG(l);
  TvmSlot args[3] = {a[0], {0}, {0}};
  args[2].i = l->count;
  return list_getrange(vm, args, r);
}

/* IndexOf (same equality as EqualityComparer<T>.Default) */
static int32_t index_of(TvmVm *vm, const TvmList *l, const void *item) {
  for (int32_t i = 0; i < l->count; i++)
    if (tvm_value_eq(vm, TVM_TYPE(l)->elem_kind, TVM_TYPE(l)->elem_type,
                     l->data + (size_t)i * TVM_TYPE(l)->elem_size, item))
      return i;
  return -1;
}

static TvmStatus list_indexof(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[0].p;
  NONNULL_ARG(l);
  r[0].i = index_of(vm, l, &a[1]);
  return TVM_OK;
}

static TvmStatus list_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[0].p;
  NONNULL_ARG(l);
  r[0].i = index_of(vm, l, &a[1]) >= 0;
  return TVM_OK;
}

static TvmStatus list_remove(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmList *l = (TvmList *)a[0].p;
  NONNULL_ARG(l);
  int32_t i = index_of(vm, l, &a[1]);
  r[0].i = i >= 0;
  if (i >= 0)
    tvm_list_remove_at(l, i);
  return TVM_OK;
}

static TvmSlot load_slot(const char *p, uint8_t kind) {
  TvmSlot s;
  s.u = 0;
  switch (kind) {
  case TVM_K_I32:
    s.i = *(const int32_t *)p;
    break;
  case TVM_K_F32:
    s.f = *(const float *)p;
    break;
  case TVM_K_BOOL:
    s.i = *(const uint8_t *)p;
    break;
  default:
    s.p = *(void *const *)p;
    break;
  }
  return s;
}

static TvmStatus list_findindex(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[0].p;
  NONNULL_ARG(l && a[1].p);
  const char sig[] = {
      tvm_sig_letter(vm, TVM_TYPE(l)->elem_kind, TVM_TYPE(l)->elem_type), ':',
      'b', 0};
  for (int32_t i = 0; i < l->count; i++) {
    TvmSlot arg = load_slot(l->data + (size_t)i * TVM_TYPE(l)->elem_size,
                            TVM_TYPE(l)->elem_kind);
    TvmSlot ret;
    TvmStatus st =
        tvm_call_delegate(vm, (const TvmClosure *)a[1].p, sig, &arg, &ret);
    if (st != TVM_OK)
      return st;
    if (ret.i) {
      r[0].i = i;
      return TVM_OK;
    }
  }
  r[0].i = -1;
  return TVM_OK;
}

/* RemoveAll: as in .NET, calls the predicate once per element from the start
 * and keeps the order of the retained elements. The length is read every time
 */
static TvmStatus list_removeall(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmList *l = (TvmList *)a[0].p;
  NONNULL_ARG(l && a[1].p);
  const TvmClosure *pred = (const TvmClosure *)a[1].p;
  const char sig[] = {
      tvm_sig_letter(vm, TVM_TYPE(l)->elem_kind, TVM_TYPE(l)->elem_type), ':',
      'b', 0};
  size_t es = TVM_TYPE(l)->elem_size;
  int32_t free_at = 0;
  for (;;) {
    if (free_at >= l->count) {
      r[0].i = 0;
      return TVM_OK;
    }
    TvmSlot arg = load_slot(l->data + (size_t)free_at * es,
                            TVM_TYPE(l)->elem_kind),
            ret;
    TvmStatus st = tvm_call_delegate(vm, pred, sig, &arg, &ret);
    if (st != TVM_OK)
      return st;
    if (ret.i)
      break;
    free_at++;
  }
  int32_t current = free_at + 1;
  while (current < l->count) {
    while (current < l->count) {
      TvmSlot arg = load_slot(l->data + (size_t)current * es,
                              TVM_TYPE(l)->elem_kind),
              ret;
      TvmStatus st = tvm_call_delegate(vm, pred, sig, &arg, &ret);
      if (st != TVM_OK)
        return st;
      if (!ret.i)
        break;
      current++;
    }
    if (current < l->count) {
      memcpy(l->data + (size_t)free_at * es, l->data + (size_t)current * es,
             es);
      free_at++;
      current++;
    }
  }
  int32_t removed = l->count - free_at;
  if (removed < 0) {
    /* The predicate shrank the List: as in tcs2c, returns only the count (.NET
     * recounts; the VM and tcs2c do not compact) */
    r[0].i = removed;
    return TVM_OK;
  }
  memset(l->data + (size_t)free_at * es, 0, (size_t)removed * es);
  l->count = free_at;
  r[0].i = removed;
  return TVM_OK;
}

static TvmStatus list_reverse(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TvmList *l = (TvmList *)a[0].p;
  NONNULL_ARG(l);
  size_t es = TVM_TYPE(l)->elem_size;
  char tmp[256];
  if (es > sizeof tmp)
    return tvm_fault(vm, TCS_FAULT_ELEMENT_SIZE);
  for (int32_t i = 0, j = l->count - 1; i < j; i++, j--) {
    memcpy(tmp, l->data + (size_t)i * es, es);
    memcpy(l->data + (size_t)i * es, l->data + (size_t)j * es, es);
    memcpy(l->data + (size_t)j * es, tmp, es);
  }
  return TVM_OK;
}

/* Sort without a comparison (.NET default order): int / float (moves NaN to the
 * front, then sorts the rest), string (ordinal) */
static int cmp_i32(void *ctx, const void *a, const void *b, int *stop) {
  (void)ctx;
  (void)stop;
  int32_t x = *(const int32_t *)a, y = *(const int32_t *)b;
  return (x > y) - (x < y);
}

static int cmp_f32(void *ctx, const void *a, const void *b, int *stop) {
  (void)ctx;
  (void)stop;
  float x = *(const float *)a, y = *(const float *)b;
  return (x > y) - (x < y);
}

static int cmp_str(void *ctx, const void *a, const void *b, int *stop) {
  (void)ctx;
  (void)stop;
  return tvm_str_compare(*(const TvmString *const *)a,
                         *(const TvmString *const *)b);
}

static TvmStatus list_sort0(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TvmList *l = (TvmList *)a[0].p;
  NONNULL_ARG(l);
  void *scratch[4];
  char *data = l->data;
  size_t n = (size_t)l->count;
  TcsSortCompare cmp;
  switch (TVM_TYPE(l)->elem_kind) {
  case TVM_K_I32:
    cmp = cmp_i32;
    break;
  case TVM_K_F32: {
    float *v = (float *)data;
    size_t left = 0;
    for (size_t i = 0; i < n; i++)
      if (v[i] != v[i]) {
        float t = v[left];
        v[left] = v[i];
        v[i] = t;
        left++;
      }
    data += left * sizeof(float);
    n -= left;
    cmp = cmp_f32;
    break;
  }
  default:
    if (TVM_TYPE(l)->elem_kind != TVM_K_REF ||
        TVM_TYPE(l)->elem_type != vm->string_type)
      return tvm_fault(vm, TCS_FAULT_SORT_ELEMENT_TYPE);
    cmp = cmp_str;
    break;
  }
  tcs_sort(data, n, TVM_TYPE(l)->elem_size, scratch, cmp, NULL);
  return TVM_OK;
}

/* ---- object / Dictionary / char ---- */

/* Object to string: box gives the contained value (float uses the f32 rules),
 * string as is, null is the empty string (il-spec §13) */
static TvmStatus obj_tostring(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmObject *o = (const TvmObject *)a[0].p;
  char buf[32];
  if (!o)
    return ret_str(vm, r, "", 0);
  const TvmType *ot = tvm_type_of(vm, o);
  if (!ot)
    return tvm_fault(vm, TCS_FAULT_TO_STRING_C_OBJECT);
  switch (ot->tkind) {
  case TVM_T_STRING:
    r[0].p = (void *)o;
    return TVM_OK;
  case TVM_T_BOX: {
    const TvmBox *b = (const TvmBox *)o;
    if (ot->elem_kind == TVM_K_I32)
      return ret_str(vm, r, buf, tcs_format_i32(b->value.i, buf));
    if (ot->elem_kind == TVM_K_F32)
      return ret_str(vm, r, buf, tcs_format_f32(b->value.f, buf));
    return ret_str(vm, r, buf, tcs_format_bool(b->value.i, buf));
  }
  default:
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  }
}

/* Version for foreach (Dictionary): read at the start and checked to be
 * unchanged on each iteration (additions during enumeration fault) */
static TvmStatus dict_version(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmDict *d = (const TvmDict *)a[0].p;
  NONNULL_ARG(d);
  r[0].i = d->version;
  return TVM_OK;
}

static TvmStatus dict_check(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  const TvmDict *d = (const TvmDict *)a[0].p;
  if (d->version != a[1].i)
    return tvm_fault(vm, TCS_FAULT_COLLECTION_MODIFIED);
  return TVM_OK;
}

static TvmStatus dict_clear(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TvmDict *d = (TvmDict *)a[0].p;
  NONNULL_ARG(d);
  if (d->entries)
    memset(d->entries, 0, (size_t)d->cap * TVM_TYPE(d)->dict_entry);
  if (d->buckets)
    memset(d->buckets, 0, (size_t)d->nbuckets * sizeof(int32_t));
  d->count = d->used = 0;
  d->version++;
  return TVM_OK;
}

#define CHAR_PRED(fname, expr)                                                 \
  static TvmStatus fname(TvmVm *vm, TvmSlot *a, TvmSlot *r) {                  \
    (void)vm;                                                                  \
    int32_t c = a[0].i;                                                        \
    r[0].i = (expr);                                                           \
    return TVM_OK;                                                             \
  }
/* char is a 1-byte code unit (same ASCII checks as Char in the tcs2c runtime)
 */
CHAR_PRED(ch_digit, c >= 48 && c <= 57)
CHAR_PRED(ch_upper, c >= 65 && c <= 90)
CHAR_PRED(ch_lower, c >= 97 && c <= 122)
CHAR_PRED(ch_letter, (c >= 65 && c <= 90) || (c >= 97 && c <= 122))
CHAR_PRED(ch_letter_digit,
          (c >= 65 && c <= 90) || (c >= 97 && c <= 122) || (c >= 48 && c <= 57))
CHAR_PRED(ch_white, c == 32 || (c >= 9 && c <= 13))
CHAR_PRED(ch_toupper, c >= 97 && c <= 122 ? c - 32 : c)
CHAR_PRED(ch_tolower, c >= 65 && c <= 90 ? c + 32 : c)

/* Elements that are values of an enum (the names String.FormatEnum writes
   with G). The text of a combination does not fit the scratch of the join, so
   it is written to spelled, which holds every name of the enum joined */
typedef struct JoinEnum {
  const int32_t *data;
  TcsEnum *e;
  TvmString **names;
  char *spelled;
} JoinEnum;

static size_t join_enum_text(void *ctx, size_t index, char *scratch,
                             const char **text) {
  const JoinEnum *j = (const JoinEnum *)ctx;
  uint32_t found[TCS_ENUM_MAX_NAMES];
  uint32_t n = tcs_enum_names(j->e, j->data[index], false, found);
  EnumCombination combination = {j->names, found};
  if (n == 0) {
    *text = scratch;
    return enum_number_text(j->data[index], j->e, scratch);
  }
  if (n == 1)
    return enum_combination_text(&combination, 0, scratch, text);
  size_t len = 0;
  tcs_join_length(2, n, enum_combination_text, &combination, &len);
  tcs_join_write(", ", 2, n, enum_combination_text, &combination, j->spelled);
  *text = j->spelled;
  return len;
}

static TvmStatus str_joinenum(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmList *l = (const TvmList *)a[1].p;
  NONNULL_ARG(l);
  if (!enum_type_ok(vm, a[2].i) || TVM_TYPE(l)->elem_kind != TVM_K_I32)
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  JoinEnum join = {(const int32_t *)l->data, &vm->types[a[2].i].members,
                   vm->consts + vm->enum_names[a[2].i], NULL};
  size_t room = 1;
  for (uint32_t i = 0; i < join.e->count; i++)
    room += (size_t)join.names[i]->len + 2;
  join.spelled = (char *)malloc(room);
  if (!join.spelled)
    return oom(vm);
  TvmStatus st = join_list(vm, a, r, join_enum_text, &join);
  free(join.spelled);
  return st;
}

/* ---- Random (il-spec §13): xoshiro256** (integers use 32-bit arithmetic,
   floats use the upper 24 bits). Same steps as tcs_rand_* in tcs2c. An instance
   is an object with 8 int leaves (64 bit × 4) ---- */

#include <time.h>

/* The state starts at byte 8 of the payload (after the pad of the type
 * descriptor; RandomT in the emitter) */
static uint64_t *rand_state(void *o) { return (uint64_t *)((char *)o + 8); }

static uint64_t rotl64(uint64_t x, int n) { return (x << n) | (x >> (64 - n)); }

static uint64_t rand_next(uint64_t *s) {
  uint64_t s0 = s[0], s1 = s[1], s2 = s[2] ^ s0, s3 = s[3] ^ s1;
  uint64_t res = rotl64(s1 * 5, 7) * 9;
  s[0] = s0 ^ s3;
  s[1] = s1 ^ s2;
  s[2] = s2 ^ (s1 << 17);
  s[3] = rotl64(s3, 45);
  return res;
}

static void rand_seed(uint64_t *s, uint32_t n1, uint32_t n2) {
  s[0] = n1;
  s[1] = 0xff;
  s[2] = n2;
  s[3] = 0;
  for (int i = 0; i < 16; i++)
    rand_next(s);
}

static uint32_t rand_auto_counter;

static uint32_t rand_auto_seed(void) {
  rand_auto_counter++;
  return (uint32_t)time(NULL) ^ (uint32_t)(uintptr_t)&rand_auto_counter ^
         (rand_auto_counter * 0x9E3779B1u);
}

static uint32_t rand_project(uint64_t *s, uint32_t ran, uint32_t n) {
  uint32_t lim = n;
  for (int sh = 1; (lim & (lim + 1)) != 0; sh *= 2)
    lim |= (lim >> sh);
  while ((ran &= lim) > n)
    ran = (uint32_t)rand_next(s);
  return ran;
}

static TvmStatus rand_range_(TvmVm *vm, uint64_t *s, int32_t low, int32_t up,
                             int32_t *out) {
  uint64_t rv = rand_next(s);
  if (low > up)
    return tvm_fault(vm, TCS_FAULT_EMPTY_INTERVAL);
  uint32_t p = rand_project(s, (uint32_t)rv, (uint32_t)up - (uint32_t)low);
  *out = (int32_t)(p + (uint32_t)low);
  return TVM_OK;
}

static TvmStatus random_seed(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  NONNULL_ARG(a[0].p);
  rand_seed(rand_state(a[0].p), (uint32_t)a[1].i, 0);
  return TVM_OK;
}

static TvmStatus random_autoseed(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  NONNULL_ARG(a[0].p);
  rand_seed(rand_state(a[0].p), rand_auto_seed(), 0);
  return TVM_OK;
}

/* Next(min, max): the upper bound is exclusive. An empty range (max == min)
 * gives min, as in .NET.
 * For max < min, max is passed as the upper end unchanged to make the range
 * empty, which faults (max - 1 overflows when max is int.MinValue) */
static TvmStatus random_next(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  int32_t min = a[1].i, max = a[2].i;
  return rand_range_(vm, rand_state(a[0].p), min, max > min ? max - 1 : max,
                     &r[0].i);
}

static TvmStatus random_range(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  return rand_range_(vm, rand_state(a[0].p), a[1].i, a[2].i, &r[0].i);
}

/* float in [0, 1) from the upper 24 bits */
static TvmStatus random_float(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  uint64_t x = rand_next(rand_state(a[0].p));
  int64_t sx = (int64_t)(x >> 40);
  float res = (float)sx * (0.5f / (float)(1 << 23));
  if (sx < 0)
    res += 1.0f;
  r[0].f = res;
  return TVM_OK;
}

/* ---- HashSet<T> (on top of Dictionary<T, bool>. Like .NET's HashSet, it
 * accepts null, and the enumeration order reuses removed slots) ---- */

static TvmStatus set_add(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmDict *d = (TvmDict *)a[0].p;
  NONNULL_ARG(d);
  if (tvm_dict_find(vm, d, a[1]) >= 0) {
    r[0].i = 0;
    return TVM_OK;
  }
  if (tvm_dict_insert(vm, d, a[1]) < 0)
    return oom(vm);
  r[0].i = 1;
  return TVM_OK;
}

static TvmStatus set_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmDict *d = (TvmDict *)a[0].p;
  NONNULL_ARG(d);
  r[0].i = tvm_dict_find(vm, d, a[1]) >= 0;
  return TVM_OK;
}

static TvmStatus set_remove(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TvmDict *d = (TvmDict *)a[0].p;
  NONNULL_ARG(d);
  r[0].i = tvm_dict_remove(vm, d, a[1]);
  return TVM_OK;
}

/* ---- switch expression ---- */

/* A switch expression where no arm matches (.NET's SwitchExpressionException)
 */
static TvmStatus switch_nomatch(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)a;
  (void)r;
  return tvm_fault(vm, TCS_FAULT_SWITCH_NO_MATCH);
}

/* ---- Table ---- */

const TvmIntrinsic tvm_intrinsics[] = {
    {"string.formatfloat", "fs", "s", fmt_float},
    {"string.formatint", "is", "s", fmt_int},
    {"string.formatenum", "iii", "s", fmt_enum},
    {"fmt.i", "is", "s", fmt_i},
    {"fmt.f", "fs", "s", fmt_f},
    {"fmt.s", "ss", "s", fmt_s},
    {"string.trim", "s", "s", str_trim},
    {"string.replace", "sss", "s", str_replace},
    {"string.contains", "ss", "b", str_contains},
    {"string.startswith", "ss", "b", str_starts},
    {"string.endswith", "ss", "b", str_ends},
    {"string.isnullorempty", "s", "b", str_empty},
    {"string.compareordinal", "ss", "i", str_compare},
    {"string.joinstrings", "sL", "s", str_joinstrings},
    {"string.joinvalues", "sLi", "s", str_joinvalues},
    {"string.split", "Lss", "", str_split},
    {"string.splitws", "Ls", "", str_split_ws},
    {"string.toupper", "s", "s", str_upper},
    {"string.tolower", "s", "s", str_lower},
    {"string.bytelen", "s", "i", str_bytelen},
    {"int.parse", "s", "i", int_parse},
    {"int.tryparse", "s", "bi", int_tryparse},
    {"float.parse", "s", "f", float_parse},
    {"float.tryparse", "s", "bf", float_tryparse},
    {"io.write", "s", "", io_write},
    {"switch.nomatch", "", "", switch_nomatch},
    {"os.getenv", "s", "s", os_getenv},
    {"char.cast", "i", "i", char_cast},
    {"char.fromutf32", "i", "s", char_from_utf32},
    {"utf8.runecount", "s", "i", rune_count},
    {"utf8.runesubstring", "sii", "s", rune_substring},
    {"utf8.runenext", "si", "ii", rune_next},
    {"utf8.at", "siii", "i", u8_at},
    {"utf8.slice", "siiii", "sii", u8_slice},
    {"utf8.tostring", "sii", "s", u8_tostring},
    {"math.min.f", "ff", "f", m_min_f},
    {"math.max.f", "ff", "f", m_max_f},
    {"math.min.i", "ii", "i", m_min_i},
    {"math.max.i", "ii", "i", m_max_i},
    {"math.abs.i", "i", "i", m_abs_i},
    {"math.abs.f", "f", "f", m_abs_f},
    {"math.sign.i", "i", "i", m_sign_i},
    {"math.sign.f", "f", "i", m_sign_f},
    {"math.clamp.i", "iii", "i", m_clamp_i},
    {"math.clamp.f", "fff", "f", m_clamp_f},
    {"math.floor", "f", "f", m_floor},
    {"math.ceiling", "f", "f", m_ceil},
    {"math.sqrt", "f", "f", m_sqrt},
    {"math.sin", "f", "f", m_sin},
    {"math.cos", "f", "f", m_cos},
    {"math.tan", "f", "f", m_tan},
    {"math.exp", "f", "f", m_exp},
    {"math.log", "f", "f", m_log},
    {"math.logb", "ff", "f", m_logb},
    {"math.atan2", "ff", "f", m_atan2},
    {"math.pow", "ff", "f", m_pow},
    {"math.round", "f", "f", m_round},
    {"math.round2", "fi", "f", m_round2},
    {"list.getrange", "Lii", "r", list_getrange},
    {"list.copy", "L", "r", list_copy},
    {"list.indexof", "Le", "i", list_indexof},
    {"list.contains", "Le", "b", list_contains},
    {"list.remove", "Le", "b", list_remove},
    {"list.findindex", "LF", "i", list_findindex},
    {"list.removeall", "LF", "i", list_removeall},
    {"list.reverse", "L", "", list_reverse},
    {"list.sort0", "L", "", list_sort0},
    {"object.tostring", "o", "s", obj_tostring},
    {"dict.clear", "D", "", dict_clear},
    {"dict.version", "D", "i", dict_version},
    {"dict.check", "Di", "", dict_check},
    {"char.isdigit", "i", "b", ch_digit},
    {"char.isupper", "i", "b", ch_upper},
    {"char.islower", "i", "b", ch_lower},
    {"char.isletter", "i", "b", ch_letter},
    {"char.isletterordigit", "i", "b", ch_letter_digit},
    {"char.iswhitespace", "i", "b", ch_white},
    {"char.toupper", "i", "i", ch_toupper},
    {"char.tolower", "i", "i", ch_tolower},
    {"string.joinenum", "sLi", "s", str_joinenum},
    {"random.seed", "oi", "", random_seed},
    {"random.autoseed", "o", "", random_autoseed},
    {"random.next", "oii", "i", random_next},
    {"random.range", "oii", "i", random_range},
    {"random.float", "o", "f", random_float},
    {"set.add", "Dk", "b", set_add},
    {"set.contains", "Dk", "b", set_contains},
    {"set.remove", "Dk", "b", set_remove},
};

const size_t tvm_nintrinsics = sizeof tvm_intrinsics / sizeof tvm_intrinsics[0];
