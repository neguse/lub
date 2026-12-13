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
    public Node Syntax;
    public bool Discard;
    public LocalSym? Local;
    public Operand Place;
    public List<DeconstructTarget>? Items;
    public TypeSym? Type;
    public int First;
    public int End;

    public DeconstructTarget(Node syntax)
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
    private readonly Declarer _d;

    public StatementBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _d = b.D;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    /// <summary>`{ ... }` の block を、それ自身の scope で bind する。</summary>
    public BoundBlock Block(Node b)
    {
        var stats = new List<BoundStat>();
        _b.PushScope();
        if (b.List != null)
        {
            DeclareRefusedFunctions(b.List);
            foreach (var st in b.List) Statement(st, stats);
        }
        _b.PopScope();
        return new BoundBlock(stats);
    }

    /// <summary>block の文 statements のうち、parser が断った local function の名前を、block 全体で見える ErrorType の local として宣言する。
    /// その名前を使う所は、断った宣言が理由で bind できないので、何も報告しない。</summary>
    public void DeclareRefusedFunctions(List<Node> statements)
    {
        foreach (var s in statements)
        {
            if (s.Kind == NodeKind.Unsupported && s.A != null && s.A.Kind == NodeKind.Method) _b.DeclareLocal(new LocalSym(s.A.Text, TypeSym.ErrorType), s);
        }
    }

    // An embedded statement (the body of an if or of a loop) has its own scope
    private BoundBlock Embedded(Node s)
    {
        if (s.Kind == NodeKind.Block) return Block(s);
        var stats = new List<BoundStat>();
        _b.PushScope();
        Statement(s, stats);
        _b.PopScope();
        return new BoundBlock(stats);
    }

    /// <summary>文 s を bind し、その node を acc に足す。式の中で宣言した local は、文の前に宣言する。</summary>
    public void Statement(Node s, List<BoundStat> acc)
    {
        var at = _b.At;
        _b.At = s;
        // A block is its statements: each one declares its own locals before itself
        if (s.Kind == NodeKind.Block)
        {
            _b.PushScope();
            if (s.List != null)
            {
                DeclareRefusedFunctions(s.List);
                foreach (var st in s.List) Statement(st, acc);
            }
            _b.PopScope();
            _b.At = at;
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
        _b.At = at;
    }

    private void StatementAt(Node s, List<BoundStat> acc)
    {
        var origin = BinderState.Origin(s);
        switch (s.Kind)
        {
            case NodeKind.Empty:
                return;
            // The parser refused the statement
            case NodeKind.Unsupported:
                _b.Fail("statement " + s.Kind);
                if (s.A != null && s.A.Kind == NodeKind.Method) _b.Decls.UnsupportedLocalFunction(s.A);
                return;
            case NodeKind.LocalDecl:
                LocalDecl(s, origin, acc, true);
                return;
            case NodeKind.DeconstructDecl:
                DeconstructDecl(s);
                _b.Refuse("statement " + s.Kind);
                return;
            case NodeKind.DeconstructAssign:
                Deconstruct(s, s.A!, origin, acc);
                return;
            case NodeKind.ExprStmt:
                _b.Exprs.ExprStatement(s.A!, origin, acc);
                return;
            case NodeKind.If:
                {
                    var cond = _b.Exprs.BindCondition(s.A!);
                    var then = Embedded(s.B!);
                    BoundBlock? otherwise = null;
                    if (s.C != null) otherwise = Embedded(s.C);
                    acc.Add(new BoundIf(_b.Val(cond, s.A!), then, otherwise, origin));
                    return;
                }
            case NodeKind.While:
                {
                    var saveBreak = _b.BreakTarget;
                    var saveContinue = _b.ContinueTarget;
                    _b.BreakTarget = JumpTarget.Here;
                    _b.ContinueTarget = JumpTarget.Here;
                    _b.PushScope();
                    var cond = _b.Exprs.BindCondition(s.A!);
                    _b.Depth++;
                    var body = Embedded(s.B!);
                    _b.Depth--;
                    _b.PopScope();
                    _b.BreakTarget = saveBreak;
                    _b.ContinueTarget = saveContinue;
                    acc.Add(new BoundWhile(_b.Val(cond, s.A!), body, null, origin));
                    return;
                }
            case NodeKind.DoWhile:
                {
                    var saveBreak = _b.BreakTarget;
                    var saveContinue = _b.ContinueTarget;
                    _b.BreakTarget = JumpTarget.Here;
                    _b.ContinueTarget = JumpTarget.Here;
                    // The body is nested in the scope of the condition's variables, as in while
                    _b.PushScope();
                    _b.Depth++;
                    var body = Embedded(s.B!);
                    _b.Depth--;
                    var cond = _b.Exprs.BindCondition(s.A!);
                    _b.PopScope();
                    _b.BreakTarget = saveBreak;
                    _b.ContinueTarget = saveContinue;
                    var test = _b.Val(cond, s.A!);
                    if (test.Type.Kind != TypeKind.Bool)
                    {
                        _b.Refuse("do while on " + test.Type.Name);
                        return;
                    }
                    acc.Add(new BoundDoWhile(body, test, origin));
                    return;
                }
            case NodeKind.For:
                For(s, origin, acc);
                return;
            case NodeKind.Foreach:
                Foreach(s, origin, acc);
                return;
            case NodeKind.Break:
                CheckJumpTarget(_b.BreakTarget, s);
                acc.Add(new BoundBreak(origin));
                return;
            case NodeKind.Continue:
                CheckJumpTarget(_b.ContinueTarget, s);
                acc.Add(new BoundContinue(origin));
                return;
            case NodeKind.Return:
                Return(s, origin, acc);
                return;
            case NodeKind.Switch:
                Switch(s, origin, acc);
                return;
        }
        Error("CS1002", "Unexpected statement", s);
        _b.Refuse("statement " + s.Kind);
    }

    private void CheckJumpTarget(JumpTarget target, Node s)
    {
        if (target == JumpTarget.None) Error("CS0139", "No enclosing loop out of which to break or continue", s);
        else if (target == JumpTarget.OutsideLambda) Error("CS1632", "Control cannot leave the body of an anonymous method or lambda expression", s);
    }

    private void Return(Node s, IlPos origin, List<BoundStat> acc)
    {
        Operand value = new Operand();
        var lambda = _b.Lambda;
        if (lambda != null)
        {
            if (lambda.Infer)
            {
                if (s.A != null) value = _b.Exprs.Synthesize(s.A);
                lambda.Returns.Add(s.A != null ? value.Type : null);
            }
            else if (s.A == null)
            {
            }
            else if (lambda.Ret == null || lambda.Ret.Kind == TypeKind.Void)
            {
                _b.Exprs.CheckStatementExpression(s.A);
                value = _b.Exprs.Synthesize(s.A);
            }
            else value = _b.Exprs.Check(s.A, lambda.Ret);
        }
        else if (s.A == null)
        {
            if (_b.ReturnType.Kind != TypeKind.Void) Error("CS0126", "An object of a type convertible to '" + _b.ReturnType.Display() + "' is required", s);
        }
        else if (_b.ReturnType.Kind == TypeKind.Void)
        {
            Error("CS0127", "Since the method returns void, a return keyword must not be followed by an object expression", s);
            value = _b.Exprs.Synthesize(s.A);
        }
        else value = _b.Exprs.Check(s.A, _b.ReturnType);
        acc.Add(new BoundReturn(s.A != null ? _b.Val(value, s.A) : null, origin));
    }

    // display: the type the declaration shows is the type as written (a `var` of a reference type has the annotation of its context); a for shows the type of the local
    private void LocalDecl(Node s, IlPos origin, List<BoundStat> acc, bool display)
    {
        bool isVar = s.A!.Kind == NodeKind.TypeName && s.A.Text == "var" && s.A.List == null && s.A.A == null && _d.LookupTypeByName("var", 0, _b.Scope!) == null;
        TypeSym? declared = isVar ? null : _d.ResolveType(s.A, _b.Scope!);
        if (s.Has(Mods.Const) && isVar) Error("CS0822", "Implicitly-typed variables cannot be constant", s.A);
        else if (s.Has(Mods.Const) && declared != null && !declared.CanBeConst)
            Error("CS0283", "The type '" + declared.Display() + "' cannot be declared const", s.A);
        foreach (var v in s.List!)
        {
            int mark = _b.Checks.Mark();
            TypeSym t;
            Operand init = new Operand();
            if (declared == null)
            {
                if (v.A == null)
                {
                    Error("CS0818", "Implicitly-typed variables must be initialized", v);
                    t = TypeSym.ErrorType;
                }
                else
                {
                    if (v.A.Kind == NodeKind.ArrayInit)
                    {
                        Error("CS0820", "Cannot initialize an implicitly-typed variable with an array initializer", v);
                    }
                    init = _b.Exprs.Synthesize(v.A);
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
                if (v.A != null) init = _b.News.InitialValue(v.A, t);
            }
            var l = new LocalSym(v.Text, t);
            if (s.Has(Mods.Const))
            {
                l.IsConst = true;
                if (v.A == null) Error("CS0145", "A const field requires a value to be provided", v);
                else if (init.Const != null) l.ConstVal = init.Const;
                else if (t.Kind != TypeKind.Double && !t.IsError && t.CanBeConst) Error("CS0133", "The expression being assigned to '" + v.Text + "' must be constant", v);
            }
            if (v.A == null && !l.IsConst) BinderState.Track(l);
            // The declarator is written before its initializer
            _b.Checks.DeclMark = mark;
            _b.Declare(v, l);
            _b.Checks.DeclMark = -1;
            if (!IsPlain(l.Type))
            {
                _b.Refuse("local of type " + l.Type.Name);
                continue;
            }
            acc.Add(new BoundLocalDecl(l, v.A != null ? _b.Val(init, v.A) : null, display ? LocalDisplayType(s, l.Type) : l.Type, origin));
        }
    }

    // A reference-type local declared with var gets a nullable annotation in a #nullable enable context (as Roslyn displays it)
    private static TypeSym LocalDisplayType(Node decl, TypeSym t)
    {
        bool isVar = decl.A != null && decl.A.Kind == NodeKind.TypeName && decl.A.Text == "var" && decl.A.A == null && decl.A.List == null;
        if (!isVar) return t;
        // A var in a disabled context has no annotation (the annotation of the initializer's type is dropped too)
        if (!decl.File.NullableEnabled || t.Oblivious) return t.WithoutAnnotation();
        if (t.Annotated) return t;
        if (t.IsValueType && !(t.Kind == TypeKind.TypeParam && !t.IsStructParam) || t.IsError || t.Kind == TypeKind.Null) return t;
        return t.WithAnnotation();
    }

    // ---- Deconstruction ----
    // `(a, b[i], var c) = value`: C# evaluates the operands of the places on the left, then the right side, then writes the places from left to right

    // var (a, b) = expr: split into the record's positional parameters
    private void DeconstructDecl(Node s)
    {
        var value = _b.Exprs.Synthesize(s.A!);
        var t = value.Type;
        if (t.Kind == TypeKind.Tuple)
        {
            if (t.Args!.Count != s.Count) Error("CS8132", "Cannot deconstruct a tuple of '" + t.Args.Count + "' elements into '" + s.Count + "' variables", s);
            for (int i = 0; i < s.Count; i++)
            {
                var nm = s.Item(i);
                _b.Declare(nm, new LocalSym(nm.Text, i < t.Args.Count ? t.Args[i] : TypeSym.ErrorType));
            }
            return;
        }
        List<ParamSym>? ps = t.Decl != null ? t.Decl.RecordParams : null;
        if (ps == null)
        {
            if (!t.IsError) _c.Refuse(Refusal.Syntax("deconstruction of " + t.Display(), Reason.Semantic), s);
            ps = new List<ParamSym>();
        }
        if (ps.Count != s.Count && !t.IsError)
            Error("CS8130", "Cannot deconstruct a record of " + ps.Count + " elements into " + s.Count + " variables", s);
        for (int i = 0; i < s.Count; i++)
        {
            var nm = s.Item(i);
            _b.Declare(nm, new LocalSym(nm.Text, i < ps.Count ? ps[i].Type.Subst(t.Args, null) : TypeSym.ErrorType));
        }
    }

    // Type of a deconstruction target (the declared type for a declaration, null for anything else)
    private TypeSym? TargetType(Node t)
    {
        if (t.Kind == NodeKind.PatDecl)
        {
            bool isVar = t.A!.Kind == NodeKind.TypeName && t.A.Text == "var" && t.A.List == null && t.A.A == null;
            if (isVar) return null;
            return _d.ResolveType(t.A, _b.Scope!);
        }
        return null;
    }

    // (a, var b, (c, d)) = value
    private void Deconstruct(Node targets, Node right, IlPos origin, List<BoundStat> acc)
    {
        int first = _b.Temps.Count;
        // Value: if it is a tuple expression, convert each element to the deconstruction target's type
        List<Operand>? elements = null;
        List<int>? elementTemps = null;
        Operand whole = new Operand();
        TypeSym vt;
        // A tuple written on the right (also in parentheses) gives each target its own element
        var written = right;
        while (written.Kind == NodeKind.Paren && written.A != null) written = written.A;
        if (written.Kind == NodeKind.Tuple)
        {
            TypeSym? expected = null;
            if (right.Kind == NodeKind.Tuple && right.Count == targets.Count)
            {
                var all = new TypeSym(TypeKind.Tuple, "tuple");
                all.Args = new List<TypeSym>();
                bool allKnown = true;
                for (int i = 0; i < targets.Count; i++)
                {
                    var tt = TargetType(targets.Item(i));
                    if (tt == null) allKnown = false;
                    all.Args.Add(tt ?? TypeSym.ErrorType);
                }
                if (allKnown) expected = all;
            }
            elements = new List<Operand>();
            elementTemps = new List<int>();
            int mark = _b.Checks.Mark();
            vt = _b.Exprs.TupleElements(written, expected, elements, elementTemps);
            if (expected == null && _b.Checks.Checking(written)) _b.Checks.Bound(written, mark, vt, null);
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
        else if (!vt.IsError) _c.Refuse(Refusal.Syntax("deconstruction of " + vt.Display(), Reason.Semantic), targets);
        if (elems != null && elems.Count != targets.Count) Error("CS8132", "Cannot deconstruct into " + targets.Count + " variables", targets);
        if (_b.Checks.Checking(targets)) _b.Checks.DoubleType(targets, vt);
        var bound = new DeconstructTarget(targets);
        bound.Items = new List<DeconstructTarget>();
        for (int i = 0; i < targets.Count; i++) bound.Items.Add(Target(targets.Item(i), elems != null && i < elems.Count ? elems[i] : TypeSym.ErrorType));
        // The places, the statements that evaluate the right side into temporaries, and the value each place takes
        var places = new List<BoundExpr>();
        var values = new List<BoundExpr>();
        var before = new List<BoundStat>();
        var order = new List<int>();
        bool ok;
        if (elements != null) ok = IntoTuple(bound, written, elements, elementTemps!, places, values, before, acc, order, origin);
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
        acc.Add(new BoundMultiAssign(places, new BoundBlock(before), values, origin));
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

    private DeconstructTarget Target(Node tgt, TypeSym et)
    {
        var bound = new DeconstructTarget(tgt);
        bound.First = _b.Temps.Count;
        bound.End = bound.First;
        switch (tgt.Kind)
        {
            case NodeKind.PatDiscard:
                bound.Discard = true;
                bound.Type = et;
                if (_b.Checks.Checking(tgt)) _b.Checks.DoubleType(tgt, et);
                return bound;
            case NodeKind.PatDecl:
                {
                    bool isVar = tgt.A!.Kind == NodeKind.TypeName && tgt.A.Text == "var" && tgt.A.List == null && tgt.A.A == null;
                    var lt = isVar ? et : _d.ResolveType(tgt.A, _b.Scope!);
                    if (!isVar && !_b.Conv.IsImplicitlyConvertible(et, lt)) Error("CS0029", "Cannot implicitly convert type '" + et.Display() + "' to '" + lt.Display() + "'", tgt);
                    var l = new LocalSym(tgt.Text, lt);
                    _b.Declare(tgt, l);
                    bound.Local = l;
                    bound.Type = lt;
                    return bound;
                }
            case NodeKind.DeconstructAssign:
                {
                    // Nested: deconstruct the value's element further
                    bound.Items = new List<DeconstructTarget>();
                    if (et.Kind != TypeKind.Tuple || et.Args!.Count != tgt.Count)
                    {
                        if (!et.IsError) _c.Refuse(Refusal.Syntax("nested deconstruction of " + et.Display(), Reason.Semantic), tgt);
                        return bound;
                    }
                    bound.Type = et;
                    if (_b.Checks.Checking(tgt)) _b.Checks.DoubleType(tgt, et);
                    for (int i = 0; i < tgt.Count; i++) bound.Items.Add(Target(tgt.Item(i), et.Args[i]));
                    return bound;
                }
        }
        bound.Place = _b.Lvalues.Target(tgt);
        bound.End = _b.Temps.Count;
        if (!_b.Conv.IsImplicitlyConvertible(et, bound.Place.Type)) Error("CS0029", "Cannot implicitly convert type '" + et.Display() + "' to '" + bound.Place.Type.Display() + "'", tgt);
        return bound;
    }

    // A tuple written on the right gives each target its own element
    private bool IntoTuple(DeconstructTarget list, Node right, List<Operand> elements, List<int> elementTemps, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, IlPos origin)
    {
        int n = list.Items!.Count;
        if (elements.Count != n || list.Syntax.Count != n)
        {
            _b.Refuse("deconstruction of a tuple of another size");
            return false;
        }
        for (int i = 0; i < n; i++)
        {
            var t = list.Items[i];
            var rhs = right.Item(i);
            while (rhs.Kind == NodeKind.Paren && rhs.A != null) rhs = rhs.A;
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
    private bool IntoOne(DeconstructTarget t, BoundExpr value, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, IlPos origin)
    {
        if (t.Items != null)
        {
            // A tuple written as an element gives each target of the nested list its own element
            if (value is BoundTuple inner)
            {
                if (inner.Items.Count != t.Items.Count || t.Syntax.Count != t.Items.Count)
                {
                    _b.Refuse("deconstruction of a tuple of another size");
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
    private bool Assign(BoundExpr place, BoundExpr value, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<int> order, IlPos origin)
    {
        int first = _b.Temps.Count;
        var held = _b.Temp(value, before);
        Note(order, first);
        if (place is BoundDiscard) return true;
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
    private bool FromValue(DeconstructTarget list, BoundExpr holder, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, List<int> order, IlPos origin)
    {
        int n = list.Syntax.Count;
        var members = MembersOf(holder.Type, n);
        if (members == null || members.Count != n || list.Items!.Count != n)
        {
            _b.Refuse("deconstruction of " + holder.Type.Name);
            return false;
        }
        for (int i = 0; i < n; i++)
        {
            var t = list.Items[i];
            BoundExpr member = new BoundField(holder, members[i].Sym, members[i].Type, origin);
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
            if (place is BoundDiscard) continue;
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
    private BoundExpr? Place(DeconstructTarget t, List<BoundStat> decls, List<int> order, IlPos origin)
    {
        if (t.Discard) return new BoundDiscard(t.Type != null && IsPlain(t.Type) ? t.Type : TypeSym.ObjectType, origin);
        if (t.Local != null)
        {
            if (!IsPlain(t.Local.Type))
            {
                _b.Refuse("deconstruction declaration");
                return null;
            }
            decls.Add(new BoundLocalDecl(t.Local, null, t.Local.Type, origin));
            return new BoundLocal(t.Local, t.Local.Type, origin);
        }
        NoteSlice(order, t.First, t.End);
        return _b.Lvalues.Place(t.Place, t.Syntax);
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
            if (m.Decl != null && m.Decl.Kind == NodeKind.Property && !m.Decl.Has(Mods.Public)) continue;
            if (!IsStorage(m)) return null;
            r.Add(new BoundPart(m, type.Args != null && type.Args.Count > 0 ? m.Type.Subst(type.Args, null) : m.Type));
        }
        return r.Count == count ? r : null;
    }

    // ---- for ----

    // The initializers, the condition and the iterators are inside the loop, as its body is: a break or continue in a lambda there jumps out of the lambda.
    // `for (init; cond; step) body`: a counting loop when IsNumericFor shows it is one, or else the init, then a while with the step, in a scope when the init declares
    private void For(Node s, IlPos origin, List<BoundStat> acc)
    {
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.BreakTarget = JumpTarget.Here;
        _b.ContinueTarget = JumpTarget.Here;
        _b.PushScope();
        Node? declaration = null;
        if (s.List != null && s.List.Count == 1 && s.List[0].Kind == NodeKind.LocalDecl) declaration = s.List[0];
        var loop = declaration != null ? new List<BoundStat>() : acc;
        int refusals = _b.Refusals;
        if (s.List != null)
        {
            foreach (var init in s.List)
            {
                if (init.Kind == NodeKind.LocalDecl)
                {
                    // More than one declaration is not a form of for the tree has
                    if (declaration == null)
                    {
                        LocalDecl(init, origin, new List<BoundStat>(), false);
                        _b.Refuse("expression statement " + init.Kind, init);
                    }
                    else LocalDecl(init, origin, loop, false);
                }
                else _b.Exprs.ExprStatement(init.A!, origin, loop);
            }
        }
        bool initRefused = _b.Refusals > refusals;
        Operand cond = new Operand();
        if (s.A != null) cond = _b.Exprs.BindCondition(s.A);
        _b.Depth++;
        var body = Embedded(s.B!);
        _b.Depth--;
        // The update expression runs after the body, so it is bound after the body.
        // Its variables are in a scope of their own that the body is not in
        var step = new List<BoundStat>();
        if (s.List2 != null)
        {
            _b.PushScope();
            foreach (var inc in s.List2) _b.Exprs.ExprStatement(inc, origin, step);
            _b.PopScope();
        }
        _b.PopScope();
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        BoundExpr test = s.A != null ? _b.Val(cond, s.A) : new BoundLiteral(ConstValue.OfBool(true), TypeSym.BoolType, origin);
        if (declaration != null && !initRefused && loop.Count == 1 && loop[0] is BoundLocalDecl counter && IsNumericFor(s, counter, test, step))
        {
            Count(s, counter, (BoundBinary)test, body, origin, acc);
            return;
        }
        loop.Add(new BoundWhile(test, body, new BoundBlock(step), origin));
        if (declaration != null) acc.Add(new BoundScope(new BoundBlock(loop), origin));
    }

    // A numeric for over an int: the variable, its start and its limit are where IsNumericFor found them
    private void Count(Node f, BoundLocalDecl counter, BoundBinary compare, BoundBlock body, IlPos origin, List<BoundStat> acc)
    {
        var local = counter.Local;
        // The variable is an int, a char or an enum of ints: a number the loop adds one to
        if (!IsPlain(local.Type) || !IsInteger(local.Type) && local.Type.Kind != TypeKind.Enum)
        {
            _b.Refuse("for over " + local.Type.Name);
            return;
        }
        var start = counter.Init!;
        var limit = compare.R;
        if (!IsInteger(start.Type) && start.Type.Kind != TypeKind.Enum || !IsInteger(limit.Type) && limit.Type.Kind != TypeKind.Enum)
        {
            _b.Refuse("for from " + start.Type.Name + " to " + limit.Type.Name);
            return;
        }
        // The limit is read at every test: it is a value nothing changes
        if (!(limit is BoundLiteral || limit is BoundLocal))
        {
            _b.Refuse("for limit");
            return;
        }
        acc.Add(new BoundCount(local, start, limit, compare.Op == BoundBinaryOp.IntLe || compare.Op == BoundBinaryOp.UIntLe, body, origin));
    }

    // Whether a for is a numeric for: `for (int i = start; i < limit; i++)` (also `<=` and `i += 1`) whose limit does not change and whose body neither writes nor captures i.
    // counter is the declaration of the one variable, test the condition and step the iterators, as they were bound
    private bool IsNumericFor(Node forStmt, BoundLocalDecl counter, BoundExpr test, List<BoundStat> step)
    {
        var declNode = forStmt.List![0];
        if (declNode.List == null || declNode.List.Count != 1) return false;
        var decl = declNode.List[0];
        // The numeric for wraps the increment at 32 bits and compares as signed: an enum of a narrower type wraps earlier and an enum of uint compares as unsigned
        if (decl.A == null || counter.Init == null || !IncrementsAsInt32(counter.Local.Type)) return false;
        var varName = decl.Text;
        var condNode = forStmt.A;
        if (condNode == null || condNode.Kind != NodeKind.Binary || (condNode.Text != "<" && condNode.Text != "<=")) return false;
        // Only comparisons between ints (a for that widens to float or T? to compare is a general for)
        BoundBinary? compare = null;
        if (test is BoundBinary tested) compare = tested;
        if (compare == null || compare.Op != BoundBinaryOp.IntLt && compare.Op != BoundBinaryOp.IntLe && compare.Op != BoundBinaryOp.UIntLt && compare.Op != BoundBinaryOp.UIntLe) return false;
        if (!IsIntValueType(compare.L.Type) || !IsIntValueType(compare.R.Type)) return false;
        var condLeft = condNode.A!;
        if (condLeft.Kind != NodeKind.Name || condLeft.Text != varName) return false;
        if (forStmt.Count2 != 1) return false;
        var inc = forStmt.List2![0];
        bool isIncByOne = (inc.Kind == NodeKind.PostIncDec && inc.Text == "++")
            || (inc.Kind == NodeKind.Assign && inc.Text == "+=" && inc.B!.Kind == NodeKind.IntLit && SourceText(inc.B) == "1");
        if (!isIncByOne) return false;
        // If the increment target is not the loop variable (`for (int i = 0; i < n; j++)`), a general for
        var incTarget = inc.A!;
        if (incTarget.Kind != NodeKind.Name || incTarget.Text != varName) return false;
        if (step.Count != 1 || !(step[0] is BoundExprStat stepped && stepped.E is BoundCompoundAssign written && written.Target is BoundLocal target && target.Local == counter.Local)) return false;
        if (!IsLoopInvariantBound(condNode.B!, compare.R)) return false;
        if (IsAssignedWithin(forStmt.B!, varName)) return false;
        if (IsCapturedByLambdaWithin(forStmt.B!, varName)) return false;
        return true;
    }

    private static string SourceText(Node n)
    {
        return n.File.Slice(n.Pos, n.End);
    }

    // Whether the upper bound of a for stays unchanged during the for: a constant, or a local variable that nothing writes to.
    // A local variable can also be written from another lambda that captured it, so even for a for inside a lambda the whole member body (including lambdas) is examined
    private bool IsLoopInvariantBound(Node bound, BoundExpr limit)
    {
        switch (bound.Kind)
        {
            case NodeKind.IntLit:
            case NodeKind.CharLit:
                return true;
        }
        if (bound.Kind != NodeKind.Name || !(limit is BoundLocal) || _b.MemberSyntax == null) return false;
        return !IsAssignedWithin(_b.MemberSyntax, bound.Text);
    }

    // Whether name (an identifier with that spelling) is written in scope (the target of an assignment or a deconstructing assignment, ++ / --, a ref / out / in argument)
    private static bool IsAssignedWithin(Node scope, string name)
    {
        switch (scope.Kind)
        {
            case NodeKind.Assign:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
                if (IsNameTarget(scope.A!, name)) return true;
                break;
            case NodeKind.DeconstructAssign:
                // The list of deconstruction targets (a nested deconstruction is seen as a child DeconstructAssign)
                if (scope.List == null) break;
                foreach (var target in scope.List)
                {
                    if (IsNameTarget(target, name)) return true;
                }
                break;
            case NodeKind.Arg:
                if ((scope.Has(Mods.Ref) || scope.Has(Mods.Out) || scope.Has(Mods.In)) && scope.A != null && IsNameTarget(scope.A, name)) return true;
                break;
        }
        return AnyChild(scope, c => IsAssignedWithin(c, name));
    }

    // Whether the write target is the variable name (also when parenthesized as `(name)`)
    private static bool IsNameTarget(Node target, string name)
    {
        var t = target;
        while (t.Kind == NodeKind.Paren) t = t.A!;
        return t.Kind == NodeKind.Name && t.Text == name;
    }

    // Whether a lambda in scope contains name (an identifier with that spelling)
    private static bool IsCapturedByLambdaWithin(Node scope, string name)
    {
        if (scope.Kind == NodeKind.Lambda) return ContainsIdentifier(scope, name);
        return AnyChild(scope, c => IsCapturedByLambdaWithin(c, name));
    }

    private static bool ContainsIdentifier(Node n, string name)
    {
        if ((n.Kind == NodeKind.Name || n.Kind == NodeKind.Member || n.Kind == NodeKind.TypeName) && n.Text == name) return true;
        return AnyChild(n, c => ContainsIdentifier(c, name));
    }

    private static bool AnyChild(Node n, System.Func<Node, bool> f)
    {
        if (n.A != null && f(n.A)) return true;
        if (n.B != null && f(n.B)) return true;
        if (n.C != null && f(n.C)) return true;
        if (n.D != null && f(n.D)) return true;
        if (n.List != null)
        {
            foreach (var x in n.List)
            {
                if (f(x)) return true;
            }
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2)
            {
                if (f(x)) return true;
            }
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3)
            {
                if (f(x)) return true;
            }
        }
        return false;
    }

    // ---- foreach ----

    private void Foreach(Node s, IlPos origin, List<BoundStat> acc)
    {
        int mark = _b.Checks.Mark();
        int first = _b.Temps.Count;
        var coll = _b.Exprs.Synthesize(s.B!);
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
                elem = TypeSym.Generic2(TypeKind.KeyValuePair, "KeyValuePair", ct.Arg(0), ct.Arg(1));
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
                _c.Refuse(Refusal.Api("string.GetEnumerator" + Lookup.StringApiHint("GetEnumerator"), Reason.Runtime), s.B!);
                break;
            case TypeKind.Error:
                break;
            default:
                Error("CS1579", "foreach statement cannot operate on variables of type '" + ct.Display() + "'", s.B!);
                break;
        }
        int afterCollection = _b.Temps.Count;
        _b.PushScope();
        LocalSym? local = null;
        List<LocalSym>? parts = null;
        // The element converted to the type of the variable, and the unnamed local the element is in
        Operand converted = new Operand();
        LocalSym? item = null;
        if (s.List != null)
        {
            // foreach (var (k, v) in dict) and sequences of tuples
            bool tupleElems = elem.Kind == TypeKind.Tuple && ct.Kind != TypeKind.Dict;
            if (ct.Kind != TypeKind.Dict && !tupleElems) _c.Refuse(Refusal.Syntax("foreach deconstruction", Reason.Semantic), s);
            parts = new List<LocalSym>();
            for (int i = 0; i < s.List.Count; i++)
            {
                var nm = s.List[i];
                TypeSym lt;
                if (tupleElems)
                {
                    lt = i < elem.Args!.Count ? elem.Args[i] : TypeSym.ErrorType;
                    if (nm.A != null)
                    {
                        var declared = _d.ResolveType(nm.A, _b.Scope!);
                        if (!_b.Conv.IsImplicitlyConvertible(lt, declared)) Error("CS0029", "Cannot implicitly convert type '" + lt.Display() + "' to '" + declared.Display() + "'", nm);
                        lt = declared;
                    }
                }
                else lt = i == 0 && ct.Kind == TypeKind.Dict ? ct.Arg(0) : ct.Kind == TypeKind.Dict ? ct.Arg(1) : TypeSym.ErrorType;
                var l = new LocalSym(nm.Text, lt);
                _b.Declare(nm, l);
                parts.Add(l);
            }
        }
        else
        {
            TypeSym vt = elem;
            bool isVar = s.A!.Kind == NodeKind.TypeName && s.A.Text == "var" && s.A.List == null && s.A.A == null;
            if (!isVar)
            {
                vt = _d.ResolveType(s.A, _b.Scope!);
                if (!_b.Conv.IsExplicitlyConvertible(elem, vt)) Error("CS0030", "Cannot convert type '" + elem.Display() + "' to '" + vt.Display() + "'", s);
                else if (!TypeSym.Same(elem, vt) && !elem.IsError && !vt.IsError)
                {
                    // The value of the variable: a cast that explicitly converts the element to its type (the same conversion as C#'s foreach; checked with the same rules as a cast).
                    // The element is an unnamed local, a temporary of the body
                    item = new LocalSym("", elem);
                    item.IlName = "__tcs_b" + _b.Temps.Count;
                    _b.Temps.Add(item);
                    // The element comes before what the collection needs
                    _b.SwapTemps(first, afterCollection, _b.Temps.Count);
                    var element = new Node(NodeKind.Name, s.File, s.Pos);
                    var read = new Operand(new BoundLocal(item, elem, BinderState.Origin(element)), elem, null);
                    converted = _b.Conv.Cast(s, read, element, vt, BinderState.Origin(s));
                    if (_b.Checks.Checking(s)) _b.Checks.CastOnly(s, elem, vt, _b.Conv.ImplicitKind(null, elem, vt) >= 0 && !TypeSym.Same(elem, vt));
                }
            }
            local = new LocalSym(s.Text, vt);
            // The variable is written before the collection
            _b.Checks.DeclMark = mark;
            _b.Declare(s, local);
            _b.Checks.DeclMark = -1;
        }
        // The collection is outside the loop: only a break or continue in the body jumps to it
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        _b.BreakTarget = JumpTarget.Here;
        _b.ContinueTarget = JumpTarget.Here;
        _b.Depth++;
        var body = Embedded(s.C!);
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
        if (IlTypes.IsDictCollection(ct))
        {
            if (over != TypeKind.Array)
            {
                _b.Refuse(what);
                return;
            }
            collection = _b.Val(coll, s.B!);
            if (!SameType(collection.Type, ct))
            {
                _b.Refuse("foreach over " + collection.Type.Name);
                return;
            }
            if (local == null || local.IsConst || !SameType(local.Type, ct.Kind == TypeKind.KeyCollection ? ct.Arg(0) : ct.Arg(1)))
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
                if (!SameType(element.Arg(0), ct.Arg(0)) || !SameType(element.Arg(1), ct.Arg(1)))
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
            if (local == null || local.IsConst || !SameType(local.Type, element))
            {
                _b.Refuse("foreach variable");
                return;
            }
            collection = _b.Val(coll, s.B!);
            if (!SameType(collection.Type, ct))
            {
                _b.Refuse("foreach over " + collection.Type.Name);
                return;
            }
        }
        acc.Add(new BoundForeach(local, collection, body, origin));
    }

    // `foreach (T x in collection)` where T is not the type of the elements: each element is converted to T where the body starts
    private void ForeachConverted(Node f, Operand coll, LocalSym item, Operand converted, LocalSym local, BoundBlock body, IlPos origin, List<BoundStat> acc)
    {
        var ct = coll.Type;
        bool part = IlTypes.IsDictCollection(ct) && IsPlain(ct);
        bool list = IsCollection(ct) && (ct.Kind == TypeKind.List || ct.Kind == TypeKind.Array || ct.Kind == TypeKind.Queue || ct.Kind == TypeKind.HashSet);
        if (!part && !list)
        {
            _b.Refuse("foreach with a conversion over " + ct.Name);
            return;
        }
        var element = ct.Kind == TypeKind.ValueCollection ? ct.Arg(1) : ct.Elem;
        if (!SameType(item.Type, element))
        {
            _b.Refuse("foreach with a conversion");
            return;
        }
        var collection = _b.Val(coll, f.B!);
        if (!SameType(collection.Type, ct))
        {
            _b.Refuse("foreach over " + collection.Type.Name);
            return;
        }
        var value = _b.Val(converted, f);
        if (!SameType(value.Type, local.Type))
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
    private void ForeachDeconstruct(Node f, Operand coll, List<LocalSym> parts, BoundBlock body, IlPos origin, List<BoundStat> acc)
    {
        var ct = coll.Type;
        if (!IsCollection(ct) || ct.Kind != TypeKind.List && ct.Kind != TypeKind.Array)
        {
            _b.Refuse("foreach deconstruction over " + ct.Name);
            return;
        }
        var collection = _b.Val(coll, f.B!);
        if (!SameType(collection.Type, ct))
        {
            _b.Refuse("foreach over " + collection.Type.Name);
            return;
        }
        var item = _b.TempLocal(ct.Elem);
        BoundExpr holder = new BoundLocal(item, ct.Elem, origin);
        var members = MembersOf(ct.Elem, parts.Count);
        if (members == null || members.Count != parts.Count)
        {
            _b.Refuse("foreach deconstruction of " + ct.Elem.Name);
            return;
        }
        var stats = new List<BoundStat>();
        var writes = new List<BoundStat>();
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var value = Conversions.ForPlace(new BoundField(holder, members[i].Sym, members[i].Type, origin), part.Type, origin);
            if (value == null)
            {
                _b.Refuse("foreach deconstruction of " + members[i].Type.Name + " for " + part.Type.Name);
                return;
            }
            stats.Add(new BoundLocalDecl(part, null, part.Type, origin));
            writes.Add(new BoundExprStat(new BoundAssign(new BoundLocal(part, part.Type, origin), value, part.Type, origin), origin));
        }
        foreach (var w in writes) stats.Add(w);
        foreach (var b in body.Stats) stats.Add(b);
        acc.Add(new BoundForeach(item, collection, new BoundBlock(stats), origin));
    }

    // ---- switch ----

    private void Switch(Node s, IlPos origin, List<BoundStat> acc)
    {
        var input = _b.Exprs.Synthesize(s.A!);
        var gt = input.Type;
        if (gt.Kind == TypeKind.Lambda || gt.Kind == TypeKind.MethodGroup) Error("CS8119", "The switch expression must be a value", s.A!);
        var inputType = _b.Pats.DecisionInput(input, s.A!);
        // A break in the sections (labels and guards included) jumps to the switch; the governing expression is outside it
        var saveBreak = _b.BreakTarget;
        _b.BreakTarget = JumpTarget.Here;
        var sections = new List<BoundSwitchSection>();
        bool hasDefault = false;
        bool ok = true;
        foreach (var sec in s.List!)
        {
            _b.PushScope();
            var pats = new List<Pat>();
            foreach (var label in sec.List!)
            {
                if (label.Kind != NodeKind.CaseLabel) continue;
                var p = _b.Pats.Pattern(label.A!, gt, false, false);
                if (_b.Checks.Checking(label.A!)) _b.Checks.Pattern(p, gt);
                pats.Add(p);
            }
            var cases = new List<BoundCase>();
            bool isDefault = false;
            int k = 0;
            foreach (var label in sec.List!)
            {
                if (label.Kind == NodeKind.DefaultLabel)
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
                if (label.Kind != NodeKind.CaseLabel)
                {
                    _b.Refuse("switch label");
                    ok = false;
                    continue;
                }
                BoundExpr? when = null;
                if (label.B != null) when = _b.Val(_b.Exprs.BindCondition(label.B), label.B);
                cases.Add(_b.Pats.Case(pats[k], label.B, when, inputType));
                k++;
            }
            var body = new List<BoundStat>();
            if (sec.List2 != null)
            {
                foreach (var st in sec.List2) Statement(st, body);
            }
            _b.PopScope();
            sections.Add(new BoundSwitchSection(cases, isDefault, new BoundBlock(body), BinderState.Origin(sec)));
        }
        _b.BreakTarget = saveBreak;
        if (ok) acc.Add(new BoundSwitch(_b.Val(input, s.A!), sections, origin));
    }
}
