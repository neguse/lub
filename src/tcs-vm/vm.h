// What the parts of the VM share.
//
//   vm_read.c   the bytes of a Patch -> a program
//   vm_code.c   the instructions of a function -> checked, and turned into Code
//               when it is called for the first time
//   vm_run.c    runs Code
//   vm_plan.c   two programs -> what becomes of a state of the first one
//   vm_move.c   carries that out
//   vm_watch.c  watches a program while it runs, and pauses it
#ifndef VM_H
#define VM_H

#include "tcs_heap.h"
#include "tcs_vm.h"
#include "vm_atomic.h"
#include "vm_ops.h"

// Each operation jumps to the next one by itself where C can say that. For
// WebAssembly it can not be.
#if (defined(__GNUC__) || defined(__clang__)) && !defined(__wasm__) &&         \
    !defined(TCS_VM_SWITCH)
#define VM_THREADED
#endif

// ---- Memory that is given back all at once

typedef struct Piece Piece;
typedef struct Arena {
  Piece *pieces;
  size_t next; // how large the next piece is
} Arena;

void *arena_take(Arena *arena, size_t size); // zeroed; NULL without memory
void arena_free(Arena *arena);

// ---- Code: what an instruction becomes (vm_ops.h). Registers are offsets from
// the start of the frame, and which size and which type is meant is in the
// operation itself. Jumps count in Code from the jump. A number is read by its
// lowest byte in places, so the machine has to keep that one first.

typedef struct Code {
#ifdef VM_THREADED
  const void *op; // the label in run()
#else
  uint32_t op;
#endif
  uint32_t a, b, c, d;
} Code;

// 8 bytes that stand in c and d.
static inline void set_wide(Code *code, uint64_t wide) {
  memcpy(&code->c, &wide, sizeof wide);
}
static inline uint64_t wide_of(const Code *code) {
  uint64_t wide;
  memcpy(&wide, &code->c, sizeof wide);
  return wide;
}

// What stands at the start of each frame.
typedef struct Frame {
  const Code *back; // behind the call. The offset for the result is in the call
                    // itself, back[-1].a
  char *caller;     // its frame
} Frame;

// A function as a Vm runs it. It becomes Code when it is called for the first
// time; until then `code` is `first`, which sees to that. It stays where it is
// in memory as long as the Vm, whatever becomes of its code.
typedef struct Function {
  const Code *code;
  uint32_t need; // bytes of stack: its frame and what it hands to others
  uint32_t keep_at, keep_size; // of a lambda: where the kept values go, behind
                               // the parameters of its own
  uint32_t result_size;
  int32_t number;
  int32_t keeps; // how many of the parameters a lambda keeps. -1 while nobody
                 // knows; then nothing here but `code` means anything
  Code first;
  uint32_t *offsets; // of its registers. They and the sizes follow from the
                     // types alone
  uint32_t frame_size;
  uint32_t taken; // how far the parameters go that a caller puts into the frame
  bool is_lambda;
  uint8_t change;          // of vm_run_program
  struct Body *body;       // what is written into others, once somebody asks
  struct Written *written; // what `code` is a part of
} Function;

// A Func of the program: what C calls (TcsFunc), what the VM calls, and behind
// it the kept values.
typedef struct Lambda {
  TcsFunc head;
  const Function *function;
} Lambda;
enum { KEEPS = (sizeof(Lambda) + 7) & ~7 };

// ---- Programs
//
// A program never changes. A Patch makes another one of it, and both share what
// is the same: an entry of a table that no Patch has given anew is the same
// object in both. So whoever has made something of an entry can keep that.
//
// Entries stand as the contract has them (src/tcs/Contract/Shapes.cs): with the
// numbers of others, and with nothing about memory. A name "" says that what
// had this number is gone.

// All that one Patch brought.
typedef struct Batch {
  int32_t uses;       // programs that still have an entry of it
  int32_t row;        // of Program.held, while a Patch is being read
  const uint8_t *end; // of its bytes
  Arena arena;
} Batch;

typedef struct Signature {
  const int32_t *parameters;
  int32_t parameter_count;
  int32_t result;
} Signature;

typedef struct Implementation {
  int32_t interface;
  const int32_t *functions;
  int32_t function_count;
} Implementation;

// A name of an enum, a part, a case, a field.
typedef struct Part {
  const char *name;
  int32_t type;
  int32_t number; // of a name of an enum its number, of a part the function
                  // that gives what stands behind its `=`, or -1
  int32_t member; // its place in TcsType.members, or -1 for a field that is
                  // gone: nothing in memory knows of it
  bool is_boxed;
  bool is_required;
} Part;

