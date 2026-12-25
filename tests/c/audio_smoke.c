// Checks sounds whose samples come part by part (audio_snd_from_source,
// Lubx.Vorbis.UseSound): they mix as the same samples given at once do, a voice
// waits where there is no sample yet, and the source is closed exactly once.
// There is no device: the test mixes the frames itself.
#include "api_internal.h"
#include "audio.h"
#include <SDL3/SDL.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int failures;

#define CHECK(cond)                                                            \
  do {                                                                         \
    if (!(cond)) {                                                             \
      fprintf(stderr, "AUDIO: %s:%d: %s\n", __FILE__, __LINE__, #cond);        \
      failures++;                                                              \
    }                                                                          \
  } while (0)

#define FRAMES 100000 // 6 whole parts and a bit
#define RATE 44100
#define MIXED 800 // of 48000 Hz for each frame, so that the parts come first

static float pcm[FRAMES * 2];

// A source that gives the first `gives` frames of pcm.
typedef struct Fake {
  uint32_t given, gives;
  int closed;
} Fake;

static uint32_t fake_read(void *self, float *to, uint32_t frames) {
  Fake *f = (Fake *)self;
  CHECK(!f->closed);
  uint32_t left = f->gives - f->given;
  uint32_t n = frames < left ? frames : left;
  memcpy(to, pcm + (size_t)f->given * 2, (size_t)n * 2 * sizeof(float));
  f->given += n;
  return n;
}

static void fake_close(void *self) { ((Fake *)self)->closed++; }

static const AudioForm form = {77, FRAMES, 2, RATE};

static int by_parts(AudioState *st, Fake *f) {
  return audio_snd_from_source(st, &form,
                               (AudioSource){f, fake_read, fake_close});
}

static int voices(AudioState *st) {
  AudioInfo info;
  audio_state_info(st, &info);
  return info.active_voices;
}

static int snds(AudioState *st) {
  AudioInfo info;
  audio_state_info(st, &info);
  return info.snds;
}

// The next frames of the voices, and nothing else.
static void mix(AudioState *st, float *out, uint32_t frames, uint32_t rate) {
  memset(out, 0, (size_t)frames * 2 * sizeof(float));
  audio_mix(st, out, frames, rate);
}

static bool is_silent(const float *mixed, uint32_t frames) {
  for (uint32_t i = 0; i < frames * 2; i++)
    if (mixed[i] != 0.0f)
      return false;
  return true;
}

// The same voice of the samples given at once and part by part, frame by frame.
// pitch is never so high that a voice comes to a part before it is there.
static void mixes_the_same(bool loop, float pitch) {
  AudioState *whole = audio_state_create(NULL);
  AudioState *parts = audio_state_create(NULL);
  Fake f = {.gives = FRAMES};
  int a = audio_snd_from_pcm(whole, pcm, FRAMES, 2, RATE);
  int b = by_parts(parts, &f);
  CHECK(a && b);
  static float x[MIXED * 2], y[MIXED * 2];
  bool is_same = true, was_heard = false;
  int frames = loop ? 400 : 1000;
  for (int i = 0; i < frames; i++) {
    float volume = 0.5f + 0.4f * sinf((float)i * 0.1f);
    audio_voice(whole, "v", a, loop, volume, pitch, 0.3f);
    audio_voice(parts, "v", b, loop, volume, pitch, 0.3f);
    audio_state_frame_end(whole, 0);
    audio_state_frame_end(parts, 0);
    mix(whole, x, MIXED, 48000);
    mix(parts, y, MIXED, 48000);
    is_same = is_same && memcmp(x, y, sizeof(x)) == 0;
    was_heard = was_heard || !is_silent(y, MIXED);
    CHECK(audio_voice_playing(whole, "v") == audio_voice_playing(parts, "v"));
  }
  CHECK(is_same);
  CHECK(was_heard);
  CHECK(audio_voice_playing(parts, "v") == loop);
  CHECK(f.closed == 1);
  audio_state_destroy(whole);
  audio_state_destroy(parts);
  CHECK(f.closed == 1);
}

// A voice that starts at the end waits until everything is there, and is then
// what it is with the samples given at once.
static void waits_for_the_end(void) {
  AudioState *whole = audio_state_create(NULL);
  AudioState *parts = audio_state_create(NULL);
  Fake f = {.gives = FRAMES};
  int a = audio_snd_from_pcm(whole, pcm, FRAMES, 2, RATE);
  int b = by_parts(parts, &f);
  audio_play(parts, b, 1, -1, 0);
  static float x[MIXED * 2], y[MIXED * 2];
  while (!f.closed) {
    mix(parts, y, MIXED, 48000);
    CHECK(is_silent(y, MIXED));
    CHECK(voices(parts) == 1);
    audio_state_frame_end(parts, 0);
  }
  audio_play(whole, a, 1, -1, 0);
  while (voices(whole)) {
    mix(whole, x, MIXED, 48000);
    mix(parts, y, MIXED, 48000);
    CHECK(memcmp(x, y, sizeof(x)) == 0);
    CHECK(voices(whole) == voices(parts));
  }
  audio_state_destroy(whole);
  audio_state_destroy(parts);
}

// A voice that is faster than the parts stops at the last sample that is there,
// and goes on from it with the next part.
static void waits_in_the_middle(void) {
  AudioState *st = audio_state_create(NULL);
  Fake f = {.gives = FRAMES};
  static float mixed[AUDIO_PART * 2 * 2];
  audio_play(st, by_parts(st, &f), 1, 1, 0);
  audio_state_frame_end(st, 0);
  // At the rate of the sound, every sample is one of pcm
  mix(st, mixed, AUDIO_PART * 2, RATE);
  uint32_t last = AUDIO_PART - 2; // the one behind it is needed for it too
  CHECK(fabsf(mixed[last * 2] - pcm[last * 2]) < 1e-4f);
  CHECK(is_silent(mixed + (size_t)(last + 1) * 2, AUDIO_PART));
  CHECK(voices(st) == 1);
  audio_state_frame_end(st, 0);
  mix(st, mixed, AUDIO_PART, RATE);
  // From silence, as at the start
  CHECK(fabsf(mixed[0]) < 0.01f);
  uint32_t loud = 8000;
  CHECK(fabsf(mixed[loud * 2] - pcm[(last + 1 + loud) * 2]) < 1e-4f);
  audio_state_destroy(st);
  CHECK(f.closed == 1);
}

static void ends_with_silence(void) {
  AudioState *st = audio_state_create(NULL);
  Fake f = {.gives = AUDIO_PART + 100};
  static float mixed[FRAMES * 2];
  audio_play(st, by_parts(st, &f), 1, 1, 0);
  audio_state_frame_end(st, 0);
  CHECK(!f.closed);
  audio_state_frame_end(st, 0);
  CHECK(f.closed == 1);
  mix(st, mixed, FRAMES / 2, RATE);
  CHECK(mixed[(AUDIO_PART + 50) * 2] != 0.0f);
  CHECK(is_silent(mixed + (size_t)(AUDIO_PART + 100) * 2, 1000));
  CHECK(voices(st) == 1); // It is as long as it was said to be
  mix(st, mixed, FRAMES, RATE);
  CHECK(voices(st) == 0);
  audio_state_destroy(st);
}

static void comes_and_goes(void) {
  AudioState *st = audio_state_create(NULL);
  static float mixed[MIXED * 2];
  Fake first = {.gives = FRAMES}, again = {.gives = FRAMES};
  int id = by_parts(st, &first);
  audio_voice(st, "v", id, true, 1, 1, 0);
  audio_state_frame_end(st, 0);
  // Declared again while the parts still come (a hot reload): the same sound
  CHECK(audio_snd_retire(st, id));
  CHECK(!audio_snd_alive(st, id));
  CHECK(by_parts(st, &again) == id);
  CHECK(again.closed == 1 && again.given == 0 && !first.closed);
  CHECK(audio_snd_alive(st, id));
  audio_voice(st, "v", id, true, 1, 1, 0);
  audio_state_frame_end(st, 0);
  mix(st, mixed, MIXED, 48000);
  CHECK(audio_voice_playing(st, "v") && voices(st) == 1);
  // The samples themselves are another sound: nothing says that they are those
  CHECK(audio_snd_from_pcm(st, pcm, FRAMES, 2, RATE) != id);

  // Nobody declares it any more. It is there until its voice has faded out
  CHECK(audio_snd_retire(st, id));
  audio_state_frame_end(st, 0);
  CHECK(!first.closed);
  while (voices(st))
    mix(st, mixed, MIXED, 48000);
  audio_state_frame_end(st, 0);
  CHECK(first.closed == 1 && first.given < FRAMES);
  CHECK(snds(st) == 1);

  // A voice that waits, and is not declared any more, goes too
  Fake waits = {.gives = FRAMES};
  audio_voice(st, "w", by_parts(st, &waits), false, 1, -1, 0);
  audio_state_frame_end(st, 0);
  audio_state_frame_end(st, 0);
  CHECK(voices(st) == 1);
  mix(st, mixed, MIXED, 48000);
  CHECK(voices(st) == 0 && !waits.closed);

  // What can not be a sound is closed at once, and the rest with the state
  Fake wrong = {.gives = FRAMES};
  AudioForm six = {78, FRAMES, 6, RATE};
  CHECK(!audio_snd_from_source(st, &six,
                               (AudioSource){&wrong, fake_read, fake_close}));
  CHECK(wrong.closed == 1);
  audio_state_destroy(st);
  CHECK(waits.closed == 1 && first.closed == 1);
}

// A song mixes as what Vorbis.Decode makes of it, and does not read the bytes
// of the game after the frame that gave them.
static void a_song(void) {
  SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
  LubHostOpts opts = {.headless = true};
  LubContext *ctx = lub_host_create(&opts);
  CHECK(ctx != NULL);
  size_t size = 0;
  uint8_t *file =
      (uint8_t *)SDL_LoadFile("tests/cs/data/test_vorbis_parts.ogg", &size);
  CHECK(file != NULL);
  if (!ctx || !file)
    return;
  App *app = lub_api_app(ctx);
  LubByteSource source = {.which = LUB_BYTE_SOURCE_BYTE_LIST,
                          .of.byte_list = {file, (int32_t)size}};
  LubDecodedAudio all;
  LubSoundRef whole, parts, other;
  CHECK(lubx_vorbis_decode(ctx, &source, &all) == LUB_OK);
  LubSampleSource samples = {.which = LUB_SAMPLE_SOURCE_BYTES,
                             .of.bytes = all.samples};
  CHECK(lub_audio_use_sound(ctx, lub_str_c("whole"), &samples, all.channels,
                            all.rate, 1, &whole) == LUB_OK);
  CHECK(lubx_vorbis_use_sound(ctx, lub_str_c("parts"), &source, 1, &parts) ==
        LUB_OK);
  CHECK(lubx_vorbis_use_sound(ctx, lub_str_c("other"), &source, 1, &other) ==
        LUB_OK);
  CHECK(other.id == parts.id && parts.id != whole.id);
  // The key has this version already, and the bytes are not looked at
  CHECK(lubx_vorbis_use_sound(
            ctx, lub_str_c("parts"),
            &(LubByteSource){.which = LUB_BYTE_SOURCE_BYTE_LIST}, 1,
            &other) == LUB_OK &&
        other.id == parts.id);
  memset(file, 0xff, size);
  CHECK(lubx_vorbis_use_sound(ctx, lub_str_c("none"), &source, 1, &other) ==
        LUB_NONE);
  SDL_free(file);

  static float x[MIXED * 2], y[MIXED * 2];
  int frames = 0;
  audio_play(app->audio, whole.id, 1, 1, 0);
  for (; voices(app->audio); frames++)
    mix(app->audio, x, MIXED, 48000);
  CHECK(frames > 3); // The song has more than one part
  // One after the other, on the same voices: x and y are the same frame
  float *heard = (float *)calloc((size_t)frames, sizeof(x));
  audio_play(app->audio, whole.id, 1, 1, 0);
  for (int i = 0; heard && i < frames; i++)
    mix(app->audio, heard + (size_t)i * MIXED * 2, MIXED, 48000);
  audio_play(app->audio, parts.id, 1, 1, 0);
  for (int i = 0; heard && i < frames; i++) {
    audio_state_frame_end(app->audio, 0);
    mix(app->audio, y, MIXED, 48000);
    CHECK(memcmp(heard + (size_t)i * MIXED * 2, y, sizeof(y)) == 0);
  }
  CHECK(voices(app->audio) == 0);
  CHECK(heard && !is_silent(heard, (uint32_t)frames * MIXED));
  free(heard);
  lub_host_destroy(ctx);
}

int main(void) {
  uint32_t seed = 1;
  for (size_t i = 0; i < SDL_arraysize(pcm); i++) {
    seed = seed * 1664525 + 1013904223;
    // Never 0, which silence is told by
    pcm[i] = 0.1f + 0.5f * (float)(seed >> 8) / (float)(1 << 24);
  }
  mixes_the_same(false, 1);
  mixes_the_same(true, 1.37f);
  waits_for_the_end();
  waits_in_the_middle();
  ends_with_silence();
  comes_and_goes();
  a_song();
  if (!failures)
    puts("audio smoke: PASS");
  return failures ? 1 : 0;
}
