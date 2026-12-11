// Gfx.UseBuffer / UseBufferArray do not read data when the given version
// matches the stored version, for INDEX buffers as well as STORAGE buffers.
// Verified deterministically by making the data page unreadable on the
// matching-version call: any read faults immediately.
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
static int make_calls;
static int update_calls;
static uint32_t uploaded[8];
static size_t uploaded_bytes;

static BackendBuffer fake_make_buffer(SglBufferType type, const void *data,
                                      size_t bytes) {
  (void)type;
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

static const RenderBackend fake_backend = {
    .name = "fake",
    .make_buffer = fake_make_buffer,
    .update_buffer = fake_update_buffer,
    .destroy_buffer = fake_destroy_buffer,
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
  float *data = (float *)alloc_page(&page_size);
  CHECK(data != NULL);
  if (!data)
    return 1;
  data[0] = 0.0f;
  data[1] = 1.0f;
  data[2] = 2.0f;

  Process proc;
  memset(&proc, 0, sizeof(proc));
  proc.phase = APP_PHASE_POST_BACKEND;

  App app;
  memset(&app, 0, sizeof(app));
  app.proc = &proc;
  app.resource_frame = 1;
  app.declare_epoch = 1;
  int32_t handle_counter = 0;
  res_table_init(&app.res, &handle_counter);

  const RenderBackend *saved_backend = g_backend;
  g_backend = &fake_backend;
  LubContext *ctx = lub_api_ctx(&app);

  int32_t ver1 = 1;
  int32_t ver2 = 2;
  LubHandle h_ib = 0, h_iba = 0, h_sb = 0;

  // Initial declarations read and upload the index and storage data.
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("ib"), SGL_BUFFER_INDEX, data, 3,
                           &ver1, &h_ib) == LUB_OK);
  CHECK(h_ib != 0 && make_calls == 1);
  CHECK(uploaded_bytes == 3 * sizeof(uint32_t));
  CHECK(uploaded[0] == 0 && uploaded[1] == 1 && uploaded[2] == 2);

  CHECK(lub_gfx_use_buffer_array(ctx, lub_str_c("iba"), SGL_BUFFER_INDEX, data,
                                 3, &ver1, &h_iba) == LUB_OK);
  CHECK(h_iba != 0 && make_calls == 2);

  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), SGL_BUFFER_STORAGE, data, 3,
                           &ver1, &h_sb) == LUB_OK);
  CHECK(h_sb != 0 && make_calls == 3);

  // Next frame: re-assert with the same version while the data page is
  // unreadable. Neither INDEX nor STORAGE may touch data.
  app.resource_frame = 2;
  app.declare_epoch = 2;
  CHECK(set_page_readable(data, page_size, false));

  LubHandle h2 = 0;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("ib"), SGL_BUFFER_INDEX, data, 3,
                           &ver1, &h2) == LUB_OK);
  CHECK(h2 == h_ib);

  h2 = 0;
  CHECK(lub_gfx_use_buffer_array(ctx, lub_str_c("iba"), SGL_BUFFER_INDEX, data,
                                 3, &ver1, &h2) == LUB_OK);
  CHECK(h2 == h_iba);

  h2 = 0;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("sb"), SGL_BUFFER_STORAGE, data, 3,
                           &ver1, &h2) == LUB_OK);
  CHECK(h2 == h_sb);
  CHECK(make_calls == 3 && update_calls == 0);

  // Empty data (count <= 0) is still rejected even when the version matches.
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("ib"), SGL_BUFFER_INDEX, data, 0,
                           &ver1, &h2) == LUB_ERROR);

  // Declaring a different version in the same frame still conflicts.
  CHECK(set_page_readable(data, page_size, true));
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("ib"), SGL_BUFFER_INDEX, data, 3,
                           &ver2, &h2) == LUB_ERROR);

  // Next frame: bumping the version reads the new data and updates the buffer.
  app.resource_frame = 3;
  app.declare_epoch = 3;
  data[0] = 3.0f;
  data[1] = 4.0f;
  data[2] = 5.0f;
  CHECK(lub_gfx_use_buffer(ctx, lub_str_c("ib"), SGL_BUFFER_INDEX, data, 3,
                           &ver2, &h2) == LUB_OK);
  CHECK(h2 == h_ib && update_calls == 1);
  CHECK(uploaded[0] == 3 && uploaded[1] == 4 && uploaded[2] == 5);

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