typedef struct Shape {
  const char *name;
  Batch *batch;
  TcsKind kind;
  const Part *parts;
  int32_t part_count, member_count; // the second one without what is gone
  int32_t of;                       // of a T? and a list
  int32_t maker;
  const Implementation *implementations;
  int32_t implementation_count;
  const Signature *methods; // of an interface; of a Func the one it has
  int32_t method_count;
} Shape;

typedef struct File {
  const char *path;
  Batch *batch;
  const int32_t *lines; // the first byte of each
  int32_t line_count;
} File;

typedef struct Static {
  const char *name;
  Batch *batch;
  int32_t type;
  bool is_readonly;
  int32_t initial; // a function
  const char *written;
  const int32_t *reads;
  int32_t read_count;
} Static;

typedef struct Routine {
  const char *name;
  Batch *batch;
  const int32_t *types; // of the registers
  int32_t register_count, parameter_count;
  int32_t result;
  int32_t instruction_count;
  const uint8_t *registers, *instructions, *places; // where they stand in the
                                                    // bytes
} Routine;

// Whether both are called in the same way.
static inline bool has_same_form(const Routine *a, const Routine *b) {
  return a->parameter_count == b->parameter_count && a->result == b->result &&
         (a->parameter_count == 0 ||
          memcmp(a->types, b->types,
                 (size_t)a->parameter_count * sizeof(int32_t)) == 0);
}

// Where the places of a function count from. The file is -1 when tcs wrote it.
typedef struct Home {
  int32_t file, start;
} Home;

typedef struct External {
  const char *name;
  Batch *batch;
  bool is_runtime;
  Signature signature;
} External;

// The types as they lie in memory. Two programs have the same ones when nothing
// alive can be of a type that another Patch in between has changed: then the
// state of one is a state of the other. More types may come behind the last
// one.
typedef struct Types {
  int32_t uses; // programs
  Arena arena;
  const struct Program *last; // the last one that was made with them
  TcsType *all;
  int32_t space;
  bool *is_data;         // nothing in it is an object or a list
  int32_t *depth;        // how deep values lie in it: 0 while nobody has looked
  int32_t *first_method; // of an interface: in the numbering of all methods of
                         // all interfaces
  int32_t method_count;
} Types;

// What is known by its name in C.
typedef struct Native {
  const char *name;
  const char *letters; // of the library: LibraryFunction.types
  TcsNative call;
} Native;

// What the programs have in common that became one another by Patches. Among
// them a number stands for the same name.
typedef struct Family {
  int32_t uses; // programs
  Arena arena;
  Native *natives; // by the hash of the name
  uint32_t native_space;
} Family;

typedef struct Held {
  Batch *batch;
  int32_t entries;
} Held;

typedef struct Called {
  TcsNative call;
  TcsSignature types;
} Called;

typedef struct Program {
  TcsProgram base; // first, so that a TcsProgram of the VM is its Program
  Arena arena;     // the lists
  Family *family;
  Types *types;
  Held *held; // the batches that its entries are from
  int32_t held_count;
  const File **files;
  int32_t file_count;
  const Shape **shapes; // as many as base.type_count
  const Static **statics;
  const int32_t *static_order;
  int32_t order_count;
  const Routine **routines;
  int32_t routine_count;
  Home *homes;
  const External **externals;
  Called *called; // the same in C
  int32_t external_count;
} Program;

static inline const Program *program_of(const TcsProgram *program) {
  return (const Program *)(const void *)program;
}

// ---- Code that is written

// A statement, and for the code of a function that was written into another
// one, the statement that calls it. The bytes count from the Home of the
// function.
typedef struct Spot {
  int32_t function, start, end;
  int32_t caller; // the number of a Spot, or -1
} Spot;

typedef struct Mark {
  int32_t spot;
  int32_t function;
  uint8_t flags;
  int32_t time; // microseconds
  int32_t made;
  uint64_t made_bytes;
} Mark;

// A place where something gets a value.
typedef struct Site {
  int32_t spot;
  int32_t function;
  const char *name;
  const TcsType *type;
  uint8_t has_value;
  char *value;   // the last one
  TcsBytes text; // of it, when a collection has come since then
} Site;

// What a function has become, in one piece of memory.
typedef struct Written {
  Code *code; // behind the last one stands an OWNER
  int32_t *spot_of;
  int32_t code_count;
  Spot *spots;
  int32_t spot_count;
  // The functions that are written into it, and behind them those whose
  // parameters and results it counts on.
  int32_t *others;
  int32_t inside_count, other_count;
  // Only when it is watched.
  Mark *marks;
  int32_t mark_count;
  Site *sites;
  int32_t site_count;
  const char **names; // of the registers
  char *text;         // the names of the registers and of the sites
} Written;

