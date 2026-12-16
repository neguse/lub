/* Implementation of tcs_migrate.h (docs/tcs/object-model.md §6). */
#include "tcs_migrate.h"

#include <stdlib.h>
#include <string.h>

static const char *type_name(const TcsType *types, uint32_t n, uint16_t t) {
  return t == TCS_NO_TYPE || t >= n ? "" : types[t].name;
}

TCS_MODEL_API int tcs_same_info(const TcsType *oldtypes, uint32_t nold,
                                TcsInfo o, const TcsType *newtypes,
                                uint32_t nnew, TcsInfo n) {
  return o.kind == n.kind && strcmp(type_name(oldtypes, nold, o.type),
                                    type_name(newtypes, nnew, n.type)) == 0;
}

/* ---- Types ---- */

static uint32_t name_hash(const char *s) {
  uint32_t h = 2166136261u;
  for (; *s; s++)
    h = (h ^ (uint8_t)*s) * 16777619u;
  return h;
}

/* Old type of a name: slots holds type number + 1 (open addressing). Types that
 * are only a name (tkind 0) are not in it */
static uint32_t old_named(const TcsMap *m, const uint32_t *slots, uint32_t cap,
                          const char *name) {
  for (uint32_t k = name_hash(name) & (cap - 1); slots[k];
       k = (k + 1) & (cap - 1))
    if (strcmp(m->oldtypes[slots[k] - 1].name, name) == 0)
      return slots[k] - 1;
  return TCS_MAP_NONE;
}

static int same_field(const TcsMap *m, const TcsField *of, const TcsField *nf) {
  return tcs_same_info(m->oldtypes, m->nold, (TcsInfo){of->kind, of->type},
                       m->newtypes, m->nnew, (TcsInfo){nf->kind, nf->type});
}

/* Whether the shape of new class / struct j differs from its old type. state:
   0 not decided, 1 same, 2 changed. A type being decided counts as same, which
   ends a cycle (laid out structs have none) */
static int changed(const TcsMap *m, uint8_t *state, uint32_t j) {
  if (state[j])
    return state[j] == 2;
  state[j] = 1;
  const TcsType *n = &m->newtypes[j];
  uint32_t oi = m->types[j].old;
  int c = oi == TCS_MAP_NONE || m->oldtypes[oi].tkind != n->tkind ||
          m->oldtypes[oi].nfields != n->nfields;
  for (uint32_t k = 0; !c && k < n->nfields; k++) {
    const TcsField *of = &m->oldtypes[oi].fields[k], *nf = &n->fields[k];
    c = strcmp(of->name, nf->name) != 0 || !same_field(m, of, nf) ||
        (nf->kind == TCS_K_STRUCT && nf->type < m->nnew &&
         changed(m, state, nf->type));
  }
  state[j] = c ? 2 : 1;
  return c;
}

static const char *map_fields(const TcsMap *m, TcsMapType *mt, uint32_t j) {
  const TcsType *o = &m->oldtypes[mt->old], *n = &m->newtypes[j];
  mt->fields =
      (TcsMapField *)calloc(n->nfields ? n->nfields : 1, sizeof(TcsMapField));
  if (!mt->fields)
    return "out of memory";
  for (uint32_t k = 0; k < n->nfields; k++) {
    const TcsField *nf = &n->fields[k];
    uint32_t at = 0;
    while (at < o->nfields && strcmp(o->fields[at].name, nf->name) != 0)
      at++;
    if (at == o->nfields)
      mt->fields[k].source = TCS_FIELD_ADDED;
    else if (!same_field(m, &o->fields[at], nf))
      mt->fields[k].source = TCS_FIELD_RESET;
    else
      mt->fields[k].old_field = (uint16_t)at;
  }
  return NULL;
}

