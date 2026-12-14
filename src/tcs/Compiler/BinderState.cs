using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// What binding an expression gives: the bound node, the type the binder gives the expression (the node of a value has it, but for an annotation
// or a conversion that keeps the node), and the value of a constant expression. The bound tree is not folded: `1 + 2` is the addition, and its Const is 3.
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

// `a?.b.c(d)` while it is bound. Each `?.` holds its receiver in a temporary (Befores) and tests it (Tests); Inner is what follows the last `?.`, on the receiver it holds.
// The expression that ends the chain closes it (ExprBinder.Close): a holds, and when it is not null the value is Inner, and else null
public sealed class BoundChain : BoundExpr
{
    public List<List<BoundStat>> Befores = new List<List<BoundStat>>();
    public List<BoundExpr> Tests = new List<BoundExpr>();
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

/// <summary>body の temporary を作るもの。</summary>
public interface TempSource
{
    BoundExpr Temp(BoundExpr value, List<BoundStat> acc);
}

// What the binder refused: the first thing of a statement of a body that has no bound node, and the statement (of the body's top level, or the expression of a body that is one)
// (File, Start and End: where the statement is written)
public sealed record BodyRefusal(Diagnostic Diagnostic, SourceFile File, int Start, int End);

// One body after binding: its bound tree, or null when it has something no bound node says (the binder reports the first such thing of each of its statements).
// Temps is how many temporaries (`<bN>`) the binder made in it: a pass that makes more goes on from there.
// The positions of its nodes are relative to Anchor, where the body starts in File (its block, its expression, its first statement)
public sealed class BoundBody
{
    public BoundBlock? Block;
    public int Temps;
    public readonly SourceFile? File;
    public readonly int Anchor;
    // What the binder writes when the bind ends (LocalFacts): the locals of the body itself in the order of their numbers (the parameters first),
    // every function value written in it, in the order they are written, and whether `this` of a struct is written inside an expression
    public List<LocalSym> Locals = new List<LocalSym>();
    public List<LambdaSym> Lambdas = new List<LambdaSym>();
    public bool ThisWrittenInExpression;

    // For an initial value: the value when it is a constant, and the static fields and properties its expression names (in the order they were bound)
    public ConstValue? Const;
    public List<Symbol>? Reads;

    public BoundBody(BoundBlock? block, int temps, SourceFile? file, int anchor)
    {
        Block = block;
        Temps = temps;
        File = file;
        Anchor = anchor;
    }

    /// <summary>body の要約: assemble が木を読まずに読む、使う generic な entity と type parameter、entry を名指すか、GC.Collect を呼ぶか。
    /// 木から必要なときに作り、毎回の compile では作らない。木の無い body は null。</summary>
    public BodySummary? Summary() => Block != null ? BodySummary.Of(Block) : null;

    /// <summary>木の hash (lowering の memo の key): node の kind、定数、local、位置 (body の先頭から)、型の identity、名指す symbol の identity と Sig。
    /// 必要なときにだけ作る (毎回の compile では作らない)。</summary>
    public Hash128 Bound()
    {
        var h = new BoundHash();
        if (Block != null) h.Tree(Block);
        return h.Finish();
    }
}

// The state the parts of the binder share: where binding is (the type, the member, the scopes of locals, the lambda), the body being bound
// (its temporaries, what was refused in it), and the parts themselves.
public sealed class BinderState : TempSource
{
    public readonly Compilation C;
    public readonly Declarer D;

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
    public readonly SubsetChecks Checks;
    public readonly Binder Decls;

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
    // The out parameters of the member being bound (null: none)
    public List<LocalSym>? Outs;
    // The syntax of the member whose body is being bound (null outside one): what a numeric for looks through for a write to its limit
    public Syntax? MemberSyntax;

    // Binding whose diagnostics are dropped (a trial), or that binds an expression a second time: the checks of the subset are for the binding that stays
    public int Quiet;
    // Inside checked(...)
    public bool CheckedOps;
    // The next conversion converts a value that is written as text (an argument of Console.WriteLine)
    public bool TextValue;

    // ---- The body being bound ----

