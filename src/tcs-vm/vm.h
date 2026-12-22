// What the parts of the VM share.
//
//   vm_read.c   the bytes of a module -> tables, with every number checked
//   vm_code.c   the instructions of a function -> checked, and turned into Code
//   vm_run.c    runs Code
//   vm_move.c   moves the state of a program under another one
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

typedef struct Function {
  const Code *code;
  uint32_t need; // bytes of stack: its frame and what it hands to others
  uint32_t keep_at, keep_size; // of a lambda: where the kept values go, behind
                               // the parameters of its own
  uint32_t result_size;
  int32_t number;
  int32_t code_count;
} Function;

// A Func of the program: what C calls (TcsFunc), what the VM calls, and behind
// it the kept values.
typedef struct Lambda {
  TcsFunc head;
  const Function *function;
} Lambda;
enum { KEEPS = (sizeof(Lambda) + 7) & ~7 };

// ---- The module

typedef struct Signature {
  int32_t *parameters;
  int32_t parameter_count;
  int32_t result;
} Signature;

typedef struct Implementation {
  int32_t interface;
  int32_t *functions;
  int32_t function_count;
} Implementation;

// What the contract says about a type and TcsType does not.
typedef struct Shape {
  int32_t *defaults; // of the parts: a function, or -1
  bool *required;    // of the fields
  int32_t maker;
  Implementation *implementations;
  int32_t implementation_count;
  Signature *methods; // of an interface; of a Func the one it has
  int32_t method_count;
  int32_t first_method; // of an interface: in the numbering of all methods of
                        // all interfaces
  int32_t depth;        // how deep values lie in it: 0 while nobody has looked
} Shape;

typedef struct File {
  const char *path;
  int32_t *lines; // the first byte of each
  int32_t line_count;
} File;

// A statement, and for the code of a function that was written into another
// one, the statement that calls it.
typedef struct Spot {
  int32_t file, start, end;
  int32_t function;
  int32_t caller; // the number of a Spot, or -1
} Spot;

typedef struct Register {
  const char *name; // "" when tcs needed it for itself
  int32_t type;
  uint32_t offset;
} Register;

typedef struct Routine {
  const char *name;
  int32_t file, start; // from where its places count. -1: tcs wrote it
  Register *registers;
  int32_t register_count, parameter_count;
  int32_t result;
  int32_t
      keeps; // how many of the parameters a lambda keeps; -1 when it is none
  bool is_maker;
  const uint8_t *instructions, *places; // where they stand in the bytes
  int32_t instruction_count;
  uint32_t frame_size;
  uint32_t taken; // how far the parameters go that a caller puts into the frame
  uint32_t keep_at, keep_size;
  int32_t link,
      link_count; // what it calls and which statics it reads, in Module.links
} Routine;

typedef struct External {
  const char *name;
  TcsNative call;
  TcsSignature types;
  Signature signature;
} External;

typedef struct CodeSet {
  Function *functions; // as many as routines
  Code *code;
  int32_t *spot_of; // for each Code the number of its Spot
  int32_t code_count;
  Spot *spots;
  int32_t spot_count;
  // What a class has for the methods of all interfaces: [class *
  // Module.method_count + the interface's first_method + method]
  const Function **methods;
} CodeSet;

// ---- Watching (vm_watch.c). In the functions that are watched, each statement
// says that it is there.

// A place where something gets a value.
typedef struct Site {
  int32_t spot;
  const char *name;
  const TcsType *type;
  uint32_t offset; // in Watch.values
} Site;

typedef struct Watch {
  Arena arena, scratch;
  CodeSet set;
  bool *is_watched; // of the files
  int32_t *marks;   // of the statements, from 1 on: the number of its Spot
  int32_t mark_count, mark_space;
  Site *sites;
  int32_t site_count, site_space;
  uint32_t values_size;
  // What is found out.
  uint8_t *flags; // of the marks
  int32_t *time;  // microseconds. This and the next two go by `first`
  int32_t *made;
  uint64_t *made_bytes;
  int32_t *by_line; // the marks in the order of their lines, from 1 on
  int32_t *first;   // for each mark the first one of the same line
  char *values;     // the last one of each site
  uint8_t *has_value;
  TcsBytes *texts; // of the sites
} Watch;

typedef struct Initial {
  int32_t function;
  const char *written;
  int32_t *reads;
  int32_t read_count;
} Initial;

typedef struct Module {
  TcsProgram program; // first, so that a TcsProgram of the VM is its Module
  Arena arena;
  Arena scratch; // only while it is being read
  uint8_t *bytes;
  size_t size;
  File *files;
  int32_t file_count;
  TcsType *types;
  Shape *shapes;
  bool *is_data;     // of the types: nothing in it is an object or a list
  Initial *initials; // of the statics
  int32_t *static_order;
  Routine *routines;
  int32_t routine_count;
  External *externals;
  int32_t external_count;
  int32_t *links; // a function, or `routine_count` + an interface, or -1 - a
                  // static
  int32_t link_count, link_space;
  int32_t method_count; // of all interfaces
  int32_t *order;       // of the functions: each behind those that it calls
  CodeSet plain;
} Module;

// ---- Reading. A Reader that comes to something that can not be says so and
// jumps back to where the reading began.

