using Common;
using Shapes;

namespace Code;

// The bytecode: what Emit hands to the VM (as bytes, from Pack) and to WriteC. Both do the same instructions in the same order, so they can
// differ only in how one instruction is carried out. Sizes and places in memory are theirs and do not stand here.
class Module
{
    public required List<FileInfo> Files;
    public required List<TypeInfo> Types;
    public required List<Static> Statics;
    public required List<int> StaticOrder;
    public required List<Routine> Functions;
    public required List<Home?> Homes;
    public required List<External> Externals;
    public required List<Game> Games;
    public required int? Main;
}

// What the VM gets: the Module as it is now, and the numbers of what it does not have yet or has in another way. The rest it has. At the start
// these are all numbers. The order of the statics, the games and the Main are always given whole. What becomes of the state of a game that runs,
// the VM finds out itself: it has the types and the statics of both programs.
class Patch
{
    public required Module Module;
    public required List<int> Files;
    public required List<int> Types;
    public required List<int> Statics;
    public required List<int> Functions;
    public required List<int> Homes;
    public required List<int> Externals;
}

// A register has one type for the whole function. The first ones are the parameters, then the writer's locals under their names, then
// nameless ones. A register of the type None holds nothing: a call without a result names one, a `return` without a value reads one, and
// nobody sets it. All others are set on every way that leads to where they are read, and a new object has all its required fields before anything
// but a StoreFieldOp reads its register: the VM refuses what does not keep to this. Places[i] is the statement that Instructions[i] belongs to,
// counted from the function's Home. The last instruction is one behind which the program does not go on.
class Routine
{
    public required string Name;
    public required List<Local> Registers;
    public required int ParameterCount;
    public required TypeId Result;
    public required List<Instruction> Instructions;
    public required List<Span> Places;
}

// Each number is a register, unless its name says what else it counts. An instruction reads all its registers before it sets Into, which can
// be one of them. A jump names the instruction it goes to.
union Instruction(
    IntOp, LongOp, FloatOp, DoubleOp, StringOp, CopyOp,
    LoadStaticOp, StoreStaticOp, LoadFieldOp, StoreFieldOp, LoadPartOp, LoadItemOp, StoreItemOp, LoadCountOp, LoadCaseOp,
    AddItemOp, AddItemsOp, AddMemoryOp, InsertItemOp, RemoveItemOp, ClearListOp,
    ArithmeticOp, NegateOp, ConvertOp, CompareOp, EqualOp, NotOp,
    NewValueOp, NewCaseOp, NewObjectOp, NewListOp, NewFilledOp, NewStringOp, NewFuncOp, IsCaseOp, EnumNumberOp, AsInterfaceOp,
    CallOp, CallExternalOp, CallInterfaceOp, CallFuncOp,
    JumpOp, JumpIfOp, SwitchOp, ReturnOp, StopOp);

record struct IntOp(int Into, int Value); // also a bool (0 or 1) and the number of an enum's name
record struct LongOp(int Into, long Value);
record struct FloatOp(int Into, float Value);
record struct DoubleOp(int Into, double Value);
record struct StringOp(int Into, string Value);
record struct CopyOp(int Into, int From);

record struct LoadStaticOp(int Into, int Static);
record struct StoreStaticOp(int Static, int From);
record struct LoadFieldOp(int Into, int Object, int Field);
record struct StoreFieldOp(int Object, int Field, int From);
record struct LoadPartOp(int Into, int Value, int Part);
record struct LoadItemOp(int Into, int List, int At);
record struct StoreItemOp(int List, int At, int From);
record struct LoadCountOp(int Into, int List);
record struct LoadCaseOp(int Into, int Union, int Case);

record struct AddItemOp(int List, int From);
record struct AddItemsOp(int List, int From);
record struct AddMemoryOp(int List, int From);
record struct InsertItemOp(int List, int At, int From);
record struct RemoveItemOp(int List, int At);
record struct ClearListOp(int List);

record struct ArithmeticOp(int Into, ArithmeticOperator Operator, NumberKind Number, int Left, int Right);
record struct NegateOp(int Into, NumberKind Number, int Of);
record struct ConvertOp(int Into, NumberKind From, NumberKind To, int Of);
record struct CompareOp(int Into, Relation Relation, NumberKind Number, int Left, int Right);
record struct EqualOp(int Into, int Left, int Right); // by the type of the two registers
record struct NotOp(int Into, int Of);

record struct NewValueOp(int Into, List<int> Parts);
record struct NewCaseOp(int Into, int Case, int Of);
record struct NewObjectOp(int Into); // and calls the Maker of its type
record struct NewListOp(int Into, List<int> Items);
record struct NewFilledOp(int Into, int Item, int Count);
record struct NewStringOp(int Into, List<int> Pieces);
record struct NewFuncOp(int Into, int Function, List<int> Keeps);
record struct IsCaseOp(int Into, int Union, int Case);
record struct EnumNumberOp(int Into, int Of);
record struct AsInterfaceOp(int Into, int Object);

record struct CallOp(int Into, int Function, List<int> Arguments);
record struct CallExternalOp(int Into, int External, List<int> Arguments);
record struct CallInterfaceOp(int Into, int Object, int Method, List<int> Arguments);
record struct CallFuncOp(int Into, int Func, List<int> Arguments);

record struct JumpOp(int To);
record struct JumpIfOp(int Condition, bool Wanted, int To);
record struct SwitchOp(int On, List<SwitchTarget> Targets, int Else); // On: an int, a byte, an enum (by its number), a union or a T? (by its case)
record struct SwitchTarget(int Number, int To);
record struct ReturnOp(int Value);
record struct StopOp(int Text);
