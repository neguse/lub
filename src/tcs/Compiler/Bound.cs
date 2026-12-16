using System.Collections.Generic;

namespace Tcs;

// The bound tree: one body (a method, a constructor, an initializer) after binding.
// A node names what the program does, not how it was written: it points to symbols, has the checked type of every expression,
// and has no node for parentheses, for a name or for a member access (those are a local, a field, a call).
// The passes after binding read this tree and never the syntax tree.
// The records here are the definition of the tree: gen-boundnodes.py reads them and generates BoundNodes.cs (the children of each node,
// the rewriter that gives the same node when no child changed, the hash of a tree, and the verifier of each stage).
//
// Stages. Each lowering pass takes the tree of one stage and gives the tree of the next, with kinds removed or added.
// A record whose kinds are not in every stage says which on the line before it (`// Stages: to Closed`, `// Stages: from Core`), and the generated verifier
// (BoundVerifier) finds a kind in a tree of a stage that does not have it.
//
// Generic bodies. The body of a generic type or method is bound once, with its type parameters open: a type parameter is a type like any other
// (a TypeSym of the kind TypeParam), and a node that names a member of a generic (a call, a method group, a static field or property) has the type arguments it names it with.
// That tree is what the binder checks and what the flow analysis reads. The lowering passes and the IL never see it: Instantiate.cs gives, for each closed instance
// the program uses, the tree with the type arguments substituted, in which no type parameter, no generic type and no tuple is left (a tuple is a closed ValueTuple struct).
//
// Values of structs. A struct is a value: a node of a struct type gives the value, and a place (Place: a local, a field, an element of an array) names where one is.
// A method, an accessor or a built-in method called on a variable of a value type runs on the variable itself: its receiver is a PlaceArg, which the binder's
// judge of variables (Lvalues) makes. Any other receiver of a value type is a value, and the call runs on a copy of it (ValueSemantics.cs places the copies).
// When each place is read is in Order.cs.

// Positions. Pos is the token the syntax a node was bound from is reported at, counted from the first token of its body (which is BoundBody.Start tokens after
// the token of BoundBody.Where), so a body that moves in its file, or whose trivia changes, keeps its tree. A node that no syntax was written for has BoundPos.None.
public interface BoundExpr
{
    TypeSym Type { get; }
    int Pos { get; }
}

public interface BoundStat
{
    int Pos { get; }
}

public static class BoundPos
{
    // The position of a node no syntax was written for
    public const int None = -1;
}

// What a labeled statement or a loop is left by: a BoundLeave names the BoundLabeled or the BoundLoop it leaves by this object
public sealed class BoundLabel
{
}

// A local variable, a parameter, or a temporary of a body or of a function value in it
public sealed class LocalSym
{
    public string Name;
    public TypeSym Type;
    public string IlName;
    public bool IsParam;
    public bool IsOut;
    public bool IsConst;
    public ConstValue? ConstVal;
    // A local declared without an initializer (tracked by definite assignment analysis)
    public bool Tracked;
    // Used by a function value other than the one that declares it
    public bool Captured;
    public int Depth;
    // A temporary the order pass made for the value of an operand
    public bool IsTemp;
    // What the binder writes when the bind of the body ends (LocalFacts). A temporary a lowering pass makes has no number (-1) and none of these facts:
    // its number in the function that declares it (the parameters first, then the locals in the order they are declared), and the function value that declares it (null: the body itself)
    public int Ordinal = -1;
    public LambdaSym? Function;
    // Written by a function value other than the one that declares it: a call can change it (any call may run that function value)
    public bool CapturedAndWritten;
    // Written anywhere but by the initializer of its declaration (an assignment, an out argument, a method that can change a struct, a target of a deconstruction,
    // the variable of a pattern, which the test writes). A local that is not keeps the value it is declared with: no operation can change it.
    // A pass that makes a local and writes it after its declaration says so
    public bool WrittenAfterInit;

    public LocalSym(string name, TypeSym type)
    {
        Name = name;
        Type = type;
        IlName = name;
    }
}

/// <summary>body が entry の形の method (static な Main) を名指す所: 名指す method と、body の先頭からの位置。</summary>
public sealed record EntryReference(Symbol Main, int Pos);