// ---- Reading. A Reader that comes to something that can not be says so and
// jumps back to where the reading began.

typedef struct Reader {
  const uint8_t *at, *end;
  Arena *arena; // where what is read goes
  jmp_buf *back;
  char *why; // the text goes here
} Reader;

enum { WHY = 400 };

#if defined(__GNUC__) || defined(__clang__)
__attribute__((noreturn, cold, format(printf, 2, 3)))
#elif defined(_MSC_VER)
__declspec(noreturn)
#endif
void bad(Reader *reader, const char *format, ...);

void *take_room(Reader *reader, size_t count, size_t size);
// An array that has room for `need` items, with what was in it. It is given
// back with free.
void *grown(Reader *reader, void *array, int32_t *space, int64_t need,
            size_t item);
int32_t read_int(Reader *reader);
int64_t read_long(Reader *reader);
bool read_bool(Reader *reader);
// A number from 0 up to, but not reaching, `below`.
int32_t read_below(Reader *reader, int32_t below, const char *what);
// The number of things that follow, each of at least one byte.
int32_t read_count(Reader *reader);
const char *read_string(Reader *reader, int32_t *count);
void read_bytes(Reader *reader, void *into, size_t count);

// An instruction of the contract as it was read. `v` holds its numbers in their
// order, up to a list, which stands in the Numbers.
typedef struct Instruction {
  int32_t kind;
  int32_t v[5];
  int64_t wide;     // of a LongOp, and the bits of a FloatOp and a DoubleOp
  const char *text; // of a StringOp
  int32_t list;     // where it begins. Of a SwitchOp pairs of a number and a
                    // target
  int32_t count;
} Instruction;

typedef struct Numbers {
  int32_t *all;
  int32_t count, space;
} Numbers;

enum InstructionKind {
  INT_OP,
  LONG_OP,
  FLOAT_OP,
  DOUBLE_OP,
  STRING_OP,
  COPY_OP,
  LOAD_STATIC_OP,
  STORE_STATIC_OP,
  LOAD_FIELD_OP,
  STORE_FIELD_OP,
  LOAD_PART_OP,
  LOAD_ITEM_OP,
  STORE_ITEM_OP,
  LOAD_COUNT_OP,
  LOAD_CASE_OP,
  ADD_ITEM_OP,
  ADD_ITEMS_OP,
  INSERT_ITEM_OP,
  REMOVE_ITEM_OP,
  CLEAR_LIST_OP,
  ARITHMETIC_OP,
  NEGATE_OP,
  CONVERT_OP,
  COMPARE_OP,
  EQUAL_OP,
  NOT_OP,
  NEW_VALUE_OP,
  NEW_CASE_OP,
  NEW_OBJECT_OP,
  NEW_LIST_OP,
  NEW_FILLED_OP,
  NEW_STRING_OP,
  NEW_FUNC_OP,
  IS_CASE_OP,
  ENUM_NUMBER_OP,
  AS_INTERFACE_OP,
  CALL_OP,
  CALL_EXTERNAL_OP,
  CALL_INTERFACE_OP,
  CALL_FUNC_OP,
  JUMP_OP,
  JUMP_IF_OP,
  SWITCH_OP,
  RETURN_OP,
  STOP_OP,
  INSTRUCTION_KINDS
};

// The next instruction. Whether its numbers mean anything is not known yet.
void read_instruction(Reader *reader, Instruction *into, Numbers *lists);

// ---- Turning functions into Code (vm_code.c)

typedef struct Vm Vm;

// Runs `now` from the next call on. What was made of functions that are the
// same in it stays. False without memory; then nothing has changed. It can
// always go back to the program that ran before.
bool vm_run_program(Vm *vm, const Program *now);
// Writes the function, which has been laid out. False when it is not one, or
// without memory; then `why` says so.
bool vm_write(Vm *vm, Function *function, char *why);
// The function, laid out to be called by its number, or NULL as above.
Function *vm_callable(Vm *vm, int32_t number, char *why);
// Every function is written again when it is called again.
void vm_forget_code(Vm *vm);
void vm_end_code(Vm *vm);

