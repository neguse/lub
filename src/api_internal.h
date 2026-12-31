// Helpers shared by the implementation of the C API (include/lub/lub_api.h).
// LubContext is the App itself.
#pragma once
#include "app.h"
#include "lub/lub_api.h"
#include "shader.h"
#include <stdbool.h>
#include <stddef.h>

static inline App *lub_api_app(LubContext *ctx) { return (App *)ctx; }
static inline LubContext *lub_api_ctx(App *app) { return (LubContext *)app; }

// Write the message to last_error and return LUB_ERROR.
LubStatus lub_api_fail(App *app, const char *fmt, ...);

// Memory that is good until the end of the frame, for what a function of the
// API gives back. Never NULL.
void *lub_api_frame_memory(App *app, size_t size);
void *lub_api_frame_copy(App *app, const void *from, size_t size);
LubStr lub_api_frame_str(App *app, const char *text);

// Bytes: an id of this frame for memory that is good until its end.
LubBytes lub_api_bytes(App *app, const void *ptr, int32_t count);
// What the id stands for. false (after lub_api_fail) for one of another frame.
bool lub_api_bytes_of(App *app, LubBytes bytes, const uint8_t **ptr,
                      int32_t *count);
// The bytes of an argument, whichever way the game gave them.
bool lub_api_source(App *app, const LubByteSource *source, const uint8_t **ptr,
                    int32_t *count);

// Ids of textures that are not in the resource table: the main target
// (Gfx.MainTex) and the render target of an XR eye (XrView.Target).
// begin_pass resolves them.
#define LUB_MAIN_TEX (-1)
#define LUB_XR_EYE_TEX(eye) (-2 - (eye))
static inline int lub_xr_eye_of(int32_t id) {
  return id == -2 || id == -3 ? (int)(-2 - id) : -1;
}

static inline LubStr lub_str_c(const char *s) {
  LubStr r = {s, s ? (int32_t)strlen(s) : 0};
  return r;
}

static inline bool lub_str_eq(LubStr a, const char *b) {
  size_t n = strlen(b);
  return (size_t)a.len == n && memcmp(a.ptr, b, n) == 0;
}

// NUL-terminated copy.
// false if it does not fit in cap.
static inline bool lub_str_copy(LubStr s, char *buf, size_t cap) {
  if (s.len < 0 || (size_t)s.len >= cap)
    return false;
  if (s.len > 0)
    memcpy(buf, s.ptr, (size_t)s.len);
  buf[s.len] = '\0';
  return true;
}

// Compile the shader for the target the current backend uses.
// On export, also put the output for the other targets used by the player of
// the export's target OS into the generated cache.
bool shader_compile_for_backend(const char *vs, const char *fs,
                                ShaderBlob *out_vs, ShaderBlob *out_fs,
                                ShaderReflection *out_refl, char *err,
                                size_t err_size);
bool shader_compile_compute_for_backend(const char *cs, ShaderBlob *out_cs,
                                        ShaderReflection *out_refl, char *err,
                                        size_t err_size);

// The forms that tcs has to write the functions for the GPU in, so that the two
// above can compile them: those of every target of this run, NULL behind the
// last (compiler.h). On export it is right once the OS is known (export_begin).
const char *const *shader_forms(void);

// Maximum key length (including the terminating NUL).
#define LUB_KEY_MAX 256

// Called at the end of the frame (app_frame_end).
// Sweep of queues / snds declared by key.
void api_gfx_frame_end(App *app);
void api_audio_frame_end(App *app);
// In the guaranteed mode, whether the readbacks to deliver this frame have
// arrived from the GPU (checked by app_frame_waits_for_gpu).
bool api_gfx_readbacks_due_ready(App *app);
// Hand over the backing data of a frame-scoped view.
// Freed by app_frame_end.
// So that calling the same API again in the same frame does not break the
// previous view, APIs that return views do not reuse results and hand them over
// here instead.
void app_frame_garbage_push(App *app, void *ptr);
// Hand over data that needs a release function other than free (stb bitmaps,
// etc.).
void app_frame_garbage_push_fn(App *app, void *ptr, void (*free_fn)(void *));
// Release all handed-over data, and start lub_api_frame_memory and
// lub_api_bytes over (app_frame_end).
void app_frame_garbage_drain(App *app);
// The same, for good (app_shutdown).
void app_frame_garbage_free(App *app);

// Release the state owned by api_*.c (readback queues, decode / poll views).
// Called by app_shutdown.
void api_gfx_shutdown(App *app);
// The queues of Gfx.RequestRead
void api_gfx_drop_reads(App *app);
// Gives the mouse back to the window when Input.CaptureMouse of this app holds
// it.
void api_input_release_mouse(App *app);
void api_audio_shutdown(App *app);
// Sweep of apps opened with App.Use, and the cleanup that closes all of them
// (api_app.c). The app the inspection APIs look at: the app itself for
// App.Self, otherwise the app opened with App.Use (NULL if closed)
App *api_app_observed(App *app, LubAppRef ref);
// Before the frame of the opener is submitted: the last frame of the apps that
// are not declared any more, or of all of them.
void api_app_close_unused(App *app, bool all);
void api_app_shutdown(App *app);
void api_io_shutdown(App *app);

// Audio.KeepSound for the function fn, which an error names. LUB_NONE: the
// sound has to be declared.
LubStatus api_audio_keep_sound(App *app, LubStr key, int32_t version,
                               const char *fn, LubSoundRef *out);
// Audio.UseSound with the samples of source, behind api_audio_keep_sound.
// source is closed also when it fails (audio_snd_from_source).
LubStatus api_audio_use_source(App *app, LubStr key, const AudioForm *form,
                               AudioSource source, int32_t version,
                               LubSoundRef *out);

// Hand the arrays of m over to the frame, as positions, normals and indices of
// out (whose rest becomes empty). m becomes empty.
struct SnMesh;
void api_mesh_take(App *app, struct SnMesh *m, LubMeshData *out);
