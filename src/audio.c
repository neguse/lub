#include "audio.h"
#include "content_hash.h"
#include "log.h"

#include <SDL3/SDL.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

#define MA_NO_ENGINE
#define MA_NO_NODE_GRAPH
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_GENERATION
#include "miniaudio.h"

#define AUDIO_MAX_SNDS 256
#define AUDIO_MAX_VOICES 64
// Of the voices that no device plays
#define AUDIO_UNHEARD_RATE 48000

// voice state machine.
// Only the game thread does FREE→CLAIMED→PLAYING/STOPPING, and only the thread
// that mixes does PLAYING/STOPPING→FREE. It does not touch a voice while
// CLAIMED, so the game thread can initialize it without a lock.
enum {
  V_FREE = 0,
  V_CLAIMED,
  V_PLAYING,
  V_STOPPING,
};

typedef struct Snd {
  float *pcm; // interleaved f32, allocated by the game thread and reclaimed in
              // frame_end
  uint32_t frames;
  uint32_t channels; // 1 or 2
  uint32_t rate;
  uint64_t hash;       // For content dedupe (content_hash)
  bool from_source;    // hash is AudioForm.contents, and pcm cannot be compared
  AudioSource source;  // Gives the frames from `there` on. Empty at the end
  SDL_AtomicInt there; // How many frames of pcm may be mixed
  uint32_t gen; // Handle generation. Advanced on free to reject stale handles
  bool in_use;
  bool retired; // Declarations stopped. lookup fails; reclaimed once the voices
                // detach
  SDL_AtomicInt alive; // 0 = freed. The mix drops the voices that reference it
  SDL_AtomicInt refs;  // Number of attached voices
} Snd;

typedef struct Voice {
  SDL_AtomicInt state;
  int snd_idx;
  uint32_t snd_gen;
  uint32_t spawn_gen; // Identifies slot reuse (game thread only)
  bool loop;
  // targets: written by the game thread, read by the mix (float bits)
  SDL_AtomicU32 t_vol, t_pitch, t_pan;
  // Of the thread that mixes (the game thread initializes them while CLAIMED)
  double pos; // Playback position in frames
  float c_vol, c_pitch, c_pan;
} Voice;

// Game-side ledger of declared voices.
// Enforces "the same voice as long as declarations of the same key continue"
// and "a key that ended naturally does not fire again until its declarations
// stop".
typedef struct Declared {
  bool in_use;
  bool ended; // The voice ended naturally. Tombstone until the key goes away
  char key[AUDIO_KEY_MAX];
  int snd_id;
  bool loop;
  int voice_idx;
  uint32_t voice_gen;
  uint64_t declared_frame;
} Declared;

struct AudioState {
  Snd snds[AUDIO_MAX_SNDS];
  Voice voices[AUDIO_MAX_VOICES];
  Declared declared[AUDIO_MAX_VOICES];
  uint64_t frame;

  AudioDevice *device; // NULL: nothing is heard
  bool on_device;      // The device mixes the voices. Until then the frames do
  AudioState *next;    // In the list of the device
  bool started;        // The voices move on, with a device or without
  double owed;         // The samples that the frames have not mixed yet
  SDL_AtomicU32 master, listener; // float bits
};

static uint32_t f2b(float f) {
  uint32_t b;
  memcpy(&b, &f, sizeof(b));
  return b;
}

static float b2f(uint32_t b) {
  float f;
  memcpy(&f, &b, sizeof(f));
  return f;
}

// ---------------------------------------------------------------------------
// mixer (the thread of the device, or the game thread while it mixes unheard)

static void voice_detach(Voice *v, Snd *snd) {
  SDL_AddAtomicInt(&snd->refs, -1);
  SDL_SetAtomicInt(&v->state, V_FREE);
}

