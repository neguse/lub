using System.Collections.Generic;

namespace Tcs;

// The bound tree: one body (a method, a constructor, an initializer) after binding.
// A node names what the program does, not how it was written: it points to symbols, has the checked type of every expression,
// and has no node for parentheses, for a name or for a member access (those are a local, a field, a call).
// The passes after binding read this tree and never the syntax tree.
// BoundNodes.cs (the children of each node) is generated from the records here by gen-boundnodes.py.

public interface BoundExpr
{
    TypeSym Type { get; }
    IlPos? Origin { get; }
}

public interface BoundStat
{
    IlPos? Origin { get; }
}

// The built-in operators, one entry for each pair of an operator and the type it works on
public enum BoundBinaryOp
{
    IntAdd,
    IntSub,
    IntMul,
    IntDiv,
    IntRem,
    IntEq,
    IntNe,
    IntLt,
    IntLe,
    IntGt,
    IntGe,
    // The bits of two ints. A shift counts by the low 5 bits of its right operand, and >> keeps the sign
    IntAnd,
    IntOr,
    IntXor,
    IntShl,
    IntShr,
    FloatAdd,
    FloatSub,
    FloatMul,
    FloatDiv,
    FloatEq,
    FloatNe,
    FloatLt,
    FloatLe,
    FloatGt,
    FloatGe,
    BoolEq,
    BoolNe,
    // An enum is compared as its number
    EnumEq,
    EnumNe,
    // The text of two strings
    StringEq,
    StringNe,
    // The text of the left string followed by the text of the right one. A null string is the empty string
    StringConcat,
    // The identity of two objects (either may be null)
    RefEq,
    RefNe,
    // && and ||: the right operand is evaluated only when the left one does not decide the value
    BoolAnd,
    BoolOr,
}

public enum BoundUnaryOp
{
    IntNeg,
    // `~`: every bit of an int flipped
    IntNot,
    FloatNeg,
    BoolNot,
}

public enum BoundConversionKind
{
    IntToFloat,
    // The text of a value, as a concatenation writes it: an int in decimal, a float as float.ToString() does, a bool as True or False
    IntToText,
    FloatToText,
    BoolToText,
    // An object seen as a wider type: a class as an interface it implements, an interface as one it inherits. The object is the same one
    Reference,
}

// ---- Expressions ----

