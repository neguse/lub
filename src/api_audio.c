// C API of Audio: sounds declared by key from raw PCM, swept when their
// declarations stop.
#include "api_internal.h"
#include "audio.h"
#include <math.h>
#include <stdlib.h>
#include <string.h>

static AudioState *audio_lazy(App *app) {
  if (!app->audio)
    app->audio = audio_state_create(app->proc->window == NULL);
  return app->audio;
}

// Table of snds declared by key.
// audio.c assigns the snd handles themselves after deduping by content, so
// multiple keys can point to the same snd.
typedef struct AudioSndEntry {
  char key[AUDIO_KEY_MAX];
  int32_t snd;
  Version version;
  int64_t last_seen_frame;
} AudioSndEntry;

struct AudioSnds {
  AudioSndEntry *e;
  int n, cap;
};

static struct AudioSnds *snds_lazy(App *app) {
  if (!app->audio_snds)
    app->audio_snds = (struct AudioSnds *)calloc(1, sizeof(struct AudioSnds));
  return app->audio_snds;
}

static bool read_key(App *app, LubStr key, char out[AUDIO_KEY_MAX],
                     const char *fn) {
  if (key.len > 0 && lub_str_copy(key, out, AUDIO_KEY_MAX))
    return true;
  lub_api_fail(app, "%s: key must be 1 to %d bytes", fn, AUDIO_KEY_MAX - 1);
  return false;
}

static AudioSndEntry *snd_entry_find(struct AudioSnds *s, LubStr key) {
  for (int i = 0; i < s->n; ++i)
    if (lub_str_eq(key, s->e[i].key))
      return &s->e[i];
  return NULL;
}

// Retire it if no other entry points to the same snd.
static void snd_release(App *app, struct AudioSnds *s, int32_t snd) {
  for (int i = 0; i < s->n; ++i)
    if (s->e[i].snd == snd)
      return;
  if (app->audio)
    audio_snd_retire(app->audio, snd);
}

LubStatus api_audio_keep_sound(App *app, LubStr key, int32_t version,
                               const char *fn, LubSoundRef *out) {
  char kbuf[AUDIO_KEY_MAX];
  if (!read_key(app, key, kbuf, fn))
    return LUB_ERROR;
  struct AudioSnds *s = snds_lazy(app);
  AudioSndEntry *e = s ? snd_entry_find(s, key) : NULL;
  if (!e || !version_is(&app->versions, &e->version, version))
    return LUB_NONE;
  e->last_seen_frame = app->resource_frame;
  out->id = e->snd;
  return LUB_OK;
}

LubStatus lub_audio_keep_sound(LubContext *ctx, LubStr key, int32_t version,
                               LubSoundRef *out) {
  return api_audio_keep_sound(lub_api_app(ctx), key, version, "keep_sound",
                              out);
}

// The table, with room for one more entry. A sound is made after this: without
// an entry nothing would ever free it.
static struct AudioSnds *snds_with_room(App *app) {
  struct AudioSnds *s = snds_lazy(app);
  if (!audio_lazy(app) || !s) {
    lub_api_fail(app, "audio: state create failed");
    return NULL;
  }
  if (s->n == s->cap) {
    int cap = s->cap ? s->cap * 2 : 16;
    AudioSndEntry *grown =
        (AudioSndEntry *)realloc(s->e, sizeof(AudioSndEntry) * (size_t)cap);
    if (!grown) {
      lub_api_fail(app, "use_sound: out of memory");
      return NULL;
    }
    s->e = grown;
    s->cap = cap;
  }
  return s;
}

// From here on key, which api_audio_keep_sound has read, stands for the sound
// with this id. 0: audio.c did not take it.
static LubStatus snd_declare(App *app, struct AudioSnds *s, LubStr key,
                             int32_t id, int32_t version, LubSoundRef *out) {
  if (id == 0)
    return lub_api_fail(app, "use_sound: rejected (too many sounds, or a wrong "
                             "number of channels or rate)");
  AudioSndEntry *e = snd_entry_find(s, key);
  if (!e) {
    e = &s->e[s->n++];
    *e = (AudioSndEntry){.snd = id};
    lub_str_copy(key, e->key, sizeof(e->key));
    e->version.key = version_key(VERSION_SOUND, e->key);
  } else if (e->snd != id) {
    int32_t old = e->snd;
    e->snd = id;
    snd_release(app, s, old);
  }
  version_give(&app->versions, &e->version, version);
  e->last_seen_frame = app->resource_frame;
  out->id = id;
  return LUB_OK;
}

LubStatus lub_audio_use_sound(LubContext *ctx, LubStr key,
                              const LubSampleSource *samples, int32_t channels,
                              int32_t rate, int32_t version, LubSoundRef *out) {
  App *app = lub_api_app(ctx);
  LubStatus kept = api_audio_keep_sound(app, key, version, "use_sound", out);
  if (kept != LUB_NONE)
    return kept;
  const float *pcm = samples->of.float_list.items;
  int32_t count = samples->of.float_list.count;
  if (samples->which == LUB_SAMPLE_SOURCE_BYTES) {
    const uint8_t *bytes;
    if (!lub_api_bytes_of(app, samples->of.bytes, &bytes, &count))
      return LUB_ERROR;
    if (count % (int32_t)sizeof(float) != 0)
      return lub_api_fail(app, "use_sound: %d bytes are not a list of f32",
                          count);
    pcm = (const float *)(const void *)bytes;
    count /= (int32_t)sizeof(float);
  }
  if (count <= 0 || channels <= 0 || count % channels != 0)
    return lub_api_fail(app,
                        "use_sound: %d samples do not divide by %d channels",
                        count, channels);
  struct AudioSnds *s = snds_with_room(app);
  if (!s)
    return LUB_ERROR;
  int id = audio_snd_from_pcm(app->audio, pcm, (uint32_t)(count / channels),
                              (uint32_t)channels, (uint32_t)rate);
  return snd_declare(app, s, key, id, version, out);
}