void audio_mix(AudioState *st, float *out, uint32_t nframes, uint32_t rate) {
  const float master =
      b2f(SDL_GetAtomicU32(&st->master)) * b2f(SDL_GetAtomicU32(&st->listener));
  // One-pole smoothing of each sample, with a tau of 5 ms and of 20 ms
  const float k_vol = 1.0f - expf(-1.0f / (0.005f * (float)rate));
  const float k_pitch = 1.0f - expf(-1.0f / (0.020f * (float)rate));

  for (int vi = 0; vi < AUDIO_MAX_VOICES; vi++) {
    Voice *v = &st->voices[vi];
    int state = SDL_GetAtomicInt(&v->state);
    if (state != V_PLAYING && state != V_STOPPING)
      continue;
    Snd *snd = &st->snds[v->snd_idx];
    if (!SDL_GetAtomicInt(&snd->alive) || snd->gen != v->snd_gen) {
      voice_detach(v, snd);
      continue;
    }
    const float *pcm = snd->pcm;
    const uint32_t there = (uint32_t)SDL_GetAtomicInt(&snd->there);
    const double sf = (double)snd->frames;
    const uint32_t ch = snd->channels;
    const double step_scale = (double)snd->rate / (double)rate;
    const float t_vol =
        state == V_STOPPING ? 0.0f : b2f(SDL_GetAtomicU32(&v->t_vol));
    const float t_pitch = b2f(SDL_GetAtomicU32(&v->t_pitch));
    const float t_pan = b2f(SDL_GetAtomicU32(&v->t_pan));

    double pos = v->pos;
    float c_vol = v->c_vol, c_pitch = v->c_pitch, c_pan = v->c_pan;
    bool ended = false;

    for (uint32_t i = 0; i < nframes; i++) {
      if (v->loop) {
        pos = fmod(pos, sf);
        if (pos < 0.0)
          pos += sf;
        if (pos >= sf) // What is a hair below 0 is rounded up to it
          pos = 0.0;
      } else if (pos < 0.0 || pos >= sf - 1.0) {
        ended = true;
        break;
      }
      uint32_t i0 = (uint32_t)pos;
      float fr = (float)(pos - (double)i0);
      uint32_t i1 = i0 + 1;
      if (i1 >= snd->frames)
        i1 = v->loop ? 0 : i0;
      if (i0 >= there || i1 >= there) {
        // Not there yet. The voice stays where it is, and goes on from volume 0
        // as at its start, which prevents a click
        c_vol = 0.0f;
        ended = state == V_STOPPING;
        break;
      }
      c_vol += (t_vol - c_vol) * k_vol;
      c_pitch += (t_pitch - c_pitch) * k_pitch;
      c_pan += (t_pan - c_pan) * k_vol;
      float l, r;
      if (ch == 1) {
        float s = pcm[i0] + (pcm[i1] - pcm[i0]) * fr;
        l = r = s;
      } else {
        l = pcm[i0 * 2] + (pcm[i1 * 2] - pcm[i0 * 2]) * fr;
        r = pcm[i0 * 2 + 1] + (pcm[i1 * 2 + 1] - pcm[i0 * 2 + 1]) * fr;
      }
      float gl = c_pan > 0.0f ? 1.0f - c_pan : 1.0f;
      float gr = c_pan < 0.0f ? 1.0f + c_pan : 1.0f;
      float g = c_vol * master;
      out[i * 2] += l * g * gl;
      out[i * 2 + 1] += r * g * gr;

      pos += (double)c_pitch * step_scale;

      if (state == V_STOPPING && c_vol < 0.0002f) {
        ended = true;
        break;
      }
    }

    v->pos = pos;
    v->c_vol = c_vol;
    v->c_pitch = c_pitch;
    v->c_pan = c_pan;
    if (ended)
      voice_detach(v, snd);
  }
}

static void mix_unheard(AudioState *st, double dt) {
  float dropped[512 * 2] = {0};
  st->owed += dt * AUDIO_UNHEARD_RATE;
  while (st->owed >= 1.0) {
    uint32_t count = st->owed < 512.0 ? (uint32_t)st->owed : 512;
    audio_mix(st, dropped, count, AUDIO_UNHEARD_RATE);
    st->owed -= count;
  }
}