// One body after binding: its bound tree, or null when it has something no bound node says (the binder reports the first such thing of each of its statements).
// Temps is how many temporaries (`<bN>`) the binder made in it: a pass that makes more goes on from there.
// The positions of its nodes are counted in tokens from the first token of the body (its block, its expression, its first statement): Start tokens after the token of Where,
// the anchor of what it was bound in (the declaration of its member, the top-level statements, or for a constant of a signature its signature token), which the compile
// that reads the body finds in its parse
public sealed class BoundBody
{
    public BoundBlock? Block;
    public int Temps;
    public readonly Anchor Where;
    public readonly int Start;
    // What the binder writes when the bind ends (LocalFacts): the locals of the body itself in the order of their numbers (the parameters first),
    // every function value written in it, in the order they are written, and whether `this` of a struct is written inside an expression
    public List<LocalSym> Locals = new List<LocalSym>();
    public List<LambdaSym> Lambdas = new List<LambdaSym>();
    public bool ThisWrittenInExpression;
    // What the binder writes about the entry, also of a body without a tree: where the body names a static method called Main (the entry point C# takes),
    // and whether the body, outside its lambdas, calls GC.Collect (the collection runs in the frame of this function). Assemble reads them (E14)
    public List<EntryReference> EntryReferences = new List<EntryReference>();
    public bool Collects;

    // For an initial value: the value when it is a constant, and the static fields and properties its expression names (in the order they were bound)
    public ConstValue? Const;
    public List<Symbol>? Reads;
    // For the initial value of a field or a property: the hash of its tokens as written (SyntaxFile.BodyHash), which hot reload tells a changed initializer by
    public string? Written;

    public BoundBody(BoundBlock? block, int temps, Anchor where, int start)
    {
        Block = block;
        Temps = temps;
        Where = where;
        Start = start;
    }

    // The summary, made on the first ask
    private BodySummary? _summary;

    /// <summary>body の要約: assemble が木を読まずに読む、使う generic な entity と type parameter、entry を名指すか、GC.Collect を呼ぶか。
    /// 木から 1 度だけ作る。木の無い body は null。</summary>
    public BodySummary? Summary()
    {
        if (_summary == null && Block != null) _summary = BodySummary.Of(Block, EntryReferences, Collects);
        return _summary;
    }

    /// <summary>木の hash (lowering の memo の key): node の kind、定数、local、位置 (body の先頭から)、型の identity、名指す symbol の identity と Sig。
    /// 必要なときにだけ作る (毎回の compile では作らない)。</summary>
    public Hash128 Bound()
    {
        var h = new BoundHash();
        if (Block != null) h.Tree(Block);
        return h.Finish();
    }
}

// A function value written in a body (BoundLambda). With the identity of the body, its number is its identity
public sealed class LambdaSym
{
    public readonly int Pos;
    // What the binder writes when the bind of the body ends (LocalFacts): its number among the function values written directly in the function around it
    // (in the order they are written), that function (null: the body itself), and its locals (its parameters first)
    public int Ordinal = -1;
    public LambdaSym? Outer;
    public readonly List<LocalSym> Locals = new List<LocalSym>();

    public LambdaSym(int pos)
    {
        Pos = pos;
    }
}

// The stages of a tree, in the order the passes make them
public enum BoundStage
{
    // What the binder gives, for a generic body with its type parameters open
    Bound,
    // Instantiate.cs: the tree of one closed instance
    Closed,
    // Desugar.cs: every construct C# defines by other statements and expressions is written as those (a decision over an input, a loop, a foreach, `??`, `with`, an initializer)
    Core,
    // Order.cs: no sequence, compound assignment or deconstruction is left
    Ordered,
    // ValueSemantics.cs: a property is read and written by calls of its accessors, and every copy of a value is a BoundCopy
    Explicit,
    // ClosureConversion.cs: no function value is nested in a body. Each is a function of its own (LoweredFunction), made by BoundMakeClosure over the cells it captures,
    // and a captured local is a cell (BoundCellDecl, CellPlace)
    Lifted,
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
    // The remainder of a float division: it has the sign of the dividend
    FloatRem,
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
    // The order of two numbers of an enum whose underlying type is uint: as numbers without a sign
    UIntLt,
    UIntLe,
    UIntGt,
    UIntGe,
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
    // The members of two values of the same record struct: equal when each member of one equals that member of the other
    ValueEq,
    ValueNe,
    // + - * on ints in a checked context: it faults when the result is not an int
    IntAddChecked,
    IntSubChecked,
    IntMulChecked,
    // && and ||: the right operand is evaluated only when the left one does not decide the value
    BoolAnd,
    BoolOr,
    // & and | on two `bool?` (only lifted): both operands are evaluated, and none is neither true nor false (true | none is true, false & none is false)
    TriAnd,
    TriOr,
    // The operation of `target ??= value` (BoundCompoundAssign): the value is evaluated and written only when the target is null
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
    // The object when it is of the type, and null when it is not (`as`). It is the one test of a type that also gives the object as that type:
    // a pattern whose variable (or whose next part) reads the object tests its type with it, and then only that it is not null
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
    // The text of the one character a Rune is
    RuneToText,
    // The same number as a value of another type that holds it the same way: a float as a double (a double is computed as a float)
    Same,
    // An integer as the number of a narrower integer type that has the same low bits: what a cast to an enum of an 8 or 16 bit type gives.
    // On a `T?` it is done to the value it has, and none stays none
    Narrow,
    // The number an object holds, as an int or a float. It faults when the object holds something else
    Unbox,
    // An `int?` as a `float?`: the value it has as a float, and none stays none
    LiftedIntToFloat,
    // The text of a value whose type does not say what it holds (an object, a `T?`, a value of a type parameter): the text of the value it holds, and the empty text for none
    HeldToText,
}