LubStatus api_audio_use_source(App *app, LubStr key, const AudioForm *form,
                               AudioSource source, int32_t version,
                               LubSoundRef *out) {
  struct AudioSnds *s = snds_with_room(app);
  if (!s) {
    source.close(source.self);
    return LUB_ERROR;
  }
  int id = audio_snd_from_source(app->audio, form, source);
  return snd_declare(app, s, key, id, version, out);
}

void api_audio_frame_end(App *app) {
  struct AudioSnds *s = app->audio_snds;
  if (!s || app->resource_sweep_after_frames <= 0)
    return;
  int64_t cf = app->resource_frame;
  int64_t thr = (int64_t)app->resource_sweep_after_frames;
  for (int i = 0; i < s->n;) {
    if (cf - s->e[i].last_seen_frame > thr) {
      int32_t snd = s->e[i].snd;
      version_drop(&app->versions, &s->e[i].version);
      s->e[i] = s->e[s->n - 1];
      s->n--;
      snd_release(app, s, snd);
    } else {
      ++i;
    }
  }
}

LubStatus lub_audio_decode(LubContext *ctx, const LubByteSource *file,
                           LubDecodedAudio *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  int32_t count;
  if (!lub_api_source(app, file, &data, &count))
    return LUB_ERROR;
  uint32_t frames = 0, channels = 0, rate = 0;
  float *samples = count > 0 ? audio_decode_bytes(data, (size_t)count, &frames,
                                                  &channels, &rate)
                             : NULL;
  if (!samples)
    return LUB_NONE;
  app_frame_garbage_push(app, samples);
  size_t size = (size_t)frames * channels * sizeof(float);
  if (size > INT32_MAX)
    return lub_api_fail(app, "audio_decode: the sound is too long");
  *out = (LubDecodedAudio){lub_api_bytes(app, samples, (int32_t)size),
                           (int32_t)channels, (int32_t)rate};
  return LUB_OK;
}

static bool snd_check(App *app, AudioState *st, LubSoundRef sound,
                      const char *fn) {
  if (audio_snd_alive(st, sound.id))
    return true;
  lub_api_fail(app, "%s: sound %d is not declared", fn, (int)sound.id);
  return false;
}

// Every value is smoothed from the one before, so a NaN would never go away,
// and it would silence all the other voices too.
static bool check_finite(App *app, const char *fn, float volume, float pitch,
                         float pan) {
  if (isfinite(volume) && isfinite(pitch) && isfinite(pan))
    return true;
  lub_api_fail(app, "%s: a value must not be NaN or infinite", fn);
  return false;
}

LubStatus lub_audio_play(LubContext *ctx, LubSoundRef sound, float volume,
                         float pitch, float pan) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "audio_play");
    digest_i32(app, sound.id);
  }
  // Do not play while the same frame is being recreated from recorded input
  AudioState *st = app->replaying ? NULL : audio_lazy(app);
  if (!st)
    return LUB_OK;
  if (!snd_check(app, st, sound, "audio_play") ||
      !check_finite(app, "audio_play", volume, pitch, pan))
    return LUB_ERROR;
  audio_play(st, sound.id, volume, pitch, pan);
  return LUB_OK;
}

LubStatus lub_audio_voice(LubContext *ctx, LubStr key, LubSoundRef sound,
                          float volume, float pitch, float pan, bool loop) {
  App *app = lub_api_app(ctx);
  char kbuf[AUDIO_KEY_MAX];
  if (!read_key(app, key, kbuf, "audio_voice"))
    return LUB_ERROR;
  AudioState *st = app->replaying ? NULL : audio_lazy(app);
  if (!st)
    return LUB_OK;
  if (!snd_check(app, st, sound, "audio_voice") ||
      !check_finite(app, "audio_voice", volume, pitch, pan))
    return LUB_ERROR;
  audio_voice(st, kbuf, sound.id, loop, volume, pitch, pan);
  return LUB_OK;
}

LubStatus lub_audio_voice_playing(LubContext *ctx, LubStr key, bool *out) {
  App *app = lub_api_app(ctx);
  char kbuf[AUDIO_KEY_MAX];
  if (!read_key(app, key, kbuf, "audio_voice_playing"))
    return LUB_ERROR;
  *out = app->audio && audio_voice_playing(app->audio, kbuf);
  return LUB_OK;
}

LubStatus lub_audio_master_volume(LubContext *ctx, float volume) {
  App *app = lub_api_app(ctx);
  AudioState *st = app->replaying ? NULL : audio_lazy(app);
  if (!st)
    return LUB_OK;
  if (!check_finite(app, "audio_master_volume", volume, 1.0f, 0.0f))
    return LUB_ERROR;
  audio_master_volume(st, volume);
  return LUB_OK;
}

void game_host_volume(App *app, float volume) {
  AudioState *st = audio_lazy(app);
  if (st)
    audio_listener_volume(st, volume);
}

LubStatus lub_audio_info(LubContext *ctx, LubAudioInfo *out) {
  memset(out, 0, sizeof(*out));
  AudioState *st = audio_lazy(lub_api_app(ctx));
  if (!st)
    return LUB_OK;
  AudioInfo info;
  audio_state_info(st, &info);
  *out = (LubAudioInfo){info.device, (int32_t)info.rate, info.active_voices,
                        info.snds};
  return LUB_OK;
}

void api_audio_shutdown(App *app) {
  if (!app->audio_snds)
    return;
  free(app->audio_snds->e);
  free(app->audio_snds);
  app->audio_snds = NULL;
}