// ---------------------------------------------------------------------------
// device

enum {
  DEVICE_NONE = 0, // The next AudioState opens it, also after a try that failed
  DEVICE_OPENING,
  DEVICE_OPEN,
  DEVICE_LEFT, // lub ended while it was opening. Its thread frees it
};

// What the thread of the device has to do with it
enum { DEVICE_PLAYS = 0, DEVICE_RESTS, DEVICE_ENDS };

struct AudioDevice {
  SDL_AtomicInt state;
  SDL_AtomicInt task;
  SDL_Mutex *lock;     // Of the list, and held while the list is mixed
  AudioState *heard;   // The first of those that it mixes, linked by next
  SDL_Thread *thread;  // Opens and closes it (game thread only)
  SDL_Semaphore *told; // Posted behind task. NULL until a thread needs it
  ma_context context;
  ma_device ma;
};

static void device_mix(ma_device *ma, void *out, const void *in,
                       ma_uint32 nframes) {
  (void)in;
  AudioDevice *dev = (AudioDevice *)ma->pUserData;
  // out comes with zeros, and miniaudio clips what is in it afterwards
  SDL_LockMutex(dev->lock);
  for (AudioState *st = dev->heard; st; st = st->next)
    audio_mix(st, (float *)out, nframes, ma->sampleRate);
  SDL_UnlockMutex(dev->lock);
}

static bool device_open(AudioDevice *dev) {
  ma_device_config cfg = ma_device_config_init(ma_device_type_playback);
  cfg.playback.format = ma_format_f32;
  cfg.playback.channels = 2;
  cfg.sampleRate = 0; // device native
  cfg.dataCallback = device_mix;
  cfg.pUserData = dev;
  ma_context *context = NULL;
#ifdef SDL_PLATFORM_IOS
  // miniaudio defaults to the playback category, which plays even when the
  // mute switch is on. Game audio uses ambient (follows mute and mixes with
  // other apps' audio). The native rate before the audio session is decided
  // is unreliable, so request 48 kHz.
  cfg.sampleRate = 48000;
  ma_context_config ctx_cfg = ma_context_config_init();
  ctx_cfg.coreaudio.sessionCategory = ma_ios_session_category_ambient;
  if (ma_context_init(NULL, 0, &ctx_cfg, &dev->context) != MA_SUCCESS)
    return false;
  context = &dev->context;
#endif
  if (ma_device_init(context, &cfg, &dev->ma) == MA_SUCCESS) {
    if (ma_device_start(&dev->ma) == MA_SUCCESS)
      return true;
    ma_device_uninit(&dev->ma);
  }
  if (context)
    ma_context_uninit(context);
  return false;
}

static void device_close(AudioDevice *dev) {
  bool own_context = dev->ma.pContext == &dev->context;
  ma_device_uninit(&dev->ma);
  if (own_context)
    ma_context_uninit(&dev->context);
}

static void device_free(AudioDevice *dev) {
  // SDL on Windows can destroy none, not even NULL, before it has created one
  if (dev->told)
    SDL_DestroySemaphore(dev->told);
  SDL_DestroyMutex(dev->lock);
  free(dev);
}

// False when lub has ended in the meantime.
static bool device_opened(AudioDevice *dev, bool is_open) {
  if (!SDL_CompareAndSwapAtomicInt(&dev->state, DEVICE_OPENING,
                                   is_open ? DEVICE_OPEN : DEVICE_NONE))
    return false;
  if (is_open)
    SDL_Log("audio: device OK (%s, %u Hz)",
            ma_get_backend_name(dev->ma.pContext->backend), dev->ma.sampleRate);
  else
    SDL_Log("audio: there is no device to play on");
  return true;
}

#ifndef __EMSCRIPTEN__
// miniaudio must not open or close two devices at the same time. One that was
// left may still be opening when lub starts again in this process (.NET), so
// the lock outlives them.
static SDL_Mutex *one_at_a_time;

