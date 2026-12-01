/* Enum descriptors shared by the VM and tcs2c (docs/tcs/object-model.md §4.3):
   the members of one enum type and the names Enum.ToString writes for a value.
 */
#ifndef TCS_ENUM_H
#define TCS_ENUM_H

#include <stdbool.h>
#include <stdint.h>

/* tcs2c embeds this file into the generated C and makes it static with
 * TCS_MODEL_STATIC (one switch for runtime/model) */
#ifdef TCS_MODEL_STATIC
#define TCS_ENUM_API static
#else
#define TCS_ENUM_API
#endif

/* flags */
#define TCS_ENUM_FLAGS 1u    /* [Flags] */
#define TCS_ENUM_UNSIGNED 2u /* uint underlying type */

/* Size of the slots of an enum with count members */
#define TCS_ENUM_SLOTS(count) ((count) * 2u + 1u)

/* The most names one value has (each name of a combination takes at least one
 * bit) */
#define TCS_ENUM_MAX_NAMES 32

typedef struct TcsEnum {
  /* Member values in the order of .NET's EnumInfo (ascending as unsigned). The
   * names are kept by the owner in the same order */
  const int32_t *values;
  uint32_t count;
  uint8_t flags;
  /* Hash table from a value to the member that names it (member + 1, 0 is
   * empty). TCS_ENUM_SLOTS(count) slots, zero until the first lookup fills it
   */
  uint32_t *slots;
  bool indexed;
} TcsEnum;

/* The members whose names spell value, as Enum.ToString writes it. Returns how
 * many are in out: 1 for a single name, more for a combination (written joined
 * with ", " in the order of out), 0 when value is written as a number.
 * combine asks for a combination of names even when the enum is not [Flags]
 * (format "F") */
TCS_ENUM_API uint32_t tcs_enum_names(TcsEnum *e, int32_t value, bool combine,
                                     uint32_t out[TCS_ENUM_MAX_NAMES]);

#endif
