// lub audio: raw-PCM snd registry + voice pool, mixed by our own sampler.
// miniaudio is used only for device output (and pure decode utilities).
// The core resource contract is raw PCM only: a snd is made from all of its
// samples (audio_snd_from_pcm), or from a source that gives them part by part
// (audio_snd_from_source). It knows nothing about file formats.
//
// Voice has two lifetime policies:
//   - oneshot (audio_play): released automatically at the end of the sample.
//     Parameters are fixed when fired.
//   - declared (audio_voice): declared every frame with a key.
//     When the declarations stop, it fades out.
//     The same key continues, keeping its playback position, and
//     volume/pitch/pan are smoothed on the audio side toward the declared
//     values. pitch also allows 0 (stopped) and negative values (reverse
//     playback).
//
// Threading: the game thread writes the snd registry and voice target values,
// and the mix advances the playback position and current values, on the thread
// of the device. Only the SDL atomic state / target cross the boundary, and no
// lock is taken for them. The samples of a source are written on the game
// thread too, and the mix reads none that lies behind the atomic count of those
// that are there.
//
// The device opens on a thread of its own: the sound service of the machine
// takes its time to answer, or never does, and neither a frame nor the end of
// lub waits for it. While no device is open (with --headless and --fixed-dt
// none ever is) nothing is heard, and each frame moves the voices on by its dt,
// on the game thread. When the device is open, the voices change to its thread
// at the end of a frame, and are heard from where they are.
#pragma once

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

typedef struct AudioState AudioState;

// What all AudioStates of lub are heard on. It is one, so that an app that
// starts while others run is heard from its first sample on, and because
// miniaudio opens and closes one at a time.
typedef struct AudioDevice AudioDevice;

typedef struct AudioInfo {
  bool device;       // Whether there is an open device that they are heard on
  uint32_t rate;     // The sample rate they are mixed at
  int active_voices; // Number of voice slots that are not FREE
  int snds;          // Number of live snds
} AudioInfo;

// All APIs are for the game thread only.
//
// Process owns create/destroy. It opens with the first AudioState, so a game
// without sounds opens none. On the web, which has no threads, it opens in the
// call that first plays something.
AudioDevice *audio_device_create(void);
// After the last AudioState.
void audio_device_destroy(AudioDevice *dev);
// While it rests it is silent, and its voices stay where they are.
void audio_device_rest(AudioDevice *dev, bool rests);

// App owns create/destroy. device: NULL for one that is never heard.
AudioState *audio_state_create(AudioDevice *device);
void audio_state_destroy(AudioState *st);

// Call at the end of the frame, which took dt seconds: takes the next part of
// each source, moves declared voices that were not declared this frame to fade
// out and reclaims the PCM of freed snds.
void audio_state_frame_end(AudioState *st, double dt);

// Create a snd from interleaved f32 PCM.
// It dedupes by content (bytes + channels + rate), so recreating the same
// waveform after a hot reload returns the same id, and declared voices that are
// playing are not interrupted. Returns a handle of 1 or more, or 0 on failure
// (full / invalid arguments).
int audio_snd_from_pcm(AudioState *st, const float *interleaved,
                       uint32_t frames, uint32_t channels, uint32_t rate);

// Where the samples come from of a snd that begins without them.
typedef struct AudioSource {
  void *self;
  // Writes the next frames, interleaved, and returns how many. Fewer than
  // asked for: there are no more.
  uint32_t (*read)(void *self, float *to, uint32_t frames);
  void (*close)(void *self);
} AudioSource;

// What is known of the samples of a source before any is there.
typedef struct AudioForm {
  uint64_t contents; // content_hash of what they are made from
  uint32_t frames, channels, rate;
} AudioForm;

// How many frames of a snd one audio_state_frame_end takes from its source. It
// is a count and not a time, so that a run is the same every time. It is far
// more than a frame plays, and little enough that decoding it is no hitch.
#define AUDIO_PART 16384

// Create a snd whose samples come from source, from the first to the last.
// A voice that comes to a sample that is not there yet waits for it, silent. So
// one that starts at the beginning is heard at once, and one that starts at the
// end (a pitch below 0) when everything is there. Where source gives less than
// form says, the rest is silent.
// It dedupes by form, as audio_snd_from_pcm does by contents.
// source is closed in any case: when it has given everything, when the snd is
// reclaimed, or right here when the snd is there already or on failure (0, as
// for audio_snd_from_pcm).
int audio_snd_from_source(AudioState *st, const AudioForm *form,
                          AudioSource source);

// Retire a snd.
// Later lookups (play / voice) fail, but playing voices play to the end, and
// the PCM is reclaimed in frame_end once no references remain. Declaring again
// with the same contents brings back the same snd through dedupe.
bool audio_snd_retire(AudioState *st, int snd);

// Whether the handle is one of a snd that is not retired.
bool audio_snd_alive(AudioState *st, int snd);

// oneshot.
// If pitch<0, playback starts from the end in reverse.
void audio_play(AudioState *st, int snd, float volume, float pitch, float pan);

// Maximum key length for voices and snds (including the terminating NUL).
// Matches the length of gfx keys.
#define AUDIO_KEY_MAX 256

// declared voice.
// Call every frame.
// As long as the key is the same, the same voice is updated.
// If snd or loop changes, the old voice fades out and the key starts anew.
void audio_voice(AudioState *st, const char *key, int snd, bool loop,
                 float volume, float pitch, float pan);

// Whether the declared voice of the key has not come to its end.
bool audio_voice_playing(AudioState *st, const char *key);

void audio_master_volume(AudioState *st, float volume);
// The volume of the page that shows the game, beside that of the game itself.
void audio_listener_volume(AudioState *st, float volume);

void audio_state_info(AudioState *st, AudioInfo *out);

// Adds the next nframes stereo frames of all voices to out, at rate. The device
// calls it on its thread, and audio_state_frame_end does while there is none.
void audio_mix(AudioState *st, float *out, uint32_t nframes, uint32_t rate);

// file format bytes → malloc'ed interleaved f32 PCM.
// A pure-function utility (on par with png_load) that does not create a snd
// handle. NULL on failure.
float *audio_decode_bytes(const void *data, size_t len, uint32_t *out_frames,
                          uint32_t *out_channels, uint32_t *out_rate);