// Does what dev->task says until that is the end.
static void device_work(AudioDevice *dev) {
  bool rests = false;
  int task;
  while ((task = SDL_GetAtomicInt(&dev->task)) != DEVICE_ENDS) {
    if (rests != (task == DEVICE_RESTS)) {
      rests = !rests;
      ma_result result =
          rests ? ma_device_stop(&dev->ma) : ma_device_start(&dev->ma);
      if (result != MA_SUCCESS)
        log_error("audio: the device does not %s: %s", rests ? "stop" : "start",
                  ma_result_description(result));
    }
    SDL_WaitSemaphore(dev->told);
  }
}

// The same thread opens and closes the device, as COM demands on Windows.
static int SDLCALL device_life(void *data) {
  AudioDevice *dev = (AudioDevice *)data;
  SDL_LockMutex(one_at_a_time);
  bool is_open = device_open(dev);
  SDL_UnlockMutex(one_at_a_time);
  bool is_left = !device_opened(dev, is_open);
  if (is_open) {
    if (!is_left)
      device_work(dev);
    SDL_LockMutex(one_at_a_time);
    device_close(dev);
    SDL_UnlockMutex(one_at_a_time);
  }
  if (is_left)
    device_free(dev);
  return 0;
}
#endif

static void device_begin(AudioDevice *dev) {
  if (SDL_GetAtomicInt(&dev->state) != DEVICE_NONE)
    return;
  SDL_SetAtomicInt(&dev->state, DEVICE_OPENING);
#ifdef __EMSCRIPTEN__
  // The web has no threads
  device_opened(dev, device_open(dev));
#else
  SDL_Log("audio: opening the device");
  SDL_WaitThread(dev->thread, NULL); // Of a try that failed: it is done
  if (!one_at_a_time)
    one_at_a_time = SDL_CreateMutex();
  if (!dev->told)
    dev->told = SDL_CreateSemaphore(0);
  dev->thread = one_at_a_time && dev->told
                    ? SDL_CreateThread(device_life, "lub audio", dev)
                    : NULL;
  if (!dev->thread)
    device_opened(dev, false);
#endif
}

AudioDevice *audio_device_create(void) {
  AudioDevice *dev = (AudioDevice *)calloc(1, sizeof(AudioDevice));
  if (!dev)
    return NULL;
  dev->lock = SDL_CreateMutex();
  if (dev->lock)
    return dev;
  free(dev);
  return NULL;
}

static void device_tell(AudioDevice *dev, int task) {
  SDL_SetAtomicInt(&dev->task, task);
  if (dev->told)
    SDL_SignalSemaphore(dev->told);
}

void audio_device_rest(AudioDevice *dev, bool rests) {
  if (dev)
    device_tell(dev, rests ? DEVICE_RESTS : DEVICE_PLAYS);
}

void audio_device_destroy(AudioDevice *dev) {
  if (!dev)
    return;
  SDL_Thread *thread = dev->thread;
  if (SDL_CompareAndSwapAtomicInt(&dev->state, DEVICE_OPENING, DEVICE_LEFT)) {
    // From here on dev is its thread's
    SDL_DetachThread(thread);
    return;
  }
  if (thread) {
    device_tell(dev, DEVICE_ENDS);
    SDL_WaitThread(thread, NULL);
  } else if (SDL_GetAtomicInt(&dev->state) == DEVICE_OPEN) {
    device_close(dev);
  }
  device_free(dev);
}

// If the device is open, it moves the voices on from now on, from where the
// frames have brought them.
static void to_device(AudioState *st) {
  AudioDevice *dev = st->device;
  if (!dev || SDL_GetAtomicInt(&dev->state) != DEVICE_OPEN)
    return;
  // They may be in the middle of their samples, and begin at volume 0 as at
  // their start, which prevents a click
  for (int i = 0; i < AUDIO_MAX_VOICES; i++)
    st->voices[i].c_vol = 0.0f;
  st->on_device = true;
  SDL_LockMutex(dev->lock);
  st->next = dev->heard;
  dev->heard = st;
  SDL_UnlockMutex(dev->lock);
}

