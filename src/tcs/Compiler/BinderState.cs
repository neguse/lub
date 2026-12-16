using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// What binding an expression gives: the bound node, the type the binder gives the expression (the node of a value has it, but for an annotation
// or a conversion that keeps the node), and the value of a constant expression. The bound tree is not folded: `1 + 2` is the addition, and its Const is 3.
// What the binder learns about one body while it binds it: what is written on the body when its bind ends (BoundBody.EntryReferences, Collects),
// and what is decided then, when every capture of a local of the body is known (BinderState.EndBody)
public sealed class BodyFacts
{
    // Where the body names a static Main, and whether it calls GC.Collect outside its lambdas
    public readonly List<EntryReference> EntryReferences = new List<EntryReference>();
    public bool Collects;
    // The calls of a method of the program that pass `out` arguments
    public readonly List<OutCall> OutCalls = new List<OutCall>();
    // The values of string.CompareOrdinal calls
    public readonly List<SignValue> Signs = new List<SignValue>();
}

// A call written in File that passes `out` arguments to a method of the program: for each argument, the local an `out` argument names (null for any other argument)
public sealed record OutCall(SyntaxFile File, CallSyntax Call, List<LocalSym?> Outs);

// The value of a string.CompareOrdinal call written in File, and whether an operand of a comparison with 0 took it
public sealed class SignValue
{
    public readonly BoundExpr Value;
    public readonly SyntaxFile File;
    public readonly CallSyntax Call;
    public bool Compared;

    public SignValue(BoundExpr value, SyntaxFile file, CallSyntax call)
    {
        Value = value;
        File = file;
        Call = call;
    }
}

public struct Operand
{
    public BoundExpr E;
    public TypeSym Type;
    public ConstValue? Const;

    public Operand(BoundExpr e, TypeSym type, ConstValue? c)
    {
        E = e;
        Type = type;
        Const = c;
    }

    // An argument that is not bound yet (a target-typed one is bound when its parameter is known)
    public bool IsBound => E != null;
}

// What an expression gives that is not a value. The parts of the binder that take one read it (the receiver of a member, the callee of a call, a conversion to a function value);
// none of these is ever in a bound tree (BinderState.Val)
public interface BoundNonValue
{
}

