using System.Collections.Generic;

namespace Tcs;

// TinyC# IL (docs/tcs/il-spec.md). Intermediate representation of method bodies.
// The builder makes all semantic decisions, and the backends (VmEmitter and CEmitter) emit output from the IL alone.
// A node names an entity (a type, a field, a function, a value of the host) by its identity (EntityId), never by a name or a symbol: the text a backend writes for it
// is a label of the export (Labels).
// Operation nodes are type-resolved and monomorphic (il-spec §4).
// Instead of inheritance, nodes are interfaces (IlExpr / IlStat) and the records implementing them, read by branching on type.
//
// Positions. A statement and a lifted function have the position (Pos) of the C# they are made from, as the bound tree has it: tokens after the first token of
// the body the IL is lowered from, so the IL of a body is the same wherever an edit moves the body or changes the trivia in it. An expression has none: a backend
// marks lines and --trace sites at statements. The export gives each body the place of its first token in the parse of the compile (BodyPlace), and the VM
// emitter makes its lines and --trace sites from that place and the positions. A position does not affect semantics

public static class IlPositions
{
    // The position of a statement the compiler made where no C# is written
    public const int None = -1;
}

// What a labeled statement is left by: an IlLeave names the IlLabeled it leaves by this object
public sealed class IlLabel
{
    // The number of the label in the text of the body it is in (given when the text is made)
    public int Number = -1;
}

public interface IlExpr
{
    // The checked type of the value. null on an expression the builder put together itself
    IlType? Ty { get; }
}

public interface IlStat
{
    int Pos { get; }
}

// ---- Expressions ----

// Literal kinds
public enum IlLitKind
{
    Null,
    Bool,
    Int,
    Float,
    String,
}

// Literal value. Kind determines which member to read: I for Bool and Int (bool is 0 / 1, char is the code unit, uint is the int with the same 32 bits),
// F for Float (NaN and ±∞ are kept as values), S for String (the raw value without escapes). Construction and display are in IlLiterals
public record IlLit(IlLitKind Kind, int I, float F, string S, IlType? Ty) : IlExpr;

// Reference to a local / parameter / type name
public record IlVar(string Name, IlType? Ty) : IlExpr;

// Place for reading and writing a field: recv.Field
public record IlField(IlExpr Recv, EntityId Field, IlType? Ty) : IlExpr;

// The reference E, checked: faults when E is null, and is E otherwise.
// A place or a call that follows a reference takes its receiver through this node unless the receiver cannot be null (the order pass puts it, Compiler/Order.cs; the IL check requires it, Compiler/IlTypeCheck.cs)
public record IlNonNull(IlExpr E, IlType? Ty) : IlExpr;

// An element of an array: recv[idx] (idx is 0-based as in C#; a null array and an index out of range fault). A place: it is read, and written as the target of an assignment.
// An element of a List and the value of a key of a Dictionary are runtime operations (IlCall of ListGet, ListSet, DictGet, DictSet)
public record IlIndex(IlExpr Recv, IlExpr Idx, IlType? Ty) : IlExpr;

// Length (List.Count / string.Length / array.Length)
public record IlLen(IlExpr E, IlType? Ty) : IlExpr;

public enum IlBinOp
{
    AddNum,
    // The text of the left string followed by the text of the right one. A null string is the empty string
    Concat,
    Sub,
    Mul,
    DivNum,
    RemNum,
    Eq,
    Ne,
    Lt,
    Le,
    Gt,
    Ge,
    And,
    Or,
    BitAnd,
    BitOr,
    BitXor,
    Shl,
    Shr,
}

public record IlBin(IlBinOp Op, IlExpr L, IlExpr R, IlType? Ty) : IlExpr;

public enum IlUnOp
{
    Neg,
    Not,
    BitNot,
    ToFloat,
}

public record IlUn(IlUnOp Op, IlExpr E, IlType? Ty) : IlExpr;

// Conditional expression (cond ? t : f)
public record IlTernary(IlExpr Cond, IlExpr T, IlExpr F, IlType? Ty) : IlExpr;

// A built-in runtime operation on args: a row of BuiltinTable (Compiler/gen-builtins.py), which says what arguments it takes and what it does
public record IlCall(BuiltinOp Op, List<IlExpr> Args, IlType? Ty) : IlExpr;

// Static field of a type the program declares (its entry is the ExField of that name in the ExClass / ExStruct of the owner).
// A place: it is read, and written as the target of an assignment
public record IlStaticField(EntityId Field, IlType? Ty) : IlExpr;

// Call of a function the program declares: a method (its entry is the ExMethod of that name in the ExClass / ExStruct of the owner), an accessor,
// the constructor of a struct (ExCtor), the equality of a struct. A static method takes its arguments; a member of a struct takes the receiver first.
// The callee is never a built-in: a user type named like a built-in owner (Char, Random) calls the user's function
public record IlStaticCall(EntityId Callee, List<IlExpr> Args, IlType? Ty) : IlExpr;