static void off_device(AudioState *st) {
  SDL_LockMutex(st->device->lock);
  AudioState **at = &st->device->heard;
  while (*at != st)
    at = &(*at)->next;
  *at = st->next;
  SDL_UnlockMutex(st->device->lock);
}

// For the first voice, or the first question about the device.
static void audio_start(AudioState *st) {
  if (st->started)
    return;
  st->started = true;
#ifdef __EMSCRIPTEN__
  // Not earlier: a browser writes a warning when a page that nobody has touched
  // yet opens a device
  if (st->device)
    device_begin(st->device);
#endif
  to_device(st);
}

// ---------------------------------------------------------------------------
// snd registry (game thread)

static Snd *snd_lookup(AudioState *st, int id) {
  if (id < 1)
    return NULL;
  int idx = (id - 1) % AUDIO_MAX_SNDS;
  uint32_t gen = (uint32_t)((id - 1) / AUDIO_MAX_SNDS);
  Snd *snd = &st->snds[idx];
  if (!snd->in_use || snd->gen != gen || snd->retired ||
      !SDL_GetAtomicInt(&snd->alive))
    return NULL;
  return snd;
}

static int snd_id(AudioState *st, Snd *snd) {
  return (int)(snd - st->snds) + 1 + (int)snd->gen * AUDIO_MAX_SNDS;
}

// The snd that was made from the same, with pcm from those samples, else from a
// source. It is not retired any more: same contents → same handle (key to
// continuity across hot reload)
static Snd *snd_again(AudioState *st, const AudioForm *form, const float *pcm) {
  size_t bytes = (size_t)form->frames * form->channels * sizeof(float);
  for (int i = 0; i < AUDIO_MAX_SNDS; i++) {
    Snd *snd = &st->snds[i];
    if (!snd->in_use || !SDL_GetAtomicInt(&snd->alive) ||
        snd->hash != form->contents || snd->frames != form->frames ||
        snd->channels != form->channels || snd->rate != form->rate ||
        snd->from_source != !pcm || (pcm && memcmp(snd->pcm, pcm, bytes) != 0))
      continue;
    snd->retired = false;
    return snd;
  }
  return NULL;
}

// A snd with room for its frames, of which none is there yet. NULL when it can
// not be of this form, all snds are taken, or there is no memory.
static Snd *snd_new(AudioState *st, const AudioForm *form) {
  if (form->frames < 2 || form->frames > INT32_MAX ||
      (form->channels != 1 && form->channels != 2) || form->rate < 1000 ||
      form->rate > 384000)
    return NULL;
  Snd *snd = NULL;
  for (int i = 0; i < AUDIO_MAX_SNDS && !snd; i++)
    if (!st->snds[i].in_use)
      snd = &st->snds[i];
  if (!snd) {
    log_error("audio: snd registry full (%d)", AUDIO_MAX_SNDS);
    return NULL;
  }
  snd->pcm =
      (float *)malloc((size_t)form->frames * form->channels * sizeof(float));
  if (!snd->pcm)
    return NULL;
  snd->frames = form->frames;
  snd->channels = form->channels;
  snd->rate = form->rate;
  snd->hash = form->contents;
  snd->from_source = false;
  snd->in_use = true;
  snd->retired = false;
  SDL_SetAtomicInt(&snd->there, 0);
  SDL_SetAtomicInt(&snd->refs, 0);
  SDL_SetAtomicInt(&snd->alive, 1);
  return snd;
}

