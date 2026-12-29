#pragma once
// The command line of every player (src/player_args.c). A program that is one
// game, and the .NET side, read theirs with lub_host_args (lub/lub_host.h).
#include "lub/lub_host.h"
#include <stddef.h>

#define RUN_WORDS 2
#define RUN_EXTENSIONS 8

// What the command line gives a run.
typedef struct RunOptions {
  LubHostOpts host;
  // What the command line has that is no option: the program, and under
  // `lub export` the OS in front of it
  const char *words[RUN_WORDS];
  int word_count;
  const char *entry;                      // --entry, NULL = none
  const char *out;                        // -o, NULL = none
  const char *extensions[RUN_EXTENSIONS]; // --extension
  int extension_count;
  bool controlled; // --control
} RunOptions;

// Reads the options from argv[first] on. What it points to stays good until the
// process ends. false after a line that says why.
bool player_args_read(RunOptions *out, int argc, char **argv, int first);
// Adds "<prefix>=<dir>" to the lines of LubHostOpts.mounts or .defaults.
bool player_args_add_line(LubStr *lines, const char *line);

// What --virtual turns on here, as a command line ("--control --headless
// ..."), for the help.
void player_args_virtual_text(char *out, size_t cap);
