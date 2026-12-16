#pragma once
// The command line of the native players (src/player_args.c): the tcs VM
// player (vm_player.c parse_args), the lub launcher (main.c, which looks for
// the entry before the player starts) and a game made with tcs c (tcs_host.c)
// all read it with player_arg_next, so the launcher never takes the value of
// an option for the entry, and --virtual means the same switches everywhere.
// It uses no SDL: the tests link tcs_host.c with it and a fake host.
#include <stdbool.h>
#include <stddef.h>

typedef enum PlayerArg {
  PLAYER_ARG_END,        // no arguments left
  PLAYER_ARG_BAD,        // PlayerArgs.error says why
  PLAYER_ARG_POSITIONAL, // not an option: the entry, or the os of lub export
  PLAYER_ARG_ENTRY,
  PLAYER_ARG_BACKEND,
  PLAYER_ARG_EXTENSION,
  PLAYER_ARG_CAPTURE,
  PLAYER_ARG_CAPTURE_FRAME,
  PLAYER_ARG_FIXED_DT,
  PLAYER_ARG_OUT, // -o of lub export
  PLAYER_ARG_DIGEST,
  PLAYER_ARG_READBACK_FIXED_LATENCY,
  PLAYER_ARG_HEADLESS,
  PLAYER_ARG_WINDOW,
  PLAYER_ARG_CONTROL,
  PLAYER_ARG_STATE_DIR,
  PLAYER_ARG_DEBUG,
  PLAYER_ARG_VIRTUAL,
  PLAYER_ARG_MOUNT,
  PLAYER_ARG_COUNT
} PlayerArg;

typedef struct PlayerArgs {
  int argc;
  char **argv;
  int next; // index in argv of the next argument to read
  // index in argv of the first argument after "--": what follows is the
  // app's (App.Args), and lub reads none of it. 0 when there is no "--"
  int app;
  unsigned seen; // bit (1 << PlayerArg) of each option read so far
  // The switches of --virtual given so far, once argv has ended (k_virtual)
  int virtual_next;
  // The option read last, as written ("--entry"), for an error that names it
  const char *option;
  char error[128];
} PlayerArgs;

// Reads the argument at args->next, and the value of an option that takes
// one. *value is that value, or the positional argument itself. "--" ends
// lub's arguments (args->app). Once they have ended, a --virtual among them
// gives the switches it names that the command line did not give, as if they
// were written last; PLAYER_ARG_STATE_DIR comes from it with *value NULL, for
// a fresh temporary directory.
PlayerArg player_arg_next(PlayerArgs *args, const char **value);

// The app's arguments (after "--") as LubHostOpts.args takes them: each
// followed by a NUL, in one block the caller frees with free(). NULL with
// *len 0 when there are none.
char *player_args_app(const PlayerArgs *args, size_t *len);

// What --virtual turns on here, as a command line ("--control --headless
// ..."), for the help.
void player_args_virtual_text(char *out, size_t cap);
