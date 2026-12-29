// Checks that nobody waits for the sound device (src/audio.h): the frames move
// the voices on while it opens, it takes them over where they are, and lub ends
// without it.
// The sound service is that of tests/c/sound_service.c. It answers only while
// the file is there that LUB_TEST_SOUND_ANSWER names, so this test decides when
// a device opens.
#include "audio.h"
#include <SDL3/SDL.h>
#include <stdio.h>

static int failures;

#define CHECK(cond)                                                            \
  do {                                                                         \
    if (!(cond)) {                                                             \
      fprintf(stderr, "AUDIO DEVICE: %s:%d: %s\n", __FILE__, __LINE__, #cond); \
      failures++;                                                              \
    }                                                                          \
  } while (0)

#define SECONDS 10
#define RATE 1000
static const float silence[SECONDS * RATE];

// Far longer than what must not wait takes, on a machine that is busy too
#define AT_ONCE_MS 5000
// Of what has to happen, before the test gives up
#define TIMEOUT_MS 20000

static void service_answers(bool answers) {
  const char *path = SDL_getenv("LUB_TEST_SOUND_ANSWER");
  if (answers)
    CHECK(SDL_SaveFile(path, "", 0));
  else
    SDL_RemovePath(path);
}

static AudioInfo info(AudioState *st) {
  AudioInfo out;
  audio_state_info(st, &out);
  return out;
}

// Frames that take no time, so that only the device can move the voices on.
static bool opens(AudioState *st) {
  Uint64 start = SDL_GetTicks();
  while (!info(st).device && SDL_GetTicks() - start < TIMEOUT_MS) {
    audio_state_frame_end(st, 0);
    SDL_Delay(1);
  }
  return info(st).device;
}

// How long the device takes to bring the voices to their end.
static Uint64 plays_ms(AudioState *st) {
  Uint64 start = SDL_GetTicks();
  while (info(st).active_voices && SDL_GetTicks() - start < TIMEOUT_MS) {
    audio_state_frame_end(st, 0);
    SDL_Delay(1);
  }
  return SDL_GetTicks() - start;
}

static void play_seconds(AudioState *st, int seconds) {
  int snd = audio_snd_from_pcm(st, silence, seconds * RATE, 1, RATE);
  CHECK(snd);
  audio_play(st, snd, 1, 1, 0);
}

static void play(AudioState *st) { play_seconds(st, SECONDS); }

static void takes_the_voices_where_they_are(void) {
  service_answers(false);
  AudioDevice *dev = audio_device_create();
  AudioState *st = audio_state_create(dev);
  play(st);
  CHECK(!info(st).device && info(st).rate == 48000);
  // To two seconds before the end of the sound
  for (int i = 0; i < SECONDS - 2; i++)
    audio_state_frame_end(st, 1);
  CHECK(!info(st).device && info(st).active_voices == 1);
  service_answers(true);
  CHECK(opens(st));
  CHECK(info(st).active_voices == 1);
  Uint64 rest = plays_ms(st);
  CHECK(rest > 250 && rest < SECONDS * 1000 / 2);

  // Another app is on the open device from its first sound on. No frame moves
  // its voices on, and it goes on without the first app
  AudioState *other = audio_state_create(dev);
  play(other);
  CHECK(info(other).device);
  for (int i = 0; i < SECONDS; i++)
    audio_state_frame_end(other, 1);
  CHECK(info(other).active_voices == 1);
  play(st);
  audio_state_destroy(st);
  CHECK(info(other).active_voices == 1);
  // The device mixes all the time
  for (int i = 0; i < 300; i++) {
    AudioState *brief = audio_state_create(dev);
    play(brief);
    CHECK(info(brief).device);
    if (i % 10 == 0)
      SDL_Delay(1);
    audio_state_destroy(brief);
  }
  audio_state_destroy(other);
  audio_device_destroy(dev);
}

// While the game is in the background nothing is heard, and the voices go on
// from where they were.
static void rests(void) {
  service_answers(false);
  AudioDevice *dev = audio_device_create();
  AudioState *st = audio_state_create(dev);
  play_seconds(st, 1);
  // The device opens in the background
  audio_device_rest(dev, true);
  service_answers(true);
  CHECK(opens(st));
  SDL_Delay(1500);
  CHECK(info(st).active_voices == 1);
  audio_device_rest(dev, false);
  Uint64 rest = plays_ms(st);
  CHECK(rest > 250 && rest < SECONDS * 1000 / 2);

  // It is open already, and lub ends while it rests
  audio_device_rest(dev, true);
  audio_device_rest(dev, false);
  audio_device_rest(dev, true);
  SDL_Delay(100);
  play_seconds(st, 1);
  SDL_Delay(1500);
  CHECK(info(st).active_voices == 1);
  audio_state_destroy(st);
  audio_device_destroy(dev);
}

// The end of lub, as lub_host_destroy brings it about.
static void ends_at_once(AudioDevice *dev, AudioState *st) {
  Uint64 start = SDL_GetTicks();
  audio_state_destroy(st);
  audio_device_destroy(dev);
  CHECK(SDL_GetTicks() - start < AT_ONCE_MS);
  SDL_Quit();
}

static void ends_without_it(void) {
  service_answers(false);
  // Twice in one process, and the first one is still opening when the second
  // begins
  for (int i = 0; i < 2; i++) {
    AudioDevice *dev = audio_device_create();
    AudioState *st = audio_state_create(dev);
    play(st);
    audio_state_frame_end(st, 1.0 / 60);
    CHECK(!info(st).device);
    ends_at_once(dev, st);
  }
  // The third opens after them. Time for each to ask the service, which finds
  // out when two do at the same time
  AudioDevice *dev = audio_device_create();
  AudioState *st = audio_state_create(dev);
  SDL_Delay(100);
  service_answers(true);
  CHECK(opens(st));
  audio_state_destroy(st);
  audio_device_destroy(dev);
}

static void ends_unused(void) {
  audio_device_destroy(audio_device_create());
  audio_device_destroy(NULL);
}

int main(void) {
  if (!SDL_getenv("LUB_TEST_SOUND_ANSWER")) {
    fputs(
        "LUB_TEST_SOUND_ANSWER is not set: see tests/lub-test/Tests/Sound.cs\n",
        stderr);
    return 1;
  }
  takes_the_voices_where_they_are();
  rests();
  ends_without_it();
  ends_unused();
  if (!failures)
    puts("audio device smoke: PASS");
  return failures ? 1 : 0;
}