int audio_snd_from_pcm(AudioState *st, const float *interleaved,
                       uint32_t frames, uint32_t channels, uint32_t rate) {
  if (!interleaved)
    return 0;
  size_t bytes = (size_t)frames * channels * sizeof(float);
  AudioForm form = {content_hash(interleaved, bytes), frames, channels, rate};
  Snd *snd = snd_again(st, &form, interleaved);
  if (snd)
    return snd_id(st, snd);
  snd = snd_new(st, &form);
  if (!snd)
    return 0;
  memcpy(snd->pcm, interleaved, bytes);
  SDL_SetAtomicInt(&snd->there, (int)frames);
  return snd_id(st, snd);
}

int audio_snd_from_source(AudioState *st, const AudioForm *form,
                          AudioSource source) {
  Snd *known = snd_again(st, form, NULL);
  Snd *snd = known ? known : snd_new(st, form);
  if (!snd || known) {
    source.close(source.self);
    return snd ? snd_id(st, snd) : 0;
  }
  snd->from_source = true;
  snd->source = source;
  return snd_id(st, snd);
}

static void snd_close_source(Snd *snd) {
  if (snd->source.close)
    snd->source.close(snd->source.self);
  snd->source = (AudioSource){0};
}

// Takes the next part of the source, if there still is one.
static void snd_take_part(Snd *snd) {
  if (!snd->source.read)
    return;
  uint32_t there = (uint32_t)SDL_GetAtomicInt(&snd->there);
  uint32_t missing = snd->frames - there;
  uint32_t asked = missing < AUDIO_PART ? missing : AUDIO_PART;
  float *to = snd->pcm + (size_t)there * snd->channels;
  uint32_t got = snd->source.read(snd->source.self, to, asked);
  if (got < asked) {
    memset(to + (size_t)got * snd->channels, 0,
           (size_t)(missing - got) * snd->channels * sizeof(float));
    got = missing;
  }
  if (got == missing)
    snd_close_source(snd);
  SDL_SetAtomicInt(&snd->there, (int)(there + got));
}

bool audio_snd_retire(AudioState *st, int id) {
  Snd *snd = snd_lookup(st, id);
  if (!snd)
    return false;
  snd->retired = true;
  return true;
}

// ---------------------------------------------------------------------------
// voices (game thread)

static Voice *voice_claim(AudioState *st, int *out_idx) {
  for (int i = 0; i < AUDIO_MAX_VOICES; i++) {
    Voice *v = &st->voices[i];
    if (SDL_CompareAndSwapAtomicInt(&v->state, V_FREE, V_CLAIMED)) {
      if (out_idx)
        *out_idx = i;
      return v;
    }
  }
  return NULL;
}

static bool voice_spawn(AudioState *st, Snd *snd, bool loop, float volume,
                        float pitch, float pan, int *out_idx,
                        uint32_t *out_gen) {
  int idx = 0;
  Voice *v = voice_claim(st, &idx);
  if (!v) {
    log_error("audio: voice pool full (%d)", AUDIO_MAX_VOICES);
    return false;
  }
  v->snd_idx = (int)(snd - st->snds);
  v->snd_gen = snd->gen;
  v->spawn_gen++;
  v->loop = loop;
  SDL_SetAtomicU32(&v->t_vol, f2b(volume));
  SDL_SetAtomicU32(&v->t_pitch, f2b(pitch));
  SDL_SetAtomicU32(&v->t_pan, f2b(pan));
  v->pos = pitch < 0.0f ? (double)snd->frames - 1.001 : 0.0;
  v->c_vol = 0.0f; // Ramp up the attack to prevent clicks
  v->c_pitch = pitch;
  v->c_pan = pan;
  SDL_AddAtomicInt(&snd->refs, 1);
  SDL_SetAtomicInt(&v->state, V_PLAYING);
  if (out_idx)
    *out_idx = idx;
  if (out_gen)
    *out_gen = v->spawn_gen;
  return true;
}

// Whether the voice is still alive according to the declared ledger
static bool voice_matches(AudioState *st, Declared *d) {
  Voice *v = &st->voices[d->voice_idx];
  int state = SDL_GetAtomicInt(&v->state);
  return (state == V_PLAYING || state == V_STOPPING) &&
         v->spawn_gen == d->voice_gen;
}