// A constant: a literal, or a const the binder folded
public record BoundLiteral(ConstValue Value, TypeSym Type, IlPos? Origin) : BoundExpr;
// A local variable, a parameter, or a temporary a lowering pass made
public record BoundLocal(LocalSym Local, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundThis(TypeSym Type, IlPos? Origin) : BoundExpr;
// An instance field of a class (an auto property is its field)
public record BoundField(BoundExpr Recv, Symbol Field, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundStaticField(Symbol Field, TypeSym Type, IlPos? Origin) : BoundExpr;
// A property with accessors: reading it is a call of its get accessor, and assigning to it a call of its set accessor. Recv is null for a static property
public record BoundProperty(BoundExpr? Recv, Symbol Property, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call of a method the program declares. Recv is null for a static method
public record BoundCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// An element of an array, a List or a Dictionary: `recv[index]`. It is a place (an assignment can target it).
// The read and the write find a null Recv, an index out of range and (the read) a key that is not there
public record BoundElement(BoundExpr Recv, BoundExpr Index, TypeSym Type, IlPos? Origin) : BoundExpr;
// A value a built-in type gives for one of its values: the Count of a List, the Length of an array. It finds a null Recv itself
public record BoundBuiltinMember(BoundExpr Recv, Symbol Member, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call of a method of a built-in type: `list.Add(x)`, `int.TryParse(s, out n)`. Recv is null for a static method. The method finds a null Recv itself, after the arguments
public record BoundBuiltinCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call that also writes places (its `out` arguments): Call is the call with its other arguments (a BoundCall or a BoundBuiltinCall), and the callee gives
// one more value for each place of Outs, in the order of its out parameters. The places are written when the call has returned.
// A place is a local or a discard, so it has no operands. After the order pass every place is a local
public record BoundOutCall(BoundExpr Call, List<BoundExpr> Outs, TypeSym Type, IlPos? Origin) : BoundExpr;
// A place that drops what is written to it: `out _`
public record BoundDiscard(TypeSym Type, IlPos? Origin) : BoundExpr;
// A new object of a class the program declares. Ctor is null when the class declares no constructor. Its value is never null
public record BoundNew(Symbol? Ctor, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// A new empty List, Dictionary, HashSet or Queue
public record BoundNewCollection(TypeSym Type, IlPos? Origin) : BoundExpr;
// A new array of Length elements, each the default value of the element type
public record BoundNewArray(BoundExpr Length, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundBinary(BoundBinaryOp Op, BoundExpr L, BoundExpr R, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundUnary(BoundUnaryOp Op, BoundExpr E, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundConversion(BoundConversionKind Kind, BoundExpr E, TypeSym Type, IlPos? Origin) : BoundExpr;
// `cond ? whenTrue : whenFalse`: only the chosen arm is evaluated
public record BoundConditional(BoundExpr Cond, BoundExpr WhenTrue, BoundExpr WhenFalse, TypeSym Type, IlPos? Origin) : BoundExpr;
// `target = value`. Its value is the value assigned
public record BoundAssign(BoundExpr Target, BoundExpr Value, TypeSym Type, IlPos? Origin) : BoundExpr;
// `target op= value`, `++` and `--`: target is evaluated once, read, and written. The order pass opens it into a BoundAssign.
// Its value is the value written, or with ValueIsOld the value read (`x++`)
public record BoundCompoundAssign(BoundBinaryOp Op, BoundExpr Target, BoundExpr Value, bool ValueIsOld, TypeSym Type, IlPos? Origin) : BoundExpr;
// The value of E, which faults when it is null. The order pass places it where C# finds the null
public record BoundNonNull(BoundExpr E, TypeSym Type, IlPos? Origin) : BoundExpr;

// ---- Statements ----

public record BoundBlock(List<BoundStat> Stats);
// DeclaredType is the type the declaration shows (a `var` of a reference type has the annotation of its context)
public record BoundLocalDecl(LocalSym Local, BoundExpr? Init, TypeSym DeclaredType, IlPos? Origin) : BoundStat;
public record BoundExprStat(BoundExpr E, IlPos? Origin) : BoundStat;
public record BoundIf(BoundExpr Cond, BoundBlock Then, BoundBlock? Else, IlPos? Origin) : BoundStat;
// Step is the increments of a `for`: it runs after the body and before the next test, also when the body continues. Null for a `while`
public record BoundWhile(BoundExpr Cond, BoundBlock Body, BoundBlock? Step, IlPos? Origin) : BoundStat;
// A counting loop: Local goes from Start up to Limit (to Limit itself when Inclusive), by one. Start is evaluated once.
// The body does not write Local, and nothing writes Limit during the loop (Limit is a literal or a local)
public record BoundCount(LocalSym Local, BoundExpr Start, BoundExpr Limit, bool Inclusive, BoundBlock Body, IlPos? Origin) : BoundStat;
// The statements of an inner scope: the locals declared in it end with it (the variable of a `for`)
public record BoundScope(BoundBlock Body, IlPos? Origin) : BoundStat;
// `foreach` over a List, an array or a Queue: Local is each element in turn. Collection is evaluated once, before the first element.
// The loop finds a null collection, and a List or a Queue that the body changed, itself
public record BoundForeach(LocalSym Local, BoundExpr Collection, BoundBlock Body, IlPos? Origin) : BoundStat;
public record BoundReturn(BoundExpr? Value, IlPos? Origin) : BoundStat;
public record BoundBreak(IlPos? Origin) : BoundStat;
public record BoundContinue(IlPos? Origin) : BoundStat;
