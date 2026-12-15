using System.Collections.Generic;

namespace Tcs;

// TinyC# IL (docs/tcs/il-spec.md). Intermediate representation of method bodies.
// The builder makes all semantic decisions, and the backends (VmEmitter and CEmitter) emit output from the IL alone.
// Operation nodes are type-resolved and monomorphic (il-spec §4).
// Origin is a position for VM line info and --trace, and does not affect semantics.
// Instead of inheritance, nodes are interfaces (IlExpr / IlStat) and the records implementing them, read by branching on type.

// C# position (file and line). IL built from the same syntax shares the same IlPos, and --trace compares by identity (it is a class, so == is identity)
public sealed class IlPos
{
    public string File;
    public int Line;
    // 1-based column (UTF-8 bytes; 0 if unknown)
    public int Col;
    // The source and the byte offset in it, for a diagnostic about what is written there (null for a position that is not of a syntax node)
    public SourceFile? Source;
    public int Pos;

    public IlPos(string file, int line)
    {
        File = file;
        Line = line;
    }
}

// What a labeled statement is left by: an IlLeave names the IlLabeled it leaves by this object
public sealed class IlLabel
{
    // The number of the label in the text of the body it is in (given when the text is made)
    public int Number = -1;
}

// What a reference to an entity names: a type, or a member of one in one of its roles
public enum IlRefKind
{
    Type,
    Field,
    Method,
    Getter,
    Setter,
    Constructor,
    Equality,
    Inequality,
}

// A reference to an entity (a type, a field, a method, an accessor, a constructor) as an IL node holds it: the symbols of the entity.
// Owner and Name are the text of the reference, for what needs text (the text of the IL, a C identifier, the names of a module of the VM).
// IlNames makes every reference, once for each entity, and it alone makes the text from the symbols
public sealed class IlRef
{
    public readonly IlRefKind Kind;
    // The type, or the type the member is a member of (null for a member of a built-in type)
    public readonly TypeDeclSym? Type;
    // The member: the field, the method, the property of an accessor, the constructor (null for a type, for the constructor a type has without declaring one, for the equality of a struct)
    public readonly Symbol? Member;
    // The name of the export entry of the type ("" for a member of a built-in type)
    public readonly string Owner;
    // The name of the member in its type (of a type: the name of its export entry)
    public readonly string Name;
    private string? _full;

    public IlRef(IlRefKind kind, TypeDeclSym? type, Symbol? member, string owner, string name)
    {
        Kind = kind;
        Type = type;
        Member = member;
        Owner = owner;
        Name = name;
    }

    // Owner.Name: the name of the entry of a function or of a value of the host
    public string Full
    {
        get
        {
            if (_full == null) _full = Owner + "." + Name;
            return _full;
        }
    }
}

public interface IlExpr
{
    // The checked type of the value. null on an expression the builder put together itself
    IlType? Ty { get; }
    IlPos? Origin { get; }
}

