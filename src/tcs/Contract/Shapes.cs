namespace Shapes;

// Types as data. The IL and the bytecode say the same thing about types, so they share this file.

// The number of a type in the program's list of types. The ones of Plain stand first, in their order, in every program.
record struct TypeId(int Number);

// The name is whole: "Cave.Cell", "TinySystem.List<Cave.Cell>", "Cave.Cell?". A reload goes by it. No later layer makes a name or takes one apart.
record struct TypeInfo(string Name, Shape Shape);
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
// A required field has no initial value of its own. All the others are set by the Maker, a function that takes the new object.
record struct Field(string Name, TypeId Type, bool IsRequired);
// The functions by which a class does what an interface asks, in the order of the interface.
record struct Implementation(TypeId Interface, List<int> Functions);

// A parameter or a local, and later its register. The name is the writer's; what Bind or Emit needed for themselves has none.
record struct Local(string Name, TypeId Type);

// Initial is the function that gives the initial value. Written and Reads are for a reload, which gives a static its initial value again when
// the text behind the `=` is another one, or when a static among Reads got its own again. Written is that text without spaces and comments,
// and the values of the consts in it. Reads are the statics that the initial value reads.
record struct Static(string Name, TypeId Type, bool IsReadonly, int Initial, string Written, List<int> Reads);

// A function written in C, by its name there. One of the runtime is called like any C function, with the types as they are in C. It takes the
// heap first. Behind it, when the result is a list, comes the type of that list, and when the result is a struct in C, the place where the result
// goes (void *), instead of a result. All others, of the engine and of extensions, have one shape:
// void name(TcsHeap *, void *into, void *const *arguments, const TcsSignature *types).
record struct External(string Name, bool IsRuntime, List<TypeId> Parameters, TypeId Result);

// A class that implements IGame, for the host to run. Start makes the object, keeps it in a static and calls its Init; Frame takes the float
// dt and calls the Frame of that object. Both are functions that Bind wrote.
record struct Game(string Name, int Start, int Frame);

enum NumberKind { Byte, Int, Long, Float, Double }
enum ArithmeticOperator { Add, Subtract, Multiply, Divide, Remainder, And, Or, Xor, ShiftLeft, ShiftRight, ShiftRightUnsigned }
enum Relation { Equal, Unequal, Less, LessOrEqual, Greater, GreaterOrEqual }
