#pragma once
// The watchdog of the game's hooks. A call from lub into the game (OnInit,
// OnFrame, OnEvent, OnReload, OnQuit, OnError, ...) that has not returned in
// WATCHDOG_SECONDS stops the run: the game is stuck, and the tcs VM cannot
// interrupt the code it runs. Time lub spends inside a hook on something that
// is not the game does not count (watchdog_wait_begin): waiting for the program
// that drives lub to read its stdout, and compiling shaders and pipelines for
// the GPU.
// The players (src/vm_player.c, src/tcs_host.c) mark each call into the game;
// lub_host_create starts the watchdog unless --debug, where a person may hold
// a hook at a breakpoint. The watchdog runs on a thread of its own, created
// at the first call into the game; without one (the web), nothing is watched.
#include <stdbool.h>

#ifdef __cplusplus
extern "C" {
#endif

#define WATCHDOG_SECONDS 10

// What happens to a hook that has not returned: called on the watchdog's
// thread, while the main thread is still in the hook (it cannot leave it
// meanwhile), and does not return.
typedef void (*WatchdogHang)(const char *hook, int seconds);

void watchdog_start(WatchdogHang hang);
void watchdog_stop(void);

// Main thread: a call into the game's hook begins and ends. Calls nest (the
// hook of an app opened with App.Use runs inside its opener's), and the
// outermost is the one timed.
void watchdog_enter(const char *hook);
void watchdog_leave(void);

// Main thread, inside a hook: lub works or waits for something that is not
// the game. Waits nest.
void watchdog_wait_begin(void);
void watchdog_wait_end(void);

#ifdef __cplusplus
}
#endif
