/* Runtime functions of the tcs VM (CALLR). A C implementation of the TinySystem
   surface (il-spec §13), with the same semantics as the tcs2c runtime. String
   conversion and number parsing, math functions, and UTF-8 call the same C code
   in runtime/fmt, runtime/math, and runtime/utf8. See TvmIntrinsic in
   tcsvm_internal.h for the kind characters of arguments and return values. */
#include "tcsvm_builtins.h"
#include "tcsvm_internal.h"

#include "../tcs-runtime/fmt/tcs_fmt.h"
#include "../tcs-runtime/math/tcs_math.h"
#include "../tcs-runtime/random/tcs_random.h"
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

/* Alignment of an interpolation hole (String.Align in il-spec §13; tcs_align_*
   in runtime/fmt). A null string is an empty string */
static TvmStatus str_align(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TvmString *s = S(a[0]);
  const char *text = s ? STR_DATA(s) : NULL;
  size_t len = s ? (size_t)s->len : 0, total;
  if (!tcs_align_length(text, len, a[1].i, &total))
    return tvm_fault(vm, TCS_FAULT_STRING_LENGTH_OVERFLOW);
  if (total == len && s) {
    r[0].p = (void *)s;
    return TVM_OK;
  }
  char *out = (char *)malloc(total + 1);
  if (!out)
    return oom(vm);
  tcs_align_write(text, len, a[1].i, out);
  TvmStatus st = ret_str(vm, r, out, total);
  free(out);
  return st;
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
  const TcsList *l = (const TcsList *)a[1].p;
  TvmString *s = NULL;
  TvmStatus st =
      join_text(vm, sep ? STR_DATA(sep) : NULL, sep ? (size_t)sep->len : 0,
                (size_t)l->length, text, ctx, &s);
  if (st == TVM_OK)
    r[0].p = s;
  return st;
}

/* JoinString: the elements of a List<string> */
static TvmStatus str_joinstrings(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsList *l = (const TcsList *)a[1].p;
  NONNULL_ARG(l);
  if (TVM_TYPE(l)->elem_kind != TVM_K_REF ||
      TVM_TYPE(l)->elem_type != vm->string_type)
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  return join_list(vm, a, r, join_string_text, l->data);
}

/* JoinInt / JoinFloat / JoinBool / JoinChar: the elements are values of the
   kind (TCS_VALUE_*), stringified as in concatenation */
static TvmStatus join_values(TvmVm *vm, TvmSlot *a, TvmSlot *r, int kind) {
  const TcsList *l = (const TcsList *)a[1].p;
  NONNULL_ARG(l);
  /* The elements have to be stored as that kind */
  int stored = kind == TCS_VALUE_F32    ? TVM_K_F32
               : kind == TCS_VALUE_BOOL ? TVM_K_BOOL
                                        : TVM_K_I32;
  if (TVM_TYPE(l)->elem_kind != stored)
    return tvm_fault(vm, TCS_FAULT_TO_STRING);
  TcsJoinValues values = {kind, l->data};
  return join_list(vm, a, r, tcs_join_value_text, &values);
}

static TvmStatus str_join_int(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return join_values(vm, a, r, TCS_VALUE_I32);
}

static TvmStatus str_join_float(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return join_values(vm, a, r, TCS_VALUE_F32);
}

static TvmStatus str_join_bool(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return join_values(vm, a, r, TCS_VALUE_BOOL);
}

static TvmStatus str_join_char(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  return join_values(vm, a, r, TCS_VALUE_CHAR);
}