// Follows what initial values call. They read only what is data, never changes
// and has its value already. So an initial value is the same whenever it is
// made, and a reload can make it while the objects are not whole.
typedef struct Checker {
  const Program *program;
  bool *has_value; // of the statics
  bool *is_seen;   // of the functions, and behind them of the types
  int32_t *open;   // still to be looked at
  int32_t open_count, open_space;
  Numbers lists;
} Checker;
bool vm_begin_check(Checker *checker, const Program *program);
// `what` has this initial value. False when it is none; then `why` says so.
bool vm_check(Checker *checker, int32_t function, const char *what, char *why);
// What it has looked at are the functions that made the constants, `all` of
// them or some besides those that the Vm knows of.
void vm_keep_makers(Vm *vm, Checker *checker, bool all);
void vm_end_check(Checker *checker);

// ---- Running

// A stretch of what is new, and the mark of the statement that made it.
typedef struct Made {
  const char *from, *to;
  Mark *mark;
} Made;

// What stays after a call of the host, by the line that made it and the field
// or the static that holds it.
typedef struct Kept {
  const Mark *mark; // NULL: this row is free
  const TcsType *type;
  const TcsMember *field; // NULL: a static
  const TcsStatic *held_by;
  int32_t count;
  size_t bytes;
} Kept;

typedef struct Break {
  char *path;
  int32_t line;
  int32_t at; // the line that it has come to; -1 when nobody has looked yet
} Break;

enum { FUNCTIONS = 256 }; // in a piece of Vm.functions

struct Vm {
  TcsHeap *heap;
  const Program *program;
  Function **functions; // by their numbers, in pieces that never move
  int32_t function_count;
  // What a class has for the methods of all interfaces, by the number of the
  // class: [the interface's first_method + method]
  Function ***methods;
  Function **no_methods; // the row of a class whose methods nobody called
  int32_t method_types, method_space; // how many rows, and how long
  // The functions that made the constants. As long as they are the same, the
  // constants are.
  bool *makes_constants;
  int32_t makes_count;
  struct Writer *writer;
  // Each text that stands in the code, once. The state may hold it for longer
  // than there is code that names it.
  Arena text_arena;
  TcsString **texts; // by their hash
  uint32_t text_count, text_space;
  char *stack, *stack_end;
  char *limit;    // stack_end, or `stack` so that the next call looks at
                  // `is_interrupted`. Another thread may set both, first that
  const Code *pc; // where the program stands, while C runs that it called
  char *frame;
  char *top;     // the stack is free from here on
  int32_t depth; // of calls from C into the program that are under way
  int32_t is_interrupted;
  const char *interrupt;
  Code leave[2]; // what the outermost function of a call from C returns to
  TcsCaller *callers;
  int32_t caller_space;
  TcsNote *notes; // of tcs_vm_notes
  int32_t note_count;
  Arena note_arena;

  bool is_watching;
  bool has_begun;  // a call of the host, while it is watched
  int32_t watches; // of TcsWatch
  char **folders;
  int32_t folder_count;
  Break *breaks;
  int32_t break_count;
  // 0 while a statement has nothing to do but to say that it was there. Another
  // thread may set ASKED, and TICKED after it has added to `waited`.
  int32_t cares;
  int32_t waited; // microseconds
  Mark *mark;     // of the statement that runs, or NULL
  bool skips;     // it belongs to another object than `only`
  uint32_t only;  // an id
  const void *only_object;
  const char
      *step_to;    // pause at a statement whose frame does not lie behind it
  TcsNewAt new_at; // what is new from here on is not counted yet
  Made *made;
  int32_t made_count, made_space;
  Kept *kept; // by a hash of mark and holder
  int32_t kept_count, kept_space;
};

// Reasons for `cares`. ASKED: somebody wants a pause, and there has been no
// statement yet that can.
enum { TICKED = 1, COUNTS = 2, ONLY = 4, STEPS = 8, BREAKS = 16, ASKED = 32 };
// Of Mark.flags.
enum { RAN = 1, BREAK_HERE = 2 };

bool is_op(const Code *code, Operation op);
static inline Vm *vm_of(TcsHeap *heap) { return heap->runner; }
static inline Function *function_at(const Vm *vm, int32_t number) {
  return &vm->functions[number / FUNCTIONS][number % FUNCTIONS];
}

void set_op(Code *code, Operation op);
// Tells the runtime how the program is run.
void vm_set_program(TcsProgram *program);

TcsPlace vm_place(const Program *program, const Spot *spot);

// The functions that are under way, the last one first. `frame` is NULL for one
// that was written into the next one.
typedef struct Callers {
  const Vm *vm;
  const Code *pc;
  char *frame, *own;
  const Written *written;
  int32_t spot;
} Callers;
Callers vm_first_caller(const Vm *vm);
bool vm_next_caller(Callers *it, const Spot **spot, char **frame);

