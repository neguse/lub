/* The rule that maps an old version of a program onto a new one
   (docs/tcs/object-model.md §6): which type is which, which field keeps its
   value, and which function a closure runs. Hot reload (the old version is the
   running module) and state loading (the old version is the type table the
   state carries) both decide with these functions, so an edit moves a value the
   same way through either. */
#ifndef TCS_MIGRATE_H
#define TCS_MIGRATE_H

#include "tcs_model.h"

#define TCS_MAP_NONE 0xFFFFFFFFu

/* What became of a type of the new version */
enum {
  TCS_MAP_SAME = 0,     /* The same shape: values are copied as they are */
  TCS_MAP_ADDED = 1,    /* The old version has no type of this name */
  TCS_MAP_RELAYOUT = 2, /* The shape changed: values are rebuilt */
  /* The old type of this name cannot become this type (another kind of type,
     another element or key, another host value). Nothing is migrated */
  TCS_MAP_MISMATCH = 3
};

/* Where the value of a field of a RELAYOUT type comes from */
enum {
  TCS_FIELD_RETAINED = 0, /* The old field of the same name, kind and type */
  TCS_FIELD_ADDED = 1,    /* No old field of this name: the zero value */
  TCS_FIELD_RESET = 2 /* The old field has another kind or type: the zero value
                       */
};

typedef struct TcsMapField {
  uint8_t source;     /* TCS_FIELD_* */
  uint16_t old_field; /* RETAINED: field number in the old type */
} TcsMapField;

typedef struct TcsMapType {
  uint8_t change;       /* TCS_MAP_* */
  uint32_t old;         /* The old type (TCS_MAP_NONE when ADDED) */
  TcsMapField *fields;  /* RELAYOUT class / struct: one per new field */
  const char *mismatch; /* MISMATCH: what differs ("has a different element") */
} TcsMapType;

typedef struct TcsMap {
  const TcsType *oldtypes, *newtypes;
  uint32_t nold, nnew;
  TcsMapType *types; /* Per new type */
  uint32_t *to; /* Per old type: the new type (TCS_MAP_NONE when the new version
                   has no type of this name: the type was removed) */
} TcsMap;

/* Maps the types of the old version onto the types of the new version.
   - Types are matched by name. Of several old types with one name only the
     first is matched: the others map to nothing, because the name cannot tell
     which of them a new type continues.
   - A class or struct is RELAYOUT when its fields differ in number, order,
     name, kind or type name, or when a struct field's struct is RELAYOUT. So a
     struct whose shape changed rebuilds every type that holds it (cells, `T?`,
     tuples and KeyValuePair are structs or classes in the table).
   - A field of a RELAYOUT type is matched by name: RETAINED when the kind and
     the type name are the same, RESET when they differ, ADDED when the old
     type has no field of that name. An old field that no new field retains is
     dropped.
   - An array, List or Dictionary is RELAYOUT when its struct element is.
   - Types of the same name whose kind, element, key or host value differ are
     MISMATCH.
   An old type with tkind 0 is only a name that old fields refer to (the old
   side does not describe it): it maps to nothing.
   Both tables must be laid out (tcs_model_layout). Returns NULL, or a message
   on failure; map can be passed to tcs_map_free either way. */
TCS_MODEL_API const char *tcs_map_types(const TcsType *oldtypes, uint32_t nold,
                                        const TcsType *newtypes, uint32_t nnew,
                                        TcsMap *map);
TCS_MODEL_API void tcs_map_free(TcsMap *map);

/* Whether a value location (kind, type) of the old version and one of the new
 * version hold the same kind of value: the same kind and the same type name */
TCS_MODEL_API int tcs_same_info(const TcsType *oldtypes, uint32_t nold,
                                TcsInfo o, const TcsType *newtypes,
                                uint32_t nnew, TcsInfo n);

/* Value migration: copies the value src of old type ot into the value dst of
   new type nt following the map. dst must be zero-filled. RETAINED fields are
   copied, struct fields recurse with the struct's own mapping, ADDED / RESET
   fields stay 0 (the caller runs the initializers later) */
TCS_MODEL_API void tcs_migrate_value(const TcsMap *map, const TcsType *ot,
                                     const char *src, const TcsType *nt,
                                     char *dst);

/* What a closure needs from a function: its name, the (kind, type) of its
 * arguments, return values and captures, and for a lambda the fingerprint of
 * its content (its body and the content of every lambda it makes) and the
 * number of lambdas its enclosing function makes (it included). print and
 * lambdas are 0 for any other function */
typedef struct TcsFunc {
  const char *name;
  uint32_t print, lambdas;
  uint16_t nparams, nrets, ncaps;
  const TcsInfo *params, *rets, *caps;
} TcsFunc;

/* Sets lambdas of every function of funcs (all the functions of one version).
 * 0 when out of memory */
TCS_MODEL_API int tcs_func_count_lambdas(TcsFunc *funcs, uint32_t n);

/* The index in funcs of the enclosing function of lambda funcs[f], when that
 * function is a lambda too (TCS_MAP_NONE otherwise, or when funcs does not
 * have it) */
TCS_MODEL_API uint32_t tcs_func_outer(const TcsFunc *funcs, uint32_t n,
                                      uint32_t f);

/* The function of the new version that a closure of old function oldfuncs[f]
   runs (TCS_MAP_NONE when there is none). A lambda is named by its identity,
   `outer<lambdaN>`: the function it is made in and its number there.
   A function that is not a lambda maps to the function of the same name.
   A lambda maps to one of the lambdas of the function its enclosing function
   maps to: the function of the same name when the enclosing function is not a
   lambda, and the one this rule gives when it is (oldfuncs holds the enclosing
   lambdas of each lambda). So a lambda never moves into another enclosing
   lambda than the one its own enclosing lambda maps to. Among those lambdas,
   with the same (kind, type name) of arguments, return values and captures, it
   is
   1. the lambda with the same number and the same content, or
   2. the only lambda with the same content (so it is found when lambdas are
      added before it, removed, or swapped), or
   3. when no lambda has its content, the lambda with the same number, only
      when the enclosing function makes as many lambdas as before (the new body
      takes effect).
   Two lambdas with the same content run the same code, so rule 1 needs no
   other lambda to lack that content. Without an answer the caller restarts */
TCS_MODEL_API uint32_t tcs_map_func(const TcsType *oldtypes, uint32_t nold,
                                    const TcsFunc *oldfuncs, uint32_t noldfuncs,
                                    uint32_t f, const TcsType *newtypes,
                                    uint32_t nnew, const TcsFunc *newfuncs,
                                    uint32_t nnewfuncs);

#endif
