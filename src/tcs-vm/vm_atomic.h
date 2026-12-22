// What two threads may do to a number at once. C11 has it, but not each
// compiler that lub is built with.
#ifndef VM_ATOMIC_H
#define VM_ATOMIC_H

#include <stdint.h>

#if defined(__GNUC__) || defined(__clang__)
static inline int32_t atomic_read(const int32_t *at) {
  return __atomic_load_n(at, __ATOMIC_RELAXED);
}
static inline void atomic_set_bits(int32_t *at, int32_t bits) {
  __atomic_fetch_or(at, bits, __ATOMIC_ACQ_REL);
}
static inline void atomic_clear_bits(int32_t *at, int32_t bits) {
  __atomic_fetch_and(at, ~bits, __ATOMIC_ACQ_REL);
}
static inline void atomic_add(int32_t *at, int32_t more) {
  __atomic_fetch_add(at, more, __ATOMIC_ACQ_REL);
}
// Reads it and leaves 0.
static inline int32_t atomic_take(int32_t *at) {
  return __atomic_exchange_n(at, 0, __ATOMIC_ACQ_REL);
}
static inline char *atomic_read_pointer(char *const *at) {
  return __atomic_load_n(at, __ATOMIC_RELAXED);
}
static inline void atomic_write_pointer(char **at, char *to) {
  __atomic_store_n(at, to, __ATOMIC_RELAXED);
}
#else
#include <intrin.h>
static inline int32_t atomic_read(const int32_t *at) {
  return *(const volatile int32_t *)at;
}
static inline void atomic_set_bits(int32_t *at, int32_t bits) {
  _InterlockedOr((volatile long *)at, bits);
}
static inline void atomic_clear_bits(int32_t *at, int32_t bits) {
  _InterlockedAnd((volatile long *)at, ~bits);
}
static inline void atomic_add(int32_t *at, int32_t more) {
  _InterlockedExchangeAdd((volatile long *)at, more);
}
static inline int32_t atomic_take(int32_t *at) {
  return _InterlockedExchange((volatile long *)at, 0);
}
static inline char *atomic_read_pointer(char *const *at) {
  return *(char *const volatile *)at;
}
static inline void atomic_write_pointer(char **at, char *to) {
  *(char *volatile *)at = to;
}
#endif

#endif