bool audio_snd_alive(AudioState *st, int id) {
  return snd_lookup(st, id) != NULL;
}

void audio_play(AudioState *st, int id, float volume, float pitch, float pan) {
  audio_start(st);
  Snd *snd = snd_lookup(st, id);
  if (snd)
    voice_spawn(st, snd, false, volume, pitch, pan, NULL, NULL);
}

static Declared *declared_find(AudioState *st, const char *key) {
  for (int i = 0; i < AUDIO_MAX_VOICES; i++) {
    Declared *d = &st->declared[i];
    if (d->in_use && strcmp(d->key, key) == 0)
      return d;
  }
  return NULL;
}

static Declared *declared_free(AudioState *st) {
  for (int i = 0; i < AUDIO_MAX_VOICES; i++)
    if (!st->declared[i].in_use)
      return &st->declared[i];
  return NULL;
}

// Its voice fades out.
static void declared_drop(AudioState *st, Declared *d) {
  if (!d->ended && voice_matches(st, d))
    SDL_CompareAndSwapAtomicInt(&st->voices[d->voice_idx].state, V_PLAYING,
                                V_STOPPING);
  d->in_use = false;
}

void audio_voice(AudioState *st, const char *key, int id, bool loop,
                 float volume, float pitch, float pan) {
  audio_start(st);
  Snd *snd = snd_lookup(st, id);
  if (!snd)
    return;

  Declared *entry = declared_find(st, key);
  if (entry && (entry->snd_id != id || entry->loop != loop)) {
    // The key stands for another sound now and starts anew.
    declared_drop(st, entry);
    entry = NULL;
  }
  if (entry) {
    entry->declared_frame = st->frame;
    // A voice that came to the end of its samples does not start again until
    // the key goes away.
    if (!voice_matches(st, entry))
      entry->ended = true;
    if (entry->ended)
      return;
    Voice *v = &st->voices[entry->voice_idx];
    SDL_SetAtomicU32(&v->t_vol, f2b(volume));
    SDL_SetAtomicU32(&v->t_pitch, f2b(pitch));
    SDL_SetAtomicU32(&v->t_pan, f2b(pan));
    return;
  }

  entry = declared_free(st);
  int vidx = 0;
  uint32_t vgen = 0;
  if (!entry || !voice_spawn(st, snd, loop, volume, pitch, pan, &vidx, &vgen))
    return;
  memset(entry, 0, sizeof(*entry));
  // The caller (lub_audio_voice) has already checked that the length is less
  // than AUDIO_KEY_MAX.
  memcpy(entry->key, key, strlen(key) + 1);
  entry->in_use = true;
  entry->snd_id = id;
  entry->loop = loop;
  entry->voice_idx = vidx;
  entry->voice_gen = vgen;
  entry->declared_frame = st->frame;
}

bool audio_voice_playing(AudioState *st, const char *key) {
  Declared *entry = declared_find(st, key);
  return entry && !entry->ended && voice_matches(st, entry);
}

void audio_master_volume(AudioState *st, float volume) {
  SDL_SetAtomicU32(&st->master, f2b(volume));
}

void audio_listener_volume(AudioState *st, float volume) {
  SDL_SetAtomicU32(&st->listener, f2b(volume));
}