TCS_MODEL_API const char *tcs_map_types(const TcsType *oldtypes, uint32_t nold,
                                        const TcsType *newtypes, uint32_t nnew,
                                        TcsMap *m) {
  memset(m, 0, sizeof *m);
  m->oldtypes = oldtypes;
  m->newtypes = newtypes;
  m->nold = nold;
  m->nnew = nnew;
  uint32_t cap = 16;
  while (cap < nold * 2u)
    cap *= 2;
  uint32_t *slots = (uint32_t *)calloc(cap, sizeof(uint32_t));
  uint8_t *state = (uint8_t *)calloc(nnew ? nnew : 1, 1);
  m->types = (TcsMapType *)calloc(nnew ? nnew : 1, sizeof(TcsMapType));
  m->to = (uint32_t *)malloc((nold ? nold : 1) * sizeof(uint32_t));
  const char *err = NULL;
  if (!slots || !state || !m->types || !m->to)
    err = "out of memory";
  for (uint32_t i = 0; !err && i < nold; i++) {
    m->to[i] = TCS_MAP_NONE;
    if (!oldtypes[i].tkind ||
        old_named(m, slots, cap, oldtypes[i].name) != TCS_MAP_NONE)
      continue;
    uint32_t k = name_hash(oldtypes[i].name) & (cap - 1);
    while (slots[k])
      k = (k + 1) & (cap - 1);
    slots[k] = i + 1;
  }
  for (uint32_t j = 0; !err && j < nnew; j++) {
    uint32_t oi = old_named(m, slots, cap, newtypes[j].name);
    m->types[j].old = oi;
    if (oi != TCS_MAP_NONE && m->to[oi] == TCS_MAP_NONE)
      m->to[oi] = j;
  }
  for (uint32_t j = 0; !err && j < nnew; j++) {
    TcsMapType *mt = &m->types[j];
    const TcsType *n = &newtypes[j];
    if (mt->old == TCS_MAP_NONE) {
      mt->change = TCS_MAP_ADDED;
      continue;
    }
    const TcsType *o = &oldtypes[mt->old];
    TcsInfo oe = {o->elem_kind, o->elem_type},
            ne = {n->elem_kind, n->elem_type};
    if (o->tkind != n->tkind) {
      mt->mismatch = "is a different kind of type";
    } else if (n->tkind == TCS_T_CLASS || n->tkind == TCS_T_STRUCT) {
      if ((o->flags ^ n->flags) & TCS_TYPEFLAG_HOST_VALUE) {
        mt->mismatch = "has a different host value";
      } else if (changed(m, state, j)) {
        mt->change = TCS_MAP_RELAYOUT;
        err = map_fields(m, mt, j);
      }
    } else if ((n->tkind == TCS_T_DICT || n->tkind == TCS_T_SET) &&
               !tcs_same_info(oldtypes, nold,
                              (TcsInfo){o->key_kind, o->key_type}, newtypes,
                              nnew, (TcsInfo){n->key_kind, n->key_type})) {
      mt->mismatch = "has a different key";
    } else if (n->tkind == TCS_T_ARRAY || n->tkind == TCS_T_LIST ||
               n->tkind == TCS_T_QUEUE || n->tkind == TCS_T_DICT) {
      if (!tcs_same_info(oldtypes, nold, oe, newtypes, nnew, ne))
        mt->mismatch = "has a different element";
      else if (n->elem_kind == TCS_K_STRUCT && n->elem_type < nnew &&
               changed(m, state, n->elem_type))
        mt->change = TCS_MAP_RELAYOUT;
    } else if (n->tkind == TCS_T_BOX && o->elem_kind != n->elem_kind) {
      mt->mismatch = "has a different element";
    }
    if (mt->mismatch)
      mt->change = TCS_MAP_MISMATCH;
  }
  free(slots);
  free(state);
  return err;
}

TCS_MODEL_API void tcs_map_free(TcsMap *m) {
  for (uint32_t j = 0; m->types && j < m->nnew; j++)
    free(m->types[j].fields);
  free(m->types);
  free(m->to);
  memset(m, 0, sizeof *m);
}

/* ---- Values ---- */

