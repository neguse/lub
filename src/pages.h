#pragma once
#include <stdbool.h>
#include <stddef.h>

// Bytes that are kept many times with little changed in them, such as the state
// of a game in each of its last frames.
//
// They are cut into pages, and a page that is the same as the one at that place
// in others is not kept again but shared with them. Each Pages still stands for
// itself: it is read and freed whatever has become of the others. So one can go
// to any frame at once and forget any of them, which a row of differences would
// not allow.
//
// Smaller pages take less for what has changed and more for the pointers, of
// which each Pages has its own. For a state of some MB both are about the same.
enum { PAGE_BYTES = 4096 };

// {0} has no bytes
typedef struct Pages {
  struct Page **all;
  size_t size; // of the bytes
} Pages;

// Gives p these bytes in the place of those it has. What is the same in `like`
// is shared: any Pages will do, also p itself, or NULL. held counts the memory,
// and is the same one for all that can come to share. false without memory,
// and then nothing has changed.
bool pages_set(Pages *p, const void *bytes, size_t size, const Pages *like,
               size_t *held);
// Writes the bytes of p, p->size of them.
void pages_read(const Pages *p, void *to);
void pages_free(Pages *p, size_t *held);
