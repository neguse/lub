#pragma once
// Where a run writes (--state-dir, LubHostOpts.state_dir). With one, each
// writer of lub puts what it writes for the run under it, so that runs of the
// same game at once share nothing:
//   <dir>/build/<project dir name>-<8 hex>/  the build of a project
//       (<Entry>.tcsb and <Entry>.inputs; without a state directory, the
//       project's .lub/). The hex is a hash of the project's directory, so
//       two projects with the same name do not meet
//   <dir>/save/<name>/   save/<name>/ of the game (without one, the user's data
//       directory)
//   <dir>/tmp/           the temporary directory (TMPDIR) of the programs lub
//       starts (tcs)
// Without one, lub writes where it always did. A run has one state directory,
// so it is the process's: lub_host_create opens it and lub_host_destroy
// closes it.
#include <stdbool.h>
#include <stddef.h>

// Opens dir as the state directory, creating it if missing, or with dir NULL
// a fresh private temporary directory that state_dir_close removes with
// everything in it. false after a line that says why.
bool state_dir_open(const char *dir);

// The absolute path of the state directory, or NULL when there is none.
const char *state_dir(void);

// Writes <state directory>/<sub>/ to out, creating it. false (logged) if it
// does not fit or cannot be created.
bool state_dir_sub(const char *sub, char *out, size_t cap);

// Removes the state directory if it is a temporary one. Safe to call from the
// watchdog's thread while the main thread is stuck in the game.
void state_dir_close(void);
