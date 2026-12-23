// Gfx.UseBuffer and Gfx.UseIndices do not read data when the given version
// matches the stored version.
// Verified deterministically by making the data page unreadable on the
// matching-version call: any read faults immediately.
// A buffer or a texture that the backend cannot make is an error, and the next
// declaration tries again. The room that a buffer gets as it grows is not
// needed for that.
#include "api_internal.h"
#include "backend.h"
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#ifdef _WIN32
#include <windows.h>
#else
#include <sys/mman.h>
#include <unistd.h>
#endif

static int failures;

#define CHECK(cond)                                                            \
  do {                                                                         \
    if (!(cond)) {                                                             \
      fprintf(stderr, "USE_BUFFER: %s:%d: %s\n", __FILE__, __LINE__, #cond);   \
      failures++;                                                              \
    }                                                                          \
  } while (0)

static BackendBuffer next_buf = 1;
static bool out_of_memory;
static size_t largest = SIZE_MAX;
static int make_calls;
static int update_calls;
static uint32_t uploaded[8];
static size_t uploaded_bytes;

static BackendBuffer fake_make_buffer(SglBufferType type, const void *data,
                                      size_t bytes) {
  (void)type;
  if (out_of_memory || bytes > largest)
    return 0;
  make_calls++;
  uploaded_bytes = bytes;
  if (data && bytes <= sizeof(uploaded))
    memcpy(uploaded, data, bytes);
  return next_buf++;
}

static void fake_update_buffer(BackendBuffer h, const void *data,
                               size_t bytes) {
  (void)h;
  update_calls++;
  uploaded_bytes = bytes;
  if (data && bytes <= sizeof(uploaded))
    memcpy(uploaded, data, bytes);
}

static void fake_destroy_buffer(BackendBuffer h) { (void)h; }

static BackendImage fake_make_image(const ImageDesc *desc) {
  (void)desc;
  return out_of_memory ? 0 : 1;
}

static void fake_destroy_image(BackendImage h) { (void)h; }

static const RenderBackend fake_backend = {
    .name = "fake",
    .make_buffer = fake_make_buffer,
    .update_buffer = fake_update_buffer,
    .destroy_buffer = fake_destroy_buffer,
    .make_image = fake_make_image,
    .destroy_image = fake_destroy_image,
};

static void *alloc_page(size_t *out_size) {
#ifdef _WIN32
  SYSTEM_INFO si;
  GetSystemInfo(&si);
  *out_size = si.dwPageSize;
  return VirtualAlloc(NULL, *out_size, MEM_COMMIT | MEM_RESERVE,
                      PAGE_READWRITE);
#else
  long ps = sysconf(_SC_PAGESIZE);
  *out_size = ps > 0 ? (size_t)ps : 4096;
  void *p = mmap(NULL, *out_size, PROT_READ | PROT_WRITE,
                 MAP_PRIVATE | MAP_ANONYMOUS, -1, 0);
  return p == MAP_FAILED ? NULL : p;
#endif
}

static bool set_page_readable(void *page, size_t size, bool readable) {
#ifdef _WIN32
  DWORD old_prot = 0;
  return VirtualProtect(page, size, readable ? PAGE_READWRITE : PAGE_NOACCESS,
                        &old_prot) != 0;
#else
  return mprotect(page, size,
                  readable ? (PROT_READ | PROT_WRITE) : PROT_NONE) == 0;
#endif
}

static void free_page(void *page, size_t size) {
#ifdef _WIN32
  (void)size;
  VirtualFree(page, 0, MEM_RELEASE);
#else
  munmap(page, size);
#endif
}

int main(void) {
  size_t page_size = 0;
  int32_t *data = (int32_t *)alloc_page(&page_size);
  CHECK(data != NULL);
  if (!data)
    return 1;
  data[0] = 0;
  data[1] = 1;
  data[2] = 2;

  Process proc;
  memset(&proc, 0, sizeof(proc));
  proc.phase = APP_PHASE_POST_BACKEND;

  App app;
  memset(&app, 0, sizeof(app));
  app.proc = &proc;
  app.resource_frame = 1;
  app.declare_epoch = 1;
  int32_t handle_counter = 0;
  res_table_init(&app.res, &handle_counter, &app.versions);

  const RenderBackend *saved_backend = g_backend;
  g_backend = &fake_backend;
  LubContext *ctx = lub_api_ctx(&app);

  LubBufferRef indices = {0}, floats = {0};

  // Initial declarations read and upload the data.
  CHECK(lub_gfx_use_indices(ctx, lub_str_c("ib"), data, 3, 1, &indices) ==
        LUB_OK);
  CHECK(indices.id != 0 && make_calls == 1);
  CHECK(uploaded_bytes == 3 * sizeof(uint32_t));
  CHECK(uploaded[0] == 0 && uploaded[1] == 1 && uploaded[2] == 2);

  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), data, 3, 4, 1, &floats) ==
        LUB_OK);
  CHECK(floats.id != 0 && make_calls == 2);

  // Next frame: re-assert with the same version while the data page is
  // unreadable.
  app.resource_frame = 2;
  app.declare_epoch = 2;
  CHECK(set_page_readable(data, page_size, false));

  LubBufferRef again = {0};
  CHECK(lub_gfx_use_indices(ctx, lub_str_c("ib"), data, 3, 1, &again) ==
        LUB_OK);
  CHECK(again.id == indices.id);

  again.id = 0;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), data, 3, 4, 1, &again) ==
        LUB_OK);
  CHECK(again.id == floats.id);
  CHECK(make_calls == 2 && update_calls == 0);

  // Empty data is still rejected even when the version matches.
  CHECK(lub_gfx_use_indices(ctx, lub_str_c("ib"), data, 0, 1, &again) ==
        LUB_ERROR);

  // Declaring a different version in the same frame still conflicts.
  CHECK(set_page_readable(data, page_size, true));
  CHECK(lub_gfx_use_indices(ctx, lub_str_c("ib"), data, 3, 2, &again) ==
        LUB_ERROR);

  // Next frame: bumping the version reads the new data and updates the buffer.
  app.resource_frame = 3;
  app.declare_epoch = 3;
  data[0] = 3;
  data[1] = 4;
  data[2] = 5;
  CHECK(lub_gfx_use_indices(ctx, lub_str_c("ib"), data, 3, 2, &again) ==
        LUB_OK);
  CHECK(again.id == indices.id && update_calls == 1);
  CHECK(uploaded[0] == 3 && uploaded[1] == 4 && uploaded[2] == 5);

  // KeepBuffer uses what is there, and there is nothing under a new version.
  app.resource_frame = 4;
  app.declare_epoch = 4;
  CHECK(lub_gfx_keep_buffer(ctx, lub_str_c("ib"), 2, &again) == LUB_OK);
  CHECK(again.id == indices.id);
  CHECK(lub_gfx_keep_buffer(ctx, lub_str_c("sb"), 7, &again) == LUB_NONE);
  CHECK(make_calls == 2 && update_calls == 1);

  LubTextureOptions image = {.filter = LUB_GFX_FILTER_LINEAR,
                             .wrap = LUB_GFX_WRAP_CLAMP,
                             .target = true};
  LubTextureRef texture;
  out_of_memory = true;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("new"), data, 3, 4, 1, &again) ==
        LUB_ERROR);
  CHECK(strstr(lub_last_error(ctx), "a buffer of 12 bytes cannot be made"));
  CHECK(lub_gfx_use_texture_empty(ctx, lub_str_c("tex"), 8, 4,
                                  LUB_GFX_PIXEL_FORMAT_RGBA8, &image,
                                  &texture) == LUB_ERROR);
  CHECK(strstr(lub_last_error(ctx), "a 8x4 rgba8 texture cannot be made"));
  app.resource_frame = 5;
  app.declare_epoch = 5;
  out_of_memory = false;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("new"), data, 3, 4, 1, &again) ==
        LUB_OK);
  CHECK(lub_gfx_use_texture_empty(ctx, lub_str_c("tex"), 8, 4,
                                  LUB_GFX_PIXEL_FORMAT_RGBA8, &image,
                                  &texture) == LUB_OK);

  // From 3 values to 5: with room for 8, or without where that is too much
  data[4] = 9;
  app.resource_frame = 6;
  app.declare_epoch = 6;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("new"), data, 5, 4, 2, &again) ==
        LUB_OK);
  data[4] = 8;
  largest = 5 * sizeof(int32_t);
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), data, 5, 4, 2, &again) ==
        LUB_OK);
  CHECK(uploaded_bytes == 5 * sizeof(int32_t) && uploaded[4] == 8);
  app.resource_frame = 7;
  app.declare_epoch = 7;
  update_calls = 0;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("new"), data, 6, 4, 3, &again) ==
        LUB_OK);
  CHECK(update_calls == 1);
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), data, 6, 4, 3, &again) ==
        LUB_ERROR);
  CHECK(strstr(lub_last_error(ctx), "a buffer of 24 bytes cannot be made"));

  res_table_shutdown(&app.res);
  g_backend = saved_backend;
  free_page(data, page_size);

  if (failures) {
    fprintf(stderr, "USE_BUFFER: %d failure(s)\n", failures);
    return 1;
  }
  puts("use_buffer smoke OK");
  return 0;
}
