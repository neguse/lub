using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// The member of a value a deconstruction reads (an element of a tuple, a positional member of a record), with the type it has in that value
public sealed class BoundPart
{
    public Symbol Sym;
    public TypeSym Type;

    public BoundPart(Symbol sym, TypeSym type)
    {
        Sym = sym;
        Type = type;
    }
}

// A target of a deconstruction, bound: a discard, a variable it declares (Local), a place (Place), or a list of targets (Items).
// First and End are the temporaries binding it made
sealed class DeconstructTarget
{
    public Syntax Syntax;
    public bool Discard;
    public LocalSym? Local;
    public Operand Place;
    public List<DeconstructTarget>? Items;
    public TypeSym? Type;
    public int First;
    public int End;

    public DeconstructTarget(Syntax syntax)
    {
        Syntax = syntax;
    }
}

// Statements. A block is its statements in a scope of locals (the scope is in the names of the locals, so the statements of a nested block follow those around it);
// a statement that declares a local in an expression (`out var x`, the variable of a pattern) has the declaration before it.
// A loop is the node that says how it runs: a counting loop where the for is one, a foreach over its collection, and else a while.
public sealed class StatementBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly TypeNames _names;

    public StatementBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    /// <summary>`{ ... }` の block を、それ自身の scope で bind する。</summary>
    public BoundBlock Block(BlockSyntax b)
    {
        var stats = new List<BoundStat>();
        _b.PushScope();
        if (b.Stmts != null)
        {
            DeclareRefusedFunctions(b.Stmts);
            foreach (var st in b.Stmts) Statement(st, stats);
        }
        _b.PopScope();
        return new BoundBlock(stats);
    }

    /// <summary>block の文 statements のうち、文の表が断る local function の名前を、block 全体で見える ErrorType の local として宣言する。
    /// その名前を使う所は、断った宣言が理由で bind できないので、何も報告しない。</summary>
    public void DeclareRefusedFunctions(List<StmtSyntax> statements)
    {
        foreach (var s in statements)
        {
            if (s is LocalFunctionSyntax local) _b.DeclareLocal(new LocalSym(local.Function.Name, TypeSym.ErrorType), s, true);
        }
    }

    // An embedded statement (the body of an if or of a loop) has its own scope
    private BoundBlock Embedded(StmtSyntax s)
    {
        if (s is BlockSyntax block) return Block(block);
        var stats = new List<BoundStat>();
        _b.PushScope();
        Statement(s, stats);
        _b.PopScope();
        return new BoundBlock(stats);
    }

    /// <summary>文 s を bind し、その node を acc に足す。式の中で宣言した local は、文の前に宣言する。</summary>
    public void Statement(StmtSyntax s, List<BoundStat> acc)
    {
        var at = _b.At;
        int start = _b.NodeStart;
        int refusals = _b.Refusals;
        int excluded = _b.Excluded;
        _b.At = s;
        _b.NodeStart = _b.Failed;
        // A block is its statements: each one declares its own locals before itself
        if (s is BlockSyntax block)
        {
            _b.PushScope();
            if (block.Stmts != null)
            {
                DeclareRefusedFunctions(block.Stmts);
                foreach (var st in block.Stmts) Statement(st, acc);
            }
            _b.PopScope();
            Done(start, refusals, excluded, at);
            return;
        }
        var outer = _b.Declared;
        _b.Declared = null;
        int first = acc.Count;
        StatementAt(s, acc);
        if (_b.Declared != null)
        {
            for (int i = 0; i < _b.Declared.Count; i++) acc.Insert(first + i, _b.Declared[i]);
        }
        _b.Declared = outer;
        Done(start, refusals, excluded, at);
    }

    // A statement is bound: what has no node in it is no operand of the statement around it (a body of a statement), so that statement still refuses what it refuses
    private void Done(int start, int refusals, int excluded, Syntax? at)
    {
        _b.Excluded = excluded + (_b.Refusals - refusals);
        _b.NodeStart = start;
        _b.At = at;
    }

    /// <summary>表に行の無い関数 (local function、匿名 method) の body を、報告するもののために bind する。type parameter typeParams と parameter ps (型を書かないものは ErrorType)、
    /// 戻り値の型 ret (null: ErrorType) を持つ。bind したものは捨てる。</summary>
    public void RefusedFunction(List<TypeParamSyntax>? typeParams, List<ParamSyntax>? ps, TypeSyntax? ret, BlockSyntax? block, ExprSyntax? arrow)
    {
        var saveLocals = _b.Locals;
        var saveReturn = _b.ReturnType;
        var saveScope = _b.Scope;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.Locals = new LocalScope(_b.Locals);
        // Names inside a local function can hide outer locals, as in lambdas (C# 8)
        _b.Locals.IsLambda = true;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        if (typeParams != null && _b.Scope != null)
        {
            var tps = new List<string>();
            if (_b.Scope.MethodTypeParams != null)
            {
                foreach (var t in _b.Scope.MethodTypeParams) tps.Add(t);
            }
            foreach (var tp in typeParams) tps.Add(tp.Name);
            _b.Scope = _b.Scope.WithMethodTypeParams(tps);
        }
        if (ps != null)
        {
            foreach (var p in ps)
            {
                var pt = p.Type != null ? _names.ResolveParamType(p.Type, _b.Scope!) : TypeSym.ErrorType;
                var ls = new LocalSym(p.Name, pt);
                ls.IsParam = true;
                _b.Declare(p, ls, true);
            }
        }
        var returns = ret != null ? _names.ResolveReturnType(ret, _b.Scope!) : TypeSym.ErrorType;
        _b.ReturnType = returns;
        // What the body is bound to is dropped: what declares the function has no bound tree
        var stats = new List<BoundStat>();
        if (block != null) Block(block);
        else if (arrow != null)
        {
            if (returns.Kind == TypeKind.Void) _b.Exprs.ExprStatement(arrow, BoundPos.None, stats);
            else _b.Exprs.Check(arrow, returns);
        }
        _b.Locals = saveLocals;
        _b.ReturnType = saveReturn;
        _b.Scope = saveScope;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
    }

    private void StatementAt(StmtSyntax s, List<BoundStat> acc)
    {
        var origin = _b.Pos(s);
        switch (s)
        {
            case EmptySyntax:
                return;
            // Semantic: IL has only structured jumps. The label has no row, and the statement it labels is in the tree
            case LabeledSyntax labeled:
                if (_b.Refusable) _b.RefuseRow(Refusal.Syntax("LabeledStatement", Reason.Semantic), s);
                Statement(labeled.Stmt, acc);
                return;
            case LocalDeclSyntax local:
                LocalDecl(local, origin, acc, true);
                return;
            case DeconstructSyntax deconstruct:
                Deconstruct(deconstruct, deconstruct.Value!, origin, acc);
                return;
            case ExprStmtSyntax statement:
                _b.Exprs.ExprStatement(statement.Expr, origin, acc);
                return;
            case IfSyntax branch:
                {
                    var cond = _b.Exprs.Check(branch.Cond, TypeSym.BoolType);
                    var then = Embedded(branch.Then);
                    BoundBlock? otherwise = null;
                    if (branch.Else != null) otherwise = Embedded(branch.Else);
                    acc.Add(new BoundIf(_b.Val(cond, branch.Cond), then, otherwise, origin));
                    return;
                }
            case WhileSyntax loop:
                {
                    var saveBreak = _b.BreakTarget;
                    var saveContinue = _b.ContinueTarget;
                    _b.BreakTarget = JumpTarget.Here;
                    _b.ContinueTarget = JumpTarget.Here;
                    _b.PushScope();
                    var cond = _b.Exprs.Check(loop.Cond, TypeSym.BoolType);
                    _b.Depth++;
                    var body = Embedded(loop.Body);
                    _b.Depth--;
                    _b.PopScope();
                    _b.BreakTarget = saveBreak;
                    _b.ContinueTarget = saveContinue;
                    acc.Add(new BoundWhile(_b.Val(cond, loop.Cond), body, null, origin));
                    return;
                }
            case DoSyntax doLoop:
                {
                    var saveBreak = _b.BreakTarget;
                    var saveContinue = _b.ContinueTarget;
                    _b.BreakTarget = JumpTarget.Here;
                    _b.ContinueTarget = JumpTarget.Here;
                    // The body is nested in the scope of the condition's variables, as in while
                    _b.PushScope();
                    _b.Depth++;
                    var body = Embedded(doLoop.Body);
                    _b.Depth--;
                    var cond = _b.Exprs.Check(doLoop.Cond, TypeSym.BoolType);
                    _b.PopScope();
                    _b.BreakTarget = saveBreak;
                    _b.ContinueTarget = saveContinue;
                    var test = _b.Val(cond, doLoop.Cond);
                    if (test.Type.Kind != TypeKind.Bool)
                    {
                        _b.Refuse("do while on " + test.Type.Name);
                        return;
                    }
                    acc.Add(new BoundDoWhile(body, test, origin));
                    return;
                }
            case ForSyntax forLoop:
                For(forLoop, origin, acc);
                return;
            case ForeachSyntax each:
                if (each.Await) AwaitForeach(each);
                else Foreach(each, origin, acc);
                return;
            case BreakSyntax:
                CheckJumpTarget(_b.BreakTarget, s);
                acc.Add(new BoundBreak(origin));
                return;
            case ContinueSyntax:
                CheckJumpTarget(_b.ContinueTarget, s);
                acc.Add(new BoundContinue(origin));
                return;
            case ReturnSyntax ret:
                Return(ret, origin, acc);
                return;
            case SwitchSyntax choice:
                Switch(choice, origin, acc);
                return;
        }
        if (RefusedStatement(s)) return;
        Error("CS1002", "Unexpected statement", s);
        _b.Refuse("statement " + SyntaxNodes.Name(s));
    }

    // ---- The statements the table has no row for ----

    // A statement the table has no row for is refused where it is written, and the body has no tree. What it declares is declared,
    // and the statements and expressions inside it bind for what they report, as C# binds them (their nodes are dropped)
    private bool RefusedStatement(StmtSyntax s)
    {
        switch (s)
        {
            case LocalFunctionSyntax local:
                Refuse(s, "LocalFunctionStatement", Reason.Semantic);
                var fn = local.Function;
                RefusedFunction(fn.TypeParams, fn.Params, fn.Return, fn.Body != null ? fn.Body.Block : null, fn.Body != null ? fn.Body.Arrow : null);
                return true;
            case GotoSyntax jump:
                Refuse(s, "GotoStatement", Reason.Semantic);
                if (jump.Case != null) _b.Exprs.Synthesize(jump.Case);
                return true;
            case ThrowSyntax thrown:
                // Runtime: no exceptions (where .NET throws, the program faults)
                Refuse(s, "ThrowStatement", Reason.Runtime);
                if (thrown.Value != null) _b.Exprs.Synthesize(thrown.Value);
                return true;
            case TrySyntax attempt:
                Refuse(s, "TryStatement", Reason.Runtime);
                Block(attempt.Block);
                if (attempt.Catches != null)
                {
                    foreach (var c in attempt.Catches)
                    {
                        _b.PushScope();
                        var caught = c.Type != null ? _names.ResolveType(c.Type, _b.Scope!) : TypeSym.ErrorType;
                        if (c.Name != "") _b.DeclareLocal(new LocalSym(c.Name, caught), c, true);
                        if (c.Filter != null) _b.Exprs.Check(c.Filter, TypeSym.BoolType);
                        Block(c.Block);
                        _b.PopScope();
                    }
                }
                if (attempt.Finally != null) Block(attempt.Finally);
                return true;
            case LockSyntax locked:
                // Runtime: one thread, no monitors
                Refuse(s, "LockStatement", Reason.Runtime);
                _b.Exprs.Synthesize(locked.Value);
                Embedded(locked.Body);
                return true;
            case UsingStmtSyntax used:
                // Runtime: no tasks for `await using`. Semantic: no disposal
                if (used.Await) Refuse(s, "AwaitExpression", Reason.Runtime);
                else Refuse(s, used.Body != null ? "UsingStatement" : "UsingDeclaration", Reason.Semantic);
                // The variables of a using declaration are those of the block it is in, and those of a using statement of its body
                if (used.Body != null) _b.PushScope();
                if (used.Decl != null) LocalDecl(used.Decl, _b.Pos(used.Decl), new List<BoundStat>(), true);
                if (used.Value != null) _b.Exprs.Synthesize(used.Value);
                if (used.Body != null)
                {
                    Embedded(used.Body);
                    _b.PopScope();
                }
                return true;
            case FixedSyntax pinned:
                // Runtime: no pointers
                Refuse(s, "FixedStatement", Reason.Runtime);
                _b.PushScope();
                LocalDecl(pinned.Decl, _b.Pos(pinned.Decl), new List<BoundStat>(), true);
                Embedded(pinned.Body);
                _b.PopScope();
                return true;
            case UnsafeSyntax block:
                Refuse(s, "UnsafeStatement", Reason.Runtime);
                Block(block.Block);
                return true;
            case CheckedBlockSyntax context:
                {
                    // Semantic: only checked(e) is implemented
                    Refuse(s, context.Checked ? "CheckedStatement" : "UncheckedStatement", Reason.Semantic);
                    bool saveUnchecked = _b.Unchecked;
                    bool saveChecked = _b.CheckedOps;
                    _b.Unchecked = !context.Checked;
                    _b.CheckedOps = context.Checked;
                    Block(context.Block);
                    _b.Unchecked = saveUnchecked;
                    _b.CheckedOps = saveChecked;
                    return true;
                }
            case YieldSyntax yield:
                // Semantic: no iterators
                Refuse(s, yield.Break ? "YieldBreakStatement" : "YieldReturnStatement", Reason.Semantic);
                if (yield.Value != null) _b.Exprs.Synthesize(yield.Value);
                return true;
        }
        return false;
    }

    private void Refuse(StmtSyntax s, string what, Reason reason) => _b.RefuseForm(s, what, reason);

    // `await foreach`, which the table has no row for (Runtime: no tasks): its variables are of an error type, and its body binds for what it reports
    private void AwaitForeach(ForeachSyntax each)
    {
        Refuse(each, "AwaitExpression", Reason.Runtime);
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.BreakTarget = JumpTarget.Here;
        _b.ContinueTarget = JumpTarget.Here;
        _b.PushScope();
        if (each.Targets != null)
        {
            foreach (var t in each.Targets) _b.DeclareLocal(new LocalSym(t.Name, TypeSym.ErrorType), t, true);
        }
        else _b.DeclareLocal(new LocalSym(each.Name, TypeSym.ErrorType), each, true);
        Embedded(each.Body);
        _b.PopScope();
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
    }

    private void CheckJumpTarget(JumpTarget target, Syntax s)
    {
        if (target == JumpTarget.None) Error("CS0139", "No enclosing loop out of which to break or continue", s);
        else if (target == JumpTarget.OutsideLambda) Error("CS1632", "Control cannot leave the body of an anonymous method or lambda expression", s);
    }

    private void Return(ReturnSyntax s, int origin, List<BoundStat> acc)
    {
        Operand value = new Operand();
        var lambda = _b.Lambda;
        if (lambda != null)
        {
            if (lambda.Infer)
            {
                if (s.Value != null) value = _b.Exprs.Synthesize(s.Value);
                lambda.Returns.Add(s.Value != null ? value.Type : null);
            }
            else if (s.Value == null)
            {
            }
            else if (lambda.Ret == null || lambda.Ret.Kind == TypeKind.Void)
            {
                _b.Exprs.CheckStatementExpression(s.Value);
                value = _b.Exprs.Synthesize(s.Value);
            }
            else value = _b.Exprs.Check(s.Value, lambda.Ret);
        }
        else if (s.Value == null)
        {
            if (_b.ReturnType.Kind != TypeKind.Void) Error("CS0126", "An object of a type convertible to '" + _b.ReturnType.Display() + "' is required", s);
        }
        else if (_b.ReturnType.Kind == TypeKind.Void)
        {
            Error("CS0127", "Since the method returns void, a return keyword must not be followed by an object expression", s);
            value = _b.Exprs.Synthesize(s.Value);
        }
        else value = _b.Exprs.Check(s.Value, _b.ReturnType);
        acc.Add(new BoundReturn(s.Value != null ? _b.Val(value, s.Value) : null, origin));
    }

    // A type written as the bare name `var`
    private static bool IsVarName(TypeSyntax? t) => t is TypeNameSyntax name && name.Name == "var" && name.Args == null && name.Qualifier == null;

    // display: the type the declaration shows is the type as written (a `var` of a reference type has the annotation of its context); a for shows the type of the local
    private void LocalDecl(LocalDeclSyntax s, int origin, List<BoundStat> acc, bool display)
    {
        // `ref var x` and `scoped var x` are refused where `ref` and `scoped` are written, and the local is of the type the rest of it gives
        var written = _names.Unwrapped(s.Type, _b.File!);
        bool isVar = IsVarName(written) && _names.LookupTypeByName("var", 0, _b.Scope!) == null;
        TypeSym? declared = isVar ? null : _names.ResolveType(written, _b.Scope!);
        if (s.Const && isVar) Error("CS0822", "Implicitly-typed variables cannot be constant", s.Type);
        else if (s.Const && declared != null && !declared.CanBeConst)
            Error("CS0283", "The type '" + declared.Display() + "' cannot be declared const", s.Type);
        foreach (var v in s.Vars)
        {
            TypeSym t;
            Operand init = new Operand();
            if (declared == null)
            {
                if (v.Init == null)
                {
                    Error("CS0818", "Implicitly-typed variables must be initialized", v);
                    t = TypeSym.ErrorType;
                }
                else
                {
                    if (v.Init is ArrayInitSyntax elements)
                    {
                        Error("CS0820", "Cannot initialize an implicitly-typed variable with an array initializer", v);
                        init = _b.News.ArrayInitializer(elements, TypeSym.ErrorType);
                    }
                    else init = _b.Exprs.Synthesize(v.Init);
                    t = init.Type;
                    if (t.Kind == TypeKind.Null || t.Kind == TypeKind.Lambda || t.Kind == TypeKind.MethodGroup || t.Kind == TypeKind.Void)
                    {
                        Error("CS0815", "Cannot assign " + t.Display() + " to an implicitly-typed variable", v);
                        t = TypeSym.ErrorType;
                    }
                    if (t.Kind == TypeKind.StaticRef)
                    {
                        Error("CS0119", "'" + t.Name + "' is a type, which is not valid in the given context", v);
                        t = TypeSym.ErrorType;
                    }
                }
            }
            else
            {
                t = declared;
                if (v.Init != null) init = _b.News.InitialValue(v.Init, t);
            }
            var l = new LocalSym(v.Name, t);
            if (s.Const)
            {
                l.IsConst = true;
                if (v.Init == null) Error("CS0145", "A const field requires a value to be provided", v);
                else if (init.Const != null) l.ConstVal = init.Const;
                // A value that is an error (one the parser could not read included) was reported where it is, and is no value to require constant
                else if (t.Kind != TypeKind.Double && !t.IsError && t.CanBeConst && !IsError(init)) Error("CS0133", "The expression being assigned to '" + v.Name + "' must be constant", v);
            }
            if (v.Init == null && !l.IsConst) BinderState.Track(l);
            // The declarator is written before its initializer
            _b.Declare(v, l, !isVar);
            if (!IsPlain(l.Type))
            {
                _b.Refuse("local of type " + l.Type.Name, l.Type);
                continue;
            }
            acc.Add(new BoundLocalDecl(l, v.Init != null ? _b.Val(init, v.Init) : null, display ? LocalDisplayType(s, l.Type) : l.Type, origin));
        }
    }

    private static bool IsError(Operand value) => value.IsBound && value.Type.IsError;

    // A reference-type local declared with var gets a nullable annotation in a #nullable enable context (as Roslyn displays it)
    private TypeSym LocalDisplayType(LocalDeclSyntax decl, TypeSym t)
    {
        if (!IsVarName(decl.Type)) return t;
        // A var in a disabled context has no annotation (the annotation of the initializer's type is dropped too)
        if (!_b.File!.NullableEnabled) return t.WithoutAnnotation();
        if (t.Annotated) return t;
        if (t.IsValueType && !(t.Kind == TypeKind.TypeParam && !t.IsStructParam) || t.IsError || t.Kind == TypeKind.Null) return t;
        return t.WithAnnotation();
    }

    // ---- Deconstruction ----
    // `(a, b[i], var c) = value`: C# evaluates the operands of the places on the left, then the right side, then writes the places from left to right

    // The number of targets of a list of deconstruction targets
    private static int TargetCount(Syntax list) => list is DeconstructSyntax d && d.Targets != null ? d.Targets.Count : 0;

    // Whether a list of deconstruction targets has an expression the parser kept nothing of, as the missing one of `(a, b,)`: the list has no count to check (CallBinder.HasErrorArg)
    private static bool HasErrorTarget(Syntax list)
    {
        if (!(list is DeconstructSyntax d) || d.Targets == null) return false;
        foreach (var t in d.Targets)
        {
            if (t is MissingSyntax) return true;
        }
        return false;
    }

    // Type of a deconstruction target (the declared type for a declaration, null for anything else)
    private TypeSym? TargetType(Syntax t)
    {
        if (t is DeclPatternSyntax decl)
        {
            if (IsVarName(decl.Type)) return null;
            return _names.ResolveType(decl.Type, _b.Scope!);
        }
        return null;
    }

    // (a, var b, (c, d)) = value
    private void Deconstruct(DeconstructSyntax targets, ExprSyntax right, int origin, List<BoundStat> acc)
    {
        int first = _b.Temps.Count;
        int count = TargetCount(targets);
        // Value: if it is a tuple expression, convert each element to the deconstruction target's type
        List<Operand>? elements = null;
        List<int>? elementTemps = null;
        Operand whole = new Operand();
        TypeSym vt;
        // A tuple written on the right (also in parentheses) gives each target its own element
        var written = right;
        while (written is ParenSyntax paren) written = paren.Inner;
        TupleSyntax? tuple = written is TupleSyntax writtenTuple ? writtenTuple : null;
        if (tuple != null)
        {
            TypeSym? expected = null;
            if (right is TupleSyntax rightTuple && rightTuple.Elems.Count == count)
            {
                var all = new List<TypeSym>();
                bool allKnown = true;
                for (int i = 0; i < count; i++)
                {
                    var tt = TargetType(targets.Targets![i]);
                    if (tt == null) allKnown = false;
                    all.Add(tt ?? TypeSym.ErrorType);
                }
                if (allKnown) expected = _c.Interner.Tuple(all, null);
            }
            elements = new List<Operand>();
            elementTemps = new List<int>();
            vt = _b.Exprs.TupleElements(tuple, expected, elements, elementTemps);
            if (expected == null && _b.Refusable) _b.RefuseDouble(tuple, vt, null, null);
        }
        else
        {
            whole = _b.Exprs.Synthesize(right);
            vt = whole.Type;
        }
        int afterValue = _b.Temps.Count;
        List<TypeSym>? elems = null;
        if (vt.Kind == TypeKind.Tuple) elems = vt.Args;
        else if (vt.Decl != null && vt.Decl.RecordParams != null)
        {
            elems = new List<TypeSym>();
            foreach (var p in vt.Decl.RecordParams) elems.Add(p.Type.Subst(vt.Args, null));
        }
        else if (!vt.IsError) _b.RefuseRow(Refusal.Syntax("deconstruction of " + vt.Display(), Reason.Semantic), targets);
        if (elems != null && elems.Count != count && !HasErrorTarget(targets)) Error("CS8132", "Cannot deconstruct into " + count + " variables", targets);
        if (_b.Refusable) _b.RefuseDouble(targets, vt, null, null);
        var bound = new DeconstructTarget(targets);
        bound.Items = new List<DeconstructTarget>();
        for (int i = 0; i < count; i++) bound.Items.Add(Target(targets.Targets![i], elems != null && i < elems.Count ? elems[i] : TypeSym.ErrorType));
        // The places, the statements that evaluate the right side into temporaries, and the value each place takes
        var places = new List<Place>();
        var values = new List<BoundExpr>();
        var before = new List<BoundStat>();
        var order = new List<int>();
        bool ok;
        if (elements != null) ok = IntoTuple(bound, tuple!, elements, elementTemps!, places, values, before, acc, order, origin);
        else
        {
            order.Add(order.Count);
            order.Add(first);
            order.Add(afterValue);
            int held = _b.Temps.Count;
            var holder = _b.Temp(_b.Val(whole, right), before);
            Note(order, held);
            ok = FromValue(bound, holder, places, values, before, acc, order, origin);
        }
        if (!ok) return;
        _b.OrderTemps(order);
        acc.Add(new BoundDeconstruct(places, new BoundBlock(before), values, origin));
    }

    // The temporaries made since there were first of them are the next ones in the order of evaluation
    private void Note(List<int> order, int first)
    {
        if (_b.Temps.Count == first) return;
        order.Add(order.Count);
        order.Add(first);
        order.Add(_b.Temps.Count);
    }

    private static void NoteSlice(List<int> order, int first, int end)
    {
        if (end == first) return;
        order.Add(order.Count);
        order.Add(first);
        order.Add(end);
    }

    private DeconstructTarget Target(Syntax tgt, TypeSym et)
    {
        var bound = new DeconstructTarget(tgt);
        bound.First = _b.Temps.Count;
        bound.End = bound.First;
        switch (tgt)
        {
            case DiscardPatternSyntax:
                bound.Discard = true;
                bound.Type = et;
                if (_b.Refusable) _b.RefuseDouble(tgt, et, null, null);
                return bound;
            case DeclPatternSyntax decl:
                {
                    bool isVar = IsVarName(decl.Type);
                    var lt = isVar ? et : _names.ResolveType(decl.Type, _b.Scope!);
                    if (!isVar && !_b.Conv.IsImplicitlyConvertible(et, lt)) NoConversion(et, lt, tgt);
                    var l = new LocalSym(decl.Name, lt);
                    _b.Declare(tgt, l, !isVar);
                    bound.Local = l;
                    bound.Type = lt;
                    return bound;
                }
            case DeconstructSyntax nested:
                {
                    // Nested: deconstruct the value's element further
                    int count = TargetCount(nested);
                    bound.Items = new List<DeconstructTarget>();
                    if (et.Kind != TypeKind.Tuple || et.Args!.Count != count)
                    {
                        if (!et.IsError && !HasErrorTarget(nested)) _b.RefuseRow(Refusal.Syntax("nested deconstruction of " + et.Display(), Reason.Semantic), tgt);
                        return bound;
                    }
                    bound.Type = et;
                    if (_b.Refusable) _b.RefuseDouble(tgt, et, null, null);
                    for (int i = 0; i < count; i++) bound.Items.Add(Target(nested.Targets![i], et.Args[i]));
                    return bound;
                }
        }
        // Any other target is an expression
        bound.Place = _b.Lvalues.Target((ExprSyntax)tgt);
        bound.End = _b.Temps.Count;
        if (!_b.Conv.IsImplicitlyConvertible(et, bound.Place.Type)) NoConversion(et, bound.Place.Type, tgt);
        return bound;
    }

    // A value of the type from that does not convert implicitly to the type to of where it goes (at). A conversion a refused declaration can give
    // has no node, and is not reported (the declaration was)
    private void NoConversion(TypeSym from, TypeSym to, Syntax at)
    {
        if (TypeFacts.ConvertsThroughRefused(from, to)) _b.Fail("conversion from " + from.Name + " to " + to.Name);
        else Error("CS0029", "Cannot implicitly convert type '" + from.Display() + "' to '" + to.Display() + "'", at);
    }

    // A tuple written on the right gives each target its own element
    private bool IntoTuple(DeconstructTarget list, TupleSyntax right, List<Operand> elements, List<int> elementTemps, List<Place> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, int origin)
    {
        int n = list.Items!.Count;
        if (elements.Count != n || TargetCount(list.Syntax) != n)
        {
            // A list with a target the parser kept nothing of (`(a, b,)`) has no count to check: the parser reported it
            if (HasErrorTarget(list.Syntax)) _b.Fail("deconstruction of a list of targets the parser kept nothing of");
            else _b.Refuse("deconstruction of a tuple of another size");
            return false;
        }
        for (int i = 0; i < n; i++)
        {
            var t = list.Items[i];
            var rhs = right.Elems[i];
            while (rhs is ParenSyntax paren) rhs = paren.Inner;
            if (t.Items != null)
            {
                NoteSlice(order, elementTemps[2 * i], elementTemps[2 * i + 1]);
                if (!IntoOne(t, _b.Val(elements[i], rhs), places, values, before, decls, order, origin)) return false;
                continue;
            }
            var place = Place(t, decls, order, origin);
            if (place == null) return false;
            NoteSlice(order, elementTemps[2 * i], elementTemps[2 * i + 1]);
            if (!Assign(place, _b.Calls.Given(elements[i], rhs, place.Type), places, values, before, order, origin)) return false;
        }
        return true;
    }

    // One target takes a value that is evaluated already
    private bool IntoOne(DeconstructTarget t, BoundExpr value, List<Place> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, int origin)
    {
        if (t.Items != null)
        {
            // A tuple written as an element gives each target of the nested list its own element
            if (value is BoundTuple inner)
            {
                if (inner.Items.Count != t.Items.Count || TargetCount(t.Syntax) != t.Items.Count)
                {
                    if (HasErrorTarget(t.Syntax)) _b.Fail("deconstruction of a list of targets the parser kept nothing of");
                    else _b.Refuse("deconstruction of a tuple of another size");
                    return false;
                }
                for (int k = 0; k < inner.Items.Count; k++)
                {
                    if (!IntoOne(t.Items[k], inner.Items[k], places, values, before, decls, order, origin)) return false;
                }
                return true;
            }
            int held = _b.Temps.Count;
            var holder = _b.Temp(value, before);
            Note(order, held);
            return FromValue(t, holder, places, values, before, decls, order, origin);
        }
        var place = Place(t, decls, order, origin);
        if (place == null) return false;
        return Assign(place, value, places, values, before, order, origin);
    }

    // The value given for a place is evaluated into a temporary, and the place takes it converted to its type
    private bool Assign(Place place, BoundExpr value, List<Place> places, List<BoundExpr> values, List<BoundStat> before, List<int> order, int origin)
    {
        int first = _b.Temps.Count;
        var held = _b.Temp(value, before);
        Note(order, first);
        if (place is DiscardPlace) return true;
        var converted = Conversions.ForPlace(held, place.Type, origin);
        if (converted == null)
        {
            _b.Refuse("deconstruction of " + value.Type.Name + " for " + place.Type.Name);
            return false;
        }
        places.Add(place);
        values.Add(converted);
        return true;
    }

    // The members of a value held in a temporary go to the targets of a list
    private bool FromValue(DeconstructTarget list, BoundExpr holder, List<Place> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, int origin)
    {
        int n = TargetCount(list.Syntax);
        var members = MembersOf(holder.Type, n);
        if (members == null || members.Count != n || list.Items!.Count != n)
        {
            _b.Refuse("deconstruction of " + holder.Type.Name);
            return false;
        }
        for (int i = 0; i < n; i++)
        {
            var t = list.Items[i];
            BoundExpr member = _b.Lvalues.Field(holder, members[i].Sym, members[i].Type, origin);
            if (t.Items != null)
            {
                int first = _b.Temps.Count;
                var inner = _b.Temp(member, before);
                Note(order, first);
                if (!FromValue(t, inner, places, values, before, decls, order, origin)) return false;
                continue;
            }
            var place = Place(t, decls, order, origin);
            if (place == null) return false;
            if (place is DiscardPlace) continue;
            var converted = Conversions.ForPlace(member, place.Type, origin);
            if (converted == null)
            {
                _b.Refuse("deconstruction of " + member.Type.Name + " for " + place.Type.Name);
                return false;
            }
            places.Add(place);
            values.Add(converted);
        }
        return true;
    }

    // A target that is not a list: a variable it declares (declared in decls), a discard, or a place
    private Place? Place(DeconstructTarget t, List<BoundStat> decls, List<int> order, int origin)
    {
        if (t.Discard) return _b.Lvalues.Discard(t.Type != null && IsPlain(t.Type) ? t.Type : TypeSym.ObjectType, origin);
        if (t.Local != null)
        {
            if (!IsPlain(t.Local.Type))
            {
                _b.Refuse("deconstruction declaration");
                return null;
            }
            decls.Add(new BoundLocalDecl(t.Local, null, t.Local.Type, origin));
            return _b.Lvalues.Local(t.Local, t.Local.Type, origin);
        }
        NoteSlice(order, t.First, t.End);
        return _b.Lvalues.Place(t.Place, (ExprSyntax)t.Syntax);
    }

    // The first count members a deconstruction reads from a value of this type, or null when the type has none
    private static List<BoundPart>? MembersOf(TypeSym type, int count)
    {
        var r = new List<BoundPart>();
        if (type.Kind == TypeKind.Tuple)
        {
            if (type.Args == null || type.Args.Count != count) return null;
            for (int i = 0; i < count; i++) r.Add(new BoundPart(new Symbol(SymKind.Field, "Item" + (i + 1), type.Args[i]), type.Args[i]));
            return r;
        }
        if (type.Decl == null || !IsPlain(type)) return null;
        // A record: its positional members, which are its first public properties
        foreach (var m in type.Decl.Members)
        {
            if (r.Count == count) break;
            if (m.Kind != SymKind.Property || m.IsStatic) continue;
            if (m.IsDeclared && !m.IsPositional && (m.Modifiers & Mods.Public) == 0) continue;
            if (!IsStorage(m)) return null;
            r.Add(new BoundPart(m, type.Args != null && type.Args.Count > 0 ? m.Type.Subst(type.Args, null) : m.Type));
        }
        return r.Count == count ? r : null;
    }

    // ---- for ----

    // The initializers, the condition and the iterators are inside the loop, as its body is: a break or continue in a lambda there jumps out of the lambda.
    // `for (init; cond; step) body`: the init, then a while with the step, in a scope when the init declares
    private void For(ForSyntax s, int origin, List<BoundStat> acc)
    {
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.BreakTarget = JumpTarget.Here;
        _b.ContinueTarget = JumpTarget.Here;
        _b.PushScope();
        LocalDeclSyntax? declaration = null;
        if (s.Init != null && s.Init.Count == 1 && s.Init[0] is LocalDeclSyntax only) declaration = only;
        var loop = declaration != null ? new List<BoundStat>() : acc;
        if (s.Init != null)
        {
            foreach (var init in s.Init)
            {
                if (init is LocalDeclSyntax local)
                {
                    // More than one declaration is not a form of for the tree has
                    if (declaration == null)
                    {
                        LocalDecl(local, origin, new List<BoundStat>(), false);
                        _b.Refuse("expression statement LocalDecl", init);
                    }
                    else LocalDecl(local, origin, loop, false);
                }
                // The parser reads the initializers as one declaration or as statements of expressions
                else if (init is ExprStmtSyntax statement) _b.Exprs.ExprStatement(statement.Expr, origin, loop);
            }
        }
        Operand cond = new Operand();
        if (s.Cond != null) cond = _b.Exprs.Check(s.Cond, TypeSym.BoolType);
        _b.Depth++;
        var body = Embedded(s.Body);
        _b.Depth--;
        // The update expression runs after the body, so it is bound after the body.
        // Its variables are in a scope of their own that the body is not in
        var step = new List<BoundStat>();
        if (s.Updates != null)
        {
            _b.PushScope();
            foreach (var inc in s.Updates) _b.Exprs.ExprStatement(inc, origin, step);
            _b.PopScope();
        }
        _b.PopScope();
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        BoundExpr test = s.Cond != null ? _b.Val(cond, s.Cond) : new BoundConst(ConstValue.OfBool(true), TypeSym.BoolType, origin);
        loop.Add(new BoundWhile(test, body, new BoundBlock(step), origin));
        if (declaration != null) acc.Add(new BoundScope(new BoundBlock(loop), origin));
    }

    // ---- foreach ----

    private void Foreach(ForeachSyntax s, int origin, List<BoundStat> acc)
    {
        int first = _b.Temps.Count;
        var coll = _b.Exprs.Synthesize(s.Collection);
        var ct = coll.Type;
        TypeSym elem = TypeSym.ErrorType;
        // What the loop reads from: a List (also the runes of a string), an array (also the keys or the values of a Dictionary), a Dictionary, a HashSet, a Queue
        TypeKind over = TypeKind.Error;
        switch (ct.Kind)
        {
            case TypeKind.List:
                elem = ct.Elem;
                over = TypeKind.List;
                break;
            case TypeKind.Array:
                elem = ct.Elem;
                over = TypeKind.Array;
                break;
            case TypeKind.KeyCollection:
                elem = ct.Arg(0);
                over = TypeKind.Array;
                break;
            case TypeKind.ValueCollection:
                elem = ct.Arg(1);
                over = TypeKind.Array;
                break;
            case TypeKind.Dict:
                elem = _c.Interner.Generic2(TypeKind.KeyValuePair, "KeyValuePair", ct.Arg(0), ct.Arg(1));
                over = TypeKind.Dict;
                break;
            case TypeKind.HashSet:
                elem = ct.Elem;
                over = TypeKind.HashSet;
                break;
            case TypeKind.Queue:
                elem = ct.Elem;
                over = TypeKind.Queue;
                break;
            case TypeKind.String:
                _b.RefuseRow(Refusal.Api("string.GetEnumerator" + Lookup.StringApiHint("GetEnumerator"), Reason.Runtime), s.Collection);
                break;
            case TypeKind.Error:
                break;
            default:
                // The enumerator of a type with a refused base can be its base's: the loop has no node, and is not reported (the base was)
                if (TypeFacts.HasRefusedBase(ct)) _b.Fail("foreach over " + ct.Name);
                else Error("CS1579", "foreach statement cannot operate on variables of type '" + ct.Display() + "'", s.Collection);
                break;
        }
        int afterCollection = _b.Temps.Count;
        _b.PushScope();
        LocalSym? local = null;
        List<LocalSym>? parts = null;
        // The element converted to the type of the variable, and the unnamed local the element is in
        Operand converted = new Operand();
        LocalSym? item = null;
        if (s.Targets != null)
        {
            // foreach (var (k, v) in dict) and sequences of tuples
            bool tupleElems = elem.Kind == TypeKind.Tuple && ct.Kind != TypeKind.Dict;
            if (ct.Kind != TypeKind.Dict && !tupleElems) _b.RefuseRow(Refusal.Syntax("foreach deconstruction", Reason.Semantic), s);
            parts = new List<LocalSym>();
            for (int i = 0; i < s.Targets.Count; i++)
            {
                var nm = s.Targets[i];
                TypeSym lt;
                if (tupleElems)
                {
                    lt = i < elem.Args!.Count ? elem.Args[i] : TypeSym.ErrorType;
                    if (nm.Type != null)
                    {
                        var declared = _names.ResolveType(nm.Type, _b.Scope!);
                        if (!_b.Conv.IsImplicitlyConvertible(lt, declared)) NoConversion(lt, declared, nm);
                        lt = declared;
                    }
                }
                else lt = i == 0 && ct.Kind == TypeKind.Dict ? ct.Arg(0) : ct.Kind == TypeKind.Dict ? ct.Arg(1) : TypeSym.ErrorType;
                var l = new LocalSym(nm.Name, lt);
                _b.Declare(nm, l, BinderState.Typed(nm.Type));
                parts.Add(l);
            }
        }
        else
        {
            TypeSym vt = elem;
            if (!IsVarName(s.Type))
            {
                vt = _names.ResolveType(s.Type!, _b.Scope!);
                if (!_b.Conv.IsExplicitlyConvertible(elem, vt))
                {
                    // A conversion a refused declaration can give has no node, and is not reported (the declaration was)
                    if (TypeFacts.ConvertsThroughRefused(elem, vt)) _b.Fail("cast from " + elem.Name + " to " + vt.Name);
                    else Error("CS0030", "Cannot convert type '" + elem.Display() + "' to '" + vt.Display() + "'", s);
                }
                else if (elem.Canon != vt.Canon && !elem.IsError && !vt.IsError)
                {
                    // The value of the variable: a cast that explicitly converts the element to its type (the same conversion as C#'s foreach; checked with the same rules as a cast).
                    // The element is an unnamed local, a temporary of the body
                    item = new LocalSym("", elem);
                    item.IlName = Names.Temp("b" + _b.Temps.Count);
                    _b.Temps.Add(item);
                    // The element comes before what the collection needs
                    _b.SwapTemps(first, afterCollection, _b.Temps.Count);
                    // The element is written nowhere: the cast and its operand are where the foreach is
                    var read = new Operand(_b.Lvalues.Local(item, elem, _b.Pos(s)), elem, null);
                    converted = _b.Conv.Cast(s, read, s, vt, _b.Pos(s));
                    if (_b.Refusable) _b.Conv.RefuseCast(s, elem, vt, _b.Conv.ImplicitKind(null, elem, vt) >= 0 && elem.Canon != vt.Canon);
                }
            }
            local = new LocalSym(s.Name, vt);
            // The variable is written before the collection
            _b.Declare(s, local, BinderState.Typed(s.Type));
        }
        // The collection is outside the loop: only a break or continue in the body jumps to it
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.BreakTarget = JumpTarget.Here;
        _b.ContinueTarget = JumpTarget.Here;
        _b.Depth++;
        var body = Embedded(s.Body);
        _b.Depth--;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        _b.PopScope();
        if (parts != null && parts.Count > 0)
        {
            ForeachDeconstruct(s, coll, parts, body, origin, acc);
            return;
        }
        // `foreach (var r in s.EnumerateRunes())`: each character of the string
        if (coll.E is BoundRunes runes)
        {
            if (item != null || local == null || local.Type.Kind != TypeKind.Rune)
            {
                _b.Refuse("foreach over the runes of a string");
                return;
            }
            if (runes.Text.Type.Kind != TypeKind.String)
            {
                _b.Refuse("foreach over the runes of " + runes.Text.Type.Name);
                return;
            }
            acc.Add(new BoundForeach(local, runes.Text, body, origin));
            return;
        }
        if (item != null)
        {
            ForeachConverted(s, coll, item, converted, local!, body, origin, acc);
            return;
        }
        string what = "foreach over " + ct.Name;
        BoundExpr collection;
        if (TypeFacts.IsDictCollection(ct))
        {
            if (over != TypeKind.Array)
            {
                _b.Refuse(what);
                return;
            }
            collection = _b.Val(coll, s.Collection);
            if (collection.Type.Canon != ct.Canon)
            {
                _b.Refuse("foreach over " + collection.Type.Name);
                return;
            }
            if (local == null || local.IsConst || local.Type.Canon != (ct.Kind == TypeKind.KeyCollection ? ct.Arg(0) : ct.Arg(1)).Canon)
            {
                _b.Refuse("foreach variable");
                return;
            }
        }
        else
        {
            if (!IsCollection(ct))
            {
                _b.Refuse(what);
                return;
            }
            TypeSym element;
            if (ct.Kind == TypeKind.Dict && over == TypeKind.Dict)
            {
                // The binder gives the variable the type of a pair
                if (local == null || local.Type.Kind != TypeKind.KeyValuePair || !IsPlain(local.Type))
                {
                    _b.Refuse("foreach variable");
                    return;
                }
                element = local.Type;
                if (element.Arg(0).Canon != ct.Arg(0).Canon || element.Arg(1).Canon != ct.Arg(1).Canon)
                {
                    _b.Refuse("foreach variable");
                    return;
                }
            }
            else if (ct.Kind == over && (ct.Kind == TypeKind.List || ct.Kind == TypeKind.Array || ct.Kind == TypeKind.Queue || ct.Kind == TypeKind.HashSet)) element = ct.Elem;
            else
            {
                _b.Refuse(what);
                return;
            }
            if (local == null || local.IsConst || local.Type.Canon != element.Canon)
            {
                _b.Refuse("foreach variable");
                return;
            }
            collection = _b.Val(coll, s.Collection);
            if (collection.Type.Canon != ct.Canon)
            {
                _b.Refuse("foreach over " + collection.Type.Name);
                return;
            }
        }
        acc.Add(new BoundForeach(local, collection, body, origin));
    }

    // `foreach (T x in collection)` where T is not the type of the elements: each element is converted to T where the body starts
    private void ForeachConverted(ForeachSyntax f, Operand coll, LocalSym item, Operand converted, LocalSym local, BoundBlock body, int origin, List<BoundStat> acc)
    {
        var ct = coll.Type;
        bool part = TypeFacts.IsDictCollection(ct) && IsPlain(ct);
        bool list = IsCollection(ct) && (ct.Kind == TypeKind.List || ct.Kind == TypeKind.Array || ct.Kind == TypeKind.Queue || ct.Kind == TypeKind.HashSet);
        if (!part && !list)
        {
            _b.Refuse("foreach with a conversion over " + ct.Name);
            return;
        }
        var element = ct.Kind == TypeKind.ValueCollection ? ct.Arg(1) : ct.Elem;
        if (item.Type.Canon != element.Canon)
        {
            _b.Refuse("foreach with a conversion");
            return;
        }
        var collection = _b.Val(coll, f.Collection);
        if (collection.Type.Canon != ct.Canon)
        {
            _b.Refuse("foreach over " + collection.Type.Name);
            return;
        }
        var value = _b.Val(converted, f);
        if (value.Type.Canon != local.Type.Canon)
        {
            _b.Refuse("foreach conversion of " + value.Type.Name + " for " + local.Type.Name);
            return;
        }
        var stats = new List<BoundStat>();
        stats.Add(new BoundLocalDecl(local, value, local.Type, origin));
        foreach (var b in body.Stats) stats.Add(b);
        acc.Add(new BoundForeach(item, collection, new BoundBlock(stats), origin));
    }

    // `foreach (var (a, b) in list)`: each element goes to a temporary, and its members to the variables where the body starts
    private void ForeachDeconstruct(ForeachSyntax f, Operand coll, List<LocalSym> parts, BoundBlock body, int origin, List<BoundStat> acc)
    {
        var ct = coll.Type;
        // Whether a collection can be deconstructed is a matter of its type, whatever failed inside the expression that gives it
        if (!IsCollection(ct) || ct.Kind != TypeKind.List && ct.Kind != TypeKind.Array)
        {
            _b.RefuseOver(coll, "foreach deconstruction over " + ct.Name);
            return;
        }
        var collection = _b.Val(coll, f.Collection);
        if (collection.Type.Canon != ct.Canon)
        {
            _b.Refuse("foreach over " + collection.Type.Name);
            return;
        }
        var item = _b.TempLocal(ct.Elem);
        BoundExpr holder = _b.Lvalues.Local(item, ct.Elem, origin);
        var members = MembersOf(ct.Elem, parts.Count);
        if (members == null || members.Count != parts.Count)
        {
            _b.RefuseOver(coll, "foreach deconstruction of " + ct.Elem.Name);
            return;
        }
        var stats = new List<BoundStat>();
        var writes = new List<BoundStat>();
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var value = Conversions.ForPlace(_b.Lvalues.Field(holder, members[i].Sym, members[i].Type, origin), part.Type, origin);
            if (value == null)
            {
                _b.Refuse("foreach deconstruction of " + members[i].Type.Name + " for " + part.Type.Name);
                return;
            }
            stats.Add(new BoundLocalDecl(part, null, part.Type, origin));
            writes.Add(new BoundExprStat(new BoundAssign(_b.Lvalues.Local(part, part.Type, origin), value, part.Type, origin), origin));
        }
        foreach (var w in writes) stats.Add(w);
        foreach (var b in body.Stats) stats.Add(b);
        acc.Add(new BoundForeach(item, collection, new BoundBlock(stats), origin));
    }

    // ---- switch ----

    private void Switch(SwitchSyntax s, int origin, List<BoundStat> acc)
    {
        var input = _b.Exprs.Synthesize(s.Value);
        var gt = input.Type;
        if (gt.Kind == TypeKind.Lambda || gt.Kind == TypeKind.MethodGroup) Error("CS8119", "The switch expression must be a value", s.Value);
        var inputType = _b.Pats.DecisionInput(input, s.Value);
        // A break in the sections (labels and guards included) jumps to the switch; the governing expression is outside it
        var saveBreak = _b.BreakTarget;
        _b.BreakTarget = JumpTarget.Here;
        var sections = new List<BoundSwitchSection>();
        bool hasDefault = false;
        bool ok = true;
        foreach (var sec in s.Sections!)
        {
            _b.PushScope();
            var pats = new List<Pat>();
            foreach (var label in sec.Labels)
            {
                if (!(label is CaseLabelSyntax)) continue;
                var pattern = ((CaseLabelSyntax)label).Pattern;
                var p = _b.Pats.Pattern(pattern, gt, false, false);
                if (_b.Refusable) _b.Pats.RefusePattern(p, gt);
                pats.Add(p);
            }
            var cases = new List<BoundCase>();
            bool isDefault = false;
            int k = 0;
            foreach (var label in sec.Labels)
            {
                if (label is DefaultLabelSyntax)
                {
                    if (hasDefault)
                    {
                        _b.Refuse("switch with two default labels");
                        ok = false;
                    }
                    hasDefault = true;
                    isDefault = true;
                    continue;
                }
                if (!(label is CaseLabelSyntax))
                {
                    _b.Refuse("switch label");
                    ok = false;
                    continue;
                }
                var guard = ((CaseLabelSyntax)label).When;
                BoundExpr? when = null;
                if (guard != null) when = _b.Val(_b.Exprs.Check(guard, TypeSym.BoolType), guard);
                cases.Add(_b.Pats.Case(pats[k], guard, when, inputType));
                k++;
            }
            var body = new List<BoundStat>();
            if (sec.Stmts != null)
            {
                foreach (var st in sec.Stmts) Statement(st, body);
            }
            _b.PopScope();
            sections.Add(new BoundSwitchSection(cases, isDefault, new BoundBlock(body), _b.Pos(sec)));
        }
        _b.BreakTarget = saveBreak;
        if (ok) acc.Add(new BoundSwitch(_b.Val(input, s.Value), sections, origin));
    }
}