// How a number becomes a number of another type (BoundNumConvert)
public enum NumConversion
{
    // An int as a float
    ToFloat,
    // An `int?` as a `float?`: the value it has as a float, and none stays none
    LiftedToFloat,
    // An integer of one type as the same number of another type that has it: a char, a byte or an enum as an int, an int as an enum, a byte as a char
    Integer,
    // The same number as a value of another type that holds it the same way: a float as a double (a double is computed as a float)
    Same,
    // An integer as the number of a narrower integer type that has the same low bits (on a `T?`, on the value it has)
    Narrow,
}

// ---- Places ----

// A variable, or a member that is read and written like one: what an assignment, an out argument and a deconstruction write, and what a method
// of a struct is called on (PlaceArg). Where it is a value, a place is read. The binder makes places only through Lvalues (the one judge of what can be written)
public interface Place : BoundExpr
{
}

// A local variable, a parameter, or a temporary a lowering pass made
public record LocalPlace(LocalSym Local, TypeSym Type, int Pos) : Place;
// The variable a captured local is: the content of its cell (a cell this function declares, or one it captures)
// Stages: from Lifted
public record CellPlace(LocalSym Local, TypeSym Type, int Pos) : Place;
// `this` of a struct: the variable the struct the method is called on is in (`this` of a class is ThisValue)
public record ThisPlace(TypeSym Type, int Pos) : Place;
// An instance field of an object of a class (an auto property is its field). Recv is the object
public record FieldPlace(BoundExpr Recv, Symbol Field, TypeSym Type, int Pos) : Place;
// An instance field of a struct (an auto property is its field): a part of the struct Recv. When Recv is a variable (a place the binder judged one), the field is part of
// the variable and is written in place; when Recv is a value (the value of a call, a readonly field outside its constructor), the field is part of the value and only read
public record StructFieldPlace(BoundExpr Recv, Symbol Field, TypeSym Type, int Pos) : Place;
// TypeArgs is the type arguments of the generic type that declares the field, as the use names them (null when that type is not generic)
public record StaticPlace(Symbol Field, List<TypeSym>? TypeArgs, TypeSym Type, int Pos) : Place;
// A property with accessors: reading it is a call of its get accessor, and assigning to it a call of its set accessor. Recv is null for a static property.
// TypeArgs is the type arguments of the generic type that declares a static property, as the use names them (null for any other property).
// It stays a place through the order pass, which finds its receiver once for a read and a write (`p.P += 1`); the value semantics pass makes it those calls
// Stages: to Ordered
public record PropertyPlace(BoundExpr? Recv, Symbol Property, List<TypeSym>? TypeArgs, TypeSym Type, int Pos) : Place;
// An element of an array: `recv[index]`. The read and the write find a null Recv and an index out of range
public record ElementPlace(BoundExpr Recv, BoundExpr Index, TypeSym Type, int Pos) : Place;
// An element of a List or a Dictionary (by its key), or a byte of a Utf8Bytes: `recv[index]`. The read and the write are operations of the runtime,
// which find a null Recv, an index out of range and (the read) a key that is not there. It stays a place through the order pass, as a property does,
// and the value semantics pass makes it those operations
// Stages: to Ordered
public record IndexerPlace(BoundExpr Recv, BoundExpr Index, TypeSym Type, int Pos) : Place;
// A place that drops what is written to it: `out _`, `_` of a deconstruction
public record DiscardPlace(TypeSym Type, int Pos) : Place;
// The receiver of a method, an accessor or a built-in method of a value type (or of a type parameter, which a struct may close) that is a variable: the call runs on
// the variable itself, so what it writes stays there, and it reads the variable as it is when the call runs (C# §12.6.6). The binder's judge of variables (Lvalues)
// makes it, and a lowering pass that calls on a local of its own. A receiver of a value type that is not one is a value: the call runs on a copy of it
public record PlaceArg(Place Place, TypeSym Type, int Pos) : BoundExpr;

