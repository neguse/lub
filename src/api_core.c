#include "api_internal.h"
#include "log.h"
#include <SDL3/SDL.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

LubStatus lub_api_fail(App *app, const char *fmt, ...) {
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(app->last_error, sizeof(app->last_error), fmt, ap);
  va_end(ap);
  return LUB_ERROR;
}

const char *lub_last_error(LubContext *ctx) {
  return lub_api_app(ctx)->last_error;
}

// Fit for every type that is given out. max_align_t is not in the C of MSVC.
typedef union {
  int64_t whole;
  double real;
  void *pointer;
} Unit;

// Blocks of memory for one frame. A block is kept for the next frame, so that
// after some frames nothing is allocated any more.
struct FrameMemory {
  struct FrameMemory *next;
  size_t size, used;
  Unit units[];
};

void *lub_api_frame_memory(App *app, size_t size) {
  const size_t align = sizeof(Unit);
  size = (size + align - 1) / align * align;
  struct FrameMemory *m = app->frame_memory;
  if (!m || m->size - m->used < size) {
    size_t room = size > 65536 ? size : 65536;
    m = (struct FrameMemory *)malloc(sizeof(*m) + room);
    if (!m) {
      log_error("out of memory (%zu bytes)", room);
      abort();
    }
    m->next = app->frame_memory;
    m->size = room;
    m->used = 0;
    app->frame_memory = m;
  }
  void *at = (char *)m->units + m->used;
  m->used += size;
  return at;
}

void *lub_api_frame_copy(App *app, const void *from, size_t size) {
  void *to = lub_api_frame_memory(app, size);
  if (size > 0)
    memcpy(to, from, size);
  return to;
}

LubStr lub_api_frame_str(App *app, const char *text) {
  size_t len = text ? strlen(text) : 0;
  return (LubStr){(const char *)lub_api_frame_copy(app, text, len),
                  (int32_t)len};
}

// The table of Bytes. An id counts on from frame to frame, so that one of an
// earlier frame is known as such. The count is kept here too: the one in the
// Bytes of the game is only for reading.
struct FrameBytes {
  struct {
    const uint8_t *ptr;
    int32_t count;
  } *at;
  int32_t first, count, cap;
};

LubBytes lub_api_bytes(App *app, const void *ptr, int32_t count) {
  struct FrameBytes *t = app->frame_bytes;
  if (!t) {
    t = (struct FrameBytes *)calloc(1, sizeof(*t));
    if (!t)
      abort();
    t->first = 1;
    app->frame_bytes = t;
  }
  if (t->count == t->cap) {
    t->cap = t->cap ? t->cap * 2 : 16;
    void *at = realloc(t->at, (size_t)t->cap * sizeof(*t->at));
    if (!at)
      abort();
    t->at = at;
  }
  t->at[t->count].ptr = (const uint8_t *)ptr;
  t->at[t->count].count = count;
  return (LubBytes){t->first + t->count++, count};
}

bool lub_api_bytes_of(App *app, LubBytes bytes, const uint8_t **ptr,
                      int32_t *count) {
  const struct FrameBytes *t = app->frame_bytes;
  int32_t i = t ? bytes.id - t->first : -1;
  if (!t || i < 0 || i >= t->count) {
    lub_api_fail(app,
                 "bytes: used after the frame that gave them (Bytes.ToList "
                 "keeps a copy)");
    return false;
  }
  *ptr = t->at[i].ptr;
  *count = t->at[i].count;
  return true;
}

bool lub_api_source(App *app, const LubByteSource *source, const uint8_t **ptr,
                    int32_t *count) {
  if (source->which == LUB_BYTE_SOURCE_BYTES)
    return lub_api_bytes_of(app, source->of.bytes, ptr, count);
  *ptr = source->of.byte_list.items;
  *count = source->of.byte_list.count;
  return true;
}

LubStatus lub_bytes_at(LubContext *ctx, LubBytes bytes, int32_t index,
                       uint8_t *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *ptr;
  int32_t count;
  if (!lub_api_bytes_of(app, bytes, &ptr, &count))
    return LUB_ERROR;
  if (index < 0 || index >= count)
    return lub_api_fail(app, "bytes: index %d of %d", index, count);
  *out = ptr[index];
  return LUB_OK;
}

LubStatus lub_bytes_to_list(LubContext *ctx, LubBytes bytes,
                            const uint8_t **out, int32_t *out_count) {
  return lub_api_bytes_of(lub_api_app(ctx), bytes, out, out_count) ? LUB_OK
                                                                   : LUB_ERROR;
}

// Keeps the largest block.
static void frame_memory_reset(App *app) {
  struct FrameMemory *kept = NULL;
  for (struct FrameMemory *m = app->frame_memory; m;) {
    struct FrameMemory *next = m->next;
    if (!kept || m->size > kept->size) {
      free(kept);
      kept = m;
    } else {
      free(m);
    }
    m = next;
  }
  if (kept) {
    kept->next = NULL;
    kept->used = 0;
  }
  app->frame_memory = kept;
}

struct FrameGarbage {
  void *ptr;
  void (*free_fn)(void *);
};

void app_frame_garbage_push_fn(App *app, void *ptr, void (*free_fn)(void *)) {
  if (!ptr)
    return;
  if (app->frame_garbage_count >= app->frame_garbage_cap) {
    int cap = app->frame_garbage_cap ? app->frame_garbage_cap * 2 : 16;
    struct FrameGarbage *grown = (struct FrameGarbage *)realloc(
        app->frame_garbage, sizeof(*grown) * (size_t)cap);
    if (!grown) {
      free_fn(ptr); // If it cannot be handed over, free it on the spot (the
                    // view is already broken)
      return;
    }
    app->frame_garbage = grown;
    app->frame_garbage_cap = cap;
  }
  struct FrameGarbage *g = &app->frame_garbage[app->frame_garbage_count++];
  g->ptr = ptr;
  g->free_fn = free_fn;
}

void app_frame_garbage_push(App *app, void *ptr) {
  app_frame_garbage_push_fn(app, ptr, free);
}

void app_frame_garbage_drain(App *app) {
  for (int i = 0; i < app->frame_garbage_count; ++i)
    app->frame_garbage[i].free_fn(app->frame_garbage[i].ptr);
  app->frame_garbage_count = 0;
  frame_memory_reset(app);
  if (app->frame_bytes) {
    app->frame_bytes->first += app->frame_bytes->count;
    app->frame_bytes->count = 0;
  }
}

void app_frame_garbage_free(App *app) {
  app_frame_garbage_drain(app);
  free(app->frame_garbage);
  app->frame_garbage = NULL;
  app->frame_garbage_count = app->frame_garbage_cap = 0;
  free(app->frame_memory);
  app->frame_memory = NULL;
  if (app->frame_bytes)
    free(app->frame_bytes->at);
  free(app->frame_bytes);
  app->frame_bytes = NULL;
}
