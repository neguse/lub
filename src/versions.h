#pragma once
#include <stdbool.h>
#include <stdint.h>

// What the version numbers of a game stand for.
//
// A game gives the contents of a texture, a buffer, a sound or a list of a
// physics form with a number, and lub takes them again only for another number.
// The game counts it in its variables, and App.Restart and App.Load set those
// back: then a number comes again that was there before, for other contents. So
// what a number stands for is a part of the state, as the variables are:
// App.Save keeps it, and App.Restart and App.Load set it back.
//
// Contents have a number of lub's own, which no others in the process have. 0
// is none.
typedef struct Meaning {
  uint64_t key;      // of its Version, 0 if the place is free
  int64_t number;    // the last one that the game gave
  uint64_t contents; // what it stands for
} Meaning;

// Those of an app, in a hash table (linear probing, at least half of it free).
typedef struct Versions {
  Meaning *all;
  uint32_t count, space; // space is a power of 2, or 0
  uint32_t turn;         // counts how often they were set back
} Versions;

// What a texture, a buffer, a sound or a shape has. One that never had a number
// may be all 0.
typedef struct Version {
  uint64_t key;   // made by version_key
  uint64_t held;  // the contents that are there
  int64_t number; // the one that stands for them, as it was in `turn`
  uint32_t turn;
} Version;

// The numbers that a game gives are int32. These are of what Use*Empty made,
// and of contents that no number stands for any more.
#define VERSION_EMPTY INT64_MIN
#define VERSION_NONE (INT64_MIN + 1)

// A key is made of the one of the game, and of where it counts: that is one of
// these, or made by this function itself.
enum { VERSION_RESOURCE = 1, VERSION_SOUND, VERSION_PHYS2D, VERSION_PHYS3D };
uint64_t version_key(uint64_t of, const char *key);

// Whether the contents that the number stands for are there
bool version_is(const Versions *all, Version *v, int64_t number);
// The game has given them
void version_give(Versions *all, Version *v, int64_t number);
// What had it is no more
void version_drop(Versions *all, const Version *v);

// `to` is an older copy, or all 0. Without memory it knows no number, and what
// a game declares behind a versions_set_back to it has to be given again.
void versions_copy(Versions *to, const Versions *from);
// Everything that has a version keeps its place. saved is all 0 for a game that
// begins.
void versions_set_back(Versions *all, const Versions *saved);
void versions_free(Versions *all);
