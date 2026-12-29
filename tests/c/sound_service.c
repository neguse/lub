// Stands in for the sound libraries of Linux (libpulse, libasound, libjack), so
// that a test decides when the sound service answers, and the run does not come
// near the sound of the machine (tests/lub-test/Tests/Sound.cs).
//
// miniaudio asks PulseAudio first. The answer comes when the file is there that
// the environment variable LUB_TEST_SOUND_ANSWER names, and it is that there is
// no PulseAudio. ALSA and JACK say the same without delay, and miniaudio opens
// what it has for a machine without any of them: a device that keeps the time
// of a real one, and is heard by nobody.
#include <errno.h>
#include <stdatomic.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <unistd.h>

void *pa_mainloop_new(void) {
  static atomic_flag is_asked = ATOMIC_FLAG_INIT;
  if (atomic_flag_test_and_set(&is_asked)) {
    fputs("sound service: two devices open at the same time, which miniaudio "
          "does not allow\n",
          stderr);
    abort();
  }
  const char *answer = getenv("LUB_TEST_SOUND_ANSWER");
  while (!answer || access(answer, F_OK) != 0)
    usleep(1000);
  atomic_flag_clear(&is_asked);
  return NULL;
}

int snd_pcm_open(void **pcm, const char *name, int stream, int mode) {
  (void)pcm;
  (void)name;
  (void)stream;
  (void)mode;
  return -ENOENT;
}

// miniaudio calls it when it gives up on ALSA
int snd_config_update_free_global(void) { return 0; }

int jack_client_name_size(void) { return 64; }

void *jack_client_open(const char *name, int options, int *status, ...) {
  (void)name;
  (void)options;
  (void)status;
  return NULL;
}