// ---- Watching (vm_watch.c)

bool vm_is_watched(const Vm *vm, int32_t function);
// A statement begins. True when the program is to pause in front of it.
bool vm_meet(Vm *vm, Mark *mark, uint32_t self);
// It goes on after a call.
void vm_meet_again(Vm *vm, Mark *mark, uint32_t self);
// Pauses at the next statement whose frame does not lie behind `to`.
void vm_step(Vm *vm, const char *to);
// Which of the marks of a function are there to pause at.
void vm_set_breaks(Vm *vm, const Written *written);
void vm_begins(Vm *vm);
// Whether things count for the statement that made them.
void vm_count_made(Vm *vm, bool on);
void vm_ends(Vm *vm);
char *vm_local(TcsHeap *heap, int32_t frame, int32_t local, const char **name,
               const TcsType **type);
// Marks may have gone away, and with them what was counted for them. The lines
// may have moved.
void vm_forget_costs(Vm *vm);
void vm_end_watch(Vm *vm);

// ---- Another program under the same state (vm_plan.c, vm_move.c)

// What a name, a case, a part or a field becomes, or from where it comes.
typedef enum EntryKind {
  TO,      // of a name its number, of a case its place
  INSTEAD, // the name is gone, and the value becomes this one
  GONE,    // the case is gone, and with it every value of it
  FROM,    // what this member of the old type holds
  INITIAL, // its initial value. `why` when it had a value before
  LOST     // it has nothing to go on with
} EntryKind;

// Why a value can not stay, and what the source declares otherwise (TcsNote).
typedef struct Reason {
  const char *text, *declared;
} Reason;

typedef struct Entry {
  EntryKind kind;
  int32_t number;
  int32_t initial; // of a part the function that gives its initial value, of a
                   // field the Maker, which sets it. -1: it has none
  const Reason *why;
} Entry;

// A class whose objects can not stand in a place for an interface any more.
typedef struct Refusal {
  int32_t class;
  const char *why;
} Refusal;

// What becomes of the values of an old type.
typedef struct TypePlan {
  const TcsType *type; // the new one. NULL when a value of it can not go on;
                       // then `why` says why
  const char *why;
  const Reason *gone; // of a class or a value of the library: why all are
  Entry *entries; // of an enum and a union by the old members, of a value and
                  // a class by the new ones
  int32_t entry_count;
  Refusal *refusals; // of an interface
  int32_t refusal_count;
  int32_t rehash;  // of a class: the function that puts its keys in order when
                   // their hash can be another one, or -1
  bool is_same;    // whoever looks at the value finds the same as before
  int32_t changed; // of one that is not the same: the old type whose
                   // declaration makes it so, itself or one that is in it
  bool is_copy;    // it has the same bytes too, and no pointer in it
  bool is_library;
} TypePlan;

typedef struct StaticPlan {
  int32_t from;      // the old one, or -1 when it is new
  const Reason *why; // it gets its initial value again. NULL: it goes on,
                     // unless its initial value reads a constant that has
                     // changed
  bool is_constant;  // readonly and data: it is no state
  bool is_made;      // a constant that is made anew
} StaticPlan;

// A game that the new program does not have. While it runs, nothing can take
// the place of its object.
typedef struct LostGame {
  int32_t number; // of the old static in which the object stands
  const char *why;
} LostGame;

// Made from the two programs alone, before anyone looks at the state.
typedef struct Plan {
  Arena arena;
  const Program *was, *now;
  StaticPlan *statics; // for each new one
  bool has_changes;    // some statics do not go on, or may not
  LostGame *lost_games;
  int32_t lost_game_count;
  // Only when the programs do not have the same types.
  int32_t *type_to; // for each old type the new one of that name, or -1
  TypePlan *types;  // for each old one
  bool can_go;      // there are values that have nowhere to go
} Plan;

// `renews` when any constant may have another value now, and not only those
// that are written in another way. False without memory.
bool vm_make_plan(Plan *plan, const Program *was, const Program *now,
                  bool renews);
// `text` is kept, and of `name`, a whole one, the last `words` words: 2 for
// Cave.Actor.Hp, 1 for the type Cave.Color. NULL without memory.
const Reason *vm_reason(Arena *arena, const char *text, const char *name,
                        int32_t words);

bool vm_attach(TcsHeap *heap);
void vm_detach(TcsHeap *heap);
void vm_start(TcsHeap *heap);
void vm_call(TcsHeap *heap, int32_t function, void *into,
             void *const *arguments);
void vm_callers(TcsHeap *heap, TcsStop *stop);

#endif
