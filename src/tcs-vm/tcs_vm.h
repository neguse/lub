// The tcs VM: runs what Packer writes, under the same heap and the same
// functions as the C of `tcs c` (tcs.h).
//
// A program never changes. The first Patch of tcs makes one, and each later one
// makes another program of the one before, which stays as it was. Both share
// what is the same, so this costs only what the Patch holds.
#ifndef TCS_VM_H
#define TCS_VM_H

#include "tcs.h"
#include "tcs_state.h"

#ifdef __cplusplus
extern "C" {
#endif

// Makes a program from the bytes of the first Patch, which are copied. NULL
// when they are damaged, or when an external is missing: then `*why` says so,
// to be given back with free. It needs no heap, so another thread can do it
// while the game runs another program.
TcsProgram *tcs_vm_load(const uint8_t *bytes, size_t size,
                        const TcsExternal *externals, int32_t external_count,
                        char **why);

// What becomes of `was` with the Patch that tcs wrote after the one that made
// `was`. Every Patch goes to the program of the one before it, whether a heap
// could take that one or not. NULL as in tcs_vm_load; then `was` is as good as
// before. A heap keeps the code of the functions that are not in the Patch, and
// counts on tcs that they still fit to the others. A program and those that
// Patches made of it belong to one thread at a time, with the heaps that run
// them.
TcsProgram *tcs_vm_patch(const TcsProgram *was, const uint8_t *bytes,
                         size_t size, char **why);

// When no heap runs the program any more. The others go on without it.
void tcs_vm_unload(TcsProgram *program);

// ---- Another program for the same state (chapter 16 of
// docs/tcs/language.md). Only while no call of the host is under way.

// Puts the program `now` in the place of the one that the heap runs, and the
// state goes on in it. Objects keep their ids and what tcs_watch_at keeps an
// eye on. False when the state can not go on: nothing has changed, and tcs_why
// says why. Afterwards the heap has no use for the old program any more, and
// what tcs_games gave for it is not good for the heap.
bool tcs_vm_reload(TcsHeap *heap, const TcsProgram *now);

// Puts a state in the place of the one that the heap has, which tcs_save wrote
// when the heap ran the program `was`. The heap goes on with the program that
// it runs now.
bool tcs_vm_load_state(TcsHeap *heap, const TcsProgram *was,
                       const uint8_t *state, size_t size);

// Something that could not keep its value.
typedef struct TcsNote {
  const char *path; // where it is (tcs_state.h). The same can have happened in
  int32_t more;     // several places: then of the first one, and how many more
  // What the source declares in another way than before, so that this came of
  // it: Actor.Hp, Game.score or the type Color, without the namespace. "" when
  // the game does not declare it
  const char *declared;
  // For the writer, in one line: where, why, and what is there now
  const char *text;
} TcsNote;

// What the last of these two that went well could not keep. Good until the next
// one.
const TcsNote *tcs_vm_notes(TcsHeap *heap, int32_t *count);

// ---- From any thread

// The call of the host that is under way stops with this text, a constant, as
// if it had met a bug.
void tcs_vm_interrupt(TcsHeap *heap, const char *text);
// The program pauses at the next statement that is watched.
void tcs_vm_pause(TcsHeap *heap);
// `microseconds` have gone by since the last time. They are added to the line
// that is running. The VM reads no clock itself: that would take longer than
// most statements.
void tcs_vm_tick(TcsHeap *heap, int32_t microseconds);

// ---- Watching the program run. Everything from here on only while no call of
// the host is under way, unless it says something else.

typedef enum TcsWatch {
  TCS_LINES = 1, // the values that variables get
  TCS_COSTS = 2, // the time and the memory that lines take
  TCS_KEPT = 4   // what stays after a call of the host. It looks through all
                 // that is alive after each one
} TcsWatch;

// Watches the functions of the files whose path begins with one of `paths`,
// through reloads too. They run slower meanwhile. `watches` is made of
// TcsWatch; which lines ran and where to pause is known in any case. With no
// paths the watching ends. False without memory.
bool tcs_vm_watch(TcsHeap *heap, const char *const *paths, int32_t count,
                  int32_t watches);

// From now on, what a method does for another object of the class than the one
// with this id leaves out lines and values. The id is one that tcs_watch_at
// gave. 0: all count.
void tcs_vm_watch_only(TcsHeap *heap, uint32_t id);

// Each of these hands over what has come together since it was asked the last
// time, in no order. `path` and the texts are good until `take` returns.
typedef struct TcsLine {
  const char *path;
  int32_t line;
  int32_t microseconds;
  int32_t made; // things. A list and its items are two
  uint64_t bytes;
} TcsLine;
typedef void (*TcsTakeLine)(void *context, const TcsLine *line);
// The lines that ran, without what they cost.
void tcs_vm_take_lines(TcsHeap *heap, TcsTakeLine take, void *context);
// What they cost, with all that they called and that is not watched.
void tcs_vm_take_costs(TcsHeap *heap, TcsTakeLine take, void *context);

typedef struct TcsValue {
  TcsPlace at;      // the statement
  const char *name; // of the local or the field, the whole one of a static, []
  const char *text; // as TcsNode has it
} TcsValue;
typedef void (*TcsTakeValue)(void *context, const TcsValue *value);
// The last value that each place gave to a variable.
void tcs_vm_take_values(TcsHeap *heap, TcsTakeValue take, void *context);

typedef struct TcsKept {
  const char *path; // where it was made
  int32_t line;
  const char
      *holder; // the field or the static that holds it: Cave.World.Enemies.
               // For what lies in new things, that of the outermost one
  int32_t count;
  uint64_t bytes;
} TcsKept;
typedef void (*TcsTakeKept)(void *context, const TcsKept *kept);
void tcs_vm_take_kept(TcsHeap *heap, TcsTakeKept take, void *context);

// ---- Pausing. A call of the host gives false when the program has paused in
// it. Then the program can be looked at and changed (tcs_state.h), and nothing
// else can be called before the call goes on or is given up. A program does not
// pause while C that it called has called it back, but as soon as that is over.

// The statements in this line, or in the next one that has any, are to pause
// the program in front of them, or not any more. It holds through reloads. The
// line that it was, 0 when there is none that is watched.
int32_t tcs_vm_break(TcsHeap *heap, const char *path, int32_t line, bool on);

bool tcs_vm_is_paused(const TcsHeap *heap);

typedef enum TcsStep {
  TCS_GO,
  TCS_INTO, // to the next statement
  TCS_OVER, // and not into what is called
  TCS_OUT   // to the next statement of whoever called
} TcsStep;
// Goes on with the call that has paused, and gives what it gives.
bool tcs_vm_go_on(TcsHeap *heap, TcsStep step);
void tcs_vm_give_up(TcsHeap *heap);

// The functions that are under way, the last one first, while the program is
// paused or calls C. The number of one is that in a path of tcs_state.h: "0:".
// `self` is the id of the object whose method it is; 0 when it is none or is
// not watched. In a signal handler too, when `take` is good for one.
typedef void (*TcsTakeCaller)(void *context, const TcsCaller *caller,
                              uint32_t self);
void tcs_vm_stack(TcsHeap *heap, TcsTakeCaller take, void *context);

#ifdef __cplusplus
}
#endif
#endif