void audio_state_frame_end(AudioState *st, double dt) {
  // Move declared voices whose declarations stopped to fade out
  for (int i = 0; i < AUDIO_MAX_VOICES; i++) {
    Declared *d = &st->declared[i];
    if (d->in_use && d->declared_frame != st->frame)
      declared_drop(st, d);
  }
  // Ahead of the mix, so that a voice that began in this frame has samples
  for (int i = 0; i < AUDIO_MAX_SNDS; i++)
    snd_take_part(&st->snds[i]);
  if (st->started && !st->on_device) {
    to_device(st);
    if (!st->on_device)
      mix_unheard(st, dt);
  }
  // Reclaim the PCM of retired snds (after all attached voices have detached).
  // Clear alive and advance gen to fully invalidate the handle.
  for (int i = 0; i < AUDIO_MAX_SNDS; i++) {
    Snd *snd = &st->snds[i];
    if (snd->in_use && snd->retired && SDL_GetAtomicInt(&snd->refs) == 0) {
      SDL_SetAtomicInt(&snd->alive, 0);
      snd->gen++;
      snd_close_source(snd);
      free(snd->pcm);
      snd->pcm = NULL;
      snd->in_use = false;
      snd->retired = false;
    }
  }
  st->frame++;
}

void audio_state_info(AudioState *st, AudioInfo *out) {
  audio_start(st);
  memset(out, 0, sizeof(*out));
  out->device = st->on_device;
  out->rate = st->on_device ? st->device->ma.sampleRate : AUDIO_UNHEARD_RATE;
  for (int i = 0; i < AUDIO_MAX_VOICES; i++)
    if (SDL_GetAtomicInt(&st->voices[i].state) != V_FREE)
      out->active_voices++;
  for (int i = 0; i < AUDIO_MAX_SNDS; i++)
    if (st->snds[i].in_use && !st->snds[i].retired &&
        SDL_GetAtomicInt(&st->snds[i].alive))
      out->snds++;
}

AudioState *audio_state_create(AudioDevice *device) {
  AudioState *st = (AudioState *)calloc(1, sizeof(AudioState));
  if (!st)
    return NULL;
  st->device = device;
  SDL_SetAtomicU32(&st->master, f2b(1.0f));
  SDL_SetAtomicU32(&st->listener, f2b(1.0f));
#ifndef __EMSCRIPTEN__
  // Ahead of the first voice, so that less of its beginning is lost
  if (device)
    device_begin(device);
#endif
  return st;
}

void audio_state_destroy(AudioState *st) {
  if (!st)
    return;
  if (st->on_device)
    off_device(st);
  for (int i = 0; i < AUDIO_MAX_SNDS; i++) {
    snd_close_source(&st->snds[i]);
    free(st->snds[i].pcm);
  }
  free(st);
}

// ---------------------------------------------------------------------------
// decode utility (pure function, does not create a snd handle)

float *audio_decode_bytes(const void *data, size_t len, uint32_t *out_frames,
                          uint32_t *out_channels, uint32_t *out_rate) {
  if (!data || len == 0)
    return NULL;
  ma_decoder_config cfg = ma_decoder_config_init(ma_format_f32, 0, 0);
  ma_decoder dec;
  if (ma_decoder_init_memory(data, len, &cfg, &dec) != MA_SUCCESS)
    return NULL;
  uint32_t ch = dec.outputChannels;
  uint32_t rate = dec.outputSampleRate;
  if (ch == 0 || rate == 0) {
    ma_decoder_uninit(&dec);
    return NULL;
  }
  uint64_t cap = 16384;
  uint64_t total = 0;
  float *buf = (float *)malloc((size_t)cap * ch * sizeof(float));
  if (!buf) {
    ma_decoder_uninit(&dec);
    return NULL;
  }
  for (;;) {
    ma_uint64 read = 0;
    ma_result res =
        ma_decoder_read_pcm_frames(&dec, buf + total * ch, cap - total, &read);
    total += read;
    if (res != MA_SUCCESS || read == 0)
      break;
    if (total == cap) {
      cap *= 2;
      float *grown = (float *)realloc(buf, (size_t)cap * ch * sizeof(float));
      if (!grown) {
        free(buf);
        ma_decoder_uninit(&dec);
        return NULL;
      }
      buf = grown;
    }
  }
  ma_decoder_uninit(&dec);
  if (total < 2) {
    free(buf);
    return NULL;
  }
  *out_frames = (uint32_t)total;
  *out_channels = ch;
  *out_rate = rate;
  return buf;
}
