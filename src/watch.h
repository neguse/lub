#pragma once
// Says whether anything under some directories may have changed. It asks the
// OS, so that a question costs next to nothing while nothing happens: inotify,
// kqueue, ReadDirectoryChangesW, each read without waiting and without a
// thread. Where the OS has nothing to say (the files of a web page, a network
// drive, no more watches to be had) the answer is yes ten times a second. A
// page that works on files after they are saved says with Module.filesReady, a
// function, when it is done with them: until then the answer is no.
//
// A yes says neither what changed nor that something did: look at the files.
// A no is certain for what was watched before the look at the files.
#include <stdbool.h>

typedef struct Watch Watch;

Watch *watch_new(void);
void watch_free(Watch *watch);

// Before a directory is listed: it is watched from then on, and not what is in
// directories below it. Once is enough, and more often does no harm.
void watch_directory(Watch *watch, const char *path);
// The same before a file is read.
void watch_file(Watch *watch, const char *path);

// Whether something may have changed since the last yes.
bool watch_changed(Watch *watch);
