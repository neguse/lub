// The watchdog of the game's calls (src/watchdog.h).
#include "watchdog.h"
#include "log.h"
#include <SDL3/SDL.h>
#if !defined(_WIN32) && !defined(__EMSCRIPTEN__)
#include <pthread.h>
#include <signal.h>
#endif

#ifdef __EMSCRIPTEN__
// No thread watches the page's frame loop: the browser tells a person about a
// page that stopped responding
void watchdog_start(WatchdogHang hang) { (void)hang; }
void watchdog_stop(void) {}
void watchdog_enter(const char *call) { (void)call; }
void watchdog_leave(void) {}
void watchdog_wait_begin(void) {}
void watchdog_wait_end(void) {}
#else

// What the main thread shares with the watchdog's thread, under lock
static struct {
  SDL_Mutex *lock;
  SDL_Condition *wake; // ends the watchdog's wait when it stops
  SDL_Thread *thread;
  WatchdogHang hang; // NULL: nothing is watched
  bool stopping;
  // The outermost call the main thread is in (NULL outside the game), how
  // deep it is in calls, and since when (SDL_GetTicksNS) that call runs, not
  // counting its waits
  const char *call;
  int depth;
  Uint64 since;
  // Nesting of the waits inside the call, and when the outermost began
  int waits;
  Uint64 waited;
} g;

static int SDLCALL watch(void *data) {
  (void)data;
#ifndef _WIN32
  // The answer the hang writes to a program that has gone fails with EPIPE
  // here, instead of a SIGPIPE ending lub before it says why it ends
  sigset_t pipe;
  sigemptyset(&pipe);
  sigaddset(&pipe, SIGPIPE);
  pthread_sigmask(SIG_BLOCK, &pipe, NULL);
#endif
  const Uint64 limit = (Uint64)WATCHDOG_SECONDS * SDL_NS_PER_SECOND;
  SDL_LockMutex(g.lock);
  while (!g.stopping) {
    // A call that starts while the watchdog waits is seen at the latest when
    // it has run for the limit
    Uint64 next = limit;
    if (g.call && g.waits == 0) {
      Uint64 ran = SDL_GetTicksNS() - g.since;
      if (ran >= limit)
        g.hang(g.call, WATCHDOG_SECONDS);
      next = limit - ran;
    }
    SDL_WaitConditionTimeout(g.wake, g.lock,
                             (Sint32)(next / SDL_NS_PER_MS) + 1);
  }
  SDL_UnlockMutex(g.lock);
  return 0;
}

void watchdog_start(WatchdogHang hang) {
  g.lock = SDL_CreateMutex();
  g.wake = SDL_CreateCondition();
  if (!g.lock || !g.wake) {
    log_error("lub: the watchdog of the game's calls cannot start: %s",
              SDL_GetError());
    watchdog_stop();
    return;
  }
  g.hang = hang;
}

void watchdog_stop(void) {
  if (g.thread) {
    SDL_LockMutex(g.lock);
    g.stopping = true;
    SDL_SignalCondition(g.wake);
    SDL_UnlockMutex(g.lock);
    SDL_WaitThread(g.thread, NULL);
  }
  SDL_DestroyCondition(g.wake);
  SDL_DestroyMutex(g.lock);
  SDL_zero(g);
}

void watchdog_enter(const char *call) {
  if (!g.hang)
    return;
  if (!g.thread) {
    g.thread = SDL_CreateThread(watch, "lub_watchdog", NULL);
    if (!g.thread) {
      log_error("lub: the watchdog of the game's calls cannot start: %s",
                SDL_GetError());
      watchdog_stop();
      return;
    }
  }
  SDL_LockMutex(g.lock);
  if (g.depth++ == 0) {
    g.call = call;
    g.since = SDL_GetTicksNS();
  }
  SDL_UnlockMutex(g.lock);
}

void watchdog_leave(void) {
  if (!g.hang)
    return;
  SDL_LockMutex(g.lock);
  if (g.depth > 0 && --g.depth == 0)
    g.call = NULL;
  SDL_UnlockMutex(g.lock);
}

void watchdog_wait_begin(void) {
  if (!g.hang)
    return;
  SDL_LockMutex(g.lock);
  if (g.call && g.waits++ == 0)
    g.waited = SDL_GetTicksNS();
  SDL_UnlockMutex(g.lock);
}

void watchdog_wait_end(void) {
  if (!g.hang)
    return;
  SDL_LockMutex(g.lock);
  if (g.call && g.waits > 0 && --g.waits == 0)
    g.since += SDL_GetTicksNS() - g.waited;
  SDL_UnlockMutex(g.lock);
}
#endif