static TvmStatus list_push_str(TvmVm *vm, TcsList *l, const char *p, size_t n) {
  TvmString *s = tvm_str_new(vm, p, n);
  void *at;
  TcsFault fault;
  if (!s)
    return oom(vm);
  if ((fault = tcs_list_add(&vm->containers, l, &at)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  *(TvmString **)at = s;
  return TVM_OK;
}

/* Split(sep): a[0] is the empty List<string> the results are added to (created
 * by the caller). If sep is empty, the original string alone */
static TvmStatus str_split(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsList *l = (TcsList *)a[0].p;
  const TvmString *s = S(a[1]), *sep = S(a[2]);
  NONNULL_ARG(s);
  const char *p = STR_DATA(s), *end = p + s->len;
  if (!sep || sep->len == 0)
    return list_push_str(vm, l, p, (size_t)s->len);
  for (;;) {
    const char *hit =
        find_bytes(p, (size_t)(end - p), STR_DATA(sep), (size_t)sep->len);
    if (!hit)
      return list_push_str(vm, l, p, (size_t)(end - p));
    TvmStatus st = list_push_str(vm, l, p, (size_t)(hit - p));
    if (st != TVM_OK)
      return st;
    p = hit + sep->len;
  }
}

/* Split without arguments: splits on whitespace (char.IsWhiteSpace) */
static TvmStatus str_split_ws(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsList *l = (TcsList *)a[0].p;
  const TvmString *s = S(a[1]);
  NONNULL_ARG(s);
  size_t pos = 0, start, stop;
  while (
      tcs_utf8_find_white_space(SDATA(s), (size_t)s->len, pos, &start, &stop)) {
    TvmStatus st = list_push_str(vm, l, STR_DATA(s) + pos, start - pos);
    if (st != TVM_OK)
      return st;
    pos = stop;
  }
  return list_push_str(vm, l, STR_DATA(s) + pos, (size_t)s->len - pos);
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
  (void)r;
  const TvmString *s = S(a[0]);
  if (s)
    tvm_write(vm, STR_DATA(s), (size_t)s->len);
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

/* ---- Objects ---- */

static TvmStatus object_equals(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  r[0].i =
      tvm_object_eq(vm, (const TvmObject *)a[0].p, (const TvmObject *)a[1].p);
  return TVM_OK;
}

/* ---- List ---- */

static TvmStatus list_getrange(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsList *l = (const TcsList *)a[0].p;
  NONNULL_ARG(l);
  TcsList *out = tvm_list_new(vm, TVM_TYPE(l));
  TcsFault fault;
  if (!out)
    return oom(vm);
  if ((fault = tcs_list_get_range(&vm->containers, l, a[1].i, a[2].i, out)) !=
      TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  r[0].p = out;
  return TVM_OK;
}

static TvmStatus list_copy(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsList *l = (const TcsList *)a[0].p;
  NONNULL_ARG(l);
  TvmSlot args[3] = {a[0], {0}, {0}};
  args[2].i = l->length;
  return list_getrange(vm, args, r);
}

/* Whether two elements are equal in the way the operation is given
   (ElementEquality, TVM_EQ_*): the compiler chose it from the element type,
   as EqualityComparer<T>.Default compares. kind is how an element is held */
static bool elem_eq(TvmVm *vm, int32_t way, uint8_t kind, const void *a,
                    const void *b) {
  switch (way) {
  case TVM_EQ_FLOAT: {
    float x = *(const float *)a, y = *(const float *)b;
    return x == y || (x != x && y != y);
  }
  case TVM_EQ_TEXT: {
    const TvmString *x = *(const TvmString *const *)a;
    const TvmString *y = *(const TvmString *const *)b;
    return x == y || (x && y && tvm_str_eq(x, y));
  }
  case TVM_EQ_IDENTITY:
    return *(const void *const *)a == *(const void *const *)b;
  case TVM_EQ_OBJECT:
    return tvm_object_eq(vm, *(const TvmObject *const *)a,
                         *(const TvmObject *const *)b);
  default:
    return kind == TVM_K_BOOL ? *(const uint8_t *)a == *(const uint8_t *)b
                              : *(const int32_t *)a == *(const int32_t *)b;
  }
}

/* IndexOf, in the way of the third argument */
static int32_t index_of(TvmVm *vm, const TcsList *l, const void *item,
                        int32_t way) {
  const TvmType *t = TVM_TYPE(l);
  for (int32_t i = 0; i < l->length; i++)
    if (elem_eq(vm, way, t->elem_kind, tcs_list_item(l, i), item))
      return i;
  return -1;
}

static TvmStatus list_indexof(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsList *l = (const TcsList *)a[0].p;
  NONNULL_ARG(l);
  r[0].i = index_of(vm, l, &a[1], a[2].i);
  return TVM_OK;
}

static TvmStatus list_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsList *l = (const TcsList *)a[0].p;
  NONNULL_ARG(l);
  r[0].i = index_of(vm, l, &a[1], a[2].i) >= 0;
  return TVM_OK;
}

static TvmStatus list_remove(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsList *l = (TcsList *)a[0].p;
  NONNULL_ARG(l);
  int32_t i = index_of(vm, l, &a[1], a[2].i);
  TcsFault fault;
  r[0].i = i >= 0;
  if (i >= 0 && (fault = tcs_list_remove_at(l, i)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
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
  const TcsList *l = (const TcsList *)a[0].p;
  NONNULL_ARG(l && a[1].p);
  const TvmType *t = TVM_TYPE(l);
  const char sig[] = {tvm_sig_letter(vm, t->elem_kind, t->elem_type), ':', 'b',
                      0};
  for (int32_t i = 0; i < l->length; i++) {
    TvmSlot arg = load_slot(tcs_list_item(l, i), t->elem_kind);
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
  TcsList *l = (TcsList *)a[0].p;
  NONNULL_ARG(l && a[1].p);
  const TvmClosure *pred = (const TvmClosure *)a[1].p;
  const TvmType *t = TVM_TYPE(l);
  const char sig[] = {tvm_sig_letter(vm, t->elem_kind, t->elem_type), ':', 'b',
                      0};
  size_t es = l->element_size;
  int32_t free_at = 0;
  for (;;) {
    if (free_at >= l->length) {
      r[0].i = 0;
      return TVM_OK;
    }
    TvmSlot arg = load_slot(tcs_list_item(l, free_at), t->elem_kind), ret;
    TvmStatus st = tvm_call_delegate(vm, pred, sig, &arg, &ret);
    if (st != TVM_OK)
      return st;
    if (ret.i)
      break;
    free_at++;
  }
  int32_t current = free_at + 1;
  while (current < l->length) {
    while (current < l->length) {
      TvmSlot arg = load_slot(tcs_list_item(l, current), t->elem_kind), ret;
      TvmStatus st = tvm_call_delegate(vm, pred, sig, &arg, &ret);
      if (st != TVM_OK)
        return st;
      if (!ret.i)
        break;
      current++;
    }
    if (current < l->length) {
      memcpy(tcs_list_item(l, free_at), tcs_list_item(l, current), es);
      free_at++;
      current++;
    }
  }
  /* The predicate may have shrunk the List below free_at: as in tcs2c, that
   * returns only the count (.NET recounts; the VM and tcs2c do not compact) */
  r[0].i = l->length - free_at;
  tcs_list_truncate(l, free_at);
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
  TcsList *l = (TcsList *)a[0].p;
  NONNULL_ARG(l);
  void *scratch[4];
  int32_t start = 0;
  TcsSortCompare cmp;
  TcsFault fault;
  switch (TVM_TYPE(l)->elem_kind) {
  case TVM_K_I32:
    cmp = cmp_i32;
    break;
  case TVM_K_F32:
    start =
        (int32_t)tcs_sort_nans_to_front((float *)l->data, (size_t)l->length);
    cmp = cmp_f32;
    break;
  default:
    if (TVM_TYPE(l)->elem_kind != TVM_K_REF ||
        TVM_TYPE(l)->elem_type != vm->string_type)
      return tvm_fault(vm, TCS_FAULT_SORT_ELEMENT_TYPE);
    cmp = cmp_str;
    break;
  }
  if ((fault = tcs_list_sort(l, start, scratch, cmp, NULL)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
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
  const TcsDict *d = (const TcsDict *)a[0].p;
  NONNULL_ARG(d);
  r[0].i = (int32_t)d->version;
  return TVM_OK;
}

static TvmStatus dict_check(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  const TcsDict *d = (const TcsDict *)a[0].p;
  TcsFault fault;
  if ((fault = tcs_dict_check(d, (uint32_t)a[1].i)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  return TVM_OK;
}

/* Clear of a Dictionary and of a HashSet */
static TvmStatus dict_clear(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsDict *d = (TcsDict *)a[0].p;
  NONNULL_ARG(d);
  tcs_dict_clear(d);
  return TVM_OK;
}

/* Keys / Values of a Dictionary, and the elements of a HashSet: added to a[0],
 * the empty List the caller made, in order */
static TvmStatus dict_keys(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsList *l = (TcsList *)a[0].p;
  const TcsDict *d = (const TcsDict *)a[1].p;
  NONNULL_ARG(d);
  TcsFault fault;
  if ((fault = tcs_dict_keys(&vm->containers, d, l)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  vm->heap->barrier(l);
  return TVM_OK;
}

static TvmStatus dict_values(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsList *l = (TcsList *)a[0].p;
  const TcsDict *d = (const TcsDict *)a[1].p;
  NONNULL_ARG(d);
  TcsFault fault;
  if ((fault = tcs_dict_values(&vm->containers, d, l)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  vm->heap->barrier(l);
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
  const TcsList *l = (const TcsList *)a[1].p;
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

/* ---- Random (il-spec §13): the sequence is tcs_random_* (runtime/random). An
   instance is an object with 8 int leaves (64 bit × 4) ---- */

/* The state starts at byte 8 of the payload (after the pad of the type
 * descriptor; RandomT in the emitter) */
static uint64_t *rand_state(void *o) { return (uint64_t *)((char *)o + 8); }

static TvmStatus random_seed(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  NONNULL_ARG(a[0].p);
  tcs_random_seed(rand_state(a[0].p), (uint32_t)a[1].i);
  return TVM_OK;
}

static TvmStatus random_autoseed(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  NONNULL_ARG(a[0].p);
  tcs_random_seed(rand_state(a[0].p), tcs_random_auto_seed());
  return TVM_OK;
}

/* Next(min, max): [min, max). max < min faults */
static TvmStatus random_next(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  return tcs_random_next(rand_state(a[0].p), a[1].i, a[2].i, &r[0].i)
             ? TVM_OK
             : tvm_fault(vm, TCS_FAULT_EMPTY_INTERVAL);
}

/* Range(min, max): [min, max]. An empty range faults */
static TvmStatus random_range(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  return tcs_random_range(rand_state(a[0].p), a[1].i, a[2].i, &r[0].i)
             ? TVM_OK
             : tvm_fault(vm, TCS_FAULT_EMPTY_INTERVAL);
}

static TvmStatus random_float(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  NONNULL_ARG(a[0].p);
  r[0].f = tcs_random_float(rand_state(a[0].p));
  return TVM_OK;
}

/* ---- HashSet<T>: a TcsDict with no value (runtime/containers) ---- */

static TvmStatus hashset_add(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsDict *d = (TcsDict *)a[0].p;
  NONNULL_ARG(d);
  int32_t at;
  bool added;
  TcsFault fault;
  if ((fault = tcs_dict_put(&vm->containers, d, tvm_key(d, a[1]), &at,
                            &added)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  vm->heap->barrier(d);
  r[0].i = added;
  return TVM_OK;
}

static TvmStatus hashset_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsDict *d = (TcsDict *)a[0].p;
  NONNULL_ARG(d);
  int32_t at;
  TcsFault fault;
  if ((fault = tcs_dict_find(&vm->containers, d, tvm_key(d, a[1]), &at)) !=
      TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  r[0].i = at >= 0;
  return TVM_OK;
}

static TvmStatus hashset_remove(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsDict *d = (TcsDict *)a[0].p;
  NONNULL_ARG(d);
  bool removed;
  TcsFault fault;
  if ((fault = tcs_dict_remove(&vm->containers, d, tvm_key(d, a[1]),
                               &removed)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  r[0].i = removed;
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

/* ---- Queue<T>. The compiler reads and writes an element through the List at
   the start of the Queue, at the index that these give ---- */

/* Enqueue: the index of the new last element, which the caller writes */
static TvmStatus queue_enqueue(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsQueue *q = (TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  void *at;
  TcsFault fault;
  if ((fault = tcs_queue_enqueue(&vm->containers, q, &at)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  vm->heap->barrier(q); /* The grown storage, and the element to come */
  r[0].i = q->items.length - 1;
  return TVM_OK;
}

/* Peek, and the first half of Dequeue: the index of the first element */
static TvmStatus queue_front(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  TcsQueue *q = (TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  void *at;
  TcsFault fault;
  if ((fault = tcs_queue_front(q, &at)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  r[0].i = q->head;
  return TVM_OK;
}

/* Dequeue, after the caller read the first element */
static TvmStatus queue_dequeue(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsQueue *q = (TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  TcsFault fault;
  if ((fault = tcs_queue_dequeue(q)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  return TVM_OK;
}

static TvmStatus queue_contains(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsQueue *q = (const TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  const TvmType *t = TVM_TYPE(q);
  r[0].i = 0;
  for (int32_t i = q->head; i < q->items.length; i++)
    if (elem_eq(vm, a[2].i, t->elem_kind, tcs_list_item(&q->items, i), &a[1])) {
      r[0].i = 1;
      break;
    }
  return TVM_OK;
}

static TvmStatus queue_count(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsQueue *q = (const TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  r[0].i = tcs_queue_count(q);
  return TVM_OK;
}

static TvmStatus queue_clear(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  TcsQueue *q = (TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  tcs_queue_clear(q);
  return TVM_OK;
}

/* foreach: the version of the items, read at the start */
static TvmStatus queue_version(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsQueue *q = (const TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  r[0].i = (int32_t)q->items.version;
  return TVM_OK;
}

/* foreach: before each step, the queue has the version and the count read at
 * the start */
static TvmStatus queue_check(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  (void)r;
  const TcsQueue *q = (const TcsQueue *)a[0].p;
  TcsFault fault;
  if ((fault = tcs_queue_check(q, (uint32_t)a[1].i, a[2].i)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  return TVM_OK;
}

/* The index in the items of element a[1] counted from the first */
static TvmStatus queue_at(TvmVm *vm, TvmSlot *a, TvmSlot *r) {
  const TcsQueue *q = (const TcsQueue *)a[0].p;
  NONNULL_ARG(q);
  void *at;
  TcsFault fault;
  if ((fault = tcs_queue_at(q, a[1].i, &at)) != TCS_FAULT_NONE)
    return tvm_fault(vm, fault);
  r[0].i = q->head + a[1].i;
  return TVM_OK;
}

/* ---- Table ---- */

/* Indexed by the number of the operation (tcsvm_builtins.h): a module calls a
   runtime function by that number */
#define TVM_BUILTIN_ROW(name, params, rets, fn)                                \
  {#name, params, rets, fn, NULL, NULL},
const TvmIntrinsic tvm_intrinsics[] = {TVM_BUILTINS(TVM_BUILTIN_ROW)};
#undef TVM_BUILTIN_ROW

const size_t tvm_nintrinsics = sizeof tvm_intrinsics / sizeof tvm_intrinsics[0];