static void copy_field(const TcsMap *m, const TcsField *of, const char *src,
                       const TcsField *nf, char *dst) {
  if (of->kind != nf->kind)
    return;
  if (nf->kind == TCS_K_STRUCT) {
    tcs_migrate_value(m, &m->oldtypes[of->type], src + of->offset,
                      &m->newtypes[nf->type], dst + nf->offset);
    return;
  }
  memcpy(dst + nf->offset, src + of->offset,
         tcs_kind_size(nf->kind, (uint32_t)sizeof(void *)));
}

TCS_MODEL_API void tcs_migrate_value(const TcsMap *m, const TcsType *ot,
                                     const char *src, const TcsType *nt,
                                     char *dst) {
  const TcsMapType *mt = &m->types[nt - m->newtypes];
  if (mt->change != TCS_MAP_RELAYOUT) {
    /* The same shape: fields correspond in order (a struct field still goes
     * through its own mapping) */
    for (uint32_t k = 0; k < nt->nfields && k < ot->nfields; k++)
      copy_field(m, &ot->fields[k], src, &nt->fields[k], dst);
    return;
  }
  for (uint32_t k = 0; k < nt->nfields; k++)
    if (mt->fields[k].source == TCS_FIELD_RETAINED &&
        mt->fields[k].old_field < ot->nfields)
      copy_field(m, &ot->fields[mt->fields[k].old_field], src, &nt->fields[k],
                 dst);
}

/* ---- Functions ---- */

static int same_infos(const TcsType *oldtypes, uint32_t nold, const TcsInfo *o,
                      const TcsType *newtypes, uint32_t nnew, const TcsInfo *n,
                      uint32_t count) {
  for (uint32_t k = 0; k < count; k++)
    if (!tcs_same_info(oldtypes, nold, o[k], newtypes, nnew, n[k]))
      return 0;
  return 1;
}

/* Splits the first len bytes of a lambda name `outer<lambdaN>` into the length
 * of the outer part (the name of the function it is made in) and the number.
 * 0 if they are not a lambda name */
static int lambda_parts(const char *name, size_t len, size_t *outer,
                        uint32_t *ordinal) {
  if (len < 9 || name[len - 1] != '>')
    return 0;
  size_t at = len - 1;
  while (at > 0 && name[at - 1] >= '0' && name[at - 1] <= '9')
    at--;
  if (at == len - 1 || at < 7 || memcmp(name + at - 7, "<lambda", 7) != 0)
    return 0;
  uint32_t k = 0;
  for (size_t i = at; i < len - 1; i++)
    k = k * 10 + (uint32_t)(name[i] - '0');
  *outer = at - 7;
  *ordinal = k;
  return 1;
}

/* Whether g is a lambda made in the function named by the first outer bytes of
 * name; its number goes to ordinal */
static int made_in(const TcsFunc *g, const char *name, size_t outer,
                   uint32_t *ordinal) {
  size_t o;
  return lambda_parts(g->name, strlen(g->name), &o, ordinal) && o == outer &&
         strncmp(g->name, name, outer) == 0;
}

TCS_MODEL_API int tcs_func_count_lambdas(TcsFunc *funcs, uint32_t n) {
  /* The lambdas and the length of their outer part, so that counting the
   * lambdas of each enclosing function looks only at lambdas */
  uint32_t *at = (uint32_t *)malloc((n ? n : 1) * sizeof(uint32_t));
  size_t *outer = (size_t *)malloc((n ? n : 1) * sizeof(size_t));
  if (!at || !outer) {
    free(at);
    free(outer);
    return 0;
  }
  uint32_t nl = 0, k;
  for (uint32_t i = 0; i < n; i++) {
    funcs[i].lambdas = 0;
    if (lambda_parts(funcs[i].name, strlen(funcs[i].name), &outer[nl], &k))
      at[nl++] = i;
  }
  for (uint32_t i = 0; i < nl; i++)
    for (uint32_t j = 0; j < nl; j++)
      funcs[at[i]].lambdas +=
          (uint32_t)(outer[j] == outer[i] &&
                     strncmp(funcs[at[j]].name, funcs[at[i]].name, outer[i]) ==
                         0);
  free(at);
  free(outer);
  return 1;
}

