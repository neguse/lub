#pragma once
#include <stddef.h>
#include <stdint.h>

// Tells contents apart: those of a file, and what a sound is made from.
uint64_t content_hash(const void *data, size_t size);