public interface IlStat
{
    IlPos? Origin { get; }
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
public record IlLit(IlLitKind Kind, int I, float F, string S, IlType? Ty, IlPos? Origin) : IlExpr;

// Reference to a local / parameter / type name
public record IlVar(string Name, IlType? Ty, IlPos? Origin) : IlExpr;

// Place for reading and writing a field: recv.Field
public record IlField(IlExpr Recv, IlRef Field, IlType? Ty, IlPos? Origin) : IlExpr;

// The reference E, checked: faults when E is null, and is E otherwise.
// A place or a call that follows a reference takes its receiver through this node unless the receiver cannot be null (the order pass puts it, Compiler/Order.cs; the IL check requires it, Compiler/IlTypeCheck.cs)
public record IlNonNull(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// An element of an array: recv[idx] (idx is 0-based as in C#; a null array and an index out of range fault). A place: it is read, and written as the target of an assignment.
// An element of a List and the value of a key of a Dictionary are runtime operations (IlCall of ListGet, ListSet, DictGet, DictSet)
public record IlIndex(IlExpr Recv, IlExpr Idx, IlType? Ty, IlPos? Origin) : IlExpr;

// Length (List.Count / string.Length / array.Length)
public record IlLen(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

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

public record IlBin(IlBinOp Op, IlExpr L, IlExpr R, IlType? Ty, IlPos? Origin) : IlExpr;

public enum IlUnOp
{
    Neg,
    Not,
    BitNot,
    ToFloat,
}

public record IlUn(IlUnOp Op, IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// Conditional expression (cond ? t : f)
public record IlTernary(IlExpr Cond, IlExpr T, IlExpr F, IlType? Ty, IlPos? Origin) : IlExpr;

// A built-in runtime operation on args: a row of BuiltinTable (Compiler/gen-builtins.py), which says what arguments it takes and what it does
public record IlCall(BuiltinOp Op, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// Static field of a type the program declares (its entry is the ExField of that name in the ExClass / ExStruct of the owner).
// A place: it is read, and written as the target of an assignment
public record IlStaticField(IlRef Field, IlType? Ty, IlPos? Origin) : IlExpr;

// Call of a function the program declares: a method (its entry is the ExMethod of that name in the ExClass / ExStruct of the owner), an accessor,
// the constructor of a struct (ExCtor), the equality of a struct. A static method takes its arguments; a member of a struct takes the receiver first.
// The callee is never a built-in: a user type named like a built-in owner (Char, Random) calls the user's function
public record IlStaticCall(IlRef Callee, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// Call of a function of the host (a method of a --ref type). The name of the entry of the function (ExForeignMethod.Name) is Callee.Full.
// A static method takes its arguments; a method with a receiver takes the receiver first and goes to the host's own function
public record IlHostCall(IlRef Callee, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// Value of the host (a static field of a --ref type), read from the host each time. The name of its entry (ExForeignValue.Name) is Value.Full
public record IlHostValue(IlRef Value, IlType? Ty, IlPos? Origin) : IlExpr;

// Call of an expression callee: callee(args)
public record IlDynCall(IlExpr Callee, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// Instance method call: recv.Method(args)
public record IlInvoke(IlExpr Recv, IlRef Method, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// Class creation: a new object of the type of Ctor, made by that constructor with args (the zero value, for a struct: its constructors are functions, IlStaticCall)
public record IlNewObj(IlRef Ctor, List<IlExpr> Args, IlType? Ty, IlPos? Origin) : IlExpr;

// A new empty List. ElementType is the type of an element
public record IlNewList(IlType ElementType, IlType? Ty, IlPos? Origin) : IlExpr;

// A new empty Dictionary
public record IlNewDict(IlType KeyType, IlType ValueType, IlType? Ty, IlPos? Origin) : IlExpr;

// Fixed-length array `new T[n]`. Its elements are the default value of T (zero, the zero value of a struct, null)
public record IlNewArray(IlType ElementType, IlExpr Length, IlType? Ty, IlPos? Origin) : IlExpr;

// Creation of an empty Queue / HashSet. Type is the type's display name (element type for the C backend)
public record IlNewQueue(IlType Type, IlType? Ty, IlPos? Origin) : IlExpr;

public record IlNewHashSet(IlType Type, IlType? Ty, IlPos? Origin) : IlExpr;

// Numeric conversion (TargetType is int / float). From an object / type argument value it is an unbox, and it faults if the runtime type differs.
// Unbox marks a conversion from an object / type argument value (it can fault in the runtime type check). The VM and C backends do not read it and decide from Value's type
public record IlNumericConvert(IlExpr Value, IlType TargetType, bool Unbox, IlType? Ty, IlPos? Origin) : IlExpr;

// Cast of a reference value. The VM and C backends build the runtime type check from TargetType
public record IlRefCast(IlExpr Value, IlType TargetType, IlType? Ty, IlPos? Origin) : IlExpr;

// Class type test: T or a class derived from it (il-spec §9)
public record IlIsType(IlExpr E, IlType Target, IlType? Ty, IlPos? Origin) : IlExpr;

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
public record IlIsPrimType(IlExpr E, IlPrimType Type, IlType? Ty, IlPos? Origin) : IlExpr;

// A function lifted out of a body (Compiler/ClosureConversion.cs): a function value written in it, or one the IL makes for it (an equality, a comparison,
// a method taken as a delegate of a wider result). Ordinal is its number among the function values of the function it is made in: with the identity of that
// function, the identity of this one. Captures are the cells it captures, in the order its closure (IlMakeClosure) passes them
public record IlLifted(int Ordinal, List<string> Params, List<string> Captures, IlBlock Body);

// A function value: the closure of the lifted function Fn over the cells of this function named by Cells, in the order of Fn.Captures. Making it runs nothing
public record IlMakeClosure(IlLifted Fn, List<string> Cells, IlType? Ty, IlPos? Origin) : IlExpr;

// The variable a captured local is: the content of the cell Name, one this function declares (IlCellLocal) or one it captures. A place: it is read, and written
public record IlCellVar(string Name, IlType? Ty, IlPos? Origin) : IlExpr;

// Method group of a static method (conversion to a delegate)
public record IlMethodGroup(IlRef Method, IlType? Ty, IlPos? Origin) : IlExpr;

// Implicit conversion to a wider type (Ty): a class to a base class or to an interface it implements, an interface to one it inherits,
// a reference to object, and a value to object (a box). A place of the wider type takes the narrower value through this node
public record IlUpcast(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// A reference as the class, the interface or the string type Ty (the C# `as`): the reference when its runtime type is Ty, derives from it or implements it, and null otherwise.
// It is the one test of a type that also gives the object as that type: a pattern whose variable (or whose next part) reads the object tests its type with it, and then only that it is not null
public record IlAs(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// Copy point of a struct value (il-spec §10).
// Nullable means E is a struct T?, and the inner struct is copied only when it has a value
public record IlStructCopy(IlExpr E, bool Nullable, IlType? Ty, IlPos? Origin) : IlExpr;

// The variable a call runs on, passed by reference (il-spec §10): the receiver of a method or an accessor of a struct, of a function of the host that takes a struct,
// of a built-in method of a value type. The call reads Place when it runs, and a method or an accessor of a struct writes Place when it returns.
// A receiver of a value type that is not one is a value: the call runs on it (on a copy, when it is a struct the program can change)
public record IlByRef(IlExpr Place, IlType? Ty, IlPos? Origin) : IlExpr;

// ---- Nullable<T> (il-spec §3 / §13). In the VM, a has-value register and a value register; in C, a { has, v } struct ----

// Implicit conversion T → T?. Type is T's display name
public record IlNullableWrap(IlExpr E, IlType Type, IlType? Ty, IlPos? Origin) : IlExpr;

// HasValue / `!= null` / `is not null` (bool)
public record IlNullableHasValue(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// .Value. Faults if there is no value
public record IlNullableValue(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// `e ?? d` / GetValueOrDefault(d). d is evaluated only when e has no value
public record IlNullableGetOrDefault(IlExpr E, IlExpr Default, IlType? Ty, IlPos? Origin) : IlExpr;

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

public record IlLiftedBin(IlLiftedOp Op, IlExpr L, IlExpr R, IlType? Ty, IlPos? Origin) : IlExpr;

// Lifted unary (Neg / Not / BitNot / ToFloat). No value if the operand has no value
public record IlLiftedUn(IlUnOp Op, IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// Explicit downcast of a class reference `(T)e` (il-spec §9)
public record IlCast(IlExpr E, IlRef Type, IlType? Ty, IlPos? Origin) : IlExpr;

// A new object of the record class of E with the members E has (the copy a `with` makes before it sets members): of its type at run time
public record IlClone(IlExpr E, IlType? Ty, IlPos? Origin) : IlExpr;

// ---- Statements ----

public record IlBlock(List<IlStat> Stats);

// Variable introduction. Type is the declared type (set even when there is an Init)
public record IlLocal(string Name, IlExpr? Init, IlType? Type, IlPos? Origin) : IlStat;

// The declaration of a captured local: a new cell Name with the value of Init (the default value of Type without one). Each time it runs it makes a new cell
public record IlCellLocal(string Name, IlExpr? Init, IlType? Type, IlPos? Origin) : IlStat;

// A temporary: a variable that has the value of Init and is read exactly once, by a statement after this one in the same block.
// The order pass makes it for the value of an operation that is not the whole value of a statement
public record IlTemp(string Name, IlExpr Init, IlType Type, IlPos? Origin) : IlStat;

public record IlAssign(IlExpr Target, IlExpr Value, IlPos? Origin) : IlStat;

public record IlCallStat(IlExpr Call, IlPos? Origin) : IlStat;

// One arm of an if
public record IlArm(IlExpr Cond, IlBlock Body);

public record IlIf(List<IlArm> Arms, IlBlock? Else, IlPos? Origin) : IlStat;

// Body again and again, until an IlLeave of Label inside it leaves it (or a return). Body is a scope that each time round starts anew:
// a local declared in it is a new variable each time (a closure that captures it captures that one). Every loop of C# is one, whose test is an IlIf that leaves it
public record IlLoop(IlLabel Label, IlBlock Body, IlPos? Origin) : IlStat;

public record IlReturn(IlExpr? Value, IlPos? Origin) : IlStat;

// The statements of Body in a scope of their own: a local declared in it ends with it
public record IlScope(IlBlock Body, IlPos? Origin) : IlStat;

// The statements of Body, which an IlLeave of Label inside it leaves. Body is not a scope of its own: a local declared in it is one of the block around it
public record IlLabeled(IlLabel Label, IlBlock Body, IlPos? Origin) : IlStat;

// Goes to the end of the IlLabeled or the IlLoop of Label, which is around it in the same body
public record IlLeave(IlLabel Label, IlPos? Origin) : IlStat;

// A call that also writes places (a call with out arguments): Call runs, and then Targets take what it gives.
// Targets are the local for the value of the call (when it gives one) and then the local for each out parameter, in the order of the parameters
public record IlCallOut(List<IlExpr> Targets, IlExpr Call, IlPos? Origin) : IlStat;
