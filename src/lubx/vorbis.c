// Lubx.Vorbis (cs-lib/lubx/Vorbis.ref.cs): turns Ogg Vorbis bytes into f32
// PCM, all at once, or as the source of a sound (src/audio.h). Not part of the
// core API.
#include "api_internal.h"
#include "content_hash.h"
#include <stdlib.h>
#include <string.h>

#define STB_VORBIS_NO_STDIO
#define STB_VORBIS_NO_PUSHDATA_API
#include "stb_vorbis.c"

// Bytes that begin to decode. The decoder reads them where they lie until it is
// closed.
typedef struct Song {
  stb_vorbis *decoder;
  int32_t channels, rate;
  uint32_t frames;
} Song;

// false for what is not Ogg Vorbis, or corrupt.
static bool song_open(Song *song, const uint8_t *data, int32_t count) {
  int error = 0;
  stb_vorbis *v =
      count > 0 ? stb_vorbis_open_memory(data, count, &error, NULL) : NULL;
  if (!v)
    return false;
  stb_vorbis_info info = stb_vorbis_get_info(v);
  // The length is known from the granule of the last page. A stream where it is
  // unknown (corrupt) is treated as unreadable.
  uint32_t frames = stb_vorbis_stream_length_in_samples(v);
  uint64_t size = (uint64_t)frames * (uint64_t)info.channels * sizeof(float);
  if (frames == 0 || size > INT32_MAX) {
    stb_vorbis_close(v);
    return false;
  }
  *song = (Song){v, info.channels, (int32_t)info.sample_rate, frames};
  return true;
}

// The next frames, interleaved. Fewer than asked for: the stream ends here, or
// goes on with what can not be decoded.
static uint32_t song_read(Song *song, float *to, uint32_t frames) {
  return (uint32_t)stb_vorbis_get_samples_float_interleaved(
      song->decoder, song->channels, to, (int)frames * song->channels);
}

LubStatus lubx_vorbis_decode(LubContext *ctx, const LubByteSource *file,
                             LubDecodedAudio *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  int32_t count;
  if (!lub_api_source(app, file, &data, &count))
    return LUB_ERROR;
  Song song;
  if (!song_open(&song, data, count))
    return LUB_NONE;
  size_t frame = (size_t)song.channels * sizeof(float);
  float *samples = (float *)lub_api_frame_memory(app, song.frames * frame);
  uint32_t frames = song_read(&song, samples, song.frames);
  stb_vorbis_close(song.decoder);
  if (!frames)
    return LUB_NONE;
  *out =
      (LubDecodedAudio){lub_api_bytes(app, samples, (int32_t)(frames * frame)),
                        song.channels, song.rate};
  return LUB_OK;
}

// A song that a sound takes its samples from, with a copy of its bytes: those
// of the game are good for one frame only.
typedef struct SongSource {
  Song song;
  uint8_t bytes[];
} SongSource;

static uint32_t source_read(void *self, float *to, uint32_t frames) {
  return song_read(&((SongSource *)self)->song, to, frames);
}

static void source_close(void *self) {
  stb_vorbis_close(((SongSource *)self)->song.decoder);
  free(self);
}

LubStatus lubx_vorbis_use_sound(LubContext *ctx, LubStr key,
                                const LubByteSource *file, int32_t version,
                                LubSoundRef *out) {
  App *app = lub_api_app(ctx);
  LubStatus kept = api_audio_keep_sound(app, key, version, "use_sound", out);
  if (kept != LUB_NONE)
    return kept;
  const uint8_t *data;
  int32_t count;
  if (!lub_api_source(app, file, &data, &count))
    return LUB_ERROR;
  SongSource *source = (SongSource *)malloc(sizeof(SongSource) + (size_t)count);
  if (!source)
    return lub_api_fail(app, "use_sound: out of memory");
  memcpy(source->bytes, data, (size_t)count);
  if (!song_open(&source->song, source->bytes, count)) {
    free(source);
    return LUB_NONE;
  }
  AudioForm form = {content_hash(data, (size_t)count), source->song.frames,
                    (uint32_t)source->song.channels,
                    (uint32_t)source->song.rate};
  return api_audio_use_source(app, key, &form,
                              (AudioSource){source, source_read, source_close},
                              version, out);
}
