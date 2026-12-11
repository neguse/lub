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
    // The members of two record objects of the same class: equal when both are null, or neither is and each member of one equals that member of the other
    RecordEq,
    RecordNe,
    // + - * on ints in a checked context: it faults when the result is not an int
    IntAddChecked,
    IntSubChecked,
    IntMulChecked,
    // && and ||: the right operand is evaluated only when the left one does not decide the value
    BoolAnd,
    BoolOr,
    // `l ?? r` on references: l when it is not null, and else r. The right operand is evaluated only when the left one is null
    Coalesce,
}

public enum BoundUnaryOp
{
    IntNeg,
    // - on an int in a checked context: it faults on int.MinValue
    IntNegChecked,
    // `~`: every bit of an int flipped
    IntNot,
    FloatNeg,
    BoolNot,
    // Whether a `T?` has a value: `x.HasValue`, `x != null`
    HasValue,
}

public enum BoundConversionKind
{
    IntToFloat,
    // An integer of one type as the same number of another type that has it: a char, a byte or an enum as an int, an int as an enum, a byte as a char
    Integer,
    // The text of a value, as a concatenation, an interpolation, ToString() and Console.WriteLine write it:
    // an integer in decimal, a float as float.ToString() does, a bool as True or False, a char as the string of that one character,
    // an enum as the name of its member (the names of its flags, or the number when it has no name). A string is its own text, and a null one the empty text
    IntToText,
    FloatToText,
    BoolToText,
    CharToText,
    EnumToText,
    // An object seen as a wider type: a class as an interface it implements, an interface as one it inherits. The object is the same one
    Reference,
    // The object when it is of the type, and null when it is not (`as`, and the value a pattern variable takes)
    As,
    // An int, a float or a bool as an object
    Box,
    // An object as an object of the type (a cast). It faults when the object is of another type; null is of every type
    Cast,
    // A float as an int, toward zero. It faults on NaN and on a value no int has
    FloatToInt,
    // An int as a char. It faults on a value below 0 or above 255
    IntToChar,
    // A value of the type T as a `T?` that has it. A `T?` is a T or nothing (a null literal of the type `T?`): T is an int, a float, a bool or an enum
    ToNullable,
    // The value a `T?` has: `x.Value`. It faults when it has none
    FromNullable,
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
// A call of a method the program declares, or of a static method the host declares (a --ref type). Recv is null for a static method
public record BoundCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// An element of an array, a List or a Dictionary: `recv[index]`. It is a place (an assignment can target it).
// The read and the write find a null Recv, an index out of range and (the read) a key that is not there
public record BoundElement(BoundExpr Recv, BoundExpr Index, TypeSym Type, IlPos? Origin) : BoundExpr;
// A value a built-in type gives for one of its values: the Count of a List, the Length of an array, the keys and the values of a Dictionary (a copy of them,
// in the order they were added), the Key and the Value of a pair of a Dictionary. It finds a null Recv itself (a pair is never null)
public record BoundBuiltinMember(BoundExpr Recv, Symbol Member, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call of a method of a built-in type: `list.Add(x)`, `int.TryParse(s, out n)`. Recv is null for a static method. The method finds a null Recv itself, after the arguments
public record BoundBuiltinCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call that also writes places (its `out` arguments): Call is the call with its other arguments (a BoundCall or a BoundBuiltinCall), and the callee gives
// one more value for each place of Outs, in the order of its out parameters. The places are written when the call has returned.
// A place is a local or a discard, so it has no operands. After the order pass every place is a local
public record BoundOutCall(BoundExpr Call, List<BoundExpr> Outs, TypeSym Type, IlPos? Origin) : BoundExpr;
// A place that drops what is written to it: `out _`
public record BoundDiscard(TypeSym Type, IlPos? Origin) : BoundExpr;
// A new object of a class the program declares. Ctor is null when the class declares no constructor. Its value is never null.
// Also a new Utf8Bytes: the bytes of the string that is its one argument, or with no argument the empty value (Ctor is null)
public record BoundNew(Symbol? Ctor, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// `src with { M = v, ... }`: a copy of the record object Src, with each member of Members set to the value of Values at the same index.
// Src is evaluated and copied (it faults when it is null) before the first value is evaluated, and the values are evaluated in order.
// When the values depend on their order, the order pass opens it into the copy (a BoundWith with no values) and one assignment for each member
public record BoundWith(BoundExpr Src, List<Symbol> Members, List<BoundExpr> Values, TypeSym Type, IlPos? Origin) : BoundExpr;
// A new empty List, Dictionary, HashSet or Queue
public record BoundNewCollection(TypeSym Type, IlPos? Origin) : BoundExpr;
// A new List or array that has these elements, evaluated in order
public record BoundItems(List<BoundExpr> Items, TypeSym Type, IlPos? Origin) : BoundExpr;
// A new List that has the elements of Source: a List or an array, or the keys or the values of a Dictionary. It faults when Source is null
public record BoundListCopy(BoundExpr Source, TypeSym Type, IlPos? Origin) : BoundExpr;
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
// Whether the value of E is an object of the type Target. Null is of no type
public record BoundTypeTest(BoundExpr E, TypeSym Target, TypeSym Type, IlPos? Origin) : BoundExpr;
// A function value: its parameters and its body, which is a body of its own nested in the body that makes the value. Making the value runs nothing.
// The body reads and writes the locals of the bodies around it: it has the variables themselves, not their values, so it sees a later write and its writes are seen.
// Two evaluations make two values that call the same function over the same variables
public record BoundLambda(List<LocalSym> Params, BoundBlock Body, TypeSym Type, IlPos? Origin) : BoundExpr;
// A static method the program declares, as a function value of the same parameters and the same result
public record BoundMethodGroup(Symbol Method, TypeSym Type, IlPos? Origin) : BoundExpr;
// A call of a function value: `callee(args)`. It finds a null Callee after the arguments
public record BoundInvoke(BoundExpr Callee, List<BoundExpr> Args, TypeSym Type, IlPos? Origin) : BoundExpr;
// The statements of Before, then the value of Value. A lowering pass makes one where an expression needs something done first
// (a temporary for a value read more than once, the write of a pattern variable, the arms of a switch expression).
// A local that Before declares is read only by Before and by Value
public record BoundSequence(List<BoundStat> Before, BoundExpr Value, TypeSym Type, IlPos? Origin) : BoundExpr;

// ---- Decisions over one input ----
// The input is evaluated once, and each pattern is a test on it that writes nothing. LowerPatterns turns these into tests, ifs and sequences before the order pass.

// `input is pattern`: whether the value of Input matches. With Local, the pattern is tested on Local, which first takes the input as an object of its type (null when it is not one)
public record BoundIs(BoundExpr Input, BoundPattern Pattern, LocalSym? Local, TypeSym Type, IlPos? Origin) : BoundExpr;
// A switch expression: the value of the first arm whose case matches the input. When none matches it faults
public record BoundSwitchValue(BoundExpr Input, List<BoundSwitchArm> Arms, TypeSym Type, IlPos? Origin) : BoundExpr;
public record BoundSwitchArm(BoundCase Case, BoundExpr Value);
// One case: the pattern matches, and then When (when there is one) is true. With Local, as in BoundIs; Local has its value before the first case is tested
public record BoundCase(BoundPattern Pattern, LocalSym? Local, BoundExpr? When);
// The cases of a section in order, and the statements that run when one of them matches. The section with Default also runs when no case of any section matches.
// A break in Body that no loop of Body takes leaves the switch (the break that ends a section is not in Body)
public record BoundSwitchSection(List<BoundCase> Cases, bool Default, BoundBlock Body);

public interface BoundPattern
{
    IlPos? Origin { get; }
}

// The input equals Value. A null Value matches a null input, and a NaN Value a NaN input
public record BoundConstantPattern(BoundLiteral Value, IlPos? Origin) : BoundPattern;
// The input compares with Value: Op is the <, <=, > or >= of the type of the input
public record BoundRelationalPattern(BoundBinaryOp Op, BoundLiteral Value, IlPos? Origin) : BoundPattern;
// The input is an object of the type Target
public record BoundTypePattern(TypeSym Target, IlPos? Origin) : BoundPattern;
// The input is not null (with Target: it is an object of that type), and then each member matches its pattern, in order
public record BoundPropertyPattern(TypeSym? Target, List<BoundMemberPattern> Members, IlPos? Origin) : BoundPattern;
// Member is a field, or with Accessed a property with a get accessor, of the type the property pattern tests
public record BoundMemberPattern(Symbol Member, bool Accessed, TypeSym Type, BoundPattern Pattern);
public record BoundNotPattern(BoundPattern Pattern, IlPos? Origin) : BoundPattern;
// Right is tested only when Left matches
public record BoundAndPattern(BoundPattern Left, BoundPattern Right, IlPos? Origin) : BoundPattern;
// Right is tested only when Left does not match
public record BoundOrPattern(BoundPattern Left, BoundPattern Right, IlPos? Origin) : BoundPattern;
// Matches every input (`_`)
public record BoundAnyPattern(IlPos? Origin) : BoundPattern;

// ---- Statements ----

public record BoundBlock(List<BoundStat> Stats);
// DeclaredType is the type the declaration shows (a `var` of a reference type has the annotation of its context)
public record BoundLocalDecl(LocalSym Local, BoundExpr? Init, TypeSym DeclaredType, IlPos? Origin) : BoundStat;
public record BoundExprStat(BoundExpr E, IlPos? Origin) : BoundStat;
public record BoundIf(BoundExpr Cond, BoundBlock Then, BoundBlock? Else, IlPos? Origin) : BoundStat;
// Step is the increments of a `for`: it runs after the body and before the next test, also when the body continues. Null for a `while`
public record BoundWhile(BoundExpr Cond, BoundBlock Body, BoundBlock? Step, IlPos? Origin) : BoundStat;
// `do body while (cond)`: the body, then the test, and again while it is true. A continue in the body goes to the test
public record BoundDoWhile(BoundBlock Body, BoundExpr Cond, IlPos? Origin) : BoundStat;
// A counting loop: Local goes from Start up to Limit (to Limit itself when Inclusive), by one. Start is evaluated once.
// The body does not write Local, and nothing writes Limit during the loop (Limit is a literal or a local)
public record BoundCount(LocalSym Local, BoundExpr Start, BoundExpr Limit, bool Inclusive, BoundBlock Body, IlPos? Origin) : BoundStat;
// The statements of an inner scope: the locals declared in it end with it (the variable of a `for`)
public record BoundScope(BoundBlock Body, IlPos? Origin) : BoundStat;
// `foreach`: Local is each element of Collection in turn. Collection is evaluated once, before the first element.
// Over a List, an array or a Queue the loop reads the collection as it goes, and finds one that the body changed itself.
// Over a HashSet, and over the keys or the values of a Dictionary, it reads the elements the collection has when the loop starts.
// Over a Dictionary, Local is each pair of a key and its value, in the order the keys were added.
// The loop finds a null collection itself
public record BoundForeach(LocalSym Local, BoundExpr Collection, BoundBlock Body, IlPos? Origin) : BoundStat;
public record BoundReturn(BoundExpr? Value, IlPos? Origin) : BoundStat;
// A switch statement: the sections are tried in order, the cases of each in order, and the first section with a case that matches runs (see BoundSwitchSection)
public record BoundSwitch(BoundExpr Input, List<BoundSwitchSection> Sections, IlPos? Origin) : BoundStat;
// A break in Body that no loop of Body takes leaves Body. A continue in Body is still of the loop around it
public record BoundBreakScope(BoundBlock Body, IlPos? Origin) : BoundStat;
// The fault of a switch expression none of whose arms matched
public record BoundNoMatch(IlPos? Origin) : BoundStat;
public record BoundBreak(IlPos? Origin) : BoundStat;
public record BoundContinue(IlPos? Origin) : BoundStat;