// ---- Expressions ----

// A constant: a literal, or a const the binder folded
public record BoundConst(ConstValue Value, TypeSym Type, int Pos) : BoundExpr;
// `this` of a class: the object the method is called on (a value: `this` of a struct is ThisPlace)
public record ThisValue(TypeSym Type, int Pos) : BoundExpr;
// A call of a method the program declares, or of a method the host declares (a --ref type). Recv is null for a static method.
// OwnerArgs is the type arguments of the generic type that declares a static method, as the use names them, and TypeArgs the type arguments of a generic method.
// Each is null when there is none. The type that declares a method called on a receiver is in the type of the receiver.
// A method called on a value of a type parameter is a method of an interface the parameter is limited to: the call is of the method that implements it in the argument
public record BoundCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, List<TypeSym>? OwnerArgs, List<TypeSym>? TypeArgs, TypeSym Type, int Pos) : BoundExpr;
// A value a built-in type gives for one of its values: the Count of a List, the Length of an array, the keys and the values of a Dictionary (a copy of them,
// in the order they were added), the Key and the Value of a pair of a Dictionary. It finds a null Recv itself (a pair is never null)
public record BoundBuiltinMember(BoundExpr Recv, Symbol Member, TypeSym Type, int Pos) : BoundExpr;
// A call of a method of a built-in type: `list.Add(x)`, `int.TryParse(s, out n)`. Recv is null for a static method. The method finds a null Recv itself, after the arguments;
// a method of a Random is called on a receiver that is checked like the receiver of a method of the program.
// Facade is the TinySystem type a static method is named on (`TinySystem.Math.Sqrt`), or null: the same method of the runtime under the name of that type
public record BoundBuiltinCall(BoundExpr? Recv, Symbol Method, List<BoundExpr> Args, TypeSym? Facade, TypeSym Type, int Pos) : BoundExpr;
// A call that also writes places (its `out` arguments): Call is the call with its other arguments (a BoundCall, a BoundBuiltinCall or a BoundOp), and the callee gives
// one more value for each place of Outs, in the order of its out parameters. The places are written when the call has returned.
// A place is a local or a discard, so it has no operands. After the order pass every place is a local
public record BoundOutCall(BoundExpr Call, List<Place> Outs, TypeSym Type, int Pos) : BoundExpr;
// A new object of a class the program declares. Ctor is null when the class declares no constructor. Its value is never null.
// Also a new Utf8Bytes: the bytes of the string that is its one argument, or with no argument the empty value (Ctor is null).
// Also `new T()` of a type parameter: a new value of its argument (Ctor is null)
public record BoundNew(Symbol? Ctor, List<BoundExpr> Args, TypeSym Type, int Pos) : BoundExpr;
// A new value of a type the host declares (a --ref type), with each member of Members set to the value of Values at the same index, evaluated in order
// Stages: to Closed
public record BoundRecord(List<Symbol> Members, List<BoundExpr> Values, TypeSym Type, int Pos) : BoundExpr;
// An operator the host declares on its types (`a + b`, `a == b`, `-a`): the host computes it from the operands, evaluated in order. Op is the operator as written
public record BoundHostOperator(string Op, List<BoundExpr> Operands, TypeSym Type, int Pos) : BoundExpr;
// `src with { M = v, ... }`: a copy of the record object Src, with each member of Members set to the value of Values at the same index.
// Src is evaluated and copied (it faults when it is null) before the first value is evaluated, and the values are evaluated in order
// Stages: to Closed
public record BoundWith(BoundExpr Src, List<Symbol> Members, List<BoundExpr> Values, TypeSym Type, int Pos) : BoundExpr;
// `new T(args) { M = v, N = { X = w }, L = { a, b } }` of a class or a struct the program declares: Source (the new object) evaluated into Hole, then the statements
// of Inits in order, which write the members of Hole and add to the lists it has; the value is Hole
// Stages: to Closed
public record BoundObjectInit(BoundExpr Source, LocalSym Hole, List<BoundStat> Inits, TypeSym Type, int Pos) : BoundExpr;
// A new object of the record class of E with the members E has: the copy a `with` makes before it sets members. It faults when E is null
// Stages: from Core
public record BoundClone(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// A new empty List, Dictionary, HashSet or Queue
public record BoundNewCollection(TypeSym Type, int Pos) : BoundExpr;
// A new List, array or HashSet that has these elements, evaluated in order (a HashSet takes each one as Add does: one that is there already is dropped)
// Stages: to Closed
public record BoundItems(List<BoundExpr> Items, TypeSym Type, int Pos) : BoundExpr;
// A new Dictionary that has these pairs: Pairs is the key and then the value of each pair, evaluated in that order
// Stages: to Closed
public record BoundEntries(List<BoundExpr> Pairs, TypeSym Type, int Pos) : BoundExpr;
// A new List that has the elements of Source: a List or an array, or the keys or the values of a Dictionary. It faults when Source is null
public record BoundListCopy(BoundExpr Source, TypeSym Type, int Pos) : BoundExpr;
// The number of elements of E: an array, a List, or the Keys or the Values of a Dictionary (what a foreach walks by index). It faults when E is null
// Stages: from Core
public record BoundCount(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// A new array of Length elements, each the default value of the element type
public record BoundNewArray(BoundExpr Length, TypeSym Type, int Pos) : BoundExpr;
public record BoundBinary(BoundBinaryOp Op, BoundExpr L, BoundExpr R, TypeSym Type, int Pos) : BoundExpr;
public record BoundUnary(BoundUnaryOp Op, BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// An operator on two `T?` (Op is the operator of T): both operands are evaluated. An arithmetic operator gives none when either has no value;
// a comparison gives false then, except == and !=, for which two values that are both none are equal
public record BoundLifted(BoundBinaryOp Op, BoundExpr L, BoundExpr R, TypeSym Type, int Pos) : BoundExpr;
// An operator on one `T?`: none stays none
public record BoundLiftedUnary(BoundUnaryOp Op, BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// A conversion of E to Type, of the kind the binder chose. The value semantics pass makes it its explicit form (the kinds after BoundSet)
// Stages: to Ordered
public record BoundConversion(BoundConversionKind Kind, BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// `l ?? r`: l when it is not null, and else r. On a `T?` l is the value it has, and r is of the type T or `T?` of the result.
// The right operand is evaluated only when the left one is null
// Stages: to Closed
public record BoundCoalesce(BoundExpr L, BoundExpr R, TypeSym Type, int Pos) : BoundExpr;
// `recv?.rest`: Recv evaluated once into Hole, and when that is not null (a `T?`: has a value) the value of WhenNotNull, which reads Hole (a `T?` through FromNullable),
// and else null of Type. A value of a value type is the `T?` that has it: WhenNotNull converts it. `a?.b?.c` is two of them, the second the WhenNotNull of the first.
// As a statement (`a?.M();`) Type is void: WhenNotNull runs only when Recv is not null, and its value is dropped
// Stages: to Closed
public record BoundConditionalAccess(BoundExpr Recv, LocalSym Hole, BoundExpr WhenNotNull, TypeSym Type, int Pos) : BoundExpr;
// The text of a number or of an enum in a format: `n.ToString("F2")`, `{n:F2}`. Format is the format as written
public record BoundFormat(BoundExpr E, string Format, TypeSym Type, int Pos) : BoundExpr;
// A text with spaces added to make it Width characters: before it, or after it when Width is negative (`{s,5}`)
// Stages: from Core
public record BoundPad(BoundExpr E, int Width, TypeSym Type, int Pos) : BoundExpr;
// `$"a{x}b"`: the texts of Parts concatenated in order. A part is a literal text (a BoundConst string) or a hole (BoundInterpHole).
// A hole that is a string alone is still text: a null string is the empty text
// Stages: to Closed
public record BoundInterpolation(List<BoundExpr> Parts, TypeSym Type, int Pos) : BoundExpr;
// A hole of an interpolated string, `{value,width:format}`: the text of Value (Conversions.TextFor), or with a Format the text of a number or an enum in it (BoundFormat),
// with spaces added to make it Width characters when Aligned (BoundPad)
// Stages: to Closed
public record BoundInterpHole(BoundExpr Value, string Format, bool Aligned, int Width, TypeSym Type, int Pos) : BoundExpr;
// `cond ? whenTrue : whenFalse`: only the chosen arm is evaluated
public record BoundConditional(BoundExpr Cond, BoundExpr WhenTrue, BoundExpr WhenFalse, TypeSym Type, int Pos) : BoundExpr;
// `target = value`. Its value is the value assigned
public record BoundAssign(Place Target, BoundExpr Value, TypeSym Type, int Pos) : BoundExpr;
// `target op= value`, `++` and `--`: target is evaluated once, read, and written. The order pass opens it into a BoundAssign.
// Its value is the value written, or with ValueIsOld the value read (`x++`).
// With Operator the operation is a call of that operator method of the program on the value read and Value. On a target of a type `T?` the operation is lifted.
// With the Op Coalesce (`target ??= value`) the value is evaluated and written only when the target is null (a `T?`: has no value), and the value of the
// expression is what the target has afterwards
// Stages: to Core
public record BoundCompoundAssign(BoundBinaryOp Op, Place Target, BoundExpr Value, Symbol? Operator, bool ValueIsOld, TypeSym Type, int Pos) : BoundExpr;
// The value of E, which faults when it is null. The order pass places it where C# finds the null
public record BoundNonNull(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// Whether the value of E is an object of the type Target. Null is of no type
// Stages: from Closed
public record BoundTypeTest(BoundExpr E, TypeSym Target, TypeSym Type, int Pos) : BoundExpr;
// A function value: its parameters and its body, which is a body of its own nested in the body that makes the value. Making the value runs nothing.
// The body reads and writes the locals of the bodies around it: it has the variables themselves, not their values, so it sees a later write and its writes are seen.
// Two evaluations make two values that call the same function over the same variables
// Stages: to Explicit
public record BoundLambda(LambdaSym Lambda, List<LocalSym> Params, BoundBlock Body, TypeSym Type, int Pos) : BoundExpr;
// A function value of the function lifted out of Lambda (ClosureConversion.cs), over the cells of this function that it captures, in the order it lists them.
// Making it runs nothing
// Stages: from Lifted
public record BoundMakeClosure(LambdaSym Lambda, List<LocalSym> Cells, TypeSym Type, int Pos) : BoundExpr;
// A static method the program declares, as a function value: the function that calls it, with the parameters and the result of Type.
// OwnerArgs is the type arguments of the generic type that declares the method, and TypeArgs those of a generic method (each null when there is none)
public record BoundMethodGroup(Symbol Method, List<TypeSym>? OwnerArgs, List<TypeSym>? TypeArgs, TypeSym Type, int Pos) : BoundExpr;
// A runtime operation of the built-in table (BuiltinTable) on Args, which a lowering pass names directly: what a foreach reads of its collection
// (its version, its slots, the next rune of a string), the Add of an initializer. It acts as its row's Effect says. An operation that gives a second value is the call of a BoundOutCall
// Stages: from Core
public record BoundOp(BuiltinOp Op, List<BoundExpr> Args, TypeSym Type, int Pos) : BoundExpr;
// A new tuple of these values, evaluated in order. A tuple is a struct whose fields are Item1, Item2, ...
public record BoundTuple(List<BoundExpr> Items, TypeSym Type, int Pos) : BoundExpr;
// The default value of a type that has no literal for it: a struct whose members all have their default values, the empty Utf8Bytes,
// and for a type parameter the default value of its argument
public record BoundDefault(TypeSym Type, int Pos) : BoundExpr;
// The value of E as a value of its own: what is done to it afterwards is not done to what E reads. The value semantics pass (ValueSemantics.cs) places it.
// For a value whose type is a type parameter it copies when the argument is a struct
public record BoundCopy(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// The call of the get accessor of Property on Recv (null for a static property): a read of a property (PropertyPlace) once the value semantics pass has made it a call
// Stages: from Explicit
public record BoundGet(BoundExpr? Recv, Symbol Property, TypeSym Type, int Pos) : BoundExpr;
// The call of the set accessor of Property on Recv (null for a static property) with Value: an assignment to a property, made a call by the value semantics pass
// Stages: from Explicit
public record BoundSet(BoundExpr? Recv, Symbol Property, BoundExpr Value, TypeSym Type, int Pos) : BoundExpr;
// The explicit forms of the conversions (BoundConversion), which the value semantics pass makes. The text of a value, and the conversions that fault on a number,
// are runtime operations (BoundOp: IntToString, FormatEnum, ValueToString, FloatToInt, IntToChar, ...)
// An int, a float or a bool as an object: a new box that holds the value
// Stages: from Explicit
public record BoundBox(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// The number an object holds, as an int or a float. It faults when the object holds something else
// Stages: from Explicit
public record BoundUnbox(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// An object as a wider type: a class as an interface it implements, an interface as one it inherits, a reference as object. The object is the same one
// Stages: from Explicit
public record BoundUpcast(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// An object as an object of the type (a cast). It faults when the object is of another type; null is of every type
// Stages: from Explicit
public record BoundCast(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// The object when it is of the type, and null when it is not (`as`): the one test of a type that also gives the object as that type
// Stages: from Explicit
public record BoundAs(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// A number as a number of another type, by Kind
// Stages: from Explicit
public record BoundNumConvert(NumConversion Kind, BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// A value of the type T as a `T?` that has it
// Stages: from Explicit
public record BoundNullableWrap(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// The value a `T?` has. It faults when it has none
// Stages: from Explicit
public record BoundNullableValue(BoundExpr E, TypeSym Type, int Pos) : BoundExpr;
// Whether L and R, values of one record class or one struct, are equal (Equal) or differ: the call of the synthesized equality member of their type
// (op_Equality or op_Inequality), which compares their members. Made by the value semantics pass from `==` and `!=` of records and record structs
// Stages: from Explicit
public record BoundEquality(BoundExpr L, BoundExpr R, bool Equal, TypeSym Type, int Pos) : BoundExpr;
// The function of two values of Element that says whether they are equal, which a runtime operation that compares elements is given (List.Contains):
// the equality member of a struct, or for a `T?` whether both have no value or both have equal values. An element of any other type is compared in a way
// (ElementEquality) the operation is given as a constant. Made by the value semantics pass
// Stages: from Explicit
public record BoundEqualityFunction(TypeSym Element, TypeSym Type, int Pos) : BoundExpr;
// A call of a function value: `callee(args)`. It finds a null Callee after the arguments
public record BoundInvoke(BoundExpr Callee, List<BoundExpr> Args, TypeSym Type, int Pos) : BoundExpr;
// The statements of Before, then the value of Value. It is made where an expression needs something done first:
// by the builder for what is defined as steps on a value held once (the text of an object that declares ToString()),
// and by a lowering pass (a temporary for a value read more than once, the write of a pattern variable, the arms of a switch expression, `?.`, an initializer).
// A local that Before declares is read only by Before and by Value
// Stages: to Core
public record BoundSequence(List<BoundStat> Before, BoundExpr Value, TypeSym Type, int Pos) : BoundExpr;

// ---- Decisions over one input ----
// The input is evaluated once, and each pattern is a test on it that writes nothing. Desugar.cs turns these into tests, ifs and sequences before the order pass.

// `input is pattern`: whether the value of Input matches. With Local of a reference type, the pattern is tested on Local, which first takes the input
// as an object of its type (null when it is not one). With Local of a value type (the input is of that type, or a `T?` of it), Local takes the value when the pattern matches
// Stages: to Closed
public record BoundIsPattern(BoundExpr Input, BoundPattern Pattern, LocalSym? Local, TypeSym Type, int Pos) : BoundExpr;
// A switch expression: the value of the first arm whose case matches the input. When none matches it faults
// Stages: to Closed
public record BoundSwitchExpr(BoundExpr Input, List<BoundSwitchArm> Arms, TypeSym Type, int Pos) : BoundExpr;
// Stages: to Closed
public record BoundSwitchArm(BoundCase Case, BoundExpr Value);
// One case: the pattern matches, and then When (when there is one) is true. With Local, as in BoundIsPattern; Local has its value before the first case is tested
// Stages: to Closed
public record BoundCase(BoundPattern Pattern, LocalSym? Local, BoundExpr? When);
// The cases of a section in order, and the statements that run when one of them matches. The section with Default also runs when no case of any section matches.
// A break in Body that no loop of Body takes leaves the switch. Control does not reach the end of Body: a section ends with a jump (its last break, a return, a continue)
// Stages: to Closed
public record BoundSwitchSection(List<BoundCase> Cases, bool Default, BoundBlock Body, int Pos);

public interface BoundPattern
{
    int Pos { get; }
}

// The input equals Value. A null Value matches a null input (a `T?` that has no value), and a NaN Value a NaN input.
// On a `T?` input Value is a T: it matches the input that has that value. A string Value on an object input matches a string of that text
// Stages: to Closed
public record BoundConstPattern(BoundConst Value, int Pos) : BoundPattern;
// The input compares with Value: Op is the <, <=, > or >= of the type of the input (of T for a `T?` input, which does not match when it has no value)
// Stages: to Closed
public record BoundRelationalPattern(BoundBinaryOp Op, BoundConst Value, int Pos) : BoundPattern;
// The input is an object of the type Target. For a value type Target the input is of that type (it always matches) or a `T?` of it (it matches when it has a value)
// Stages: to Closed
public record BoundTypePattern(TypeSym Target, int Pos) : BoundPattern;
// The input is not null (with Target: it is an object of that type; a `T?`: it has a value), and then each member matches its pattern, in order.
// An input of a struct type is never null
// Stages: to Closed
public record BoundPropertyPattern(TypeSym? Target, List<BoundMemberPattern> Members, int Pos) : BoundPattern;
// Member is a field, or with Accessed a property with a get accessor, of the type the property pattern tests
// Stages: to Closed
public record BoundMemberPattern(Symbol Member, bool Accessed, TypeSym Type, BoundPattern Pattern);
// Stages: to Closed
public record BoundNotPattern(BoundPattern Pattern, int Pos) : BoundPattern;
// Right is tested only when Left matches. Narrowed is the type the input has for Right when Left, a pattern that tests a type, matched (null when Left tests none)
// Stages: to Closed
public record BoundAndPattern(BoundPattern Left, BoundPattern Right, TypeSym? Narrowed, int Pos) : BoundPattern;
// Right is tested only when Left does not match
// Stages: to Closed
public record BoundOrPattern(BoundPattern Left, BoundPattern Right, int Pos) : BoundPattern;
// Matches every input (`_`)
// Stages: to Closed
public record BoundDiscardPattern(int Pos) : BoundPattern;

// ---- Statements ----

public record BoundBlock(List<BoundStat> Stats);
// DeclaredType is the type the declaration shows (a `var` of a reference type has the annotation of its context)
public record BoundLocalDecl(LocalSym Local, BoundExpr? Init, TypeSym DeclaredType, int Pos) : BoundStat;
public record BoundExprStat(BoundExpr E, int Pos) : BoundStat;
// The declaration of a captured local: a new cell, with the value of Init (the default value without one). Each time it runs it makes a new cell, so a function value
// made in one iteration of a loop captures the variable of that iteration
// Stages: from Lifted
public record BoundCellDecl(LocalSym Local, BoundExpr? Init, TypeSym DeclaredType, int Pos) : BoundStat;
public record BoundIf(BoundExpr Cond, BoundBlock Then, BoundBlock? Else, int Pos) : BoundStat;
// Step is the increments of a `for`: it runs after the body and before the next test, also when the body continues. Null for a `while`
// Stages: to Closed
public record BoundWhile(BoundExpr Cond, BoundBlock Body, BoundBlock? Step, int Pos) : BoundStat;
// `do body while (cond)`: the body, then the test, and again while it is true. A continue in the body goes to the test
// Stages: to Closed
public record BoundDoWhile(BoundBlock Body, BoundExpr Cond, int Pos) : BoundStat;
// The statements of an inner scope: the locals declared in it end with it (the variable of a `for`)
public record BoundScope(BoundBlock Body, int Pos) : BoundStat;
// `foreach`: Local is each element of Collection in turn. Collection is evaluated once, before the first element.
// Over a string, Local is each character of it (a Rune).
// Over a List, an array or a Queue the loop reads the collection as it goes, and finds one that the body changed itself.
// Over a HashSet, and over the keys or the values of a Dictionary, it reads the elements the collection has when the loop starts.
// Over a Dictionary, Local is each pair of a key and its value, in the order the keys were added.
// The loop finds a null collection itself
// Stages: to Closed
public record BoundForeach(LocalSym Local, BoundExpr Collection, BoundBlock Body, int Pos) : BoundStat;
public record BoundReturn(BoundExpr? Value, int Pos) : BoundStat;
// A deconstruction: each place of Targets takes the value of Values at the same index, in order, after the operands of every target are evaluated (in order)
// and then the statements of Before, which evaluate the right side into temporaries. A value is a temporary of Before, a member of one, or a constant.
// A target that is a discard takes nothing. The order pass opens it into those statements and assignments
// Stages: to Core
public record BoundDeconstruct(List<Place> Targets, BoundBlock Before, List<BoundExpr> Values, int Pos) : BoundStat;
// A switch statement: the sections are tried in order, the cases of each in order, and the first section with a case that matches runs (see BoundSwitchSection)
// Stages: to Closed
public record BoundSwitch(BoundExpr Input, List<BoundSwitchSection> Sections, int Pos) : BoundStat;
// The statements of Body, which a BoundLeave of Label inside it leaves. Body is not a scope of its own: a local declared in it is one of the block around it
// Stages: from Core
public record BoundLabeled(BoundLabel Label, BoundBlock Body, int Pos) : BoundStat;
// Body again and again, until a BoundLeave of Label inside it leaves it (or a return). Body is a scope, which each time round starts anew
// (a local declared in it is a new variable each time). Every loop of C# is one: the test that ends it is an if that leaves it
// Stages: from Core
public record BoundLoop(BoundLabel Label, BoundBlock Body, int Pos) : BoundStat;
// Goes to the end of the BoundLabeled or the BoundLoop of Label, which is around it in the same body
// Stages: from Core
public record BoundLeave(BoundLabel Label, int Pos) : BoundStat;
// The fault of a switch expression none of whose arms matched
// Stages: from Core
public record BoundNoMatch(int Pos) : BoundStat;
// Stages: to Closed
public record BoundBreak(int Pos) : BoundStat;
// Stages: to Closed
public record BoundContinue(int Pos) : BoundStat;
