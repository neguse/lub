namespace Shapes;

// What the IL and the bytecode say in the same way: types as data, statics, functions written in C and games.
//
// A program is lists of files, types, statics, functions and externals, and each of them is known by its number, the place in its list. It gets
// the number when its name first comes up and keeps it for as long as the program is being edited. So what was made of one function still fits when
// another one has changed. The number of what is gone is given to nobody else: there stands an entry with the Name "", and nothing
// leads to it. A file that is gone is an empty one. The fields of a class have their numbers in the same way. In a program that is compiled once,
// nothing is gone.
//
// An entry is never changed. As long as nothing about it is different, the program after an edit has the very same object in that place: who has
// made something of it can keep that, and what an edit has changed is found with ==.
//
// The parts of a value, the cases of a union and the methods of an interface are counted as they are written.

// The number of a type. The ones of Plain stand first, in their order, in every program.
record struct TypeId(int Number);

// The name is whole: "Cave.Cell", "TinySystem.List<Cave.Cell>", "Cave.Cell?". No later layer makes a name or takes one apart.
class TypeInfo
{
    public required string Name;
    public required Shape Shape;
}
union Shape(Plain, EnumShape, ValueShape, MaybeShape, UnionShape, ClassShape, InterfaceShape, ListShape, FuncShape);

enum Plain { None, Bool, Byte, Int, Long, Float, Double, String }
record struct EnumShape(List<EnumName> Names);
record struct EnumName(string Name, int Number); // a value of the enum is this number: 0, 1, 2, ... or what a library file writes
record struct ValueShape(List<Part> Parts); // a record struct or a tuple
record struct MaybeShape(TypeId Of); // T?: read as a union whose case 0 is None and whose case 1 is a T
record struct UnionShape(List<UnionCase> Cases);
record struct UnionCase(TypeId Type, bool IsBoxed); // IsBoxed: a value of the case can hold the union itself, so the union holds a reference to it. Only for a value with parts or a union
record struct ClassShape(List<Field> Fields, int Maker, List<Implementation> Implements);
record struct InterfaceShape(List<FuncShape> Methods);
record struct ListShape(TypeId Item);
record struct FuncShape(List<TypeId> Parameters, TypeId Result);

// Default is the function without parameters that gives what the writer put behind the `=` of the part. Calls have filled it in long before;
// only a reload asks, when the values that are alive have to grow a part.
record struct Part(string Name, TypeId Type, int? Default);
// A required field has no initial value of its own. All the others are set by the Maker, a function that takes the new object. Where a field is
// gone, the Name is "" and the Type is None.
record struct Field(string Name, TypeId Type, bool IsRequired);
// The functions by which a class does what an interface asks, in the order of the interface.
record struct Implementation(TypeId Interface, List<int> Functions);

// A parameter or a local, and later its register. The name is the writer's; what Bind or Emit needed for themselves has none.
record struct Local(string Name, TypeId Type);

// Initial is the function that gives the initial value. Written and Reads are for a reload, which gives a static its initial value again when
// the text behind the `=` is another one, or when a static among Reads got its own again. Written is that text without spaces and comments,
// and the values of the consts in it. Reads are the statics in that text, and not those that a function or an object in it reads.
class Static
{
    public required string Name;
    public required TypeId Type;
    public required bool IsReadonly;
    public required int Initial;
    public required string Written;
    public required List<int> Reads;
}

// A function written in C, by its name there. One of the runtime is called like any C function, with the types as they are in C. It takes the
// heap first. Behind it, when the result is a list, comes the type of that list, and when the result is a struct in C, the place where the result
// goes (void *), instead of a result. All others, of the engine and of extensions, have one shape:
// void name(TcsHeap *, void *into, void *const *arguments, const TcsSignature *types).
class External
{
    public required string Name;
    public required bool IsRuntime;
    public required List<TypeId> Parameters;
    public required TypeId Result;
}

// A class that implements IGame, for the host to run. Make makes the object and keeps it in a static; Init, and Frame, which takes the float
// dt, call the methods of that object. All three are functions that Bind wrote.
record struct Game(string Name, int Make, int Init, int Frame);

enum NumberKind { Byte, Int, Long, Float, Double }
enum ArithmeticOperator { Add, Subtract, Multiply, Divide, Remainder, And, Or, Xor, ShiftLeft, ShiftRight, ShiftRightUnsigned }
enum Relation { Equal, Unequal, Less, LessOrEqual, Greater, GreaterOrEqual }