TCS_MODEL_API uint32_t tcs_func_outer(const TcsFunc *funcs, uint32_t n,
                                      uint32_t f) {
  size_t outer, o;
  uint32_t k;
  const char *name = funcs[f].name;
  if (!lambda_parts(name, strlen(name), &outer, &k) ||
      !lambda_parts(name, outer, &o, &k))
    return TCS_MAP_NONE;
  for (uint32_t i = 0; i < n; i++)
    if (strlen(funcs[i].name) == outer &&
        strncmp(funcs[i].name, name, outer) == 0)
      return i;
  return TCS_MAP_NONE;
}

static int same_shape(const TcsType *oldtypes, uint32_t nold, const TcsFunc *f,
                      const TcsType *newtypes, uint32_t nnew,
                      const TcsFunc *g) {
  return g->nparams == f->nparams && g->nrets == f->nrets &&
         g->ncaps == f->ncaps &&
         same_infos(oldtypes, nold, f->params, newtypes, nnew, g->params,
                    f->nparams) &&
         same_infos(oldtypes, nold, f->rets, newtypes, nnew, g->rets,
                    f->nrets) &&
         same_infos(oldtypes, nold, f->caps, newtypes, nnew, g->caps, f->ncaps);
}

TCS_MODEL_API uint32_t tcs_map_func(const TcsType *oldtypes, uint32_t nold,
                                    const TcsFunc *oldfuncs, uint32_t noldfuncs,
                                    uint32_t fi, const TcsType *newtypes,
                                    uint32_t nnew, const TcsFunc *newfuncs,
                                    uint32_t nnewfuncs) {
  const TcsFunc *f = &oldfuncs[fi];
  size_t outer;
  uint32_t ordinal;
  if (!lambda_parts(f->name, strlen(f->name), &outer, &ordinal)) {
    for (uint32_t i = 0; i < nnewfuncs; i++)
      if (strcmp(newfuncs[i].name, f->name) == 0)
        return same_shape(oldtypes, nold, f, newtypes, nnew, &newfuncs[i])
                   ? i
                   : TCS_MAP_NONE;
    return TCS_MAP_NONE;
  }
  /* The function the lambdas to choose from are made in: the enclosing
   * function's own name, or what the enclosing lambda maps to. The name of a
   * lambda's enclosing function is shorter than its own, so this ends */
  const char *within = f->name;
  size_t wlen = outer, o;
  uint32_t k;
  if (lambda_parts(f->name, outer, &o, &k)) {
    uint32_t oi = tcs_func_outer(oldfuncs, noldfuncs, fi);
    uint32_t ni = oi == TCS_MAP_NONE
                      ? TCS_MAP_NONE
                      : tcs_map_func(oldtypes, nold, oldfuncs, noldfuncs, oi,
                                     newtypes, nnew, newfuncs, nnewfuncs);
    if (ni == TCS_MAP_NONE)
      return TCS_MAP_NONE;
    within = newfuncs[ni].name;
    wlen = strlen(within);
  }
  uint32_t by_print = TCS_MAP_NONE, by_print_count = 0,
           by_ordinal = TCS_MAP_NONE, siblings = 0;
  for (uint32_t i = 0; i < nnewfuncs; i++) {
    const TcsFunc *g = &newfuncs[i];
    if (!made_in(g, within, wlen, &k))
      continue;
    siblings++;
    if (!same_shape(oldtypes, nold, f, newtypes, nnew, g))
      continue;
    if (k == ordinal && g->print == f->print)
      return i;
    if (g->print == f->print) {
      by_print = i;
      by_print_count++;
    }
    if (k == ordinal)
      by_ordinal = i;
  }
  if (by_print_count == 1)
    return by_print;
  if (by_print_count == 0 && by_ordinal != TCS_MAP_NONE &&
      siblings == f->lambdas)
    return by_ordinal;
  return TCS_MAP_NONE;
}
