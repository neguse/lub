// What a player written in C shares with the engine, beside the functions of
// include/lub/lub_host.h: the entry points it gives (GameHost), and the
// functions only it calls.
#pragma once
#include "input.h"
#include "lub/lub_host.h"
#include <SDL3/SDL_events.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

struct App;

// The player's side of Sys.*, which looks at an app that runs. of is the app
// that is looked at; asker is the app that asks, and what it gets lies in the
// frame memory of that one (lub_api_frame_memory). An entry point that is NULL
// gives nothing.
typedef struct LubDebugHooks {
  // Leave out the lines that only other instances of the class of the instance
  // pinned with key passed (every line when key is empty)
  void (*take_trace)(struct App *of, struct App *asker, LubStr key,
                     const LubStr **out, int32_t *count);
  void (*take_values)(struct App *of, struct App *asker,
                      const LubTraceValue **out, int32_t *count);
  // false when it cannot give the children: there is no game, or the path
  // leads nowhere
  bool (*inspect)(struct App *of, struct App *asker, LubStr path,
                  int32_t offset, int32_t count, const LubInspectNode **out,
                  int32_t *n);
  void (*inspect_instances)(struct App *of, struct App *asker,
                            int32_t max_depth, int32_t max_children,
                            const LubInspectInstance **out, int32_t *n);
  void (*inspect_pin)(struct App *of, LubStr key, LubStr path);
  bool (*inspect_pinned)(struct App *of, LubStr key, LubStr id);
  // Write text to the value at path. false, with why in error, when it cannot
  bool (*inspect_set)(struct App *of, LubStr path, LubStr text, char *error,
                      size_t error_size);
  // Start and stop to count the cost of each line
  void (*profile_lines)(struct App *of, bool on);
  void (*take_profile)(struct App *of, struct App *asker,
                       const LubProfileLine **out, int32_t *count);
  void (*take_gc_pauses)(struct App *of, struct App *asker,
                         const LubGcPause **out, int32_t *count);
  void (*take_kept)(struct App *of, struct App *asker,
                    const LubKeptObject **out, int32_t *count);
  // The line that runs now ("file:line") while the cost is counted. false when
  // there is none
  bool (*profile_site)(struct App *of, char *out, size_t size);
} LubDebugHooks;

// The player's side of App.Use and App.Step. child is the app it opens, with
// resources, physics, sound and input of its own; player is what open gave.
typedef struct LubAppHooks {
  // Open the entry of the module (.tcsb or .csproj) and call its Init. Gives
  // the player's state even when the module cannot be read (it waits until it
  // can), and NULL only without memory.
  void *(*open)(struct App *owner, struct App *child, const char *module,
                const char *entry);
  // Call Frame(dt). false when there is no module or Frame stopped
  // (lub_host_stopped). A player that wants to make the app anew by itself
  // calls lub_app_restart for it.
  bool (*step)(void *player, float dt);
  // Make the app anew: everything at its first value, then Init
  void (*restart)(void *player);
  void (*close)(void *player);
  // out comes zero-filled; what it points to lies in the frame memory of owner
  void (*status)(void *player, struct App *owner, LubAppStatus *out);
  // bytes is from malloc and becomes the caller's. false with why in error
  bool (*save)(void *player, uint8_t **bytes, size_t *size, char *error,
               size_t error_size);
  // Refused: false with why in error, and the app is as before
  bool (*load)(void *player, const uint8_t *bytes, size_t size, char *error,
               size_t error_size);
  // What the .csproj compiles, as paths of this machine, in the frame memory
  // of owner. false when it cannot be read. NULL in a player that reads none
  bool (*inputs)(struct App *owner, const char *csproj, LubProjectInputs *out);
} LubAppHooks;

// Writes where in the game the call that runs was made: one "file:line" for
// each level, from the inside, with a line end between, and behind it "\t" and
// the id of the object it runs on, if it has one. A text that ends with NUL and
// fits in size; what does not fit is left out.
typedef void (*CallSites)(void *user, char *out, size_t size);

typedef struct GameHost {
  const LubDebugHooks *debug;
  const LubAppHooks *apps;
  CallSites call_sites; // for Gfx.Pick. NULL: a pick has no callers
  void *user;           // argument of call_sites
  // The player can make the game anew (LUB_HOST_RESTART). Without it
  // App.Restart does nothing
  bool restarts;
} GameHost;

// For the started app after lub_host_create, and for each app the player opens
// in LubAppHooks.open.
void game_host_set(struct App *app, const GameHost *host);

// The end was asked for: App.Quit, the closed window, --control, or a capture
// that is done. lub_host_frame_begin gives one more frame, then LUB_HOST_END.
bool game_host_quits(const struct App *app);

// New code runs from the next frame on (App.Reloaded).
void game_host_reloaded(struct App *app);

// An event of a loop that SDL drives (SDL_AppEvent). A loop of its own needs
// nothing: lub_host_frame_begin takes the events that wait.
void game_host_sdl_event(struct App *app, const SDL_Event *e);

// A change of an input device that does not come from SDL (--control). The
// next frame sees it.
void game_host_input(struct App *app, const InputEvent *e);