// A name that is a type: `int` in `int.Parse`, `Color` in `Color.Red`. Type is the type, or the StaticRef type of a built-in one
public record BoundTypeName(TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// A name that is a namespace: Name is its full name
public record BoundNamespace(string Name, TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// The methods a name finds, before a call or a conversion to a function value chooses one. Syntax is the name (a Name or a Member), Recv what it is named on
// (null for a simple name; a BoundTypeName for a type), RecvType the type the methods were looked up on, and Extension says they are extension methods
public record BoundMethods(ExprSyntax Syntax, BoundExpr? Recv, TypeSym? RecvType, List<Symbol> Cands, bool Extension, TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// A lambda that has no function type yet: it is bound when it is converted to one
public record BoundUnboundLambda(LambdaSyntax Syntax, TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// A parenthesized name that is not a value: the parentheses keep it from being read as the type, the namespace, the methods or the lambda it names
public record BoundInert(TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// `s.EnumerateRunes()`: the characters of the string Text, which only a foreach reads
public record BoundRunes(BoundExpr Text, TypeSym Type, int Pos) : BoundExpr, BoundNonValue;
// An expression that has no bound node: one with an error, or one the binder refused (BinderState.Refuse). The body it is in has no bound tree.
// It stands for a place too (a target that cannot be written)
public record BoundBad(TypeSym Type, int Pos) : Place;

// `a?.b.c(d)` while it is bound. Each `?.` has its receiver (Recvs) and the hole it is held in (Holes); Inner is what follows the last `?.`, on the receiver it holds.
// The expression that ends the chain closes it (ExprBinder.Close) into a BoundConditionalAccess for each `?.`, from the last one out
public sealed class BoundChain : BoundExpr
{
    public List<BoundExpr> Recvs = new List<BoundExpr>();
    public List<LocalSym> Holes = new List<LocalSym>();
    public BoundExpr Inner;
    // The type Inner has for the binder (the type of the chain is the `T?` of it for a value type)
    public TypeSym InnerType;
    public int At;

    public BoundChain(BoundExpr inner, TypeSym innerType, int at)
    {
        Inner = inner;
        InnerType = innerType;
        At = at;
    }

    public TypeSym Type => Inner.Type;
    public int Pos => At;
}

// Kinds of implicit conversion (Conversions.ImplicitKind)
public static class ConvKind
{
    public const int Identity = 0;
    public const int IntToFloat = 1;
    // Lifted int? → float?
    public const int NullableIntToFloat = 12;
}

public sealed class LocalScope
{
    public Dictionary<string, LocalSym> Vars = new Dictionary<string, LocalSym>();
    // The declarations of this scope and of its closed nested scopes that have not clashed with another one, as their nodes by name.
    // A local's scope is its whole block, so a later declaration in this scope still clashes with those of the nested scopes
    public Dictionary<string, List<Syntax>> Unclashed = new Dictionary<string, List<Syntax>>();
    public LocalScope? Parent;
    // Holds the parameters of a lambda. The names inside the lambda may hide those outside this scope
    public bool IsLambda;
    // Boundary of a static lambda, which captures nothing
    public bool IsStatic;

    public LocalScope(LocalScope? parent)
    {
        Parent = parent;
    }
}

// Context while binding a lambda body
public sealed class LambdaFrame
{
    public TypeSym? Ret;
    // The type of the value of each return statement of the body, in order (null for a return without a value). Filled while the return type is inferred
    public List<TypeSym?> Returns = new List<TypeSym?>();
    public bool Infer;
    // This lambda or an enclosing one is static, so this is not available
    public bool Static;
}

// Where a break or continue being bound can jump
public enum JumpTarget
{
    // No enclosing statement to jump to (CS0139). A local function body starts with none: it does not see the statements around it
    None,
    // An enclosing statement of the same function body
    Here,
    // Only a statement around an enclosing lambda, which control cannot leave (CS1632)
    OutsideLambda,
}

// The constants a bind reads. The bind of a body reads the table the constants pass made (Binder); the constants pass reads itself, and works a constant out when it is read first
public interface ConstSource
{
    /// <summary>定数 s (const の field、enum の member、組み込みの型の定数) の値。値の無い定数は null。</summary>
    ConstValue? Constant(Symbol s);

    /// <summary>enum の member m の値。</summary>
    ConstValue EnumValue(Symbol m);

    /// <summary>const の field f の値 (値の無いものは null)。</summary>
    ConstValue? ConstOfField(Symbol f);

    /// <summary>parameter p に書いた default が値を持つか、その値 (p の型の定数。null は型の default の値)、default を bind した body。</summary>
    bool HasDefault(ParamSym p);

    ConstValue? Default(ParamSym p);

    BoundBody? DefaultBody(ParamSym p);
}

/// <summary>body の temporary を作るもの。</summary>
public interface TempSource
{
    BoundExpr Temp(BoundExpr value, List<BoundStat> acc);
}

// The state the parts of the binder share: where binding is (the type, the member, the scopes of locals, the lambda), the body being bound
// (its temporaries, what was refused in it), and the parts themselves.
// A trial bind begun (BinderState.BeginTrial): where its reports go back to, and what had no node before it
public sealed class Attempt
{
    public readonly Reported Outer;
    public readonly int Refusals;
    public readonly int Excluded;

    public Attempt(Reported outer, int refusals, int excluded)
    {
        Outer = outer;
        Refusals = refusals;
        Excluded = excluded;
    }
}

public sealed class BinderState : TempSource, TypeFailures
{
    public readonly Compilation C;
    public readonly TypeNames TypeNames;

    public readonly ExprBinder Exprs;
    public readonly Lookup Lookup;
    public readonly AccessBinder Access;
    public readonly CallBinder Calls;
    public readonly Overloads Overloads;
    public readonly Conversions Conv;
    public readonly OperatorBinder Ops;
    public readonly Lvalues Lvalues;
    public readonly NewBinder News;
    public readonly PatternBinder Pats;
    public readonly StatementBinder Stmts;
    // The constants binding reads: the table the constants pass made, or (in the constants pass) the pass, which works one out when it is read first
    public readonly ConstSource Consts;
    // Where the bind reports: its diagnostics, the host and the libraries it names
    public readonly Reports Out;

    // ---- Where binding is ----

    public TypeDeclSym? Type;
    public TypeScope? Scope;
    public bool Static;
    public bool InInitAccessor;
    public bool InReadonlyAccessor;
    // Whether inside an instance field / auto property initializer (instance members and this cannot be used)
    public bool InstanceFieldInit;
    // Whether inside unchecked(...) (no CS0220 for overflow in constant expressions)
    public bool Unchecked;
    public Symbol? Member;
    public LocalScope? Locals;
    public TypeSym ReturnType = TypeSym.VoidType;
    public LambdaFrame? Lambda;
    // Binding the argument of nameof, which reads only names: it captures no local and does not use this
    public bool Nameof;
    public int Depth;
    // Where a break (the innermost enclosing loop or switch) and a continue (the innermost enclosing loop) jump
    public JumpTarget BreakTarget;
    public JumpTarget ContinueTarget;
    // The syntax of the member whose body is being bound (null outside one): what a numeric for looks through for a write to its limit
    public Syntax? MemberSyntax;

    // Binding whose diagnostics are dropped (a trial), or that binds an expression a second time: the checks of the subset are for the binding that stays
    public int Quiet;
    // Inside checked(...)
    public bool CheckedOps;
    // The next conversion converts a value that is written as text (an argument of Console.WriteLine)
    public bool TextValue;

    // ---- The body being bound ----

    // How many times something had no bound node while this binder ran (a refusal, or an error): a part of a body has none when binding it makes this larger
    public int Refusals;
    // Refusals when the body being bound began: the body has no tree when binding it made Refusals larger
    public int BodyRefusals;
    // Binding an expression whose node is not kept, only its value or its name (the constant of a pattern, the argument of nameof): no node is refused there
    public bool NoNode;
    // An expression or a statement an operand of which has no node has none either, and refuses nothing: what its operand has no node for was reported (or the
    // operand has the error type of an error reported). Failed counts what has no node in what is being bound: Refusals but those of the statements bound inside it
    // (a body of a statement is no operand of it), and NodeStart is Failed when the expression or the statement being bound began (-1: outside any)
    public int Excluded;
    public int NodeStart = -1;
    public int Failed => Refusals - Excluded;
    // The statement or expression being bound: where a refusal is reported
    public Syntax? At;
    // The temporaries of the body, in the order of their numbers
    public List<LocalSym> Temps = new List<LocalSym>();
    // The locals the expressions of the statement being bound declare (`out var x`, the variable of a pattern): they are declared before the statement (null: none yet)
    public List<BoundStat>? Declared;
    // The position of the outermost expression of the `?.` chain being bound
    public int ChainPos;
    // What the binder learns about the body being bound, which is decided or written on the body when its bind ends (BodyFacts)
    public BodyFacts Facts = new BodyFacts();

    /// <summary>at が method m を名指す。m が static な Main なら、body の entry の参照として覚える (試しの bind のものは覚えない)。</summary>
    public void NamesMethod(Symbol m, Syntax at)
    {
        if (Quiet == 0 && m.Kind == SymKind.Method && m.IsStatic && m.Builtin == "" && m.Name == "Main") Facts.EntryReferences.Add(new EntryReference(m, Pos(at)));
    }

    // ---- The rows of the subset ----

    /// <summary>body の bind が終わったときに決まる行を断る: local の capture が全部わかった後の `out` 引数と、CompareOrdinal の値の使い道。</summary>
    public void EndBody()
    {
        foreach (var call in Facts.OutCalls) OutArguments(call);
        foreach (var sign in Facts.Signs)
        {
            // Only the sign of string.CompareOrdinal's value is guaranteed, so it can only be used as an operand of a comparison with 0
            if (!sign.Compared) Out.Refuse(Refusal.Syntax("CompareOrdinalValue", Reason.Semantic), sign.File, sign.Call);
        }
    }

    // `out` of a method of the program takes only a new variable (`out var x`, `out _`) or a local that is not a parameter and that no lambda captures.
    // The call writes its out targets after it returns, so a target the callee can see (a field, an element, a parameter, a captured variable) would look different from C#,
    // and one local given to two outs would make the two parameters aliases inside the call
    private void OutArguments(OutCall f)
    {
        var call = f.Call;
        var outLocals = new List<LocalSym>();
        for (int i = 0; i < call.Args!.Count; i++)
        {
            var a = call.Args[i];
            if ((a.Mods & Mods.Out) == 0) continue;
            var x = a.Value;
            var local = f.Outs[i];
            bool name = x is NameSyntax;
            bool ok = x is DeclPatternSyntax || x is DiscardPatternSyntax || (x is NameSyntax discard && discard.Name == "_" && local == null)
                || (name && local != null && !local.IsParam && !local.Captured);
            if (!ok) Out.Refuse(Refusal.Syntax("OutArgumentNotDeclaration", Reason.Runtime), f.File, a);
            else if (name && local != null)
            {
                if (outLocals.Contains(local)) Out.Refuse(Refusal.Syntax("OutArgumentDuplicate", Reason.Runtime), f.File, a);
                else outLocals.Add(local);
            }
        }
    }

    /// <summary>bind しているものに、subset の表の行が当たるか: program の source の、残る bind (試しの bind、2 度目の bind でない)。
    /// --ref の宣言と tcs が配る library は、そのままのものである。</summary>
    public bool Refusable => Quiet == 0 && !File!.Source.IsRef && !File.Source.IsLibrary;

    /// <summary>binder が決めた型 type (local が名指す local、typeArgs は書いた型引数) が double を持つなら、at で断る (storage の表に double は無い)。
    /// 書いた型は、書いた所 (Declarer) で断る。double そのものの値は、それを作った所 (literal、library の member) で断る。
    /// double を持つ local は、宣言した所で 1 度だけ断る (DeclareLocal)。</summary>
    public void RefuseDouble(Syntax at, TypeSym? type, LocalSym? local, List<TypeSym>? typeArgs)
    {
        if (local != null && !local.IsParam && Subset.HoldsDouble(local.Type)) return;
        bool held = type != null && type.Kind != TypeKind.Double && Subset.HoldsDouble(type);
        if (typeArgs != null)
        {
            foreach (var a in typeArgs)
            {
                if (Subset.HoldsDouble(a)) held = true;
            }
        }
        if (held) RefuseRow(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), at);
    }
    // The first token of the body being bound, in its file: the token the positions of its nodes are counted from (BoundPos).
    // The body keeps where it starts as BodyStart tokens after the token of BodyWhere (BoundBody.Where)
    public int BodyToken;
    public Anchor BodyWhere;
    public int BodyStart;
    // The file of the syntax being bound: of the body, or of the declaration whose initial value or default value is being bound
    public SyntaxFile? File;
    // The static fields and properties the initial value being bound names (null: not an initial value)
    public List<Symbol>? Reads;
    // How deep the expression being bound is nested in the expressions around it
    public int ExprDepth;
    // Binding a lambda to find what it returns: what it binds is dropped
    public bool Trial;

    /// <summary>1 つの bind の状態: compile c (symbol table と、Declare が決めた名前の scope)、定数 consts を読み、output に報告する。</summary>
    public BinderState(Compilation c, ConstSource consts, Reports output)
    {
        C = c;
        TypeNames = new TypeNames(c, output, this);
        Consts = consts;
        Out = output;
        Exprs = new ExprBinder(this);
        Lookup = new Lookup(this);
        Access = new AccessBinder(this);
        Calls = new CallBinder(this);
        Overloads = new Overloads(this);
        Conv = new Conversions(this);
        Ops = new OperatorBinder(this);
        Lvalues = new Lvalues(this);
        News = new NewBinder(this);
        Pats = new PatternBinder(this);
        Stmts = new StatementBinder(this);
    }

    // How many errors of C# the bind has met so far: its own, those of the names of types it resolved, and the expressions the parser kept nothing of.
    // Read only as the difference over a part of the bind (whether a lambda's body is valid with some parameter types)
    public int Errors;

    // An error of C# at the syntax at: what it is about failed to bind, so it has no node, and refuses nothing more (a body with an error has no tree)
    public void Error(string code, string message, Syntax at)
    {
        Out.Error(code, message, File!, at);
        Errors++;
        Refusals++;
    }

    // An error of C# at the declaration at (a constant the constants pass works out)
    public void Error(string code, string message, DeclRef at)
    {
        Out.Error(code, message, at);
        Errors++;
        Refusals++;
    }

    // Resolving the name of a type met a row that stops every output: what it resolved has no node
    public void TypeFailed() => Refusals++;

    // Resolving the name of a type reported an error of C#: what it resolved has no node
    public void TypeError()
    {
        Errors++;
        Refusals++;
    }

    /// <summary>表の行 r が at で断る。両方の出力を止める行なら、断ったものは node を持たず、それ以上は何も断らない。片方の出力だけを止める行は、もう片方の出力のために node を残す。</summary>
    public void RefuseRow(Refusal r, Syntax at)
    {
        Out.Refuse(r, File!, at);
        if (r.Blocks == Outputs.Both) Refusals++;
    }

    // ---- Trials ----

    /// <summary>試しの bind を始める: 報告は scratch に行き、node を持たないものは、binding が残るとき (EndTrial の keep) だけ数える。</summary>
    public Attempt BeginTrial() => new Attempt(Out.Trial(), Refusals, Excluded);

    /// <summary>試しの bind を終える。keep: binding が残り、報告も node を持たないものも残る。そうでなければ両方を捨てる。</summary>
    public void EndTrial(Attempt a, bool keep)
    {
        Out.End(a.Outer, keep);
        if (keep) return;
        Refusals = a.Refusals;
        Excluded = a.Excluded;
    }

    // ---- Positions ----

    // The position of a syntax node of the body being bound: the token it is reported at, counted from the first token of the body
    public int Pos(Syntax node) => SyntaxNodes.At(node) - BodyToken;

    // ---- Operands ----

    public static Operand Value(BoundExpr e) => new Operand(e, e.Type, null);

    // The operand of an expression that has no bound node because of an error reported already: the body has no tree
    public Operand Bad(TypeSym type, int origin)
    {
        Fail("expression of type " + type.Name);
        return new Operand(new BoundBad(type, origin), type, null);
    }

    // The operand when it is a chain, methods or a local, and else null
    public static BoundChain? Chain(BoundExpr? e)
    {
        if (e is BoundChain chain) return chain;
        return null;
    }

    public static BoundMethods? Methods(BoundExpr? e)
    {
        if (e is BoundMethods methods) return methods;
        return null;
    }

    public static LocalPlace? Local(BoundExpr? e)
    {
        if (e is LocalPlace local) return local;
        return null;
    }

    // An operand as a node of the tree. What is not a value has none: the body is refused, as it is for anything else the bound tree has no node for
    public BoundExpr Val(Operand a, Syntax at)
    {
        var e = a.E;
        if (e is BoundNonValue)
        {
            if (e is BoundRunes) Refuse("builtin String.EnumerateRunes", at);
            else if (a.Type.ContainsError()) Fail("name of type " + a.Type.Name);
            else Refuse((at is MemberAccessSyntax ? "member of type " : at is LambdaSyntax ? "lambda of type " : "name of type ") + a.Type.Name, at);
            return new BoundBad(a.Type, e.Pos);
        }
        // A null literal has the type of where it goes: one that goes nowhere has none
        if (a.Type.Kind == TypeKind.Null && e is BoundConst)
        {
            Refuse("expression NullLit", at);
            return new BoundBad(a.Type, e.Pos);
        }
        return e;
    }

    // ---- Uses of the host ----

    // The expression at names a type or a member the host declares (a --ref declaration): the export lists what the program uses of the host, in the order it is written
    public void UseOfHost(Syntax at, Symbol? sym, TypeSym? type, int deeper)
    {
        if (Trial) return;
        if (sym != null)
        {
            if (sym.Owner == null || !sym.Owner.IsRef) return;
            // The program is outside the --ref type, and the host binds none of its private members (Declarer.CheckHostNames)
            if (sym.IsPrivate && !File!.Source.IsRef) Error("CS0122", "'" + sym.Owner.SelfType().FullDisplay() + "." + sym.Name + "' is inaccessible due to its protection level", at);
        }
        else if (type == null || type.Decl == null || !type.Decl.IsRef) return;
        Out.UseOfHost(File!, at, ExprDepth + deeper, sym, sym == null ? type : null);
    }

    // A static field or property the initial value being bound names
    public void Read(Symbol s)
    {
        if (Reads == null || Trial) return;
        if (s.Owner != null && (s.Kind == SymKind.Field || s.Kind == SymKind.Property) && (s.IsStatic || s.IsConst)) Reads.Add(s);
    }

    // ---- Refusals ----

    // The body being bound has something the bound tree has no node for (Semantic: no lowering of it is implemented): it is reported where it is written (At),
    // and the body has no tree. --ref declarations are what they are, and a node that is not kept (NoNode) is refused nothing
    public void Refuse(string what)
    {
        bool operandHasNone = NodeStart >= 0 && Failed > NodeStart;
        if (At != null && !NoNode && !operandHasNone && !File!.Source.IsRef) Out.Refuse(Refusal.Syntax(what, Reason.Semantic), File, At);
        Refusals++;
    }

    public void Refuse(string what, Syntax at)
    {
        var outer = At;
        At = at;
        Refuse(what);
        At = outer;
    }

    // Refuses a form that the type of operand alone decides. An operand that has a node and a type without an error gives that type whatever failed inside it,
    // so the refusal is reported: no earlier error made it. An operand without a node, or with an error in its type, had its error reported, and nothing is refused
    public void RefuseOver(Operand operand, string what)
    {
        if (operand.E is BoundBad || operand.Type.ContainsError())
        {
            Fail(what);
            return;
        }
        if (At != null && !NoNode && !File!.Source.IsRef) Out.Refuse(Refusal.Syntax(what, Reason.Semantic), File, At);
        Refusals++;
    }

    /// <summary>表に行の無い形 at を、行 what (理由 reason) で断る。表が当たる bind なら at に報告し、body は木を持たない。</summary>
    public void RefuseForm(Syntax at, string what, Reason reason)
    {
        if (Refusable) Out.Refuse(Refusal.Syntax(what, reason), File!, at);
        Fail(what);
    }

    /// <summary>表に行の無い式 at を行 what (理由 reason) で断り、その値 (誤りの値) を返す。</summary>
    public Operand RefusedValue(Syntax at, string what, Reason reason)
    {
        RefuseForm(at, what, reason);
        return new Operand(new BoundBad(TypeSym.ErrorType, Pos(at)), TypeSym.ErrorType, null);
    }

    // The body has something the bound tree has no node for because of an error reported already (C#'s error, or a refusal where the syntax was read or a type resolved,
    // which gave it an error type): the body has no tree, and the error says why. Nothing is reported here: an error type is refused nothing
    public void Fail(string what) => Refusals++;

    // Refuses what has no bound node, unless it is so because about is or has an error type: then the error that made it so was reported
    public void Refuse(string what, TypeSym about)
    {
        if (about.ContainsError()) Fail(what);
        else Refuse(what);
    }


    // Refuses, and gives the operand that stands for what was refused
    public Operand Refused1(string what, TypeSym type, int origin)
    {
        Refuse(what, type);
        return new Operand(new BoundBad(type, origin), type, null);
    }

    // ---- Temporaries ----

    /// <summary>この body の新しい temporary に value を置く。宣言は acc に足す。</summary>
    public BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = new LocalSym(Names.Temp("b" + Temps.Count), value.Type);
        Temps.Add(local);
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Pos));
        return Lvalues.Local(local, value.Type, value.Pos);
    }

    // A temporary that is not declared by a statement of its own (the element of a foreach that converts)
    public LocalSym TempLocal(TypeSym type)
    {
        var local = new LocalSym(Names.Temp("b" + Temps.Count), type);
        Temps.Add(local);
        return local;
    }

    // Drops the temporaries made since there were count of them (a trial binding, an expression bound again)
    public void DropTemps(int count)
    {
        while (Temps.Count > count) Temps.RemoveAt(Temps.Count - 1);
    }

    // The temporaries are numbered in the order the parts of an expression are evaluated. Where the binder binds two parts in the other order
    // (the temporaries [first, middle) were made before those of [middle, end), and come after them), the numbers are given again
    public void SwapTemps(int first, int middle, int end)
    {
        if (middle == first || end == middle) return;
        var moved = new List<LocalSym>();
        for (int i = middle; i < end; i++) moved.Add(Temps[i]);
        for (int i = first; i < middle; i++) moved.Add(Temps[i]);
        for (int i = 0; i < moved.Count; i++)
        {
            var l = moved[i];
            // The element of a foreach that converts has no name of its own
            l.IlName = Names.Temp("b" + (first + i));
            if (l.Name != "") l.Name = l.IlName;
            Temps[first + i] = l;
        }
    }

    // Gives the temporaries of slices their numbers again, in the order of the keys of the slices. slices has (key, first, end) triples in the order the slices were made,
    // which together are one run of temporaries
    public void OrderTemps(List<int> slices)
    {
        int n = slices.Count / 3;
        bool sorted = true;
        int first = slices[1];
        int end = slices[2];
        int total = 0;
        for (int k = 0; k < n; k++)
        {
            if (k > 0 && slices[3 * k] < slices[3 * (k - 1)]) sorted = false;
            if (slices[3 * k + 1] < first) first = slices[3 * k + 1];
            if (slices[3 * k + 2] > end) end = slices[3 * k + 2];
            total += slices[3 * k + 2] - slices[3 * k + 1];
        }
        if (sorted || total != end - first) return;
        var moved = new List<LocalSym>();
        int last = -1;
        for (int done = 0; done < n; done++)
        {
            int pick = -1;
            for (int k = 0; k < n; k++)
            {
                if (slices[3 * k] <= last) continue;
                if (pick < 0 || slices[3 * k] < slices[3 * pick]) pick = k;
            }
            if (pick < 0) break;
            last = slices[3 * pick];
            for (int i = slices[3 * pick + 1]; i < slices[3 * pick + 2]; i++) moved.Add(Temps[i]);
        }
        if (moved.Count != total) return;
        for (int i = 0; i < moved.Count; i++)
        {
            var l = moved[i];
            // The element of a foreach that converts has no name of its own
            l.IlName = Names.Temp("b" + (first + i));
            if (l.Name != "") l.Name = l.IlName;
            Temps[first + i] = l;
        }
    }

    // A local that is not assigned where it is declared (no initializer, the variable of a pattern, `out var`) is tracked by the flow analysis (Flow).
    // A struct or a tuple can be assigned member by member, so it is not tracked
    public static void Track(LocalSym l)
    {
        var t = l.Type;
        if (!(t.Decl != null && t.Decl.IsStruct) && t.Kind != TypeKind.Tuple && t.Kind != TypeKind.KeyValuePair) l.Tracked = true;
    }

    // ---- Local variable scopes ----

    // The local each declaration declares, by its file and the first token of its syntax (the one bound last, for a declaration bound more than once):
    // what the names of the locals are given from (LocalNames)
    private readonly Dictionary<SyntaxFile, Dictionary<int, LocalSym>> _declarations = new Dictionary<SyntaxFile, Dictionary<int, LocalSym>>();

    public Dictionary<int, LocalSym> DeclarationsIn(SyntaxFile file)
    {
        if (!_declarations.TryGetValue(file, out var d))
        {
            d = new Dictionary<int, LocalSym>();
            _declarations[file] = d;
        }
        return d;
    }

    // The declarations of each file that are pattern designations, by their first token
    private readonly Dictionary<SyntaxFile, HashSet<int>> _patterns = new Dictionary<SyntaxFile, HashSet<int>>();

    public HashSet<int> PatternsIn(SyntaxFile file)
    {
        if (!_patterns.TryGetValue(file, out var p))
        {
            p = new HashSet<int>();
            _patterns[file] = p;
        }
        return p;
    }

    /// <summary>型を書いたか: 型の syntax があって、`var` でない。</summary>
    public static bool Typed(TypeSyntax? t) => t != null && !(t is TypeNameSyntax name && name.Name == "var" && name.Args == null && name.Qualifier == null);

    // Declares the local l that the syntax at declares. typed: its type is written
    public void Declare(Syntax at, LocalSym l, bool typed)
    {
        // LocalNames names the locals of parameters, declarators, foreach variables and pattern designations (the target of a foreach deconstruction keeps its name)
        bool pattern = at is DeclPatternSyntax || at is VarPatternSyntax || at is PropertyPatternSyntax;
        if (pattern || at is ParamSyntax || at is VarDeclaratorSyntax || at is ForeachSyntax) DeclarationsIn(File!)[at.First] = l;
        if (pattern) PatternsIn(File!).Add(at.First);
        DeclareLocal(l, at, typed);
    }

    public void PushScope()
    {
        Locals = new LocalScope(Locals);
    }

    public void PopScope()
    {
        var closed = Locals!;
        Locals = closed.Parent;
        // Names inside a lambda may hide the locals outside it (C# 8), so its declarations clash with nothing outside it
        if (closed.IsLambda || Locals == null) return;
        foreach (var kv in closed.Unclashed)
        {
            if (Locals.Unclashed.TryGetValue(kv.Key, out var into))
            {
                foreach (var at in kv.Value) into.Add(at);
            }
            else Locals.Unclashed[kv.Key] = kv.Value;
        }
    }

    /// <summary>at が宣言する local l。typed: l の型は書いてある (書いた型は、書いた所で断る)。</summary>
    public void DeclareLocal(LocalSym l, Syntax at, bool typed)
    {
        // A local whose type the binder gave (var, a pattern's variable, a lambda's parameter) and that holds a double is refused where it is declared
        if (!typed && !l.IsParam && Refusable && Subset.HoldsDouble(l.Type)) RefuseRow(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), at);
        // A discard declares no name, and neither does a name that is missing (the parser reported it)
        if (l.Name == "_" || l.Name == "") return;
        CheckClash(l.Name, at);
        l.IlName = l.Name;
        l.Depth = Depth;
        Locals!.Vars[l.Name] = l;
    }

    // A declaration clashes with the nearest declaration of the same name in a scope that contains it, whichever comes first (CS0128 / CS0136).
    // The check stops after the scope of a lambda's own parameters, which its body is nested in, and each declaration is reported once
    private void CheckClash(string name, Syntax at)
    {
        var s = Locals;
        while (s != null)
        {
            if (s.Vars.ContainsKey(name))
            {
                if (s == Locals) Error("CS0128", "A local variable or function named '" + name + "' is already defined in this scope", at);
                else EnclosingNameError(name, at);
                return;
            }
            if (s.IsLambda) break;
            s = s.Parent;
        }
        // The current scope has no earlier declaration of the name, so the ones recorded under it are in closed nested scopes
        if (Locals!.Unclashed.TryGetValue(name, out var nested))
        {
            foreach (var n in nested) EnclosingNameError(name, n);
            nested.Clear();
        }
        else
        {
            nested = new List<Syntax>();
            Locals.Unclashed[name] = nested;
        }
        nested.Add(at);
    }

    private void EnclosingNameError(string name, Syntax at) => Error("CS0136", "A local or parameter named '" + name + "' cannot be declared in this scope because that name is used in an enclosing local scope to define a local or parameter", at);

    // The local named name, seen from the current scope. A lambda that uses a local of an enclosing scope captures it.
    // An out parameter is the caller's variable, which a lambda may outlive, so a lambda cannot use it (CS1628, reported at `at`)
    // A static lambda captures nothing, so it cannot use an outer local or parameter other than a constant (CS8820)
    // nameof reads only the name, so a lookup inside it captures nothing
    public LocalSym? LookupLocal(string name, Syntax? at)
    {
        var s = Locals;
        bool crossedLambda = false;
        bool crossedStatic = false;
        while (s != null)
        {
            if (s.Vars.TryGetValue(name, out var l))
            {
                if (crossedLambda && !Nameof)
                {
                    l.Captured = true;
                    if (l.IsParam && l.IsOut && at != null) Error("CS1628", "Cannot use ref, out, or in parameter '" + name + "' inside an anonymous method, lambda expression, query expression, or local function", at);
                    else if (crossedStatic && !l.IsConst && at != null) Error("CS8820", "A static anonymous function cannot contain a reference to '" + name + "'.", at);
                }
                return l;
            }
            if (s.IsLambda) crossedLambda = true;
            if (s.IsStatic) crossedStatic = true;
            s = s.Parent;
        }
        return null;
    }
}
