// Lubx.Vorbis (cs-lib/lubx/Vorbis.ref.cs): decodes Ogg Vorbis bytes into f32
// PCM. Not part of the core API.
#include "api_internal.h"
#include <stdlib.h>

#define STB_VORBIS_NO_STDIO
#define STB_VORBIS_NO_PUSHDATA_API
#include "stb_vorbis.c"

LubStatus lubx_vorbis_decode(LubContext *ctx, const LubByteSource *file,
                             LubDecodedAudio *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  int32_t count;
  if (!lub_api_source(app, file, &data, &count))
    return LUB_ERROR;
  int error = 0;
  stb_vorbis *v =
      count > 0 ? stb_vorbis_open_memory(data, count, &error, NULL) : NULL;
  if (!v)
    return LUB_NONE; // Not Ogg Vorbis, or corrupt
  stb_vorbis_info info = stb_vorbis_get_info(v);
  int ch = info.channels;
  // The length is known from the granule of the last page. A stream where it is
  // unknown (corrupt) is treated as unreadable.
  uint64_t frames = stb_vorbis_stream_length_in_samples(v);
  uint64_t size = frames * (uint64_t)ch * sizeof(float);
  if (size > INT32_MAX)
    frames = 0;
  float *samples = NULL;
  if (frames) {
    samples = (float *)lub_api_frame_memory(app, (size_t)size);
    frames = (uint64_t)stb_vorbis_get_samples_float_interleaved(
        v, ch, samples, (int)(size / sizeof(float)));
  }
  stb_vorbis_close(v);
  if (!frames)
    return LUB_NONE;
  size = frames * (uint64_t)ch * sizeof(float);
  *out = (LubDecodedAudio){lub_api_bytes(app, samples, (int32_t)size), ch,
                           (int32_t)info.sample_rate};
  return LUB_OK;
}
