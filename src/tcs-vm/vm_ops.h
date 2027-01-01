// The operations of the VM: OP(name, form, traits).
//
// The form says of each of a, b, c, d what it is, in two characters. W: a
// register that the operation sets; R: one that it reads, and it reads all
// before it sets one. Behind it stand the bytes: 1 4 8 p (a pointer) n (as many
// as the step says). I: a number. J: where to jump. The code of vm_code.c that
// joins and leaves out operations goes by the form alone, so a form that says
// something else than vm_run.c does is a bug that shows far away.
//
// PURE: nothing but the register is changed, so it can go when nobody reads
// that. CALL: runs other code of the program in a new frame at b. What was put
// there is read, and gone afterwards. END: the next operation does not follow.
#ifndef VM_OPS_H
#define VM_OPS_H

// Where a value can have any size there is one operation for each usual size.
// While a function is being written, there is only the one that ends with N.
#define OPS_SIZED(OP, name, form, traits)                                      \
  OP(name##_1, form, traits)                                                   \
  OP(name##_4, form, traits)                                                   \
  OP(name##_8, form, traits)                                                   \
  OP(name##_12, form, traits)                                                  \
  OP(name##_16, form, traits)                                                  \
  OP(name##_N, form, traits)

#define OPS_WHOLE(OP, kind, n)                                                 \
  OP(ADD_##kind, "W" n "R" n "R" n, PURE)                                      \
  OP(SUBTRACT_##kind, "W" n "R" n "R" n, PURE)                                 \
  OP(MULTIPLY_##kind, "W" n "R" n "R" n, PURE)                                 \
  OP(DIVIDE_##kind, "W" n "R" n "R" n, 0)                                      \
  OP(REMAINDER_##kind, "W" n "R" n "R" n, 0)                                   \
  OP(AND_##kind, "W" n "R" n "R" n, PURE)                                      \
  OP(OR_##kind, "W" n "R" n "R" n, PURE)                                       \
  OP(XOR_##kind, "W" n "R" n "R" n, PURE)                                      \
  OP(SHIFT_LEFT_##kind, "W" n "R" n "R4", PURE)                                \
  OP(SHIFT_RIGHT_##kind, "W" n "R" n "R4", PURE)                               \
  OP(SHIFT_RIGHT_UNSIGNED_##kind, "W" n "R" n "R4", PURE)                      \
  OP(NEGATE_##kind, "W" n "R" n, PURE)

#define OPS_REAL(OP, kind, n)                                                  \
  OP(ADD_##kind, "W" n "R" n "R" n, PURE)                                      \
  OP(SUBTRACT_##kind, "W" n "R" n "R" n, PURE)                                 \
  OP(MULTIPLY_##kind, "W" n "R" n "R" n, PURE)                                 \
  OP(DIVIDE_##kind, "W" n "R" n "R" n, PURE)                                   \
  OP(REMAINDER_##kind, "W" n "R" n "R" n, PURE)                                \
  OP(NEGATE_##kind, "W" n "R" n, PURE)

// vm_code.c counts from the first one of these.
#define OPS_RELATIONS(OP, kind, n)                                             \
  OP(EQUAL_##kind, "W1R" n "R" n, PURE)                                        \
  OP(UNEQUAL_##kind, "W1R" n "R" n, PURE)                                      \
  OP(LESS_##kind, "W1R" n "R" n, PURE)                                         \
  OP(LESS_OR_EQUAL_##kind, "W1R" n "R" n, PURE)                                \
  OP(JUMP_EQUAL_##kind, "R" n "R" n "J.", 0)                                   \
  OP(JUMP_UNEQUAL_##kind, "R" n "R" n "J.", 0)                                 \
  OP(JUMP_LESS_##kind, "R" n "R" n "J.", 0)                                    \
  OP(JUMP_LESS_OR_EQUAL_##kind, "R" n "R" n "J.", 0)

#define VM_OPS(OP)                                                             \
  OPS_SIZED(OP, COPY, "WnRn", PURE)                                            \
  OP(INT, "W4I.", PURE)                                                        \
  OP(BYTE, "W1I.", PURE)                                                       \
  OP(WIDE, "W8", PURE)    /* c and d: the 8 bytes */                           \
  OP(POINTER, "Wp", PURE) /* c and d: the pointer */                           \
                                                                               \
  OPS_SIZED(OP, LOAD_STATIC, "WnI.", PURE)                                     \
  OPS_SIZED(OP, STORE_STATIC, "RnI.", 0)                                       \
  OPS_SIZED(OP, LOAD, "WnRpI.", PURE)                                          \
  OPS_SIZED(OP, STORE, "RpI.Rn", 0)                                            \
  OP(STORE_POINTER, "RpI.Rn", 0)                                               \
  OP(STORE_POINTERS, "RpI.Rn", 0)                                              \
  OP(STORE_INT, "RpI.I.", 0)                                                   \
  OP(STORE_BYTE, "RpI.I.", 0)                                                  \
  OPS_SIZED(OP, ITEM, "WnRpR4", 0)                                             \
  /* d: the size of an item in the lower half, and which byte of it in the     \
     upper one */                                                              \
  OPS_SIZED(OP, ITEM_PART, "WnRpR4", 0)                                        \
  OPS_SIZED(OP, SET_ITEM, "RpR4Rn", 0)                                         \
  OP(SET_ITEM_POINTER, "RpR4Rn", 0)                                            \
  OP(SET_ITEM_POINTERS, "RpR4Rn", 0)                                           \
  OPS_SIZED(OP, ADD_ITEM, "RpRn", 0)                                           \
  OP(ADD_ITEM_POINTER, "RpRn", 0)                                              \
  OP(ADD_ITEM_POINTERS, "RpRn", 0)                                             \
  OP(APPEND, "RpRp", 0)                                                        \
  OP(APPEND_MEMORY, "RpRp", 0)                                                 \
  OP(INSERT, "RpR4Rn", 0)                                                      \
  OP(REMOVE, "RpR4", 0)                                                        \
  OP(CLEAR, "Rp", 0)                                                           \
                                                                               \
  OPS_WHOLE(OP, INT, "4")                                                      \
  OPS_WHOLE(OP, LONG, "8")                                                     \
  OPS_REAL(OP, FLOAT, "4")                                                     \
  OPS_REAL(OP, DOUBLE, "8")                                                    \
  OP(ADD_INT_K, "W4R4I.", PURE)                                                \
  OP(MULTIPLY_INT_K, "W4R4I.", PURE)                                           \
  OP(DIVIDE_INT_K, "W4R4I.", PURE)                                             \
  OP(REMAINDER_INT_K, "W4R4I.", PURE)                                          \
  OP(AND_INT_K, "W4R4I.", PURE)                                                \
  OP(SHIFT_LEFT_INT_K, "W4R4I.", PURE)                                         \
  OP(SHIFT_RIGHT_INT_K, "W4R4I.", PURE)                                        \
  OP(SHIFT_RIGHT_UNSIGNED_INT_K, "W4R4I.", PURE)                               \
  OP(ADD_FLOAT_K, "W4R4I.", PURE)                                              \
  OP(MULTIPLY_FLOAT_K, "W4R4I.", PURE)                                         \
                                                                               \
  OP(BYTE_TO_INT, "W4R1", PURE)                                                \
  OP(INT_TO_LONG, "W8R4", PURE)                                                \
  OP(INT_TO_FLOAT, "W4R4", PURE)                                               \
  OP(INT_TO_DOUBLE, "W8R4", PURE)                                              \
  OP(LONG_TO_FLOAT, "W4R8", PURE)                                              \
  OP(LONG_TO_DOUBLE, "W8R8", PURE)                                             \
  OP(FLOAT_TO_BYTE, "W1R4", PURE)                                              \
  OP(FLOAT_TO_INT, "W4R4", PURE)                                               \
  OP(FLOAT_TO_LONG, "W8R4", PURE)                                              \
  OP(FLOAT_TO_DOUBLE, "W8R4", PURE)                                            \
  OP(DOUBLE_TO_BYTE, "W1R8", PURE)                                             \
  OP(DOUBLE_TO_INT, "W4R8", PURE)                                              \
  OP(DOUBLE_TO_LONG, "W8R8", PURE)                                             \
  OP(DOUBLE_TO_FLOAT, "W4R8", PURE)                                            \
                                                                               \
  OPS_RELATIONS(OP, INT, "4")                                                  \
  OPS_RELATIONS(OP, LONG, "8")                                                 \
  OPS_RELATIONS(OP, FLOAT, "4")                                                \
  OPS_RELATIONS(OP, DOUBLE, "8")                                               \
  OP(JUMP_NOT_LESS_FLOAT, "R4R4J.", 0)                                         \
  OP(JUMP_NOT_LESS_OR_EQUAL_FLOAT, "R4R4J.", 0)                                \
  OP(JUMP_NOT_LESS_DOUBLE, "R8R8J.", 0)                                        \
  OP(JUMP_NOT_LESS_OR_EQUAL_DOUBLE, "R8R8J.", 0)                               \
  OP(EQUAL_INT_K, "W1R4I.", PURE)                                              \
  OP(UNEQUAL_INT_K, "W1R4I.", PURE)                                            \
  OP(JUMP_EQUAL_INT_K, "R4I.J.", 0)                                            \
  OP(JUMP_UNEQUAL_INT_K, "R4I.J.", 0)                                          \
  OP(JUMP_LESS_INT_K, "R4I.J.", 0)                                             \
  OP(JUMP_LESS_OR_EQUAL_INT_K, "R4I.J.", 0)                                    \
  OP(JUMP_GREATER_INT_K, "R4I.J.", 0)                                          \
  OP(JUMP_GREATER_OR_EQUAL_INT_K, "R4I.J.", 0)                                 \
  OP(JUMP_LESS_COUNT, "R4RpJ.", 0) /* less than the length of a list */        \
  OP(EQUAL_BYTE, "W1R1R1", PURE)                                               \
  OP(EQUAL_POINTER, "W1RpRp", PURE)                                            \
  OP(EQUAL_STRING, "W1RpRp", PURE)                                             \
  OP(IS_NULL, "W1Rp", PURE)                                                    \
  OP(IS_THERE, "W1Rp", PURE)                                                   \
  OP(NOT, "W1R1", PURE)                                                        \
                                                                               \
  OP(NEW_BOX, "WpRnI.", PURE)                                                  \
  OP(NEW_OBJECT, "WpI.I.", PURE)                                               \
  OP(NEW_LIST, "WpRnI.", PURE)                                                 \
  OP(NEW_FILLED, "WpR4RnI.", PURE) /* d: the type of the list */               \
  OP(NEW_STRING, "WpRnI.", PURE)                                               \
  OP(NEW_FUNC, "WpRnI.", PURE)                                                 \
  OP(CHECK_CASE, "R4I.", 0)                                                    \
  OP(CHECK_THERE, "Rp", 0)                                                     \
                                                                               \
  OP(CALL_FUNCTION, "WnI.", CALL)                                              \
  OP(CALL_INTERFACE, "WnI.I.", CALL)                                           \
  OP(CALL_FUNC, "WnI.Rp", CALL)                                                \
  OP(CALL_EXTERNAL, "WnI.I.I.", 0)                                             \
                                                                               \
  OP(JUMP, "J.", END)                                                          \
  OP(JUMP_TRUE, "R1J.", 0)                                                     \
  OP(JUMP_FALSE, "R1J.", 0)                                                    \
  OP(JUMP_NULL, "RpJ.", 0)                                                     \
  OP(JUMP_THERE, "RpJ.", 0)                                                    \
  OP(SWITCH, "R4I.I.J.", END)                                                  \
  OP(RETURN_NONE, "", END)                                                     \
  OPS_SIZED(OP, RETURN, "Rn", END)                                             \
  OP(STOP, "Rp", END)                                                          \
  OP(LEAVE, "", END)                                                           \
                                                                               \
  /* Only in functions that are watched (vm_watch.c). MARK: a statement        \
     begins. a: its number, b: where `this` is, or 0. MARK_AGAIN: it goes on   \
     after a call. VALUE: a: the number of a Site. c and d: the Mark, the      \
     Site. */                                                                  \
  OP(MARK, "I.I.", 0)                                                          \
  OP(MARK_AGAIN, "I.I.", 0)                                                    \
  OP(VALUE, "I.Rn", 0)                                                         \
  OP(ZERO_FRAME, "I.I.", 0)                                                    \
  OP(ZERO_OBJECT, "RpI.", 0)                                                   \
                                                                               \
  /* c and d: the Function. WRITE: it has no code yet. OWNER: what stands in   \
     front of this is its code. Nobody runs it. */                             \
  OP(WRITE, "", END)                                                           \
  OP(OWNER, "", END)                                                           \
                                                                               \
  /* Rows of a table: TARGET behind a SWITCH, ARGUMENT, the place of a         \
     register, behind a CALL_EXTERNAL. */                                      \
  OP(TARGET, "J.", END)                                                        \
  OP(ARGUMENT, "Rn", 0)                                                        \
                                                                               \
  /* These are only there while a function is being written. BEGIN says that a \
     register gets a new value, which the next operations put together. */     \
  OP(BEGIN, "Wn", PURE)                                                        \
  OP(LABEL, "", 0)                                                             \
  OP(GONE, "", 0)

enum { PURE = 1, CALL = 2, END = 4 };

typedef enum Operation {
#define OP(name, form, traits) name##_OPERATION,
  VM_OPS(OP)
#undef OP
      OPERATIONS
} Operation;

#endif
