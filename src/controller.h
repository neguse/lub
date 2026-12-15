#pragma once
// The side of --control that runs in a player's frame loop
// (docs/manual/11-export-and-run.md). It takes the lines of the program that
// drives lub (stdin; on the web, lub_control from the page), runs each command
// over as many iterations of the loop as it takes, and writes the answers and
// the events (stdout; on the web, Module.onControlLine). src/control.c reads
// a line and builds the lines that go back; the player gives the frames, the
// callbacks of its game, and its reloads (ControlPlayer). Every player that
// takes --control (the tcs VM player, src/vm_player.c, and the tcs C host,
// src/tcs_host.c) runs the commands here, so they answer the same lines.
#include <lub/lub_host.h>
#include <stdbool.h>
#include <stddef.h>

// How a reload ends: the diff was applied, the build had errors (the running
// code is unchanged), the game was started again from OnInit, or it failed
// (the diff or the module did not load)
typedef enum ReloadEnd {
  RELOAD_NONE,
  RELOAD_APPLIED,
  RELOAD_BUILD_FAILED,
  RELOAD_RESTARTED,
  RELOAD_FAILED,
} ReloadEnd;

typedef struct ControlPlayer {
  void *user;
  // OnEvent of the game with one input event, already in the input state
  void (*event)(void *user, const LubEventData *event);
  // One frame of the game: false if it did not start (the host waits for the
  // GPU, or the run is ending)
  bool (*frame)(void *user);
  // Looks once for the end of a reload: how it ended (RELOAD_NONE: not yet),
  // and for RELOAD_BUILD_FAILED and RELOAD_FAILED, *errors says why. NULL for
  // a player that does not reload.
  ReloadEnd (*reload)(void *user, const char **errors);
  // Why the game has not started ("its build has errors"), with *errors, or
  // NULL once it has. NULL for a player whose game starts with it.
  const char *(*unstarted)(void *user, const char **errors);
} ControlPlayer;

// Whether --control was started
bool control_on(void);
// Starts --control before the game's first callback: on native, stdout is kept
// for the lines, and whatever else writes to it goes to stderr. The input of
// the game starts empty, with the window focused, and only the commands give
// it.
bool control_start(LubContext *ctx, const ControlPlayer *player);
// Console output of the game: one log event per line
void control_write(void *user, const char *text, size_t len);
// A callback of the game failed (a fault, the equivalent of a C# exception)
void control_fault(const char *in, const char *text);
// stdin ended, and every line it gave was taken (never on the web)
bool control_drained(void);
// One iteration of the frame loop: takes the next line when no command runs,
// and moves the command that runs by one frame or one look for a reload. Ends
// lub (quit_requested) at quit and at the end of stdin.
void control_iterate(void);
// When lub ends, after OnQuit: answers quit, or the command that the end cut
// short
void control_end(void);
// A hook of the game has not returned, and lub ends (src/watchdog.h): answers
// the command the program waits on with error, and keeps any other line from
// stdout. Called on the watchdog's thread. Not on the web.
void control_hang(const char *error);