// Call of a function of the host (a method of a --ref type). The name of the entry of the function (ExForeignMethod.Name) is Callee.Full.
// A static method takes its arguments; a method with a receiver takes the receiver first and goes to the host's own function
public record IlHostCall(EntityId Callee, List<IlExpr> Args, IlType? Ty) : IlExpr;

// Value of the host (a static field of a --ref type), read from the host each time. The name of its entry (ExForeignValue.Name) is Value.Full
public record IlHostValue(EntityId Value, IlType? Ty) : IlExpr;

// Call of an expression callee: callee(args)
public record IlDynCall(IlExpr Callee, List<IlExpr> Args, IlType? Ty) : IlExpr;

// Instance method call: recv.Method(args)
public record IlInvoke(IlExpr Recv, EntityId Method, List<IlExpr> Args, IlType? Ty) : IlExpr;

// Class creation: a new object of the type of Ctor, made by that constructor with args (the zero value, for a struct: its constructors are functions, IlStaticCall)
public record IlNewObj(EntityId Ctor, List<IlExpr> Args, IlType? Ty) : IlExpr;

// A new empty List. ElementType is the type of an element
public record IlNewList(IlType ElementType, IlType? Ty) : IlExpr;

// A new empty Dictionary
public record IlNewDict(IlType KeyType, IlType ValueType, IlType? Ty) : IlExpr;

// Fixed-length array `new T[n]`. Its elements are the default value of T (zero, the zero value of a struct, null)
public record IlNewArray(IlType ElementType, IlExpr Length, IlType? Ty) : IlExpr;

// Creation of an empty Queue / HashSet. Type is the type's display name (element type for the C backend)
public record IlNewQueue(IlType Type, IlType? Ty) : IlExpr;

public record IlNewHashSet(IlType Type, IlType? Ty) : IlExpr;

// Numeric conversion (TargetType is int / float). From an object / type argument value it is an unbox, and it faults if the runtime type differs.
// Unbox marks a conversion from an object / type argument value (it can fault in the runtime type check). The VM and C backends do not read it and decide from Value's type
public record IlNumericConvert(IlExpr Value, IlType TargetType, bool Unbox, IlType? Ty) : IlExpr;

// Cast of a reference value. The VM and C backends build the runtime type check from TargetType
public record IlRefCast(IlExpr Value, IlType TargetType, IlType? Ty) : IlExpr;

// Class type test: T or a class derived from it (il-spec §9)
public record IlIsType(IlExpr E, IlType Target, IlType? Ty) : IlExpr;

// Type for primitive type tests. Number is either int or float (or enum)
public enum IlPrimType
{
    Number,
    Int,
    Float,
    Bool,
    String,
}

// Primitive type test of the value inside an object
public record IlIsPrimType(IlExpr E, IlPrimType Type, IlType? Ty) : IlExpr;

// A function lifted out of a body (Compiler/ClosureConversion.cs): a function value written in it, or one the IL makes for it (an equality, a comparison,
// a method taken as a delegate of a wider result). It is a function of its own, not part of the IL of the function it is made in: Id is the identity of that
// function and its number among the function values made there (Identity.Lambda). Type is its function type, Captures the cells it captures, in the order its
// closure (IlMakeClosure) passes them, and Pos where it is written (where the IL makes it, for one the IL makes), in the body it is lifted out of. A backend emits it from this alone
public record IlLifted(EntityId Id, IlType Type, List<string> Params, List<IlCapture> Captures, IlBlock Body, int Pos);

// A cell a lifted function captures: the name the function knows it by, and the type of the value in it
public sealed record IlCapture(string Name, IlType Type);

// A function value: the closure of the lifted function Fn (an entry of ExportResult.Lambdas) over the cells of this function named by Cells, in the order of
// the captures of Fn. Fn is a function value made in this function. Making it runs nothing
public record IlMakeClosure(EntityId Fn, List<string> Cells, IlType? Ty) : IlExpr;

// The variable a captured local is: the content of the cell Name, one this function declares (IlCellLocal) or one it captures. A place: it is read, and written
public record IlCellVar(string Name, IlType? Ty) : IlExpr;

// Method group of a static method (conversion to a delegate)
public record IlMethodGroup(EntityId Method, IlType? Ty) : IlExpr;

// Implicit conversion to a wider type (Ty): a class to a base class or to an interface it implements, an interface to one it inherits,
// a reference to object, and a value to object (a box). A place of the wider type takes the narrower value through this node
public record IlUpcast(IlExpr E, IlType? Ty) : IlExpr;

// A reference as the class, the interface or the string type Ty (the C# `as`): the reference when its runtime type is Ty, derives from it or implements it, and null otherwise.
// It is the one test of a type that also gives the object as that type: a pattern whose variable (or whose next part) reads the object tests its type with it, and then only that it is not null
public record IlAs(IlExpr E, IlType? Ty) : IlExpr;