typedef struct Reader {
  const uint8_t *at, *end;
  Arena *arena, *scratch; // what is taken, and what is only there while reading
  Module *module;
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

void *take(Reader *reader, size_t count, size_t size);
// An array that has room for `need` items, with what was in it. The old one and
// the new one are scratch.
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
// What stands in front of everything that Packer writes.
void read_mark(Reader *reader, const char *what);
void read_bytes(Reader *reader, void *into, size_t count);

// Whether a function that a table names for `what` takes one value of the type
// `parameter`, or nothing when that is -1, and gives a `result`.
void function_like(Reader *reader, const Module *module, int32_t number,
                   const char *what, int32_t parameter, int32_t result);

// An instruction of the contract as it was read. `v` holds its numbers in their
// order, up to a list, which stands in `list`.
typedef struct Instruction {
  int32_t kind;
  int32_t v[5];
  int64_t wide;     // of a LongOp, and the bits of a FloatOp and a DoubleOp
  const char *text; // of a StringOp
  int32_t *list;    // of a SwitchOp pairs of a number and a target
  int32_t count;
  int32_t space;
} Instruction;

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

// The next instruction. Whether its numbers mean anything is not known yet. The
// list is used again by the next call.
void read_instruction(Reader *reader, Instruction *into);

// ---- Turning functions into Code

// What has to be known about all functions before the first one becomes Code.
void prepare_code(Reader *reader);
// With `joins`, functions are written into each other and copies are left out.
// In those that are watched, each instruction is there and each register too.
void write_code(Reader *reader, CodeSet *set, bool joins, Watch *watch);

// ---- Running

// A stretch of what is new, and the mark of the statement that made it.
typedef struct Made {
  const char *from, *to;
  int32_t mark;
} Made;

// What stays after a call of the host, by the line that made it and the field
// or the static that holds it.
typedef struct Kept {
  int32_t mark; // 0: this row is free
  const TcsType *type;
  const TcsMember *field; // NULL: a static
  const TcsStatic *held_by;
  int32_t count;
  size_t bytes;
} Kept;

typedef struct Break {
  char *path;
  int32_t line;
} Break;

typedef struct Vm {
  TcsHeap *heap;
  const Module *module;
  const CodeSet *set;
  char *stack, *stack_end;
  char *limit;    // stack_end, or `stack` so that the next call looks at
                  // `attention`. Another thread may set both, first that
  const Code *pc; // where the program stands, while C runs that it called
  char *frame;
  char *top;     // the stack is free from here on
  int32_t depth; // of calls from C into the program that are under way
  int32_t attention;
  const char *interrupt;
  Code leave[2]; // what the outermost function of a call from C returns to
  TcsCaller *callers;
  int32_t caller_space;
  char *notes; // of tcs_vm_notes

  Watch *watch;    // NULL while nothing is watched
  int32_t watches; // of TcsWatch
  char **folders;
  int32_t folder_count;
  Break *breaks;
  int32_t break_count;
  // 0 while a statement has nothing to do but to say that it was there. Another
  // thread may set TICKED, after it has added to `waited`.
  int32_t cares;
  int32_t waited; // microseconds
  int32_t mark;   // of the statement that runs, or 0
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
} Vm;

// What `attention` asks for.
enum { INTERRUPT = 1, PAUSE = 2 };
// Reasons for `cares`.
enum { TICKED = 1, COUNTS = 2, ONLY = 4, STEPS = 8, BREAKS = 16 };
// Of Watch.flags.
enum { RAN = 1, BREAK_HERE = 2, LINE_RAN = 4 };

static inline Vm *vm_of(TcsHeap *heap) { return heap->runner; }

void set_op(Code *code, Operation op);

// Runs the functions of `program` from the next call on.
void vm_run_program(Vm *vm, const TcsProgram *program);
TcsPlace vm_place(const Module *module, const Spot *spot);

// The functions that are under way, the last one first. `frame` is NULL for one
// that was written into the next one.
typedef struct Callers {
  const Vm *vm;
  const Code *pc;
  char *frame, *own;
  int32_t spot;
} Callers;
Callers vm_first_caller(const Vm *vm);
bool vm_next_caller(Callers *it, const Spot **spot, char **frame);

// A statement begins. True when the program is to pause in front of it.
bool vm_meet(Vm *vm, int32_t mark, uint32_t self);
// It goes on after a call.
void vm_meet_again(Vm *vm, int32_t mark, uint32_t self);
// Pauses at the next statement whose frame does not lie behind `to`.
void vm_step(Vm *vm, const char *to);
void vm_begins(Vm *vm);
void vm_ended(TcsHeap *heap);
char *vm_local(TcsHeap *heap, int32_t frame, int32_t local, const char **name,
               const TcsType **type);
// For another program than before.
void vm_watch_again(Vm *vm);
void vm_end_watch(Vm *vm);

bool vm_attach(TcsHeap *heap);
void vm_detach(TcsHeap *heap);
void vm_start(TcsHeap *heap);
void vm_call(TcsHeap *heap, int32_t function, void *into,
             void *const *arguments);
void vm_callers(TcsHeap *heap, TcsStop *stop);

#endif
