#pragma once
// A program that runs: its heap, its game, and what becomes of both when there
// is a newer program. The same for the game that lub was started with and for
// one that it opened with App.Use.
//
// Where the program comes from is the Origin, a case of three: it is linked in
// (a game made with `tcs c`, src/linked.h), it is a module, or it is a project
// that is being edited (src/vm_origin.h). A player asks it at the border of
// each frame, and it answers with the functions below.
#include "app.h"
#include "compiler.h"
#include "controller.h"
#include "tcs-runtime/tcs.h"
#include "tcs-runtime/tcs_state.h"
#include "tcs-vm/tcs_vm.h"
#include <stdbool.h>
#include <stdint.h>

typedef void (*TakeCaller)(void *context, const TcsCaller *caller,
                           uint32_t self);

// What only the VM can do with a program (tcs_vm.h).
typedef struct ProgramOps {
  bool (*reload)(TcsHeap *heap, const TcsProgram *now);
  const TcsNote *(*notes)(TcsHeap *heap, int32_t *count);
  bool (*load_state)(TcsHeap *heap, const TcsProgram *was, const uint8_t *state,
                     size_t size);
  void (*stack)(TcsHeap *heap, TakeCaller take, void *context);
  void (*unload)(TcsProgram *program);
} ProgramOps;

// A program and how many have a use for it: the heap that runs it, the states
// that were saved under it, the origin that makes the next one of it.
typedef struct Program {
  const TcsProgram *tcs;
  const ProgramOps *ops; // NULL for a program that is linked in
  int32_t uses;
} Program;

// The first use is that of the caller, and tcs belongs to the program. Without
// memory it is unloaded, and there is NULL.
Program *program_new(const TcsProgram *tcs, const ProgramOps *ops);
Program *program_keep(Program *program);
void program_drop(Program *program);

typedef struct Player Player;
typedef struct Origin Origin;
struct Origin {
  // At the border of a frame, and once before the first one.
  void (*update)(Origin *origin, Player *player);
  void (*free)(Origin *origin);
  // Gives the beginnings of the paths of the game's own sources, which are what
  // Sys looks at. NULL: all are.
  int32_t (*folders)(Origin *origin, const char *const **out);
  // From now on, what an editor has for a source of the program, instead of the
  // disk; NULL: the disk again. NULL for a program that is not built here.
  void (*edit)(Origin *origin, const char *path, const char *text);
  // The program can change: what is wrong with it can still be put right.
  bool is_live;
};

// The program that is called `name` by whoever opens it. The player with the VM
// reads it at path, which is of this machine and absolute: a .csproj is a
// project, everything else a module (src/module.c). A game made with `tcs c`
// has it linked in under the name (src/linked.c). NULL without memory; that
// there is no such program is told to the player.
Origin *origin_of(const char *path, const char *name);

// The origin becomes the player's. The game is the class with the name `entry`,
// or without one of that name the only class that is called so in a namespace.
// "": the only game, or with several the one that is called, by the same rule,
// as the file `module`. That is where the program is from, as whoever opened it
// says it, and the log names it so. .NET follows the same rule
// (dotnet/Lub/LubHost.cs).
Player *player_new(App *app, Origin *origin, const char *entry,
                   const char *module);
void player_free(Player *player);

// Asks the origin. A game that has none of its own yet starts here, and one
// that runs goes on in the new program, or asks for a restart when it can not.
void player_update(Player *player);
// False when there is no game, or when it stopped in the frame.
bool player_frame(Player *player, float dt);
// Makes the game anew, with the newest program: every value at its first one,
// then Init.
void player_restart(Player *player);

// ---- For the origin

// The program to run from now on. `changed` names the files that are new in it
// and `began` is when the work on them began (SDL_GetTicksNS), for the line in
// the log. False when the player has no game in this program and stays with
// what it has: *why, which is given back with free, is for player_refuse.
bool player_take(Player *player, Program *program, const char *changed,
                 uint64_t began, char **why);
// The same for an origin that has one program and never another: the player
// takes it, or it refuses. Without a program, why says what is wrong with
// `name`. program and why become the player's.
void player_take_only(Player *player, Program *program, const char *name,
                      uint64_t began, char *why);
// There is no program because of these errors, or for a reason that no file has
// (`end` is RELOAD_FAILED). The game goes on as it is.
void player_refuse(Player *player, ReloadEnd end, const BuildError *errors,
                   int32_t count);

// ---- For those who look at a player

// NULL when no game runs.
TcsHeap *player_heap(const Player *player);
Program *player_program(const Player *player);
int32_t player_folders(Player *player, const char *const **out);
// How the last player_update or player_restart ended, with the errors as text.
ReloadEnd player_end(const Player *player, const char **errors);
// Why there is no game that runs, with the errors as text. NULL when one does.
const char *player_unstarted(Player *player, const char **errors);

typedef struct PlayerStatus {
  bool is_running;
  int32_t reloads, restarts;
  // Of the last build. None when it went well
  const BuildError *errors;
  int32_t error_count;
  // What the last reload could not keep
  const TcsNote *notes;
  int32_t note_count;
} PlayerStatus;
PlayerStatus player_status(const Player *player);

// Somebody who looks at each heap while it runs (src/debug.c).
typedef struct Observer Observer;
struct Observer {
  // In front of each call into the game
  void (*before)(Observer *observer, TcsHeap *heap);
  // The heap goes: no other thread may have to do with it from here on
  void (*ends)(Observer *observer, TcsHeap *heap);
  void (*free)(Observer *observer);
};
// The observer becomes the player's.
void player_observe(Player *player, Observer *observer);
Observer *player_observer(const Player *player);

// Where in the game the call that runs was made (CallSites of game_host.h).
void player_call_sites(void *player, char *out, size_t size);

// A crash of the process says where in the game it was. The thread that asks is
// the one that plays.
void player_catch_crashes(void);