// Copy point of a struct value (il-spec §10).
// Nullable means E is a struct T?, and the inner struct is copied only when it has a value
public record IlStructCopy(IlExpr E, bool Nullable, IlType? Ty) : IlExpr;

// The variable a call runs on, passed by reference (il-spec §10): the receiver of a method or an accessor of a struct, of a function of the host that takes a struct,
// of a built-in method of a value type. The call reads Place when it runs, and a method or an accessor of a struct writes Place when it returns.
// A receiver of a value type that is not one is a value: the call runs on it (on a copy, when it is a struct the program can change)
public record IlByRef(IlExpr Place, IlType? Ty) : IlExpr;

// ---- Nullable<T> (il-spec §3 / §13). In the VM, a has-value register and a value register; in C, a { has, v } struct ----

// Implicit conversion T → T?. Type is T's display name
public record IlNullableWrap(IlExpr E, IlType Type, IlType? Ty) : IlExpr;

// HasValue / `!= null` / `is not null` (bool)
public record IlNullableHasValue(IlExpr E, IlType? Ty) : IlExpr;

// .Value. Faults if there is no value
public record IlNullableValue(IlExpr E, IlType? Ty) : IlExpr;

// `e ?? d` / GetValueOrDefault(d). d is evaluated only when e has no value
public record IlNullableGetOrDefault(IlExpr E, IlExpr Default, IlType? Ty) : IlExpr;

// Lifted operators (C# §12.4.8). Both operands are T?
public enum IlLiftedOp
{
    Add,
    Sub,
    Mul,
    DivFloat,
    DivInt,
    RemFloat,
    RemInt,
    BitAnd,
    BitOr,
    BitXor,
    Shl,
    Shr,
    Eq,
    Ne,
    Lt,
    Le,
    Gt,
    Ge,
    And,
    Or,
}

public record IlLiftedBin(IlLiftedOp Op, IlExpr L, IlExpr R, IlType? Ty) : IlExpr;

// Lifted unary (Neg / Not / BitNot / ToFloat). No value if the operand has no value
public record IlLiftedUn(IlUnOp Op, IlExpr E, IlType? Ty) : IlExpr;

// Explicit downcast of a class reference `(T)e` (il-spec §9)
public record IlCast(IlExpr E, EntityId Type, IlType? Ty) : IlExpr;

// A new object of the record class of E with the members E has (the copy a `with` makes before it sets members): of its type at run time
public record IlClone(IlExpr E, IlType? Ty) : IlExpr;

// ---- Statements ----

public record IlBlock(List<IlStat> Stats);

// Variable introduction. Type is the declared type (set even when there is an Init)
public record IlLocal(string Name, IlExpr? Init, IlType? Type, int Pos) : IlStat;

// The declaration of a captured local: a new cell Name with the value of Init (the default value of Type without one). Each time it runs it makes a new cell
public record IlCellLocal(string Name, IlExpr? Init, IlType? Type, int Pos) : IlStat;

// A temporary: a variable that has the value of Init and is read exactly once, by a statement after this one in the same block.
// The order pass makes it for the value of an operation that is not the whole value of a statement
public record IlTemp(string Name, IlExpr Init, IlType Type, int Pos) : IlStat;

public record IlAssign(IlExpr Target, IlExpr Value, int Pos) : IlStat;

public record IlCallStat(IlExpr Call, int Pos) : IlStat;

// One arm of an if
public record IlArm(IlExpr Cond, IlBlock Body);

public record IlIf(List<IlArm> Arms, IlBlock? Else, int Pos) : IlStat;

// Body again and again, until an IlLeave of Label inside it leaves it (or a return). Body is a scope that each time round starts anew:
// a local declared in it is a new variable each time (a closure that captures it captures that one). Every loop of C# is one, whose test is an IlIf that leaves it
public record IlLoop(IlLabel Label, IlBlock Body, int Pos) : IlStat;

public record IlReturn(IlExpr? Value, int Pos) : IlStat;

// The statements of Body in a scope of their own: a local declared in it ends with it
public record IlScope(IlBlock Body, int Pos) : IlStat;

// The statements of Body, which an IlLeave of Label inside it leaves. Body is not a scope of its own: a local declared in it is one of the block around it
public record IlLabeled(IlLabel Label, IlBlock Body, int Pos) : IlStat;

// Goes to the end of the IlLabeled or the IlLoop of Label, which is around it in the same body
public record IlLeave(IlLabel Label, int Pos) : IlStat;

// A call that also writes places (a call with out arguments): Call runs, and then Targets take what it gives.
// Targets are the local for the value of the call (when it gives one) and then the local for each out parameter, in the order of the parameters
public record IlCallOut(List<IlExpr> Targets, IlExpr Call, int Pos) : IlStat;