    // What was refused in the body (null: nothing)
    public List<BodyRefusal>? Refused;
    // The statement of the body's top level being bound (the expression of a body that is one): what a refusal is about.
    // StatementFile is the file of the body it is in, which File is not while a default value written in another file is bound
    public Syntax? Statement;
    public SyntaxFile? StatementFile;
    // How many times something was refused while this binder ran: a part of a body has a refusal when binding it makes this larger
    public int Refusals;
    // Refusals when the body being bound began: the body has no tree when binding it made Refusals larger
    public int BodyRefusals;
    // Whether the statement of the body being bound has a refusal already (what follows the first one in a statement is a consequence of it)
    public bool RefusedHere;
    // The statement or expression being bound: where a refusal is reported
    public Syntax? At;
    // The temporaries of the body, in the order of their numbers
    public List<LocalSym> Temps = new List<LocalSym>();
    // The locals the expressions of the statement being bound declare (`out var x`, the variable of a pattern): they are declared before the statement (null: none yet)
    public List<BoundStat>? Declared;
    // The position of the outermost expression of the `?.` chain being bound
    public int ChainPos;
    // Where the body being bound starts, in its file: the anchor the positions of its nodes are relative to (BoundPos)
    public int Anchor;
    // The file of the syntax being bound: of the body, or of the declaration whose initial value or default value is being bound
    public SyntaxFile? File;
    // While a default value of a parameter is bound where a call leaves it out: the position of the call, which every node of the value has
    // (the value is written in the declaration of the parameter, which may be in another file). BoundPos.None otherwise
    public int Fixed = BoundPos.None;
    // The static fields and properties the initial value being bound names (null: not an initial value)
    public List<Symbol>? Reads;
    // How deep the expression being bound is nested in the expressions around it
    public int ExprDepth;
    // Binding a lambda to find what it returns: what it binds is dropped
    public bool Trial;

    public BinderState(Compilation c, Declarer d, Binder decls)
    {
        C = c;
        D = d;
        Decls = decls;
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
        Checks = new SubsetChecks(this);
    }

    public void Error(string code, string message, Syntax at) => C.Error(code, message, File!, at);

    // ---- Positions ----

    // The position of a syntax node of the body being bound, relative to its anchor
    public int Pos(Syntax node) => Fixed != BoundPos.None ? Fixed : File!.Pos(node) - Anchor;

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
        C.HostUses.Add(new HostUse(File!.Source, File.Pos(at), ExprDepth + deeper, sym, sym == null ? type : null));
    }

    // A static field or property the initial value being bound names
    public void Read(Symbol s)
    {
        if (Reads == null || Trial) return;
        if (s.Owner != null && (s.Kind == SymKind.Field || s.Kind == SymKind.Property) && (s.IsStatic || s.IsConst)) Reads.Add(s);
    }

    // ---- Refusals ----

    // The body being bound has something the bound tree has no node for (Semantic: no lowering of it is implemented). The first one of each statement of the body is kept, with where it is written
    public void Refuse(string what)
    {
        if (!RefusedHere && At != null)
        {
            if (Refused == null) Refused = new List<BodyRefusal>();
            var statement = Statement ?? At;
            var statementFile = Statement != null ? StatementFile! : File!;
            Refused.Add(new BodyRefusal(Diagnostic.Of(Refusal.Syntax(what, Reason.Semantic), File!.Source, File.Pos(At)), statementFile.Source, statementFile.Pos(statement), statementFile.End(statement)));
        }
        RefusedHere = true;
        Refusals++;
    }

    public void Refuse(string what, Syntax at)
    {
        var outer = At;
        At = at;
        Refuse(what);
        At = outer;
    }

    // The body has something the bound tree has no node for because of an error reported already (C#'s error, or a refusal where the syntax was read or a type resolved):
    // the body has no tree, and nothing more is said of it in its statement. Without an error that stops every output reported first, what has no node is refused
    public void Fail(string what)
    {
        if (!C.Diags.StopsEveryOutput())
        {
            Refuse(what);
            return;
        }
        RefusedHere = true;
        Refusals++;
    }

    // Refuses what has no bound node, unless it is so because about is or has an error type: then the error that made it so was reported
    public void Refuse(string what, TypeSym about)
    {
        if (about.ContainsError()) Fail(what);
        else Refuse(what);
    }

    // Drops what was refused since the body had count refusals, here said whether its statement had one, and Refusals was refusals:
    // what was bound since is not part of the body (a trial, the argument of nameof, the constant of a pattern)
    public void DropRefusals(int count, bool here, int refusals)
    {
        if (Refused != null)
        {
            while (Refused.Count > count) Refused.RemoveAt(Refused.Count - 1);
        }
        RefusedHere = here;
        Refusals = refusals;
    }

    public int RefusedCount => Refused != null ? Refused.Count : 0;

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

    // Declares the local l that the syntax at declares
    public void Declare(Syntax at, LocalSym l)
    {
        // LocalNames names the locals of parameters, declarators, foreach variables and pattern designations (the target of a foreach deconstruction keeps its name)
        bool pattern = at is DeclPatternSyntax || at is VarPatternSyntax || at is PropertyPatternSyntax;
        if (pattern || at is ParamSyntax || at is VarDeclaratorSyntax || at is ForeachSyntax) DeclarationsIn(File!)[at.First] = l;
        if (pattern) PatternsIn(File!).Add(at.First);
        DeclareLocal(l, at);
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

    public void DeclareLocal(LocalSym l, Syntax at)
    {
        if (Checks.Checking(at)) Checks.DoubleLocal(l, at);
        if (l.Name == "_") return;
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
