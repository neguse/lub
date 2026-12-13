using System.Collections.Generic;

namespace Tcs;

// Bound syntax tree → bound tree, for one body. This is the one place that reads what the Binder wrote on the syntax nodes.
// A body with something this builder does not turn into a bound node gives null, and what it refused with where it is written (Refused): that body has no IL.
// What is left to refuse is what no backend runs (a form the binder accepts and the compile then reports).
//
// Where the meaning of a construct is steps on a value held once, the builder writes those steps (a BoundSequence over a temporary `__tcs_bN`):
// an object with an initializer (the object, then each member in order), `a?.b` (a, then the test, then `.b` on what was held),
// the text of an object whose class declares ToString() (the object, then the call when it is not null). A deconstruction is one node (BoundMultiAssign),
// because the order of its parts is not the order of statements: the order pass opens it.
public sealed class BoundBuilder : TempSource
{
    // What the builder refused, when it gave null: for each statement of the body (or for the expression that is the body), the first thing it has no bound node for
    public readonly List<Refusal> Refused = new List<Refusal>();

    // The member the body is of: what a numeric for looks through for a write to its limit
    private readonly Node? _member;

    // The statement or expression being built: where a refusal is reported
    private Node? _at;
    // Whether the statement being built has a refusal already (what follows the first one in a statement is a consequence of it)
    private bool _refused;

    public BoundBuilder(Node? member)
    {
        _member = member;
    }

    // Each statement of the body is built, also after one was refused: every statement that has no bound tree is reported
    public BoundBlock? Body(List<Node>? statements)
    {
        var stats = new List<BoundStat>();
        if (statements != null)
        {
            foreach (var s in statements)
            {
                int before = Refused.Count;
                _refused = false;
                _at = s;
                // A form the builder tried and then built in another way is not a refusal
                if (!Stat(s, stats)) No("statement " + s.Kind);
                else
                {
                    while (Refused.Count > before) Refused.RemoveAt(Refused.Count - 1);
                }
            }
        }
        return Refused.Count == 0 ? new BoundBlock(stats) : null;
    }

    // The body of a member written as one expression (`=> e`): the return of its value, or for a member that gives none the expression as a statement
    public BoundBlock? ExpressionBody(Node expr, bool returns)
    {
        _at = expr;
        var stats = new List<BoundStat>();
        if (!ExpressionStats(expr, returns ? null : TypeSym.VoidType, Origin(expr), stats))
        {
            No("expression " + expr.Kind);
            return null;
        }
        Refused.Clear();
        return new BoundBlock(stats);
    }

    // An expression that is not in a body: the initial value of a field, the default value of a parameter.
    // place is the type of where the value goes (null when it is not known: a null literal has no type of its own)
    public BoundExpr? Value(Node expr, TypeSym? place)
    {
        _at = expr;
        if (expr.Kind == NodeKind.NullLit)
        {
            if (place == null || !IsReference(place) && !IsNullable(place)) return NoExpr("null for " + (place != null ? place.Name : "?"));
            return new BoundLiteral(new ConstValue(ConstKind.Null), place, Origin(expr));
        }
        var outer = _declared;
        _declared = new List<BoundStat>();
        var value = Expr(expr);
        // A local declared by an expression that is not in a body has no body to be a local of
        if (value != null && _declared.Count > 0) value = NoExpr("declaration outside a body");
        _declared = outer;
        if (value == null) No("expression " + expr.Kind);
        else Refused.Clear();
        return value;
    }

    // The statements of an expression that is a whole body. result is the type the body gives: void for one that gives nothing (the expression is a statement),
    // null for a value that is not checked against a type. The locals the expression declares (`out var`, the variable of a pattern) are locals of that body
    private bool ExpressionStats(Node expr, TypeSym? result, IlPos origin, List<BoundStat> acc)
    {
        var outer = _declared;
        _declared = new List<BoundStat>();
        var built = new List<BoundStat>();
        bool ok;
        if (result != null && result.Kind == TypeKind.Void) ok = ExprStat(expr, origin, built);
        else
        {
            var value = Expr(expr);
            ok = value != null;
            if (value != null && result != null && !SameType(value.Type, result)) ok = No("value of " + value.Type.Name + " for " + result.Name);
            if (ok) built.Add(new BoundReturn(value, origin));
        }
        foreach (var d in _declared) acc.Add(d);
        foreach (var b in built) acc.Add(b);
        _declared = outer;
        return ok;
    }

    private bool No(string what)
    {
        if (!_refused && _at != null) Refused.Add(new Refusal(what, _at.File, _at.Pos));
        _refused = true;
        return false;
    }

    private BoundExpr? NoExpr(string what)
    {
        No(what);
        return null;
    }

    // ---- Statements ----

    private BoundBlock? Block(Node stmt)
    {
        var stats = new List<BoundStat>();
        if (stmt.Kind == NodeKind.Block)
        {
            if (stmt.List != null)
            {
                foreach (var s in stmt.List)
                {
                    if (!Stat(s, stats)) return null;
                }
            }
        }
        else if (!Stat(stmt, stats)) return null;
        return new BoundBlock(stats);
    }

    // The locals the expressions of the statement being built declare (`out var x`): they are declared before the statement
    private List<BoundStat> _declared = new List<BoundStat>();

    private bool Stat(Node stmt, List<BoundStat> acc)
    {
        // A block is its statements: each one declares its own locals before itself
        if (stmt.Kind == NodeKind.Block) return Statement(stmt, acc);
        var outer = _declared;
        _declared = new List<BoundStat>();
        var built = new List<BoundStat>();
        bool ok = Statement(stmt, built);
        foreach (var d in _declared) acc.Add(d);
        foreach (var b in built) acc.Add(b);
        _declared = outer;
        return ok;
    }

    private bool Statement(Node stmt, List<BoundStat> acc)
    {
        var outer = _at;
        _at = stmt;
        bool ok = StatementAt(stmt, acc);
        _at = outer;
        return ok;
    }

    private bool StatementAt(Node stmt, List<BoundStat> acc)
    {
        var origin = Origin(stmt);
        switch (stmt.Kind)
        {
            case NodeKind.Empty:
                return true;
            // The scope of a block is in the names of its locals (LocalNames gives each local of a body its own name)
            case NodeKind.Block:
                if (stmt.List != null)
                {
                    foreach (var s in stmt.List)
                    {
                        if (!Stat(s, acc)) return false;
                    }
                }
                return true;
            case NodeKind.Break:
                acc.Add(new BoundBreak(origin));
                return true;
            case NodeKind.Continue:
                acc.Add(new BoundContinue(origin));
                return true;
            case NodeKind.Return:
                {
                    BoundExpr? value = null;
                    if (stmt.A != null)
                    {
                        value = Expr(stmt.A);
                        if (value == null) return false;
                    }
                    acc.Add(new BoundReturn(value, origin));
                    return true;
                }
            case NodeKind.LocalDecl:
                {
                    if (stmt.List == null) return true;
                    foreach (var v in stmt.List)
                    {
                        if (v.Local == null) return No("local declaration");
                        if (!IsPlain(v.Local.Type)) return No("local of type " + v.Local.Type.Name);
                        BoundExpr? init = null;
                        if (v.A != null)
                        {
                            init = Expr(v.A);
                            if (init == null) return false;
                        }
                        acc.Add(new BoundLocalDecl(v.Local, init, LocalDisplayType(stmt, v.Local.Type), origin));
                    }
                    return true;
                }
            case NodeKind.ExprStmt:
                return ExprStat(stmt.A!, origin, acc);
            case NodeKind.DeconstructAssign:
                return Deconstruct(stmt, stmt.A!, origin, acc);
            case NodeKind.For:
                return For(stmt, origin, acc);
            case NodeKind.If:
                {
                    var cond = Expr(stmt.A!);
                    if (cond == null) return false;
                    var then = Block(stmt.B!);
                    if (then == null) return false;
                    BoundBlock? otherwise = null;
                    if (stmt.C != null)
                    {
                        otherwise = Block(stmt.C);
                        if (otherwise == null) return false;
                    }
                    acc.Add(new BoundIf(cond, then, otherwise, origin));
                    return true;
                }
            case NodeKind.Foreach:
                return Foreach(stmt, origin, acc);
            case NodeKind.Switch:
                return Switch(stmt, origin, acc);
            case NodeKind.While:
                {
                    var cond = Expr(stmt.A!);
                    if (cond == null) return false;
                    var body = Block(stmt.B!);
                    if (body == null) return false;
                    acc.Add(new BoundWhile(cond, body, null, origin));
                    return true;
                }
            case NodeKind.DoWhile:
                {
                    var body = Block(stmt.B!);
                    if (body == null) return false;
                    var cond = Expr(stmt.A!);
                    if (cond == null) return false;
                    if (cond.Type.Kind != TypeKind.Bool) return No("do while on " + cond.Type.Name);
                    acc.Add(new BoundDoWhile(body, cond, origin));
                    return true;
                }
        }
        return No("statement " + stmt.Kind);
    }

    // An expression as a statement: an assignment, `++` and `--`, a call, a `new`
    private bool ExprStat(Node e, IlPos origin, List<BoundStat> acc)
    {
        var at = Origin(e);
        BoundExpr? built;
        // `a?.M();`: the call runs when a is not null, and what it gives is dropped
        if (e.Kind == NodeKind.Call && e.CondTop && e.CondChain) return Chain(e, at, acc) != null;
        if (e.Kind == NodeKind.Assign)
        {
            built = Assign(e, at);
            // The value of `x ??= y` on a `T?` is the T it has afterwards: a statement drops it
            if (built is BoundConversion taken && taken.Kind == BoundConversionKind.FromNullable && taken.E is BoundCompoundAssign) built = taken.E;
        }
        else if (e.Kind == NodeKind.PostIncDec || e.Kind == NodeKind.PreIncDec) built = Step(e, at);
        // `new C();` runs the constructor and drops the object
        else if (e.Kind == NodeKind.Call || e.Kind == NodeKind.New) built = Expr(e);
        else return No("expression statement " + e.Kind);
        if (built == null) return false;
        acc.Add(new BoundExprStat(built, origin));
        return true;
    }

    // `for (init; cond; step) body`: a counting loop when IsNumericFor shows it is one, or else the init, then a while with the step, in a scope when the init declares
    private bool For(Node f, IlPos origin, List<BoundStat> acc)
    {
        if (IsNumericFor(f, _member)) return Count(f, origin, acc);
        Node? declaration = null;
        if (f.List != null && f.List.Count == 1 && f.List[0].Kind == NodeKind.LocalDecl) declaration = f.List[0];
        var loop = declaration != null ? new List<BoundStat>() : acc;
        if (declaration == null && f.List != null)
        {
            foreach (var init in f.List)
            {
                if (!ExprStat(init.Kind == NodeKind.ExprStmt ? init.A! : init, origin, loop)) return false;
            }
        }
        if (declaration != null && declaration.List != null)
        {
            foreach (var v in declaration.List)
            {
                if (v.Local == null) return No("local declaration");
                if (!IsPlain(v.Local.Type)) return No("local of type " + v.Local.Type.Name);
                BoundExpr? init = null;
                if (v.A != null)
                {
                    init = Expr(v.A);
                    if (init == null) return false;
                }
                loop.Add(new BoundLocalDecl(v.Local, init, v.Local.Type, origin));
            }
        }
        BoundExpr? cond = new BoundLiteral(ConstValue.OfBool(true), TypeSym.BoolType, origin);
        if (f.A != null) cond = Expr(f.A);
        if (cond == null) return false;
        var body = Block(f.B!);
        if (body == null) return false;
        var step = new List<BoundStat>();
        if (f.List2 != null)
        {
            foreach (var inc in f.List2)
            {
                if (!ExprStat(inc, origin, step)) return false;
            }
        }
        loop.Add(new BoundWhile(cond, body, new BoundBlock(step), origin));
        if (declaration != null) acc.Add(new BoundScope(new BoundBlock(loop), origin));
        return true;
    }

    // A numeric for over an int: the variable, its start and its limit are where IsNumericFor found them
    private bool Count(Node f, IlPos origin, List<BoundStat> acc)
    {
        var decl = f.List![0].List![0];
        var compare = StripConv(f.A!);
        var local = decl.Local!;
        // The variable is an int, a char or an enum of ints: a number the loop adds one to
        if (!IsPlain(local.Type) || !IsInteger(local.Type) && local.Type.Kind != TypeKind.Enum) return No("for over " + local.Type.Name);
        var start = Expr(decl.A!);
        if (start == null) return false;
        var limit = Expr(compare.B!);
        if (limit == null) return false;
        if (!IsInteger(start.Type) && start.Type.Kind != TypeKind.Enum || !IsInteger(limit.Type) && limit.Type.Kind != TypeKind.Enum) return No("for from " + start.Type.Name + " to " + limit.Type.Name);
        // The limit is read at every test: it is a value nothing changes
        if (!(limit is BoundLiteral || limit is BoundLocal)) return No("for limit");
        var body = Block(f.B!);
        if (body == null) return false;
        acc.Add(new BoundCount(local, start, limit, compare.Text == "<=", body, origin));
        return true;
    }

    // `foreach (T x in collection)` over a List, an array, a Queue or a HashSet whose elements are the type of x, over a Dictionary (x is a pair),
    // and over the keys or the values of a Dictionary
    private bool Foreach(Node f, IlPos origin, List<BoundStat> acc)
    {
        if (f.List != null && f.List.Count > 0) return ForeachDeconstruct(f, origin, acc);
        // `foreach (var r in s.EnumerateRunes())`: each character of the string
        var runes = StripConv(f.B!);
        if (runes.Kind == NodeKind.Call && runes.A != null && runes.A.Kind == NodeKind.Member && runes.A.Text == "EnumerateRunes" && runes.A.A != null && NaturalType(runes.A.A).Kind == TypeKind.String)
        {
            if (f.D != null || f.Local == null || f.Local.Type.Kind != TypeKind.Rune) return No("foreach over the runes of a string");
            var text = Expr(runes.A.A);
            if (text == null) return false;
            if (text.Type.Kind != TypeKind.String) return No("foreach over the runes of " + text.Type.Name);
            var each = Block(f.C!);
            if (each == null) return false;
            acc.Add(new BoundForeach(f.Local, text, each, origin));
            return true;
        }
        if (f.D != null) return ForeachConverted(f, origin, acc);
        var ct = f.B!.Type;
        string over = "foreach over " + (ct != null ? ct.Name : "?");
        if (ct == null) return No(over);
        var local = f.Local;
        BoundExpr? collection;
        if (IlTypes.IsDictCollection(ct))
        {
            if (f.Info != ForeachKind.Array) return No(over);
            collection = Expr(f.B);
            if (collection == null) return false;
            if (!SameType(collection.Type, ct)) return No("foreach over " + collection.Type.Name);
            if (local == null || local.IsConst || !SameType(local.Type, ct.Kind == TypeKind.KeyCollection ? ct.Arg(0) : ct.Arg(1))) return No("foreach variable");
        }
        else
        {
            if (!IsCollection(ct)) return No(over);
            TypeSym element;
            if (ct.Kind == TypeKind.Dict && f.Info == ForeachKind.Dict)
            {
                // The binder gives the variable the type of a pair
                if (local == null || local.Type.Kind != TypeKind.KeyValuePair || !IsPlain(local.Type)) return No("foreach variable");
                element = local.Type;
                if (!SameType(element.Arg(0), ct.Arg(0)) || !SameType(element.Arg(1), ct.Arg(1))) return No("foreach variable");
            }
            else if (ct.Kind == TypeKind.List && f.Info == ForeachKind.List || ct.Kind == TypeKind.Array && f.Info == ForeachKind.Array
                || ct.Kind == TypeKind.Queue && f.Info == ForeachKind.Queue || ct.Kind == TypeKind.HashSet && f.Info == ForeachKind.HashSet) element = ct.Elem;
            else return No(over);
            if (local == null || local.IsConst || !SameType(local.Type, element)) return No("foreach variable");
            collection = Expr(f.B);
            if (collection == null) return false;
            if (!SameType(collection.Type, ct)) return No("foreach over " + collection.Type.Name);
        }
        var body = Block(f.C!);
        if (body == null) return false;
        acc.Add(new BoundForeach(local, collection, body, origin));
        return true;
    }

    // `foreach (T x in collection)` where T is not the type of the elements: each element is converted to T where the body starts
    private bool ForeachConverted(Node f, IlPos origin, List<BoundStat> acc)
    {
        var ct = NaturalType(f.B!);
        bool part = IlTypes.IsDictCollection(ct) && IsPlain(ct);
        bool list = IsCollection(ct) && (ct.Kind == TypeKind.List || ct.Kind == TypeKind.Array || ct.Kind == TypeKind.Queue || ct.Kind == TypeKind.HashSet);
        if (!part && !list || f.Local == null || f.D!.B == null) return No("foreach with a conversion over " + ct.Name);
        var element = ct.Kind == TypeKind.ValueCollection ? ct.Arg(1) : ct.Elem;
        // The binder wrote the conversion as an expression on a local that stands for the element
        var item = StripConv(f.D.B).Local;
        if (item == null || !SameType(item.Type, element)) return No("foreach with a conversion");
        item.IlName = "__tcs_b" + _temps;
        _temps++;
        var collection = Expr(f.B!);
        if (collection == null) return false;
        if (!SameType(collection.Type, ct)) return No("foreach over " + collection.Type.Name);
        var converted = Expr(f.D);
        if (converted == null) return false;
        if (!SameType(converted.Type, f.Local.Type)) return No("foreach conversion of " + converted.Type.Name + " for " + f.Local.Type.Name);
        var body = Block(f.C!);
        if (body == null) return false;
        var stats = new List<BoundStat>();
        stats.Add(new BoundLocalDecl(f.Local, converted, f.Local.Type, origin));
        foreach (var b in body.Stats) stats.Add(b);
        acc.Add(new BoundForeach(item, collection, new BoundBlock(stats), origin));
        return true;
    }

    // `foreach (var (a, b) in list)`: each element goes to a temporary, and its members to the variables where the body starts
    private bool ForeachDeconstruct(Node f, IlPos origin, List<BoundStat> acc)
    {
        var ct = NaturalType(f.B!);
        if (!IsCollection(ct) || ct.Kind != TypeKind.List && ct.Kind != TypeKind.Array || f.D != null) return No("foreach deconstruction over " + ct.Name);
        var collection = Expr(f.B!);
        if (collection == null) return false;
        if (!SameType(collection.Type, ct)) return No("foreach over " + collection.Type.Name);
        var item = new LocalSym("__tcs_b" + _temps, ct.Elem);
        _temps++;
        BoundExpr holder = new BoundLocal(item, ct.Elem, origin);
        var members = MembersOf(ct.Elem, f.List!.Count);
        if (members == null || members.Count != f.List.Count) return No("foreach deconstruction of " + ct.Elem.Name);
        var stats = new List<BoundStat>();
        var writes = new List<BoundStat>();
        for (int i = 0; i < f.List.Count; i++)
        {
            var name = f.List[i];
            if (name.Local == null)
            {
                if (name.Text != "_") return No("foreach deconstruction");
                continue;
            }
            var value = Converted(Member(holder, members[i], origin), name.Local.Type, origin);
            if (value == null) return No("foreach deconstruction of " + members[i].Type.Name + " for " + name.Local.Type.Name);
            stats.Add(new BoundLocalDecl(name.Local, null, name.Local.Type, origin));
            writes.Add(new BoundExprStat(new BoundAssign(new BoundLocal(name.Local, name.Local.Type, origin), value, name.Local.Type, origin), origin));
        }
        var body = Block(f.C!);
        if (body == null) return false;
        foreach (var w in writes) stats.Add(w);
        foreach (var b in body.Stats) stats.Add(b);
        acc.Add(new BoundForeach(item, collection, new BoundBlock(stats), origin));
        return true;
    }

    // ---- Deconstruction ----
    // `(a, b[i], var c) = value`: C# evaluates the operands of the places on the left, then the right side, then writes the places from left to right

    private bool Deconstruct(Node targets, Node right, IlPos origin, List<BoundStat> acc)
    {
        var places = new List<BoundExpr>();
        var values = new List<BoundExpr>();
        var before = new List<BoundStat>();
        if (!DeconstructInto(targets, right, places, values, before, acc, origin)) return false;
        acc.Add(new BoundMultiAssign(places, new BoundBlock(before), values, origin));
        return true;
    }

    private static Node TupleElement(Node e)
    {
        return e.Kind == NodeKind.Arg ? e.A! : e;
    }

    // One target (a place, a declaration, a discard, or a list of targets) and what is written for it on the right.
    // A value is evaluated into a temporary of before; a declared variable is declared in decls
    private bool DeconstructInto(Node target, Node right, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, IlPos origin)
    {
        var t = StripConv(target);
        var rhs = right;
        while (rhs.Kind == NodeKind.Paren && rhs.A != null) rhs = rhs.A;
        if (t.Kind == NodeKind.DeconstructAssign || t.Kind == NodeKind.Tuple)
        {
            int n = t.List != null ? t.List.Count : 0;
            // A tuple written on the right gives each target its own element
            if (rhs.Kind == NodeKind.Tuple)
            {
                if (rhs.List == null || rhs.List.Count != n) return No("deconstruction of a tuple of another size");
                for (int i = 0; i < n; i++)
                {
                    if (!DeconstructInto(TupleElement(t.List![i]), TupleElement(rhs.List[i]), places, values, before, decls, origin)) return false;
                }
                return true;
            }
            var whole = Expr(rhs);
            if (whole == null) return false;
            return DeconstructValue(t, Temp(whole, before), places, values, before, decls, origin);
        }
        var place = DeconstructPlace(t, decls, origin);
        if (place == null) return false;
        var value = Given(rhs, place.Type);
        if (value == null) return false;
        var held = Temp(value, before);
        if (place is BoundDiscard) return true;
        var converted = Converted(held, place.Type, origin);
        if (converted == null) return No("deconstruction of " + value.Type.Name + " for " + place.Type.Name);
        places.Add(place);
        values.Add(converted);
        return true;
    }

    // The members of a value held in a temporary go to the targets of a list
    private bool DeconstructValue(Node list, BoundExpr holder, List<BoundExpr> places, List<BoundExpr> values, List<BoundStat> before, List<BoundStat> decls, IlPos origin)
    {
        int n = list.List != null ? list.List.Count : 0;
        var members = MembersOf(holder.Type, n);
        if (members == null || members.Count != n) return No("deconstruction of " + holder.Type.Name);
        for (int i = 0; i < n; i++)
        {
            var t = StripConv(TupleElement(list.List![i]));
            var member = Member(holder, members[i], origin);
            if (t.Kind == NodeKind.DeconstructAssign || t.Kind == NodeKind.Tuple)
            {
                if (!DeconstructValue(t, Temp(member, before), places, values, before, decls, origin)) return false;
                continue;
            }
            var place = DeconstructPlace(t, decls, origin);
            if (place == null) return false;
            if (place is BoundDiscard) continue;
            var converted = Converted(member, place.Type, origin);
            if (converted == null) return No("deconstruction of " + member.Type.Name + " for " + place.Type.Name);
            places.Add(place);
            values.Add(converted);
        }
        return true;
    }

    // A target that is not a list: a variable it declares (declared in decls), a discard, or a place
    private BoundExpr? DeconstructPlace(Node t, List<BoundStat> decls, IlPos origin)
    {
        if (t.Kind == NodeKind.PatDiscard || t.Kind == NodeKind.Name && t.Text == "_" && t.Info != RefKind.Local && t.Sym == null && t.Local == null)
            return new BoundDiscard(t.Type != null && IsPlain(t.Type) ? t.Type : TypeSym.ObjectType, origin);
        if (t.Kind == NodeKind.PatDecl)
        {
            if (t.Local == null || !IsPlain(t.Local.Type)) return NoExpr("deconstruction declaration");
            decls.Add(new BoundLocalDecl(t.Local, null, t.Local.Type, origin));
            return new BoundLocal(t.Local, t.Local.Type, origin);
        }
        return Target(t);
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

    private static BoundExpr Member(BoundExpr holder, BoundPart part, IlPos origin)
    {
        return new BoundField(holder, part.Sym, part.Type, origin);
    }

    // A value as a value of the type of the place it goes to: the same, an integer as a float, and a T as a `T?`. Null when it is none of these
    private static BoundExpr? Converted(BoundExpr value, TypeSym to, IlPos origin)
    {
        if (SameType(value.Type, to)) return value;
        if (IsNullable(to) && !IsNullable(value.Type))
        {
            var held = Converted(value, to.Elem, origin);
            return held != null ? new BoundConversion(BoundConversionKind.ToNullable, held, to, origin) : null;
        }
        if (IsFloat(to) && IsInteger(value.Type))
        {
            if (value is BoundLiteral lit && lit.Value.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfFloat((float)lit.Value.I), to, origin);
            return new BoundConversion(BoundConversionKind.IntToFloat, value, to, origin);
        }
        return Widened(value, to, origin);
    }

    // `d.Keys` and `d.Values`: a copy of the keys or of the values of a Dictionary, taken where it is evaluated
    private BoundExpr? DictionaryPart(Node x)
    {
        var s = x.Sym;
        var t = x.Type;
        if (x.Kind != NodeKind.Member || Linked(x) || s == null || t == null || x.A == null || x.A.Info == RefKind.Type || x.Info != RefKind.Property) return NoExpr("keys or values of a Dictionary");
        if (!(s.Builtin == "Dict.Keys" && t.Kind == TypeKind.KeyCollection) && !(s.Builtin == "Dict.Values" && t.Kind == TypeKind.ValueCollection)) return NoExpr("keys or values of a Dictionary");
        var dt = x.A.Type;
        if (dt == null || dt.Kind != TypeKind.Dict || !IsCollection(dt) || t.Args == null || t.Args.Count != 2 || !SameType(t.Arg(0), dt.Arg(0)) || !SameType(t.Arg(1), dt.Arg(1))) return NoExpr("keys or values of " + (dt != null ? dt.Name : "?"));
        var recv = Expr(x.A);
        if (recv == null) return null;
        if (!SameType(recv.Type, dt)) return NoExpr("keys or values of " + recv.Type.Name);
        return new BoundBuiltinMember(recv, s, t, Origin(x));
    }

    // ---- Decisions over one input: is, switch ----

    // The input of a decision, with the type the patterns were bound for
    private BoundExpr? DecisionInput(Node input)
    {
        var built = Expr(input);
        if (built == null) return null;
        if (!SameType(NaturalType(input), built.Type)) return NoExpr("pattern on a converted input");
        return built;
    }

    // `input is pattern`. The variable of the pattern is declared before the statement
    private BoundExpr? Is(Node test, IlPos origin)
    {
        if (test.Type == null || test.Type.Kind != TypeKind.Bool) return NoExpr("is");
        var input = DecisionInput(test.A!);
        if (input == null) return null;
        var c = Case(test.B!, null, input.Type);
        if (c == null) return null;
        if (c.Local != null) _declared.Add(new BoundLocalDecl(c.Local, null, c.Local.Type, origin));
        return new BoundIs(input, c.Pattern, c.Local, test.Type, origin);
    }

    // A pattern in the root position (the right side of is, a case, an arm), where it can have a variable, and its `when`
    private BoundCase? Case(Node p, Node? when, TypeSym input)
    {
        LocalSym? local = null;
        BoundPattern? pattern;
        // `T _` is the type pattern T
        bool named = p.Local != null && p.Text != "_";
        if (p.Kind == NodeKind.PatDecl)
        {
            if (p.Type == null || !IsTested(input, p.Type)) return NoCase("pattern " + (p.Type != null ? p.Type.Name : "?") + " on " + input.Name);
            pattern = new BoundTypePattern(p.Type, Origin(p));
            if (named)
            {
                if (!SameType(p.Local!.Type, p.Type)) return NoCase("pattern variable");
                // A variable of a value type takes the value of an input of that type, or of a `T?` of it: the IL has no way to take one out of an object
                // On an input of a type parameter that is decided where the body is closed (Instantiator)
                if (input.Kind != TypeKind.TypeParam && !TakesValue(input, p.Type)) return NoCase("pattern variable of " + p.Type.Name + " on " + input.Name);
                local = p.Local;
            }
        }
        // `var x` takes the input as it is
        else if (p.Kind == NodeKind.PatVar)
        {
            pattern = new BoundAnyPattern(Origin(p));
            if (named)
            {
                if (!SameType(p.Local!.Type, input)) return NoCase("pattern variable");
                local = p.Local;
            }
        }
        else if (p.Kind == NodeKind.PatProp && p.Local != null)
        {
            pattern = Property(p, input);
            if (pattern == null) return null;
            if (named)
            {
                var held = p.A != null ? p.Type! : IsNullable(input) ? input.Elem : input;
                if (!IsPlain(p.Local.Type) || !SameType(p.Local.Type, held)) return NoCase("pattern variable");
                local = p.Local;
            }
        }
        else pattern = Pattern(p, input);
        if (pattern == null) return null;
        BoundExpr? condition = null;
        if (when != null)
        {
            condition = Expr(when);
            if (condition == null) return null;
            if (condition.Type.Kind != TypeKind.Bool) return NoCase("when");
        }
        return new BoundCase(pattern, local, condition);
    }

    // Whether an input of this type has a test in the IL for being of the type target (what IlGen gives one for):
    // a class or an interface (whatever the input: a backend says which inputs it tests); a value type, for an input of that type or a `T?` of it;
    // a string, a bool, a number or an enum, for an object that may hold one; a collection, for an input of that same type (it is one when it is not null)
    private static bool IsTested(TypeSym input, TypeSym target)
    {
        if (!IsPlain(input) || !IsPlain(target)) return false;
        if (IsObject(target)) return true;
        // `is T?` tests what `is T` tests
        if (IsNullable(target)) target = target.Elem;
        if (target.IsValueType && (SameType(input, target) || IsNullable(input) && SameType(input.Elem, target))) return true;
        // A char has no test: the IL does not tell a char in a box from another number
        if (target.Kind == TypeKind.String || target.Kind == TypeKind.Bool || target.Kind == TypeKind.Enum || IsInteger(target) && target.Kind != TypeKind.Char || IsFloat(target)) return true;
        if (IsCollection(target)) return SameType(input, target);
        return false;
    }

    /// <summary>型 type の pattern の変数が、型 input の入力から値を受け取れるか。値型の変数は、その型か、その型の `T?` の入力からだけ受け取る (IL は object から値を取り出せない)。</summary>
    public static bool TakesValue(TypeSym input, TypeSym type)
    {
        return !type.IsValueType || SameType(input, type) || IsNullable(input) && SameType(input.Elem, type);
    }

    private BoundCase? NoCase(string what)
    {
        No(what);
        return null;
    }

    private BoundPattern? NoPattern(string what)
    {
        No(what);
        return null;
    }

    // The type a pattern that tests a type gives the input when it matches (null for a pattern that tests none): what the right side of `and` is tested on
    private static TypeSym? NarrowedBy(Node p, TypeSym input)
    {
        if (p.Kind == NodeKind.PatType || p.Kind == NodeKind.PatDecl) return p.Type;
        if (p.Kind == NodeKind.PatProp) return p.A != null ? p.Type : IsNullable(input) ? input.Elem : null;
        return null;
    }

    // A pattern on an input of the type given. A pattern has a variable only in the root position (Case)
    private BoundPattern? Pattern(Node p, TypeSym input)
    {
        var origin = Origin(p);
        switch (p.Kind)
        {
            case NodeKind.PatDiscard:
                return new BoundAnyPattern(origin);
            case NodeKind.PatConst:
                {
                    var value = PatternConstant(p.A!, input);
                    if (value == null) return null;
                    return new BoundConstantPattern(value, origin);
                }
            case NodeKind.PatRel:
                {
                    var held = IlTypes.UnwrapNullable(input);
                    BoundBinaryOp op;
                    bool known = p.Text == "<" || p.Text == "<=" || p.Text == ">" || p.Text == ">=";
                    if (!known || !IsPlain(input) || !OperatorOf(p.Text, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op)) return NoPattern("pattern " + p.Text + " on " + input.Name);
                    if (IlTypes.IsUIntEnum(held)) op = Unsigned(op);
                    var value = PatternConstant(p.A!, input);
                    if (value == null) return null;
                    if (value.Value.Kind == ConstKind.Null) return NoPattern("pattern " + p.Text + " null");
                    return new BoundRelationalPattern(op, value, origin);
                }
            case NodeKind.PatType:
                if (p.Type == null || !IsTested(input, p.Type)) return NoPattern("pattern " + (p.Type != null ? p.Type.Name : "?") + " on " + input.Name);
                return new BoundTypePattern(p.Type, origin);
            case NodeKind.PatNot:
                {
                    var inner = Pattern(p.A!, input);
                    if (inner == null) return null;
                    return new BoundNotPattern(inner, origin);
                }
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                {
                    var left = Pattern(p.A!, input);
                    if (left == null) return null;
                    // The right side of `and` after a pattern that tests a type is bound for an input of that type
                    var narrowed = p.Kind == NodeKind.PatAnd ? NarrowedBy(p.A!, input) : null;
                    if (narrowed != null && (SameType(narrowed, input) || !IsPlain(narrowed))) narrowed = null;
                    var right = Pattern(p.B!, narrowed != null ? narrowed : input);
                    if (right == null) return null;
                    if (p.Kind == NodeKind.PatAnd) return new BoundAndPattern(left, right, narrowed, origin);
                    return new BoundOrPattern(left, right, origin);
                }
            case NodeKind.PatProp:
                if (p.Local != null) return NoPattern("pattern variable inside a pattern");
                return Property(p, input);
            case NodeKind.PatDecl:
            case NodeKind.PatVar:
                return NoPattern("pattern variable inside a pattern");
        }
        return NoPattern("pattern " + p.Kind);
    }

    // The constant of a constant or relational pattern, of the type of the input (of T for a `T?` input; a string for an object input). null has the type of the input
    private BoundLiteral? PatternConstant(Node value, TypeSym input)
    {
        var origin = Origin(value);
        var c = value.HasConst ? value.Const : null;
        var x = value;
        while ((x.Kind == NodeKind.Paren || x.Kind == NodeKind.Conv || x.Kind == NodeKind.Cast) && (x.Kind == NodeKind.Cast ? x.B : x.A) != null) x = x.Kind == NodeKind.Cast ? x.B! : x.A!;
        if (x.Kind == NodeKind.NullLit) c = new ConstValue(ConstKind.Null);
        // A member of an enum is its number
        if (c == null && x.Sym != null && x.Sym.Kind == SymKind.EnumMember && x.Sym.ConstVal != null) c = ConstValue.OfInt(x.Sym.ConstVal.I);
        if (c == null || !IsPlain(input))
        {
            No("pattern constant on " + input.Name);
            return null;
        }
        var held = IlTypes.UnwrapNullable(input);
        if (c.Kind == ConstKind.Null)
        {
            if (IsReference(input) || IsNullable(input)) return new BoundLiteral(c, input, origin);
        }
        else
        {
            if (IsInteger(held) && c.Kind == ConstKind.Int) return new BoundLiteral(c, held, origin);
            if (held.Kind == TypeKind.Enum && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfInt(c.I), held, origin);
            if (IsFloat(held) && c.Kind == ConstKind.Float) return new BoundLiteral(c, held, origin);
            if (IsFloat(held) && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfFloat((float)c.I), held, origin);
            if (held.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundLiteral(c, held, origin);
            if ((held.Kind == TypeKind.String || held.Kind == TypeKind.Object) && c.Kind == ConstKind.String) return new BoundLiteral(c, TypeSym.StringType, origin);
        }
        No("pattern constant " + c.Kind + " on " + input.Name);
        return null;
    }

    // A property pattern `T { A: p, B: q }` or `{ A: p }` on an object, a struct or a `T?` of a struct:
    // each member is a field or a property with a get accessor of the type the pattern tests
    private BoundPattern? Property(Node p, TypeSym input)
    {
        var origin = Origin(p);
        TypeSym? target = p.A != null ? p.Type : null;
        var holder = target != null ? target : IsNullable(input) ? input.Elem : input;
        // A member of a built-in type (the Count of a List) is read as a field: the backends say which of them they have
        bool builtin = target == null && (IsCollection(input) || input.Kind == TypeKind.String);
        // `{ }` with no member is the test that the input is not null: any input has it
        bool own = target != null && target.IsValueType && (SameType(input, target) || IsNullable(input) && SameType(input.Elem, target));
        bool bare = (target == null || own) && (p.List == null || p.List.Count == 0) && IsPlain(input);
        bool known = bare || builtin || IsObject(input) || IsStruct(input) || IsNullable(input) && IsStruct(input.Elem) || input.Kind == TypeKind.Object && target != null;
        if (!known || !builtin && !bare && (!IsObject(holder) && !IsStruct(holder) || holder.Decl == null && holder.Kind != TypeKind.Tuple)) return NoPattern("property pattern on " + input.Name);
        if (target != null && (!IsTested(input, target) || target.IsValueType && !own)) return NoPattern("property pattern " + target.Name + " on " + input.Name);
        var members = new List<BoundMemberPattern>();
        if (p.List != null)
        {
            foreach (var sub in p.List)
            {
                var s = sub.Sym;
                if (sub.Text == "" || s == null || s.IsStatic || (s.Builtin != "") != builtin || sub.A == null || sub.Type == null || !IsPlain(sub.Type)) return NoPattern("property pattern member");
                bool element = builtin || holder.Kind == TypeKind.Tuple && s.Kind == SymKind.Field && s.Owner == null;
                if (!element && (s.Owner == null || s.Owner != holder.Decl)) return NoPattern("property pattern member of another type");
                bool accessed = sub.Info == RefKind.Property && IsAccessed(s);
                if (!accessed && !element && (sub.Info != RefKind.Field && sub.Info != RefKind.Property || !IsStorage(s) || holder.Kind == TypeKind.Interface)) return NoPattern("property pattern member: " + NotStorage(s));
                if (accessed && !s.HasGetter) return NoPattern("property pattern member");
                var inner = Pattern(sub.A, sub.Type);
                if (inner == null) return null;
                members.Add(new BoundMemberPattern(s, accessed, sub.Type, inner));
            }
        }
        return new BoundPropertyPattern(target, members, origin);
    }

    private bool Switch(Node sw, IlPos origin, List<BoundStat> acc)
    {
        var input = DecisionInput(sw.A!);
        if (input == null) return false;
        var sections = new List<BoundSwitchSection>();
        bool hasDefault = false;
        if (sw.List != null)
        {
            foreach (var section in sw.List)
            {
                var cases = new List<BoundCase>();
                bool isDefault = false;
                if (section.List != null)
                {
                    foreach (var label in section.List)
                    {
                        if (label.Kind == NodeKind.DefaultLabel)
                        {
                            if (hasDefault) return No("switch with two default labels");
                            hasDefault = true;
                            isDefault = true;
                            continue;
                        }
                        if (label.Kind != NodeKind.CaseLabel || label.A == null) return No("switch label");
                        var c = Case(label.A, label.B, input.Type);
                        if (c == null) return false;
                        cases.Add(c);
                    }
                }
                var body = new List<BoundStat>();
                if (section.List2 != null)
                {
                    foreach (var stmt in section.List2)
                    {
                        if (!Stat(stmt, body)) return false;
                    }
                }
                sections.Add(new BoundSwitchSection(cases, isDefault, new BoundBlock(body), Origin(section)));
            }
        }
        acc.Add(new BoundSwitch(input, sections, origin));
        return true;
    }

    // A switch expression: each arm is a case and the value it gives, of the type of the expression
    private BoundExpr? SwitchValue(Node sx, IlPos origin)
    {
        if (!IsPlain(sx.Type) || sx.List == null || sx.List.Count == 0) return NoExpr("switch expression of type " + (sx.Type != null ? sx.Type.Name : "?"));
        var input = DecisionInput(sx.A!);
        if (input == null) return null;
        var arms = new List<BoundSwitchArm>();
        foreach (var arm in sx.List)
        {
            if (arm.A == null || arm.C == null) return NoExpr("switch arm");
            var c = Case(arm.A, arm.B, input.Type);
            if (c == null) return null;
            var value = Expr(arm.C);
            if (value == null) return null;
            if (!SameType(value.Type, sx.Type!)) return NoExpr("switch arm of " + value.Type.Name + " for " + sx.Type!.Name);
            arms.Add(new BoundSwitchArm(c, value));
        }
        return new BoundSwitchValue(input, arms, sx.Type!, origin);
    }

    // ---- Types ----

    // The types whose values this builder handles so far: int, float, bool, string, char, byte, Utf8Bytes, the enums, the classes and interfaces the program declares,
    // and the arrays, Lists, Dictionaries, HashSets and Queues of these
    private static bool IsPlain(TypeSym? t)
    {
        if (t == null) return false;
        switch (t.Kind)
        {
            // A value of a type parameter: what it holds is known where the generic type or method is closed
            case TypeKind.TypeParam:
                return true;
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
            case TypeKind.String:
            // A char and a byte are integers: a value of one is read, written, compared, converted to int and written as text. Arithmetic on one is on its int
            case TypeKind.Char:
            case TypeKind.Byte:
            // The other integers that run as an int: uint, and short, sbyte and ushort. A double is computed as a float
            case TypeKind.UInt:
            case TypeKind.Short:
            case TypeKind.Double:
            // A Rune is the number of its character, and a Random an object of the runtime
            case TypeKind.Rune:
            case TypeKind.Random:
            // The bytes of a string: a value that is never null and never changes
            case TypeKind.Utf8Bytes:
            // Any object, or a number, a bool, a char or an enum in a box
            case TypeKind.Object:
                return true;
            case TypeKind.Class:
            case TypeKind.Interface:
                {
                    if (t.Decl == null) return false;
                    if (t.Args != null)
                    {
                        foreach (var a in t.Args)
                        {
                            if (!IsPlain(a)) return false;
                        }
                    }
                    return true;
                }
            // A struct the program or the host declares, and a tuple (a struct whose fields are Item1, Item2, ...)
            case TypeKind.Struct:
            case TypeKind.Tuple:
                {
                    if (t.Kind == TypeKind.Struct && t.Decl == null) return false;
                    if (t.Kind == TypeKind.Tuple && t.Args == null) return false;
                    if (t.Args != null)
                    {
                        foreach (var a in t.Args)
                        {
                            if (!IsPlain(a)) return false;
                        }
                    }
                    return true;
                }
            case TypeKind.Enum:
                return t.Decl != null;
            // A value or nothing: `T?` of a value type (a number, a bool, an enum, a struct, a Utf8Bytes, a type parameter that is limited to structs)
            case TypeKind.Nullable:
                return t.Args != null && t.Args.Count == 1 && (t.Elem.IsValueType || t.Elem.Kind == TypeKind.TypeParam) && t.Elem.Kind != TypeKind.Nullable && IsPlain(t.Elem);
            case TypeKind.Array:
            case TypeKind.List:
            case TypeKind.Queue:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem);
            case TypeKind.HashSet:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem);
            case TypeKind.Dict:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A pair of a key and a value of a Dictionary: a value that is never null and never changes
            case TypeKind.KeyValuePair:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A copy of the keys or of the values of a Dictionary, in the order they were added
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A function value: an Action, a Func, a Comparison or a Predicate over these types
            case TypeKind.Delegate:
                {
                    if (t.Args == null || t.Ret == null || t.Ret.Kind != TypeKind.Void && !IsPlain(t.Ret)) return false;
                    foreach (var p in t.Args)
                    {
                        if (!IsPlain(p)) return false;
                    }
                    return true;
                }
        }
        return false;
    }

    // A type of the elements of a collection
    private static bool IsElement(TypeSym? t)
    {
        return IsPlain(t);
    }

    // `T?` of a value type this builder handles
    private static bool IsNullable(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Nullable && IsPlain(t);
    }

    // An array or one of the built-in collections, of types this builder handles
    private static bool IsCollection(TypeSym? t)
    {
        if (t == null || !IsPlain(t)) return false;
        return t.Kind == TypeKind.Array || t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue;
    }

    // The name the table of built-in members (Builtins) gives the type of a receiver, or "" for a type whose built-in members are not built here
    private static string BuiltinOwner(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Array: return "Array";
            case TypeKind.List: return "List";
            case TypeKind.Dict: return "Dictionary";
            case TypeKind.HashSet: return "HashSet";
            case TypeKind.Queue: return "Queue";
            case TypeKind.String: return "string";
            case TypeKind.Utf8Bytes: return "Utf8Bytes";
        }
        return "";
    }

    private static bool IsObject(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface) && IsPlain(t);
    }

    // A type whose values can be null: a string, an object of the program, a collection, an object, a function value,
    // and a type parameter that is not limited to structs (its null is the null of its argument)
    private static bool IsReference(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.String || t.Kind == TypeKind.Object || t.Kind == TypeKind.Random || IsObject(t) || IsCollection(t) || IsFunction(t) || t.Kind == TypeKind.TypeParam && !t.IsStructParam);
    }

    // An integer that runs as an int: an int, a uint, a char, a byte, a short, an sbyte or a ushort
    private static bool IsInteger(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Int || t.Kind == TypeKind.UInt || t.Kind == TypeKind.Char || t.Kind == TypeKind.Byte || t.Kind == TypeKind.Short);
    }

    private static bool IsFloat(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Float || t.Kind == TypeKind.Double);
    }

    // A struct the program declares, or a tuple
    private static bool IsStruct(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Struct || t.Kind == TypeKind.Tuple) && IsPlain(t);
    }

    // A type whose values take a call of a method the program declares: an object of the program, and a value of a type parameter (the method is of an interface it is limited to)
    private static bool IsReceiver(TypeSym? t)
    {
        return IsObject(t) || IsStruct(t) || t != null && t.Kind == TypeKind.TypeParam;
    }

    private static bool IsFunction(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Delegate && IsPlain(t);
    }

    // ---- Expressions ----

    // ---- `?.` and `?[]` ----
    // The binder marks every node of a chain (CondChain), its outermost node (CondTop), and each `?.` and `?[` (Value 1).
    // Inside a chain a node has the type it has when the receiver is not null in Type2 (Type is the type of the whole, a `T?` for a value).
    // `a?.b.c(d)` evaluates a once; when it is not null the value is `a.b.c(d)` (of a value type: the `T?` that has it), and else null: nothing after the `?.` is evaluated.
    // A `T?` receiver is not null when it has a value, and what follows is on the value it has. The next `?.` of the chain does the same on what comes before it

    // The node an expression that is built stands for (the receiver of a `?.`, already evaluated), and the expression it is
    private Node? _held;
    private BoundExpr? _heldValue;
    // The top of the chain being built, and the `?.` whose receiver is held
    private Node? _chain;
    private Node? _link;

    // A `?.` or `?[` that is not the one being built on its held receiver: it is built only as the link of its chain
    private bool Linked(Node n)
    {
        return n.Value == 1 && n != _link && n != _held;
    }

    // The call that follows the `?.` being built is part of the link
    private bool LinkedCall(Node call)
    {
        return call.Value == 1 && call != _link && call.A != _link;
    }

    private static bool IsLink(Node n)
    {
        return (n.Kind == NodeKind.Member || n.Kind == NodeKind.Index || n.Kind == NodeKind.Call) && n.Value == 1;
    }

    // The nodes of a chain from the outermost to the first `?.`
    private static List<Node> ChainPath(Node top)
    {
        var path = new List<Node>();
        var n = top;
        while (true)
        {
            path.Add(n);
            if (IsLink(n) && (n.A == null || !StripConv(n.A).CondChain)) break;
            Node? next = n.Kind == NodeKind.Member || n.Kind == NodeKind.Call || n.Kind == NodeKind.Index || n.Kind == NodeKind.Conv ? n.A : null;
            if (next == null || !(next.CondChain || next.Kind == NodeKind.Conv && StripConv(next).CondChain)) break;
            n = next;
        }
        return path;
    }

    // A chain in the position of a value, or with stats as a statement (what it gives is dropped: the statements go to stats, and the result is not null when it is built)
    private BoundExpr? Chain(Node top, IlPos origin, List<BoundStat>? stats)
    {
        var path = ChainPath(top);
        var first = path[path.Count - 1];
        if (!IsLink(first) || first.A == null) return NoExpr("conditional access");
        var whole = top.Type;
        var saved = new List<TypeSym?>();
        foreach (var n in path)
        {
            saved.Add(n.Type);
            if (n.CondChain && n.Type2 != null) n.Type = n.Type2;
        }
        var outer = _chain;
        _chain = top;
        BoundExpr? result = null;
        var receiver = Expr(first.A);
        if (receiver != null) result = Link(receiver, path, path.Count - 1, 0, origin, stats);
        _chain = outer;
        for (int i = 0; i < path.Count; i++) path[i].Type = saved[i];
        if (result != null && stats == null && (whole == null || !SameType(result.Type, whole))) return NoExpr("conditional access of " + result.Type.Name + " for " + (whole != null ? whole.Name : "?"));
        return result;
    }

    // receiver is evaluated once; when it is not null, path[bottom..top] on it (path[bottom] is the `?.`)
    private BoundExpr? Link(BoundExpr receiver, List<Node> path, int bottom, int top, IlPos origin, List<BoundStat>? stats)
    {
        var rt = receiver.Type;
        if (!IsReference(rt) && !IsNullable(rt)) return NoExpr("conditional access on " + rt.Name);
        var before = new List<BoundStat>();
        var held = Temp(receiver, before);
        BoundExpr some;
        BoundExpr on = held;
        if (IsNullable(rt))
        {
            some = new BoundUnary(BoundUnaryOp.HasValue, held, TypeSym.BoolType, origin);
            on = new BoundConversion(BoundConversionKind.FromNullable, held, rt.Elem, origin);
        }
        else some = new BoundBinary(rt.Kind == TypeKind.String ? BoundBinaryOp.StringNe : BoundBinaryOp.RefNe, held, new BoundLiteral(new ConstValue(ConstKind.Null), rt, origin), TypeSym.BoolType, origin);
        var inner = stats != null ? new List<BoundStat>() : null;
        var value = WhenNotNull(path, bottom, top, on, origin, inner);
        if (value == null) return null;
        if (stats != null)
        {
            foreach (var b in before) stats.Add(b);
            stats.Add(new BoundIf(some, new BoundBlock(inner!), null, origin));
            return held;
        }
        // A value of a value type is the `T?` that has it
        if (value.Type.IsValueType && !IsNullable(value.Type))
        {
            if (!IsPlain(TypeSym.NullableOf(value.Type))) return NoExpr("conditional access of " + value.Type.Name);
            value = new BoundConversion(BoundConversionKind.ToNullable, value, TypeSym.NullableOf(value.Type), origin);
        }
        if (!IsReference(value.Type) && !IsNullable(value.Type)) return NoExpr("conditional access of " + value.Type.Name);
        BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), value.Type, origin);
        return new BoundSequence(before, new BoundConditional(some, value, none, value.Type, origin), value.Type, origin);
    }

    // path[bottom..top] on the receiver on, which is not null. With stats, the statements that evaluate it (and the result is not null when they are built)
    private BoundExpr? WhenNotNull(List<Node> path, int bottom, int top, BoundExpr on, IlPos origin, List<BoundStat>? stats)
    {
        // The next `?.` of the chain: what comes before it is its receiver
        for (int i = bottom - 1; i >= top; i--)
        {
            if (!IsLink(path[i])) continue;
            var inner = WhenNotNull(path, bottom, i + 1, on, origin, null);
            if (inner == null) return null;
            return Link(inner, path, i, top, origin, stats);
        }
        // The `?.` itself: a member, an element, or (with the call that follows a member) a call
        var link = path[bottom];
        int at = bottom;
        if (link.Kind == NodeKind.Member && bottom - 1 >= top && path[bottom - 1].Kind == NodeKind.Call && path[bottom - 1].A == link) at = bottom - 1;
        var outerHeld = _held;
        var outerValue = _heldValue;
        var outerLink = _link;
        var outerChain = _chain;
        var receiver = link.A!;
        var receiverType = receiver.Type;
        receiver.Type = on.Type;
        _held = receiver;
        _heldValue = on;
        _link = link;
        _chain = path[at];
        var built = Expr(path[at]);
        receiver.Type = receiverType;
        // The rest of the chain, on what the `?.` gave
        if (built != null && at != top)
        {
            _held = path[at];
            _heldValue = built;
            _link = null;
            _chain = path[top];
            built = Expr(path[top]);
        }
        _held = outerHeld;
        _heldValue = outerValue;
        _link = outerLink;
        _chain = outerChain;
        if (built == null || stats == null) return built;
        if (!(built is BoundCall || built is BoundBuiltinCall || built is BoundInvoke || built is BoundOutCall)) return NoExpr("conditional access as a statement");
        stats.Add(new BoundExprStat(built, origin));
        return built;
    }

    private BoundExpr? Expr(Node e)
    {
        var outer = _at;
        _at = e;
        var built = ExprAt(e);
        _at = outer;
        return built;
    }

    private BoundExpr? ExprAt(Node e)
    {
        var origin = Origin(e);
        if (_held != null && e == _held) return _heldValue;
        if (e.CondTop && e.CondChain && e != _chain) return Chain(e, origin, null);
        switch (e.Kind)
        {
            case NodeKind.Paren:
                return Expr(e.A!);
            // checked and unchecked set the context of the + - * and the negations of ints written inside them
            case NodeKind.Checked:
                {
                    bool outer = _checked;
                    _checked = e.Value == 1;
                    var inner = Expr(e.A!);
                    _checked = outer;
                    return inner;
                }
            case NodeKind.IntLit:
                if (e.Const == null || e.Type == null || !IsInteger(e.Type) || e.Const.Kind != ConstKind.Int) return NoExpr("literal");
                return new BoundLiteral(e.Const, e.Type, origin);
            case NodeKind.FloatLit:
                if (e.Const == null || e.Type == null || !IsFloat(e.Type) || e.Const.Kind != ConstKind.Float) return NoExpr("literal");
                return new BoundLiteral(e.Const, e.Type, origin);
            case NodeKind.BoolLit:
                return new BoundLiteral(ConstValue.OfBool(e.Value != 0), e.Type!, origin);
            case NodeKind.StringLit:
                return new BoundLiteral(ConstValue.OfString(e.Text), e.Type!, origin);
            case NodeKind.CharLit:
                if (e.Type == null || e.Type.Kind != TypeKind.Char) return NoExpr("literal");
                return new BoundLiteral(ConstValue.OfInt(e.Value), e.Type, origin);
            case NodeKind.InterpString:
                return Interpolation(e, origin);
            case NodeKind.This:
                if (!IsObject(e.Type) && !IsStruct(e.Type)) return NoExpr("this of type " + (e.Type != null ? e.Type.Name : "?"));
                return new BoundThis(e.Type!, origin);
            case NodeKind.Name:
                return Name(e, origin);
            case NodeKind.Member:
                return Member(e, origin);
            case NodeKind.Call:
                return Call(e, origin);
            case NodeKind.Index:
                return Element(e, origin);
            case NodeKind.New:
                return New(e, origin);
            case NodeKind.NewArray:
                return NewArray(e, origin);
            case NodeKind.Binary:
                return Binary(e, origin);
            case NodeKind.Unary:
                return Unary(e, origin);
            case NodeKind.Conv:
                return Conversion(e, origin);
            // In the position of a value: the value of `x = v` is the value assigned, of `x += v` and `++x` the value written, of `x++` the value read
            case NodeKind.Assign:
                return Assign(e, origin);
            case NodeKind.PreIncDec:
            case NodeKind.PostIncDec:
                return Step(e, origin);
            case NodeKind.Is:
                return Is(e, origin);
            case NodeKind.Cast:
                return Cast(e, origin);
            case NodeKind.As:
                {
                    var to = e.Type;
                    // `as` to a class is not in the language (support-matrix): only an interface is tried here
                    if (to == null || !IsObject(to) || to.Kind != TypeKind.Interface || e.A == null) return NoExpr("as " + (to != null ? to.Name : "?"));
                    var tried = Expr(e.A);
                    if (tried == null) return null;
                    return new BoundConversion(BoundConversionKind.As, tried, to, origin);
                }
            case NodeKind.SwitchExpr:
                return SwitchValue(e, origin);
            case NodeKind.Lambda:
                return Lambda(e, origin);
            case NodeKind.DefaultLit:
                return DefaultOf(e.Type, origin);
            case NodeKind.Tuple:
                return Tuple(e, origin);
            // `{ a, b }` where an array is declared: an array of these elements
            case NodeKind.ArrayInit:
                if (e.Type == null || e.Type.Kind != TypeKind.Array || !IsCollection(e.Type)) return NoExpr("array initializer");
                return Items(e.List, e.Type, origin);
            case NodeKind.Conditional:
                {
                    if (!IsPlain(e.Type)) return NoExpr("conditional of type " + (e.Type != null ? e.Type.Name : "?"));
                    var cond = Expr(e.A!);
                    if (cond == null) return null;
                    var whenTrue = Expr(e.B!);
                    if (whenTrue == null) return null;
                    var whenFalse = Expr(e.C!);
                    if (whenFalse == null) return null;
                    if (!SameType(whenTrue.Type, e.Type!) || !SameType(whenFalse.Type, e.Type!)) return NoExpr("conditional arms");
                    return new BoundConditional(cond, whenTrue, whenFalse, e.Type!, origin);
                }
        }
        return NoExpr("expression " + e.Kind);
    }

    // `(a, b)`: a tuple of these values, each of the type of its element
    private BoundExpr? Tuple(Node tuple, IlPos origin)
    {
        var t = tuple.Type;
        if (t == null || t.Kind != TypeKind.Tuple || !IsStruct(t) || tuple.List == null || tuple.List.Count != t.Args!.Count) return NoExpr("tuple of type " + (t != null ? t.Name : "?"));
        var items = new List<BoundExpr>();
        for (int i = 0; i < tuple.List.Count; i++)
        {
            var written = tuple.List[i];
            var value = Expr(written.Kind == NodeKind.Arg ? written.A! : written);
            if (value == null) return null;
            if (!SameType(value.Type, t.Args[i])) return NoExpr("tuple element of " + value.Type.Name + " for " + t.Args[i].Name);
            items.Add(value);
        }
        return new BoundTuple(items, t, origin);
    }

    // A field as storage: a field, or an auto property (which is its field)
    private static bool IsStorage(Symbol? s)
    {
        if (s == null || s.IsConst || s.Owner == null || s.Owner.IsInterface) return false;
        if (s.Kind == SymKind.Field) return true;
        return s.Kind == SymKind.Property && !IlTypes.IsCustomProperty(s);
    }

    // A const field is its value: an int, a float, a bool or a string
    private BoundExpr? Constant(Symbol s, TypeSym? type, IlPos origin)
    {
        var c = s.ConstVal!;
        if (type != null && s.Type.Kind == type.Kind)
        {
            if ((type.Kind == TypeKind.Int || type.Kind == TypeKind.Char || type.Kind == TypeKind.Byte) && c.Kind == ConstKind.Int) return new BoundLiteral(c, type, origin);
            if (IsFloat(type) && c.Kind == ConstKind.Float) return new BoundLiteral(c, type, origin);
            // A float const written as an integer
            if (IsFloat(type) && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfFloat((float)c.I), type, origin);
            if ((type.Kind == TypeKind.UInt || type.Kind == TypeKind.Short) && c.Kind == ConstKind.Int) return new BoundLiteral(c, type, origin);
            if (type.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundLiteral(c, type, origin);
            if (type.Kind == TypeKind.String && c.Kind == ConstKind.String) return new BoundLiteral(c, type, origin);
        }
        return NoExpr("const of type " + s.Type.Name);
    }

    private static bool IsFoldedBool(Node e)
    {
        return e.HasConst && e.Const != null && e.Const.Kind == ConstKind.Bool && e.Type != null && e.Type.Kind == TypeKind.Bool;
    }

    private static bool IsConstant(Symbol? s)
    {
        return s != null && s.IsConst && s.Kind != SymKind.EnumMember && s.ConstVal != null;
    }

    // Why a field or a property is not storage this builder reads and writes (IsStorage)
    private static string NotStorage(Symbol? s)
    {
        if (s == null) return "member without a symbol";
        if (s.Kind != SymKind.Field && s.Kind != SymKind.Property) return "member " + s.Kind;
        if (s.IsConst) return "const member";
        if (s.Owner == null) return "member without an owner";
        if (s.Owner.IsInterface) return "property of an interface";
        return "property with an accessor";
    }

    // A property whose accessors are methods of a class or an interface the program declares
    private static bool IsAccessed(Symbol? s)
    {
        if (s == null || s.Kind != SymKind.Property || s.IsConst || s.Builtin != "" || !IlTypes.IsCustomProperty(s)) return false;
        return s.Owner != null;
    }

    // The type arguments of the generic type that declares a static member, as the use names them: those of the type the member is named on (`Box<int>.Count`),
    // or inside the type its own type parameters. Null when the type is not generic
    private static List<TypeSym>? OwnerArgs(Symbol s, Node? on)
    {
        if (s.Owner == null || s.Owner.TypeParams.Count == 0) return null;
        if (on != null && on.Type != null && on.Type.Decl == s.Owner && on.Type.Args != null) return on.Type.Args;
        return s.Owner.SelfType().Args;
    }

    // Whether the expression being built is in a checked context
    private bool _checked;

    private BoundExpr? Name(Node id, IlPos origin)
    {
        if (IsConstant(id.Sym)) return Constant(id.Sym!, id.Type, origin);
        if (!IsPlain(id.Type)) return NoExpr("name of type " + (id.Type != null ? id.Type.Name : "?"));
        if (id.Info == RefKind.Local)
        {
            var local = id.Local;
            // A const local is a local the program never writes. An out parameter is a local the body writes before it returns
            if (local == null) return NoExpr("local");
            return new BoundLocal(local, id.Type!, origin);
        }
        if (id.Info == RefKind.EnumMember && id.Sym != null && id.Sym.ConstVal != null) return new BoundLiteral(ConstValue.OfInt(id.Sym.ConstVal.I), id.Type!, origin);
        if (id.Info == RefKind.Field || id.Info == RefKind.Property)
        {
            var s = id.Sym;
            if (id.Info == RefKind.Property && IsAccessed(s))
            {
                if (s!.IsStatic) return new BoundProperty(null, s, OwnerArgs(s, null), id.Type!, origin);
                if (s.Owner!.IsInterface) return NoExpr(NotStorage(s));
                return new BoundProperty(new BoundThis(s.Owner.SelfType(), origin), s, null, id.Type!, origin);
            }
            if (!IsStorage(s)) return NoExpr(NotStorage(s));
            if (s!.IsStatic) return new BoundStaticField(s, OwnerArgs(s, null), id.Type!, origin);
            return new BoundField(new BoundThis(s.Owner!.SelfType(), origin), s, id.Type!, origin);
        }
        return NoExpr("name");
    }

    private BoundExpr? Member(Node ma, IlPos origin)
    {
        if (Linked(ma)) return NoExpr("conditional access");
        var s = ma.Sym;
        if (ma.Info != RefKind.Type && IsConstant(s)) return Constant(s!, ma.Type, origin);
        if (!IsPlain(ma.Type)) return NoExpr("member of type " + (ma.Type != null ? ma.Type.Name : "?"));
        if (s != null && s.Kind == SymKind.EnumMember && s.ConstVal != null) return new BoundLiteral(ConstValue.OfInt(s.ConstVal.I), ma.Type!, origin);
        if (s != null && s.Builtin != "") return BuiltinMember(ma, s, origin);
        if (ma.Info != RefKind.Field && ma.Info != RefKind.Property) return NoExpr(ma.Info == RefKind.MethodGroup ? "method group" : "member");
        if (ma.Info == RefKind.Property && IsAccessed(s))
        {
            if (s!.IsStatic) return new BoundProperty(null, s, OwnerArgs(s, ma.A), ma.Type!, origin);
            if (ma.A == null || !IsReceiver(ma.A.Type)) return NoExpr("member receiver");
            var owner = Expr(ma.A);
            if (owner == null) return null;
            return new BoundProperty(owner, s, null, ma.Type!, origin);
        }
        // An element of a tuple is its field ItemN, whatever name the tuple type gives it
        bool element = s != null && s.Kind == SymKind.Field && s.Owner == null && !s.IsStatic && ma.A != null && ma.A.Type != null && ma.A.Type.Kind == TypeKind.Tuple;
        if (!element && !IsStorage(s)) return NoExpr(NotStorage(s));
        if (s!.IsStatic) return new BoundStaticField(s, OwnerArgs(s, ma.A), ma.Type!, origin);
        if (ma.A == null || !(IsObject(ma.A.Type) && ma.A.Type!.Kind == TypeKind.Class || IsStruct(ma.A.Type))) return NoExpr("member receiver");
        var recv = Expr(ma.A);
        if (recv == null) return null;
        if (!SameType(recv.Type, ma.A.Type!)) return NoExpr("member receiver of " + recv.Type.Name);
        return new BoundField(recv, s, ma.Type!, origin);
    }

    // The Count of a collection, the Length of an array and of a Utf8Bytes
    private BoundExpr? BuiltinMember(Node ma, Symbol s, IlPos origin)
    {
        // `Random.Shared`: the one Random of the runtime
        if (s.Builtin == "Random.Shared" && ma.Type != null && ma.Type.Kind == TypeKind.Random) return new BoundBuiltinCall(null, s, new List<BoundExpr>(), null, ma.Type, origin);
        if (ma.Info != RefKind.Property || s.Kind != SymKind.Property || s.IsStatic || ma.A == null || ma.A.Info == RefKind.Type) return NoExpr("builtin member " + s.Builtin);
        var rt = ma.A.Type;
        // The Value of a Rune is the number of its character: the number the Rune is
        if (s.Builtin == "Rune.Value")
        {
            if (rt == null || rt.Kind != TypeKind.Rune || ma.Type == null || ma.Type.Kind != TypeKind.Int) return NoExpr("builtin member " + s.Builtin);
            var rune = Expr(ma.A);
            if (rune == null) return null;
            return new BoundConversion(BoundConversionKind.Integer, rune, ma.Type, origin);
        }
        // `x.HasValue` and `x.Value` of a `T?`
        if (s.Builtin == "Nullable.HasValue" || s.Builtin == "Nullable.Value")
        {
            if (!IsNullable(rt)) return NoExpr("builtin member " + s.Builtin);
            var held = Expr(ma.A);
            if (held == null) return null;
            if (!SameType(held.Type, rt!)) return NoExpr("builtin member " + s.Builtin + " on " + held.Type.Name);
            if (s.Builtin == "Nullable.HasValue") return ma.Type!.Kind == TypeKind.Bool ? new BoundUnary(BoundUnaryOp.HasValue, held, ma.Type, origin) : NoExpr("builtin member " + s.Builtin);
            if (!SameType(ma.Type!, rt!.Elem)) return NoExpr("builtin member " + s.Builtin);
            return new BoundConversion(BoundConversionKind.FromNullable, held, ma.Type!, origin);
        }
        if (s.Builtin == "Dict.Keys" || s.Builtin == "Dict.Values") return DictionaryPart(ma);
        // The number of keys or of values in a copy of them
        if (s.Builtin == "Array.Length" && IlTypes.IsDictCollection(rt))
        {
            if (!IsPlain(rt) || ma.Type!.Kind != TypeKind.Int) return NoExpr("builtin member " + s.Builtin);
            var part = Expr(ma.A);
            if (part == null) return null;
            if (!SameType(part.Type, rt!)) return NoExpr("builtin member " + s.Builtin + " on " + part.Type.Name);
            return new BoundBuiltinMember(part, s, ma.Type, origin);
        }
        // The Key and the Value of a pair of a Dictionary
        if (s.Builtin == "KVP.Key" || s.Builtin == "KVP.Value")
        {
            if (rt == null || rt.Kind != TypeKind.KeyValuePair || !IsPlain(rt) || !SameType(ma.Type!, s.Builtin == "KVP.Key" ? rt.Arg(0) : rt.Arg(1))) return NoExpr("builtin member " + s.Builtin);
            var pair = Expr(ma.A);
            if (pair == null) return null;
            if (!SameType(pair.Type, rt)) return NoExpr("builtin member " + s.Builtin + " on " + pair.Type.Name);
            return new BoundBuiltinMember(pair, s, ma.Type!, origin);
        }
        if (!IsCollection(rt) && !IlTypes.IsUtf8Bytes(rt) || s.BuiltinOwner != BuiltinOwner(rt!) || ma.Type!.Kind != TypeKind.Int) return NoExpr("builtin member " + s.Builtin);
        switch (s.Builtin)
        {
            case "Utf8.Length":
            case "Array.Length":
            case "List.Count":
            case "Dict.Count":
            case "HashSet.Count":
            case "Queue.Count":
                break;
            default:
                return NoExpr("builtin member " + s.Builtin);
        }
        var recv = Expr(ma.A);
        if (recv == null) return null;
        return new BoundBuiltinMember(recv, s, ma.Type, origin);
    }

    // `recv[index]` of an array, a List or a Dictionary
    private BoundExpr? Element(Node ea, IlPos origin)
    {
        if (Linked(ea)) return NoExpr("conditional access");
        var rt = ea.A != null ? ea.A.Type : null;
        if (rt == null || ea.List == null || ea.List.Count != 1) return NoExpr("index");
        bool bytes = IlTypes.IsUtf8Bytes(rt);
        if (!bytes && (!IsCollection(rt) || rt.Kind != TypeKind.Array && rt.Kind != TypeKind.List && rt.Kind != TypeKind.Dict)) return NoExpr("index of " + rt.Name);
        // A byte of a Utf8Bytes is read by its index; it is not a place
        var elem = bytes ? ea.Type! : rt.Kind == TypeKind.Dict ? rt.Arg(1) : rt.Elem;
        if (bytes && (ea.Type == null || ea.Type.Kind != TypeKind.Byte)) return NoExpr("index of " + rt.Name);
        var key = rt.Kind == TypeKind.Dict ? rt.Arg(0) : TypeSym.IntType;
        if (ea.Type == null || !SameType(ea.Type, elem)) return NoExpr("index of " + rt.Name);
        var recv = Expr(ea.A!);
        if (recv == null) return null;
        var index = Expr(ea.List[0]);
        if (index == null) return null;
        if (!SameType(index.Type, key)) return NoExpr("index of type " + index.Type.Name);
        return new BoundElement(recv, index, ea.Type, origin);
    }

    // The place an out argument names, of the type of its parameter: a local (`out x`, or `out var x`, which declares it before the statement) or a discard
    private BoundExpr? OutPlace(Node arg, TypeSym type)
    {
        var x = arg.A!;
        var origin = Origin(x);
        if (!arg.Has(Mods.Out) || arg.Has(Mods.Ref) || arg.Has(Mods.In)) return NoExpr("out, ref or in argument");
        if (!IsPlain(type)) return NoExpr("out argument of type " + type.Name);
        if (x.Kind == NodeKind.PatDiscard || x.Kind == NodeKind.PatDecl && x.Text == "_") return new BoundDiscard(type, origin);
        if (x.Kind == NodeKind.Name && x.Text == "_" && x.Info != RefKind.Local && x.Local == null && x.Sym == null) return new BoundDiscard(type, origin);
        if (x.Kind == NodeKind.PatDecl)
        {
            if (x.Local == null || !SameType(x.Local.Type, type)) return NoExpr("out declaration");
            _declared.Add(new BoundLocalDecl(x.Local, null, x.Local.Type, origin));
            return new BoundLocal(x.Local, x.Local.Type, origin);
        }
        if (x.Kind != NodeKind.Name || x.Info != RefKind.Local || x.Local == null || x.Local.IsConst) return NoExpr("out argument that is not a local");
        if (!SameType(x.Local.Type, type)) return NoExpr("out argument of " + x.Local.Type.Name + " for " + type.Name);
        return new BoundLocal(x.Local, x.Local.Type, origin);
    }

    // The arguments of a call, each of the type of its parameter: the type the parameter has when the type arguments of the type that declares the method (typeArgs)
    // and of the method (methodArgs) are put in. The first skip parameters have no argument here (the receiver of an extension method called on it).
    // An omitted argument is the default value of its parameter. The place of an out argument goes to outs (a call that takes none passes null)
    private List<BoundExpr>? Args(Node call, List<ParamSym>? parameters, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs, int skip, List<BoundExpr>? outs)
    {
        int count = call.List != null ? call.List.Count : 0;
        if (parameters == null || parameters.Count - skip < count)
        {
            No("call arguments");
            return null;
        }
        var args = new List<BoundExpr>();
        for (int i = skip; i < parameters.Count; i++)
        {
            var a = i - skip < count ? call.List![i - skip] : null;
            var p = parameters[i];
            var type = typeArgs != null || methodArgs != null ? p.Type.Subst(typeArgs, methodArgs) : p.Type;
            if (p.IsOut && outs != null && a != null && a.A != null)
            {
                var place = OutPlace(a, type);
                if (place == null) return null;
                outs.Add(place);
                continue;
            }
            if (a != null && a.Flags != 0 || p.IsByRef || p.IsOut || a != null && a.A == null)
            {
                No("out, ref or in argument");
                return null;
            }
            if (!IsPlain(type))
            {
                No("call argument of type " + type.Name);
                return null;
            }
            if (a == null && p.Default == null)
            {
                No("call with omitted arguments");
                return null;
            }
            // The default value of a parameter whose type has a type parameter in it is the default value of the type it has here
            var arg = a != null ? Given(a.A!, type) : p.Type.ContainsTypeParam() ? DefaultOf(type, Origin(call)) : DefaultValue(p.Default!, type);
            if (arg == null) return null;
            // The binder converts an argument to the type of its parameter: another type here is a form of call not built yet (a params array)
            if (!SameType(arg.Type, type))
            {
                No("call argument of " + arg.Type.Name + " for " + type.Name);
                return null;
            }
            args.Add(arg);
        }
        return args;
    }

    // A value given for a place of the type given. A null literal has no type of its own (also in parentheses): it has the type of the place
    private BoundExpr? Given(Node value, TypeSym place)
    {
        var x = value;
        while (x.Kind == NodeKind.Paren && x.A != null) x = x.A;
        if (x.Kind == NodeKind.NullLit && (IsReference(place) || IsNullable(place))) return new BoundLiteral(new ConstValue(ConstKind.Null), place, Origin(value));
        return Expr(value);
    }

    // The default value of a type: the literal of it when the type has one, and BoundDefault for a struct, a Utf8Bytes and a type parameter
    private BoundExpr? DefaultOf(TypeSym? type, IlPos origin)
    {
        var value = type != null ? DefaultFor(type, origin) : null;
        return value != null ? value : NoExpr("default of " + (type != null ? type.Name : "?"));
    }

    /// <summary>型の default の値。この builder が扱わない型なら null。</summary>
    public static BoundExpr? DefaultFor(TypeSym type, IlPos? origin)
    {
        if (!IsPlain(type)) return null;
        switch (type.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Char:
            case TypeKind.Byte:
            case TypeKind.UInt:
            case TypeKind.Short:
            case TypeKind.Enum:
                return new BoundLiteral(ConstValue.OfInt(0), type, origin);
            case TypeKind.Float:
            case TypeKind.Double:
                return new BoundLiteral(ConstValue.OfFloat(0f), type, origin);
            case TypeKind.Bool:
                return new BoundLiteral(ConstValue.OfBool(false), type, origin);
            case TypeKind.TypeParam:
            case TypeKind.Utf8Bytes:
            case TypeKind.Struct:
            case TypeKind.Tuple:
                return new BoundDefault(type, origin);
        }
        if (IsReference(type) || IsNullable(type)) return new BoundLiteral(new ConstValue(ConstKind.Null), type, origin);
        return null;
    }

    // The default value of a parameter, where a call omits the argument
    private BoundExpr? DefaultValue(Node value, TypeSym type)
    {
        if (value.Kind == NodeKind.NullLit && (IsReference(type) || IsNullable(type))) return new BoundLiteral(new ConstValue(ConstKind.Null), type, Origin(value));
        // C# takes only a constant, a default value or a new value of a struct as a default: it is built where the call is, as an argument written there would be
        return Expr(value);
    }

    // A method of a built-in type called on a value: `list.Add(x)`, `x.CompareTo(y)`, `rng.Next(6)`, `n.ToString("F2")`
    private BoundExpr? BuiltinCall(Node call, Symbol m, IlPos origin)
    {
        if ((call.Info != CallKind.Builtin && call.Info != CallKind.Method) || m.Kind != SymKind.Method || call.Text == "with") return NoExpr("call");
        if (LinkedCall(call)) return NoExpr("conditional call");
        var callee = call.A!;
        if (IlBuiltins.OutCallee(m) != "") return OutBuiltinCall(call, m, origin);
        if (m.IsStatic) return StaticBuiltinCall(call, m, origin);
        if (callee.Kind != NodeKind.Member || Linked(callee) || callee.A == null || callee.A.Info == RefKind.Type) return NoExpr("call receiver");
        var rt = callee.A.Type;
        switch (m.Builtin)
        {
            // ToString() of a value is its text. Of a string it is the string, and it faults on null; of an object it faults on null too
            case "Int.ToString":
            case "Float.ToString":
            case "Bool.ToString":
            case "Char.ToString":
            case "Enum.ToString":
            case "Nullable.ToString":
            case "Rune.ToString":
                if (call.Count != 0 || rt == null || rt.Kind == TypeKind.String) return NoExpr("builtin " + m.Builtin);
                return Text(callee.A, origin, "builtin " + m.Builtin + " on ");
            // ToString() of a value of a type parameter is the ToString() of its argument: the text of a value, the call of the method the argument declares.
            // It faults on null, which the text of a value in a concatenation does not: the value is marked as one that is not null
            case "TypeParam.ToString":
                {
                    if (call.Count != 0 || rt == null || rt.Kind != TypeKind.TypeParam) return NoExpr("builtin " + m.Builtin);
                    var held = Expr(callee.A);
                    if (held == null) return null;
                    return new BoundConversion(BoundConversionKind.HeldToText, new BoundNonNull(held, held.Type, origin), TypeSym.StringType, origin);
                }
            case "Object.ToString":
                {
                    if (call.Count != 0 || rt == null || rt.Kind == TypeKind.String) return NoExpr("builtin " + m.Builtin);
                    if (rt.WithoutAnnotation().Kind != TypeKind.Object) return Text(callee.A, origin, "builtin " + m.Builtin + " on ");
                    var held = Expr(callee.A);
                    if (held == null) return null;
                    return new BoundConversion(BoundConversionKind.HeldToText, new BoundNonNull(held, held.Type, origin), TypeSym.StringType, origin);
                }
            case "String.ToString":
                {
                    if (call.Count != 0 || rt == null || rt.Kind != TypeKind.String) return NoExpr("builtin " + m.Builtin);
                    var text = Expr(callee.A);
                    if (text == null) return null;
                    return new BoundNonNull(text, text.Type, origin);
                }
            // `x.ToString("F2")`: the format is a constant. The empty format of a number is no format
            case "Enum.ToStringFormat":
            case "Float.ToStringFormat":
            case "Int.ToStringFormat":
                {
                    if (call.Count != 1 || call.List![0].Flags != 0 || call.List[0].A == null) return NoExpr("builtin " + m.Builtin);
                    var format = call.List[0].A!;
                    if (!format.HasConst || format.Const == null || format.Const.Kind != ConstKind.String) return NoExpr("builtin " + m.Builtin + " with a format that is not a constant");
                    if (format.Const.S == "" && m.Builtin != "Enum.ToStringFormat") return Text(callee.A, origin, "builtin " + m.Builtin + " on ");
                    return Formatted(callee.A, format.Const.S, origin, "builtin " + m.Builtin);
                }
            // `x.CompareTo(y)` of two ints or two floats, and `n.GetValueOrDefault(d)`, `n.GetValueOrDefault()` of a `T?`
            case "Math.CompareTo":
            case "Nullable.GetValueOrDefault":
            case "Nullable.GetValueOrDefaultValue":
                {
                    bool compare = m.Builtin == "Math.CompareTo";
                    if (rt == null || !IsPlain(rt) || (compare ? !IsInteger(rt) && !IsFloat(rt) : !IsNullable(rt))) return NoExpr("builtin " + m.Builtin + " on " + (rt != null ? rt.Name : "?"));
                    if (call.Type == null || !IsPlain(call.Type) || !SameType(call.Type, compare ? TypeSym.IntType : rt.Elem)) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
                    var on = Expr(callee.A);
                    if (on == null) return null;
                    if (!SameType(on.Type, rt)) return NoExpr("builtin " + m.Builtin + " on " + on.Type.Name);
                    var given = Args(call, m.Params, rt.Args, null, 0, null);
                    if (given == null) return null;
                    if (given.Count != (m.Builtin == "Nullable.GetValueOrDefault" ? 0 : 1)) return NoExpr("builtin " + m.Builtin);
                    return new BoundBuiltinCall(on, m, given, null, call.Type, origin);
                }
            case "Random.Next":
            case "Random.NextFloat":
            case "Random.Range":
                {
                    if (rt == null || rt.Kind != TypeKind.Random || call.Type == null || !IsPlain(call.Type) || !SameType(call.Type, m.Type)) return NoExpr("builtin " + m.Builtin);
                    var on = Expr(callee.A);
                    if (on == null) return null;
                    var given = Args(call, m.Params, null, null, 0, null);
                    if (given == null) return null;
                    return new BoundBuiltinCall(on, m, given, null, call.Type, origin);
                }
        }
        if (IlBuiltins.Callee(m) == "") return NoExpr("builtin " + m.Builtin);
        if (rt == null || !IsPlain(rt) || BuiltinOwner(rt) == "" || m.BuiltinOwner != BuiltinOwner(rt)) return NoExpr("builtin " + m.Builtin + " on " + (rt != null ? rt.Name : "?"));
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        if (call.Type.Kind != TypeKind.Void && !SameType(call.Type, m.Type.Subst(rt.Args, null))) return NoExpr("call of type " + call.Type.Name);
        var recv = Expr(callee.A);
        if (recv == null) return null;
        var args = Args(call, m.Params, rt.Args, null, 0, null);
        if (args == null) return null;
        CheckFunctions(args, IlBuiltins.Callee(m), 1);
        // A char argument of a string method is the string of that one character
        if (m.Builtin.StartsWith("String.") && m.Builtin.EndsWith("Char"))
        {
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i].Type.Kind == TypeKind.Char) args[i] = new BoundConversion(BoundConversionKind.CharToText, args[i], TypeSym.StringType, args[i].Origin);
            }
        }
        return new BoundBuiltinCall(recv, m, args, null, call.Type, origin);
    }

    // A method of the runtime that calls a function it is given (a comparison, a predicate) finds a null one where it is given.
    // first is the position the first of these arguments has in the call of the runtime
    private static void CheckFunctions(List<BoundExpr> args, string runtime, int first)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (IsFunction(args[i].Type) && !(args[i] is BoundLambda) && !(args[i] is BoundMethodGroup) && IlBuiltins.TakesFunction(runtime, i + first)) args[i] = new BoundNonNull(args[i], args[i].Type, args[i].Origin);
        }
    }

    // The TinySystem types whose static methods are the methods of the runtime under the name of the type (`TinySystem.Math.Sqrt`)
    private static bool IsFacade(TypeSym? on)
    {
        if (on == null || on.Kind != TypeKind.StaticRef) return false;
        return on.Name == "TinySystem.Math" || on.Name == "TinySystem.String" || on.Name == "TinySystem.List" || on.Name == "TinySystem.Dict";
    }

    // A static method of a built-in type, called on the name of the type: `Console.WriteLine(x)`, `string.Join(sep, list)`, `char.IsDigit(c)`, `MathF.Sqrt(x)`
    private BoundExpr? StaticBuiltinCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (callee.Kind != NodeKind.Member || Linked(callee) || callee.A == null || callee.A.Info != RefKind.Type) return NoExpr("builtin " + m.Builtin);
        var on = callee.A.Type;
        if (on == null) return NoExpr("builtin " + m.Builtin);
        TypeSym? facade = IsFacade(on) ? on : null;
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        if (facade == null && (m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write"))
        {
            var printed = new List<BoundExpr>();
            if (call.List != null)
            {
                foreach (var a in call.List)
                {
                    if (a.Flags != 0 || a.A == null) return NoExpr("builtin " + m.Builtin);
                    var text = PrintOperand(a.A, origin);
                    if (text == null) return null;
                    printed.Add(text);
                }
            }
            if (printed.Count > 1) return NoExpr("builtin " + m.Builtin);
            return new BoundBuiltinCall(null, m, printed, null, call.Type, origin);
        }
        if (IlBuiltins.IsJoin(m) && call.Count == 2) return Join(call, m, facade, origin);
        string runtime = facade != null ? facade.Name + "." + m.Name : IlBuiltins.Callee(m);
        if (runtime == "" && !IlBuiltins.IsJoin(m)) return NoExpr("builtin " + m.Builtin);
        var args = Args(call, m.Params, null, call.TypeArgs, 0, null);
        if (args == null) return null;
        CheckFunctions(args, runtime, 0);
        return new BoundBuiltinCall(null, m, args, facade, call.Type, origin);
    }

    // Strips the conversion to object the binder puts around a value whose text is taken
    private static Node Unboxed(Node operand)
    {
        while (operand.Kind == NodeKind.Conv && operand.Info == ConvKind.Identity && operand.A != null && operand.Type != null && operand.Type.WithoutAnnotation().Kind == TypeKind.Object
            && operand.A.Type != null && operand.A.Type.Kind != TypeKind.Null && operand.A.Type.WithoutAnnotation().Kind != TypeKind.Object) operand = operand.A;
        return operand;
    }

    // What Console.WriteLine writes for an argument: an integer and a string are written as they are, and any other value as its text.
    // The argument is the value converted to object; the text is made from the value before that conversion
    private BoundExpr? PrintOperand(Node arg, IlPos origin)
    {
        var inner = Unboxed(arg);
        var t = inner.Type;
        if (t == null || !SameType(NaturalType(inner), t)) return NoExpr("print of a converted value");
        if (!IsPlain(t)) return NoExpr("print of " + t.Name);
        var value = Expr(inner);
        if (value == null) return null;
        if (!SameType(value.Type, t)) return NoExpr("print of " + value.Type.Name);
        if ((IsInteger(t) && t.Kind != TypeKind.Char || t.Kind == TypeKind.String) && ToStringOf(t) == null) return value;
        // A value of a type that has no text is given as it is: the backends say which of them they write
        var text = TextOf(value, origin);
        return text != null ? text : value;
    }

    // `string.Join(separator, values)`: values is a List, an array, or the keys or the values of a Dictionary
    private BoundExpr? Join(Node call, Symbol m, TypeSym? facade, IlPos origin)
    {
        var first = call.List![0];
        var second = call.List[1];
        if (first.Flags != 0 || second.Flags != 0 || first.A == null || second.A == null) return NoExpr("builtin " + m.Builtin);
        var separator = Expr(first.A);
        if (separator == null) return null;
        if (separator.Type.Kind != TypeKind.String) return NoExpr("builtin " + m.Builtin + " with a separator of type " + separator.Type.Name);
        var joined = second.A;
        while (joined.Kind == NodeKind.Conv && joined.Info == ConvKind.Identity && joined.A != null) joined = joined.A;
        var vt = joined.Type;
        if (vt == null || !IsPlain(vt)) return NoExpr("builtin " + m.Builtin + " of " + (vt != null ? vt.Name : "?"));
        var values = Expr(joined);
        if (values == null) return null;
        if (!SameType(values.Type, vt)) return NoExpr("builtin " + m.Builtin + " of " + values.Type.Name);
        var args = new List<BoundExpr>();
        args.Add(separator);
        args.Add(values);
        return new BoundBuiltinCall(null, m, args, facade, call.Type!, origin);
    }

    // A built-in method that gives a second value through an out parameter: `d.TryGetValue(key, out v)`, `int.TryParse(s, out n)`, `float.TryParse(s, out f)`
    private BoundExpr? OutBuiltinCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (call.Type == null || call.Type.Kind != TypeKind.Bool || call.Count != 2 || m.Params == null || m.Params.Count != 2 || !m.Params[1].IsOut) return NoExpr("builtin " + m.Builtin);
        if (callee.Kind != NodeKind.Member || Linked(callee) || callee.A == null) return NoExpr("call receiver");
        BoundExpr? recv = null;
        List<TypeSym>? typeArgs = null;
        if (m.Builtin == "Dict.TryGetValue")
        {
            var rt = callee.A.Type;
            if (m.IsStatic || callee.A.Info == RefKind.Type || rt == null || rt.Kind != TypeKind.Dict || !IsCollection(rt)) return NoExpr("builtin " + m.Builtin + " on " + (rt != null ? rt.Name : "?"));
            recv = Expr(callee.A);
            if (recv == null) return null;
            if (!SameType(recv.Type, rt)) return NoExpr("builtin " + m.Builtin + " on " + recv.Type.Name);
            typeArgs = rt.Args;
        }
        else if (!m.IsStatic || callee.A.Info != RefKind.Type) return NoExpr("builtin " + m.Builtin);
        var outs = new List<BoundExpr>();
        var args = Args(call, m.Params, typeArgs, null, 0, outs);
        if (args == null) return null;
        if (args.Count != 1 || outs.Count != 1) return NoExpr("builtin " + m.Builtin);
        return new BoundOutCall(new BoundBuiltinCall(recv, m, args, null, call.Type, origin), outs, call.Type, origin);
    }

    // `new C(args)` of a class the program declares, and a new empty List, Dictionary, HashSet or Queue
    private BoundExpr? New(Node creation, IlPos origin)
    {
        var t = creation.Type;
        if (t == null) return NoExpr("new");
        int count = creation.List != null ? creation.List.Count : 0;
        var init = creation.B;
        // `new List<T> { a, b }` and `new HashSet<T> { a, b }`: a collection of these elements. `new Dictionary<K, V> { { k, v }, [k] = v }`: one of these pairs
        if (init != null && (creation.Info == NewKind.List || creation.Info == NewKind.HashSet || creation.Info == NewKind.Dict))
        {
            bool empty = init.List == null || init.List.Count == 0;
            if (count != 0 || !IsCollection(t)) return NoExpr("initializer of " + t.Name);
            if (creation.Info == NewKind.Dict) return t.Kind == TypeKind.Dict ? Entries(init.List, t, origin) : NoExpr("initializer of " + t.Name);
            if (init.Kind != NodeKind.CollectionInit && !empty) return NoExpr("initializer of " + t.Name);
            if (creation.Info == NewKind.List ? t.Kind != TypeKind.List : t.Kind != TypeKind.HashSet) return NoExpr("initializer of " + t.Name);
            if (empty) return new BoundNewCollection(t, origin);
            return Items(init.List, t, origin);
        }
        // `new T?()` has no value, and `new T?(v)` has v
        if (t.Kind == TypeKind.Nullable)
        {
            if (!IsNullable(t) || init != null && init.List != null && init.List.Count > 0 || count > 1) return NoExpr("new of " + t.Name);
            if (count == 0) return new BoundConversion(BoundConversionKind.Cast, new BoundLiteral(new ConstValue(ConstKind.Null), t, origin), t, origin);
            var a = creation.List![0];
            if (a.Flags != 0 || a.A == null) return NoExpr("new of " + t.Name);
            var held = Expr(a.A);
            if (held == null) return null;
            if (!SameType(held.Type, t.Elem)) return NoExpr("new of " + t.Name + " from " + held.Type.Name);
            return new BoundConversion(BoundConversionKind.ToNullable, held, t, origin);
        }
        // A new value of a type of the host: its members by name (the host makes the value; a constructor with arguments is not called)
        if (t.Decl != null && t.Decl.IsRef && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct))
        {
            if (count > 0 || !IsPlain(t)) return NoExpr("new of a host type with arguments");
            var members = new List<Symbol>();
            var values = new List<BoundExpr>();
            if (init != null && init.List != null)
            {
                foreach (var e in init.List)
                {
                    if (e.Kind != NodeKind.MemberInit || e.A == null || e.Sym == null || e.A.Kind == NodeKind.ObjectInit || e.A.Kind == NodeKind.CollectionInit) return NoExpr("initializer of " + t.Name);
                    var value = Given(e.A, e.Sym.Type);
                    if (value == null) return null;
                    members.Add(e.Sym);
                    values.Add(value);
                }
            }
            return new BoundRecord(members, values, t, origin);
        }
        // `new T(args) { M = v }`: the object, then each member set in order
        if (init != null)
        {
            if (creation.Info != NewKind.Class && creation.Info != NewKind.Struct || !IsObject(t) && !IsStruct(t)) return NoExpr("initializer of " + t.Name);
            creation.B = null;
            var made = New(creation, origin);
            creation.B = init;
            if (made == null) return null;
            var before = new List<BoundStat>();
            var held = Temp(made, before);
            if (!Initializer(held, init, before)) return null;
            return new BoundSequence(before, held, t, origin);
        }
        // `new List<T>(source)`: a List of the elements of a List or an array of T, or of the keys or the values of a Dictionary
        if (creation.Info == NewKind.ListCopy)
        {
            if (count != 1 || t.Kind != TypeKind.List || !IsCollection(t)) return NoExpr("new of " + t.Name);
            var a = creation.List![0];
            if (a.Flags != 0 || a.A == null) return NoExpr("new of " + t.Name);
            var st = NaturalType(a.A);
            BoundExpr? source;
            if (IlTypes.IsDictCollection(st))
            {
                if (!SameType(st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Arg(1), t.Elem)) return NoExpr("new of " + t.Name + " from " + st.Name);
                source = Expr(StripConv(a.A));
                if (source != null && !SameType(source.Type, st)) return NoExpr("new of " + t.Name + " from " + source.Type.Name);
            }
            else
            {
                if (st.Kind != TypeKind.List && st.Kind != TypeKind.Array || !IsCollection(st) || !SameType(st.Elem, t.Elem)) return NoExpr("new of " + t.Name + " from " + st.Name);
                source = Expr(StripConv(a.A));
                if (source != null && !SameType(source.Type, st)) return NoExpr("new of " + t.Name + " from " + source.Type.Name);
            }
            if (source == null) return null;
            return new BoundListCopy(source, t, origin);
        }
        if (creation.Info == NewKind.List || creation.Info == NewKind.Dict || creation.Info == NewKind.HashSet || creation.Info == NewKind.Queue)
        {
            if (count != 0 || !IsCollection(t) || t.Kind == TypeKind.Array) return NoExpr("new of " + t.Name);
            return new BoundNewCollection(t, origin);
        }
        if (creation.Info == NewKind.Utf8Bytes)
        {
            if (!IlTypes.IsUtf8Bytes(t) || count > 1) return NoExpr("new of " + t.Name);
            var bytes = new List<BoundExpr>();
            if (count == 1)
            {
                var a = creation.List![0];
                if (a.Flags != 0 || a.A == null) return NoExpr("new of " + t.Name);
                var text = Expr(a.A);
                if (text == null) return null;
                if (text.Type.Kind != TypeKind.String) return NoExpr("new of " + t.Name + " from " + text.Type.Name);
                bytes.Add(text);
            }
            return new BoundNew(null, bytes, t, origin);
        }
        // A new Random of the runtime: with no argument, or with a seed
        if (creation.Info == NewKind.Random)
        {
            if (t.Kind != TypeKind.Random || count > 1) return NoExpr("new of " + t.Name);
            var seeds = new List<BoundExpr>();
            if (count == 1)
            {
                var a = creation.List![0];
                if (a.Flags != 0 || a.A == null) return NoExpr("new of " + t.Name);
                var seed = Expr(a.A);
                if (seed == null) return null;
                if (seed.Type.Kind != TypeKind.Int) return NoExpr("new of " + t.Name + " from " + seed.Type.Name);
                seeds.Add(seed);
            }
            return new BoundNew(null, seeds, t, origin);
        }
        // `new T()` of a type parameter that has a constructor with no parameters
        if (creation.Info == NewKind.TypeParam)
        {
            if (t.Kind != TypeKind.TypeParam || count != 0) return NoExpr("new of " + t.Name);
            return new BoundNew(null, new List<BoundExpr>(), t, origin);
        }
        // `new S()` of a struct is its default value: no constructor runs. `new S(args)` runs the constructor on a new value
        if (creation.Info == NewKind.Struct && IsStruct(t) && t.Kind == TypeKind.Struct)
        {
            var made = creation.Sym;
            if (count == 0)
            {
                if (made != null && made.Params != null && made.Params.Count > 0) return NoExpr("new of " + t.Name + " with omitted arguments");
                return new BoundDefault(t, origin);
            }
            if (made == null || made.Builtin != "" || made.Owner != t.Decl) return NoExpr("constructor");
            var given = Args(creation, made.Params, t.Args, null, 0, null);
            if (given == null) return null;
            return new BoundNew(made, given, t, origin);
        }
        if (creation.Info != NewKind.Class || t.Kind != TypeKind.Class || !IsObject(t)) return NoExpr("new of " + t.Name);
        var ctor = creation.Sym;
        if (ctor == null)
        {
            if (count != 0) return NoExpr("call arguments");
            return new BoundNew(null, new List<BoundExpr>(), t, origin);
        }
        if (ctor.Kind != SymKind.Ctor || ctor.Builtin != "" || ctor.Owner != t.Decl) return NoExpr("constructor");
        var args = Args(creation, ctor.Params, t.Args, null, 0, null);
        if (args == null) return null;
        return new BoundNew(ctor, args, t, origin);
    }

    // The members an object initializer sets on target, in order: `M = v` is an assignment, `M = { X = 1 }` sets the members of the object or struct M has,
    // and `M = { a, b }` adds to the List M has
    private bool Initializer(BoundExpr target, Node init, List<BoundStat> acc)
    {
        if (init.List == null) return true;
        var owner = target.Type;
        foreach (var e in init.List)
        {
            var s = e.Sym;
            var origin = Origin(e);
            if (e.Kind != NodeKind.MemberInit || e.A == null || s == null || s.IsStatic || s.Builtin != "" || owner.Decl == null || s.Owner != owner.Decl) return No("initializer of " + owner.Name);
            var type = owner.Args != null && owner.Args.Count > 0 ? s.Type.Subst(owner.Args, null) : s.Type;
            if (!IsPlain(type)) return No("initializer member of type " + type.Name);
            BoundExpr member;
            if (IsAccessed(s)) member = new BoundProperty(target, s, null, type, origin);
            else if (IsStorage(s)) member = new BoundField(target, s, type, origin);
            else return No("initializer member: " + NotStorage(s));
            if (e.A.Kind == NodeKind.ObjectInit)
            {
                if (!IsObject(type) && !IsStruct(type)) return No("initializer of " + type.Name);
                if (!Initializer(member, e.A, acc)) return false;
                continue;
            }
            if (e.A.Kind == NodeKind.CollectionInit)
            {
                if (type.Kind != TypeKind.List || !IsCollection(type)) return No("initializer of " + type.Name);
                Symbol? add = null;
                var named = Builtins.Lookup(type, "Add", false);
                if (named != null)
                {
                    foreach (var c in named)
                    {
                        if (c.Builtin == "List.Add") add = c;
                    }
                }
                if (add == null) return No("initializer of " + type.Name);
                if (e.A.List != null)
                {
                    foreach (var item in e.A.List)
                    {
                        var added = Expr(item);
                        if (added == null) return false;
                        if (!SameType(added.Type, type.Elem)) return No("element of " + added.Type.Name + " for " + type.Name);
                        var one = new List<BoundExpr>();
                        one.Add(added);
                        acc.Add(new BoundExprStat(new BoundBuiltinCall(member, add, one, null, TypeSym.VoidType, origin), origin));
                    }
                }
                continue;
            }
            var value = Expr(e.A);
            if (value == null) return false;
            if (!SameType(value.Type, type)) return No("initializer of " + value.Type.Name + " for " + type.Name);
            acc.Add(new BoundExprStat(new BoundAssign(member, value, type, origin), origin));
        }
        return true;
    }

    // The pairs written for a new Dictionary: `{ key, value }` or `[key] = value`
    private BoundExpr? Entries(List<Node>? written, TypeSym type, IlPos origin)
    {
        var pairs = new List<BoundExpr>();
        if (written != null)
        {
            foreach (var e in written)
            {
                Node keyNode;
                Node valueNode;
                if (e.Kind == NodeKind.ArrayInit && e.Count == 2)
                {
                    keyNode = e.List![0];
                    valueNode = e.List[1];
                }
                else if (e.Kind == NodeKind.IndexInit && e.A != null && e.B != null)
                {
                    keyNode = e.A;
                    valueNode = e.B;
                }
                else return NoExpr("initializer of " + type.Name);
                var key = Expr(keyNode);
                if (key == null) return null;
                var value = Expr(valueNode);
                if (value == null) return null;
                if (!SameType(key.Type, type.Arg(0)) || !SameType(value.Type, type.Arg(1))) return NoExpr("pair of " + key.Type.Name + " and " + value.Type.Name + " for " + type.Name);
                pairs.Add(key);
                pairs.Add(value);
            }
        }
        return new BoundEntries(pairs, type, origin);
    }

    // The elements written for a new List or array, each of the type of an element
    private BoundExpr? Items(List<Node>? written, TypeSym type, IlPos origin)
    {
        var items = new List<BoundExpr>();
        if (written != null)
        {
            foreach (var item in written)
            {
                var value = Expr(item);
                if (value == null) return null;
                if (!SameType(value.Type, type.Elem)) return NoExpr("element of " + value.Type.Name + " for " + type.Name);
                items.Add(value);
            }
        }
        return new BoundItems(items, type, origin);
    }

    // `new T[n]`: n elements of the default value of T. `new T[] { a, b }`: an array of these elements
    private BoundExpr? NewArray(Node na, IlPos origin)
    {
        var at = na.Type;
        if (na.C != null)
        {
            if (na.B != null || at == null || at.Kind != TypeKind.Array || !IsCollection(at)) return NoExpr("array initializer");
            return Items(na.C.List, at, origin);
        }
        if (na.B == null || at == null || at.Kind != TypeKind.Array || !IsCollection(at)) return NoExpr("new array");
        var length = Expr(na.B);
        if (length == null) return null;
        if (length.Type.Kind != TypeKind.Int) return NoExpr("array length of type " + length.Type.Name);
        return new BoundNewArray(length, at, origin);
    }

    private BoundExpr? Call(Node call, IlPos origin)
    {
        var m = call.Sym;
        if (m != null && m.Builtin != "") return BuiltinCall(call, m, origin);
        if (call.Text == "with") return With(call, origin);
        // nameof is the name, a constant the binder folded
        if (call.Info == CallKind.Nameof)
        {
            if (!call.HasConst || call.Const == null || call.Const.Kind != ConstKind.String || call.Type == null || call.Type.Kind != TypeKind.String) return NoExpr("nameof");
            return new BoundLiteral(call.Const, call.Type, origin);
        }
        if (call.Info == CallKind.Delegate) return Invoke(call, origin);
        if ((call.Info != CallKind.Method && call.Info != CallKind.Extension) || m == null || m.Kind != SymKind.Method || m.Builtin != "") return NoExpr("call");
        if (LinkedCall(call)) return NoExpr("conditional call");
        var owner = m.Owner;
        if (owner == null) return NoExpr("callee");
        if (owner.IsRef) return HostCall(call, m, origin);
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        var callee = call.A!;
        if (m.TypeParams != null && m.TypeParams.Count > 0 && call.TypeArgs == null) return NoExpr("call of a generic method without type arguments");
        // An extension method called on its first argument: `xs.Total(f)` is `Agg.Total(xs, f)`
        bool reduced = call.Info == CallKind.Extension && callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info != RefKind.Type;
        var ownerArgs = CalleeOwnerArgs(call, m);
        var outs = new List<BoundExpr>();
        var args = Args(call, m.Params, ownerArgs, call.TypeArgs, reduced ? 1 : 0, outs);
        if (args == null) return null;
        BoundExpr? recv = null;
        if (reduced)
        {
            if (m.Params == null || m.Params.Count == 0 || !m.IsStatic) return NoExpr("call of an extension method");
            var first = Expr(callee.A!);
            if (first == null) return null;
            // The binder does not write the conversion of the receiver to the type of the first parameter: it is one that keeps the value (to object, to an interface, to a wider number)
            var type = m.Params[0].Type.Subst(ownerArgs, call.TypeArgs);
            if (!SameType(first.Type, type))
            {
                BoundExpr? wide = null;
                if (type.Kind == TypeKind.Object && !IsFunction(first.Type)) wide = new BoundConversion(IsReference(first.Type) ? BoundConversionKind.Reference : BoundConversionKind.Box, first, type, origin);
                else if (IsObject(type) && (IsObject(first.Type) || first.Type.Kind == TypeKind.TypeParam)) wide = new BoundConversion(BoundConversionKind.Reference, first, type, origin);
                else wide = Converted(first, type, origin);
                if (wide == null) return NoExpr("extension receiver of " + first.Type.Name + " for " + type.Name);
                first = wide;
            }
            args.Insert(0, first);
        }
        else if (!m.IsStatic)
        {
            if (callee.Kind == NodeKind.Name) recv = new BoundThis(owner.SelfType(), origin);
            else if (callee.Kind == NodeKind.Member && !Linked(callee) && callee.A != null && IsReceiver(callee.A.Type))
            {
                recv = Expr(callee.A);
                if (recv == null) return null;
            }
            else return NoExpr("call receiver");
        }
        else if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info == RefKind.Type)) return NoExpr("static callee");
        var built = new BoundCall(recv, m, args, m.IsStatic ? ownerArgs : null, m.TypeParams != null && m.TypeParams.Count > 0 ? call.TypeArgs : null, call.Type, origin);
        if (outs.Count == 0) return built;
        return new BoundOutCall(built, outs, call.Type, origin);
    }

    // The type arguments of the generic type that declares the method a call names: those of the type of its receiver or of the type it is named on (`Box<int>.Of`),
    // and inside the type its own type parameters. Null when the type is not generic
    private static List<TypeSym>? CalleeOwnerArgs(Node call, Symbol m)
    {
        if (m.Owner == null || m.Owner.TypeParams.Count == 0) return null;
        var callee = call.A;
        if (callee != null && callee.Kind == NodeKind.Member && callee.A != null && callee.A.Type != null && callee.A.Type.Args != null) return callee.A.Type.Args;
        return m.Owner.SelfType().Args;
    }

    // `x => body` and `(x, y) => { ... }`: the parameters and the result are those of the type of function value the binder gave it.
    // An expression body is the return of its value, or for a function that gives none the expression as a statement
    private BoundExpr? Lambda(Node lambda, IlPos origin)
    {
        var type = lambda.Type;
        if (type == null || !IsFunction(type)) return NoExpr("lambda of type " + (type != null ? type.Name : "?"));
        var parameters = new List<LocalSym>();
        int count = lambda.List != null ? lambda.List.Count : 0;
        if (count != type.Args!.Count) return NoExpr("lambda parameters");
        for (int i = 0; i < count; i++)
        {
            var local = lambda.List![i].Local;
            if (local == null || !SameType(local.Type, type.Args[i])) return NoExpr("lambda parameters");
            parameters.Add(local);
        }
        var stats = new List<BoundStat>();
        if (lambda.A != null)
        {
            if (!ExpressionStats(lambda.A, type.Ret!, origin, stats)) return null;
        }
        else if (lambda.B != null)
        {
            var block = Block(lambda.B);
            if (block == null) return null;
            stats = block.Stats;
        }
        else return NoExpr("lambda body");
        return new BoundLambda(parameters, new BoundBlock(stats), type, origin);
    }

    // A static method where a function value is expected. A method whose result is of a narrower type than the function value gives is the function that calls it and converts
    private BoundExpr? MethodGroup(Node conv, IlPos origin)
    {
        var type = conv.Type;
        var named = conv.A!;
        var m = named.Sym;
        if (type == null || !IsFunction(type)) return NoExpr("method group of type " + (type != null ? type.Name : "?"));
        if ((named.Kind != NodeKind.Name && named.Kind != NodeKind.Member) || named.Info != RefKind.MethodGroup || m == null || m.Kind != SymKind.Method) return NoExpr("method group");
        if (!m.IsStatic || m.Builtin != "" || m.Owner == null || m.Owner.IsRef) return NoExpr("method group");
        if (m.TypeParams != null && m.TypeParams.Count > 0 && named.TypeArgs == null) return NoExpr("method group of a generic method without type arguments");
        return new BoundMethodGroup(m, OwnerArgs(m, named.Kind == NodeKind.Member ? named.A : null), named.TypeArgs, type, origin);
    }

    // `f(args)`: a call of a function value, each argument of the type of its parameter
    private BoundExpr? Invoke(Node call, IlPos origin)
    {
        var callee = call.A!;
        if (LinkedCall(call) || callee.Kind == NodeKind.Member && Linked(callee)) return NoExpr("conditional call");
        var ft = callee.Type;
        if (ft == null || !IsFunction(ft)) return NoExpr("call of a delegate of type " + (ft != null ? ft.Name : "?"));
        // A property with an accessor, named without a receiver, has no bound node as the callee
        if (callee.Kind == NodeKind.Name && callee.Sym != null && callee.Sym.Kind == SymKind.Property && IlTypes.IsCustomProperty(callee.Sym)) return NoExpr("call of a delegate property");
        if (call.Type == null || !SameType(call.Type, ft.Ret!) || call.Type.Kind != TypeKind.Void && !IsPlain(call.Type)) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        int count = call.List != null ? call.List.Count : 0;
        if (count != ft.Args!.Count) return NoExpr("call arguments");
        var target = Expr(callee);
        if (target == null) return null;
        if (!SameType(target.Type, ft)) return NoExpr("call of a delegate of type " + target.Type.Name);
        var args = new List<BoundExpr>();
        for (int i = 0; i < count; i++)
        {
            var a = call.List![i];
            if (a.Flags != 0 || a.A == null) return NoExpr("out, ref or in argument");
            var arg = Expr(a.A);
            if (arg == null) return null;
            if (!SameType(arg.Type, ft.Args[i])) return NoExpr("call argument of " + arg.Type.Name + " for " + ft.Args[i].Name);
            args.Add(arg);
        }
        return new BoundInvoke(target, args, call.Type, origin);
    }

    // `src with { M = v, ... }` on a record class: each member is a field (an auto property is its field)
    private BoundExpr? With(Node copied, IlPos origin)
    {
        var t = copied.Type;
        if (t == null || !(IsObject(t) && t.Kind == TypeKind.Class && t.Decl!.IsRecord || IsStruct(t) && t.Kind == TypeKind.Struct) || copied.A == null || copied.Value == 1) return NoExpr("with on " + (t != null ? t.Name : "?"));
        var src = Expr(copied.A);
        if (src == null) return null;
        if (!SameType(src.Type, t)) return NoExpr("with on " + src.Type.Name);
        var members = new List<Symbol>();
        var values = new List<BoundExpr>();
        if (copied.B != null && copied.B.List != null)
        {
            if (copied.B.Kind != NodeKind.ObjectInit) return NoExpr("with initializer");
            foreach (var item in copied.B.List)
            {
                var s = item.Sym;
                if (item.Kind != NodeKind.MemberInit || item.A == null || s == null || s.IsStatic || s.Owner != t.Decl || !IsStorage(s)) return NoExpr("with member");
                if (item.A.Kind == NodeKind.ObjectInit || item.A.Kind == NodeKind.CollectionInit) return NoExpr("with member initializer");
                var value = Expr(item.A);
                if (value == null) return null;
                if (!IsPlain(s.Type) || !SameType(value.Type, s.Type)) return NoExpr("with member of " + value.Type.Name + " for " + s.Type.Name);
                members.Add(s);
                values.Add(value);
            }
        }
        return new BoundWith(src, members, values, t, origin);
    }

    // A call of a method the host declares (a --ref type). An argument the call omits is not given: the host has its own default.
    // A method of a host object is called on the object, and one of a host struct is a function of the host that takes the struct first
    private BoundExpr? HostCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (m.TypeParams != null || m.IsExtension || m.Owner!.TypeParams.Count > 0) return NoExpr("call of a method of a host type");
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type)) || !SameType(call.Type, m.Type)) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        int count = call.List != null ? call.List.Count : 0;
        if (m.Params == null || count > m.Params.Count) return NoExpr("call arguments");
        var given = new List<ParamSym>();
        for (int i = 0; i < count; i++) given.Add(m.Params[i]);
        var outs = new List<BoundExpr>();
        var args = Args(call, given, null, null, 0, outs);
        if (args == null) return null;
        BoundExpr? recv = null;
        if (m.IsStatic)
        {
            if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info == RefKind.Type)) return NoExpr("static callee");
        }
        else
        {
            if (callee.Kind != NodeKind.Member || Linked(callee) || callee.A == null || !IsReceiver(callee.A.Type)) return NoExpr("call receiver");
            recv = Expr(callee.A);
            if (recv == null) return null;
        }
        // An out argument is given by a call that names the method on its receiver: the host gives the values after its result
        if (outs.Count > 0 && callee.Kind != NodeKind.Member) return NoExpr("call of a method of a host type with out arguments");
        var built = new BoundCall(recv, m, args, null, null, call.Type, origin);
        if (outs.Count == 0) return built;
        return new BoundOutCall(built, outs, call.Type, origin);
    }

    // An operator of a type of the host: the host computes it
    private BoundExpr? HostOperator(string op, List<Node> operands, TypeSym? type, IlPos origin)
    {
        bool known = operands.Count == 1 ? op == "-" : op == "+" || op == "-" || op == "*" || op == "/" || op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=";
        if (!known || type == null || !IsPlain(type)) return NoExpr("operator " + op + " of a host type");
        var values = new List<BoundExpr>();
        foreach (var o in operands)
        {
            var value = Expr(o);
            if (value == null) return null;
            values.Add(value);
        }
        return new BoundHostOperator(op, values, type, origin);
    }

    private BoundExpr? Binary(Node bin, IlPos origin)
    {
        var lt = bin.A!.Type;
        var rt = bin.B!.Type;
        if (lt == null || rt == null || bin.Type == null) return NoExpr("binary operands");
        if (bin.Sym != null && bin.Sym.Builtin == "")
        {
            var operands = new List<Node>();
            operands.Add(bin.A);
            operands.Add(bin.B);
            return UserOperator(bin.Sym, operands, bin.Type, origin);
        }
        // A bool the binder folded (a comparison of constants, && and || of constants) is its value: what is reachable is decided from it
        if (IsFoldedBool(bin)) return new BoundLiteral(bin.Const!, bin.Type, origin);
        // A constant integer remainder is the value the binder folded: C# folds int.MinValue % -1 to 0, while the remainder at run time faults on it (il-spec §5)
        if (bin.Text == "%" && bin.HasConst && bin.Const != null && bin.Const.Kind == ConstKind.Int && bin.Type.Kind == TypeKind.Int) return new BoundLiteral(bin.Const, bin.Type, origin);
        bool equality = bin.Text == "==" || bin.Text == "!=";
        // `x == null`: the literal has the type of the other operand
        if (equality && (lt.Kind == TypeKind.Null) != (rt.Kind == TypeKind.Null))
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            bool never = IsInteger(other) || IsFloat(other) || other.Kind == TypeKind.Bool || other.Kind == TypeKind.Enum;
            if (!IsReference(other) && !IsNullable(other) && !never) return NoExpr("operator " + bin.Text + " on " + other.Name + " and null");
            var value = Expr(lt.Kind == TypeKind.Null ? bin.B : bin.A);
            if (value == null) return null;
            // A value that is never null is compared as the `T?` that has it with none: the value is still evaluated
            if (never)
            {
                var maybe = TypeSym.NullableOf(other);
                if (!SameType(value.Type, other) || !IsPlain(maybe)) return NoExpr("operator " + bin.Text + " on " + value.Type.Name + " and null");
                BoundExpr held = new BoundConversion(BoundConversionKind.ToNullable, value, maybe, origin);
                BoundExpr absent = new BoundLiteral(new ConstValue(ConstKind.Null), maybe, origin);
                var same = bin.Text == "==" ? BoundBinaryOp.IntEq : BoundBinaryOp.IntNe;
                return lt.Kind == TypeKind.Null ? new BoundLifted(same, absent, held, bin.Type, origin) : new BoundLifted(same, held, absent, bin.Type, origin);
            }
            // A `T?` is not null when it has a value
            if (IsNullable(other))
            {
                if (!SameType(value.Type, other)) return NoExpr("operator " + bin.Text + " on " + value.Type.Name + " and null");
                BoundExpr has = new BoundUnary(BoundUnaryOp.HasValue, value, bin.Type, origin);
                return bin.Text == "!=" ? has : new BoundUnary(BoundUnaryOp.BoolNot, has, bin.Type, origin);
            }
            BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), other, origin);
            var nullOp = other.Kind == TypeKind.String ? (bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe) : (bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe);
            return lt.Kind == TypeKind.Null ? new BoundBinary(nullOp, none, value, bin.Type, origin) : new BoundBinary(nullOp, value, none, bin.Type, origin);
        }
        if (bin.Text == "+" && bin.Type.Kind == TypeKind.String)
        {
            var first = ConcatOperand(bin.A, origin);
            if (first == null) return null;
            var second = ConcatOperand(bin.B, origin);
            if (second == null) return null;
            return new BoundBinary(BoundBinaryOp.StringConcat, first, second, bin.Type, origin);
        }
        if (!IsPlain(bin.Type) || !IsPlain(lt) || !IsPlain(rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
        if (bin.Text == "??")
        {
            // On a `T?` the value is the T it has, or the right operand (a T, or a `T?` when the result is one)
            bool held = IsNullable(lt);
            if (!held && (!IsReference(lt) || !SameType(lt, rt) || !SameType(bin.Type, lt))) return NoExpr("operator ?? on " + lt.Name + " and " + rt.Name);
            if (held && !SameType(bin.Type, rt) || held && !SameType(rt, lt) && !SameType(rt, lt.Elem)) return NoExpr("operator ?? on " + lt.Name + " and " + rt.Name);
            var first = Expr(bin.A);
            if (first == null) return null;
            var second = Expr(bin.B);
            if (second == null) return null;
            if (!SameType(first.Type, lt) || !SameType(second.Type, rt)) return NoExpr("operator ?? on " + first.Type.Name + " and " + second.Type.Name);
            return new BoundBinary(BoundBinaryOp.Coalesce, first, second, bin.Type, origin);
        }
        if (IsNullable(lt) || IsNullable(rt)) return Lifted(bin, lt, rt, origin);
        BoundBinaryOp op;
        if (lt.Kind == TypeKind.Enum || rt.Kind == TypeKind.Enum)
        {
            // An enum is its number: the operators are the ones of ints, between two values of one enum, or of an enum and an integer
            if (!(lt.Kind == TypeKind.Enum || IsInteger(lt)) || !(rt.Kind == TypeKind.Enum || IsInteger(rt))) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum && !SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            if (equality) op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
            else if (!OperatorOf(bin.Text, TypeKind.Int, out op)) return NoExpr("operator " + bin.Text + " on " + lt.Name);
            if (op == BoundBinaryOp.IntMul || op == BoundBinaryOp.IntDiv || op == BoundBinaryOp.IntRem || op == BoundBinaryOp.IntShl || op == BoundBinaryOp.IntShr) return NoExpr("operator " + bin.Text + " on " + lt.Name);
            if (IlTypes.IsUIntEnum(lt) || IlTypes.IsUIntEnum(rt)) op = Unsigned(op);
        }
        else if (equality && (IsObject(lt) || lt.Kind == TypeKind.Object || lt.Kind == TypeKind.TypeParam) && (IsObject(rt) || rt.Kind == TypeKind.Object || rt.Kind == TypeKind.TypeParam))
        {
            // Two records of one class are compared by their members
            if (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord && SameType(lt, rt)) op = bin.Text == "==" ? BoundBinaryOp.RecordEq : BoundBinaryOp.RecordNe;
            // An object of a class and one of an interface, or of object, are compared by identity. A record on either side of two types is compared by the IL as records are
            else if (!SameType(lt, rt) && (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord || rt.Kind == TypeKind.Class && rt.Decl!.IsRecord)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            else op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // A function value is compared only with null (a null that has its type: `f == default`)
        else if (equality && IsFunction(lt) && IsFunction(rt))
        {
            var f = Expr(bin.A);
            if (f == null) return null;
            var g = Expr(bin.B);
            if (g == null) return null;
            bool none = f is BoundLiteral fl && fl.Value.Kind == ConstKind.Null || g is BoundLiteral gl && gl.Value.Kind == ConstKind.Null;
            if (!none) return NoExpr("operator " + bin.Text + " on " + lt.Name);
            return new BoundBinary(bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe, f, g, bin.Type, origin);
        }
        // A shift counts by an int, whatever integer it shifts
        else if ((bin.Text == "<<" || bin.Text == ">>") && (lt.Kind == TypeKind.Int || lt.Kind == TypeKind.UInt) && IsInteger(rt)) op = bin.Text == "<<" ? BoundBinaryOp.IntShl : BoundBinaryOp.IntShr;
        else if (lt.Kind != rt.Kind && !(IsFloat(lt) && IsFloat(rt))) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
        // Two collections of one type, and two Randoms, are the same when they are the same object
        else if (equality && (IsCollection(lt) || lt.Kind == TypeKind.Random))
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // Two values of one record struct are compared by their members
        else if (equality && IsStruct(lt) && lt.Kind == TypeKind.Struct && lt.Decl!.IsRecord)
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.ValueEq : BoundBinaryOp.ValueNe;
        }
        else if (equality && lt.Kind == TypeKind.String) op = bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe;
        else if (!OperatorOf(bin.Text, lt.Kind, out op)) return NoExpr("operator " + bin.Text + " on " + lt.Name);
        if (_checked && bin.Type.Kind == TypeKind.Int) op = Checked(op);
        var l = Expr(bin.A);
        if (l == null) return null;
        var r = Expr(bin.B);
        if (r == null) return null;
        return new BoundBinary(op, l, r, bin.Type, origin);
    }

    // + - * in a checked context
    private static BoundBinaryOp Checked(BoundBinaryOp op)
    {
        if (op == BoundBinaryOp.IntAdd) return BoundBinaryOp.IntAddChecked;
        if (op == BoundBinaryOp.IntSub) return BoundBinaryOp.IntSubChecked;
        if (op == BoundBinaryOp.IntMul) return BoundBinaryOp.IntMulChecked;
        return op;
    }

    // The order of the numbers of a uint enum
    private static BoundBinaryOp Unsigned(BoundBinaryOp op)
    {
        if (op == BoundBinaryOp.IntLt) return BoundBinaryOp.UIntLt;
        if (op == BoundBinaryOp.IntLe) return BoundBinaryOp.UIntLe;
        if (op == BoundBinaryOp.IntGt) return BoundBinaryOp.UIntGt;
        if (op == BoundBinaryOp.IntGe) return BoundBinaryOp.UIntGe;
        return op;
    }

    // An operator on operands of which one is a `T?`: the operator of T on two `T?` (a T operand is the `T?` that has it)
    private BoundExpr? Lifted(Node bin, TypeSym lt, TypeSym rt, IlPos origin)
    {
        string what = "operator " + bin.Text + " on " + lt.Name + " and " + rt.Name;
        var held = IlTypes.UnwrapNullable(IsNullable(lt) ? lt : rt);
        bool comparison = bin.Text == "==" || bin.Text == "!=" || bin.Text == "<" || bin.Text == "<=" || bin.Text == ">" || bin.Text == ">=";
        if (!SameType(IlTypes.UnwrapNullable(lt), IlTypes.UnwrapNullable(rt)) && !(held.Kind == TypeKind.Enum && (IsInteger(IlTypes.UnwrapNullable(lt)) || IsInteger(IlTypes.UnwrapNullable(rt))))) return NoExpr(what);
        BoundBinaryOp op;
        if (held.Kind == TypeKind.Bool && bin.Text == "&") op = BoundBinaryOp.TriAnd;
        else if (held.Kind == TypeKind.Bool && bin.Text == "|") op = BoundBinaryOp.TriOr;
        // ^ on two `bool?` is the lifted ^ of the bits
        else if (held.Kind == TypeKind.Bool && bin.Text == "^") op = BoundBinaryOp.IntXor;
        else if (held.Kind == TypeKind.Enum && (bin.Text == "==" || bin.Text == "!=")) op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
        else if (!OperatorOf(bin.Text, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op) || op == BoundBinaryOp.BoolAnd || op == BoundBinaryOp.BoolOr) return NoExpr(what);
        if (comparison ? bin.Type!.Kind != TypeKind.Bool : !IsNullable(bin.Type)) return NoExpr(what);
        var l = Expr(bin.A!);
        if (l == null) return null;
        var r = Expr(bin.B!);
        if (r == null) return null;
        if (!IsNullable(l.Type)) l = new BoundConversion(BoundConversionKind.ToNullable, l, TypeSym.NullableOf(l.Type), origin);
        if (!IsNullable(r.Type)) r = new BoundConversion(BoundConversionKind.ToNullable, r, TypeSym.NullableOf(r.Type), origin);
        return new BoundLifted(op, l, r, bin.Type!, origin);
    }

    // An operator the program declares (+ - * / % and the negation) is a call of its method with the operands as arguments
    private BoundExpr? UserOperator(Symbol op, List<Node> operands, TypeSym? type, IlPos origin)
    {
        if (op.Kind == SymKind.Method && op.Owner != null && op.Owner.IsRef && op.Decl != null) return HostOperator(op.Decl.Text, operands, type, origin);
        if (op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || IlNames.OperatorName(op.Decl, op) == null || op.Params == null || op.Params.Count != operands.Count)
            return NoExpr("user operator");
        if (type == null || !IsPlain(type)) return NoExpr("user operator of type " + (type != null ? type.Name : "?"));
        var ownerArgs = OperatorOwnerArgs(op, operands);
        var args = new List<BoundExpr>();
        for (int i = 0; i < operands.Count; i++)
        {
            var value = Expr(operands[i]);
            if (value == null) return null;
            var expected = op.Params[i].Type.Subst(ownerArgs, null);
            if (!SameType(value.Type, expected)) return NoExpr("user operator on " + value.Type.Name + " for " + expected.Name);
            args.Add(value);
        }
        return new BoundCall(null, op, args, ownerArgs, null, type, origin);
    }

    // The type arguments of the generic type that declares an operator: those of the operand of that type, or inside the type its own type parameters
    private static List<TypeSym>? OperatorOwnerArgs(Symbol op, List<Node> operands)
    {
        if (op.Owner == null || op.Owner.TypeParams.Count == 0) return null;
        foreach (var o in operands)
        {
            var t = IlTypes.UnwrapNullable(NaturalType(o));
            if (t.Decl == op.Owner && t.Args != null) return t.Args;
        }
        return op.Owner.SelfType().Args;
    }

    // An operand of a string concatenation, as a string
    private BoundExpr? ConcatOperand(Node operand, IlPos origin)
    {
        return Text(operand, origin, "operator + on string and ");
    }

    // The text of a value (BoundConversionKind): a string is its own text, and a value of another type is converted. what starts the reason when the type has no text here
    private BoundExpr? Text(Node operand, IlPos origin, string what)
    {
        operand = Unboxed(operand);
        var t = operand.Type;
        if (t == null || !SameType(NaturalType(operand), t)) return NoExpr(what + "a converted operand");
        if (!IsPlain(t)) return NoExpr(what + t.Name);
        var value = Expr(operand);
        if (value == null) return null;
        if (!SameType(value.Type, t)) return NoExpr(what + value.Type.Name);
        var text = TextOf(value, origin);
        return text != null ? text : NoExpr(what + t.Name);
    }

    // The text of a value, or null for a value of a type that has none: a string is its own text, a class or a struct that declares ToString() gives it,
    // and a number, a bool, a char, an enum, a `T?`, an object and a value of a type parameter have the text the runtime makes
    private BoundExpr? TextOf(BoundExpr value, IlPos origin)
    {
        return TextFor(value, origin, this);
    }

    /// <summary>値の文字列。文字列を持たない型の値なら null。temps は、値を 1 度だけ持つための temporary を作る。</summary>
    public static BoundExpr? TextFor(BoundExpr value, IlPos? origin, TempSource temps)
    {
        var t = value.Type;
        var declared = ToStringOf(t);
        if (declared != null) return DeclaredText(value, declared, origin, temps);
        BoundConversionKind kind;
        switch (t.Kind)
        {
            case TypeKind.String: return value;
            case TypeKind.Int:
            case TypeKind.Byte:
            case TypeKind.UInt:
            case TypeKind.Short:
                kind = BoundConversionKind.IntToText;
                break;
            case TypeKind.Float:
            case TypeKind.Double:
                kind = BoundConversionKind.FloatToText;
                break;
            case TypeKind.Bool: kind = BoundConversionKind.BoolToText; break;
            case TypeKind.Char: kind = BoundConversionKind.CharToText; break;
            case TypeKind.Rune: kind = BoundConversionKind.RuneToText; break;
            // The names of the members are in the metadata of the enum. An enum that has none there is written as its number
            case TypeKind.Enum: kind = IlNames.EnumTypeRef(t) != null ? BoundConversionKind.EnumToText : BoundConversionKind.IntToText; break;
            case TypeKind.Nullable: kind = t.Elem.Kind == TypeKind.Enum && IlNames.EnumTypeRef(t.Elem) != null ? BoundConversionKind.EnumToText : BoundConversionKind.HeldToText; break;
            case TypeKind.Object:
            case TypeKind.TypeParam:
                kind = BoundConversionKind.HeldToText;
                break;
            default: return null;
        }
        return new BoundConversion(kind, value, TypeSym.StringType, origin);
    }

    // The ToString() a class or a struct of the program declares, or null
    public static Symbol? ToStringOf(TypeSym t)
    {
        if (t.Decl == null || t.Decl.IsRef || t.Kind != TypeKind.Class && t.Kind != TypeKind.Struct) return null;
        Symbol? method = null;
        var named = t.Decl.Lookup("ToString");
        if (named != null)
        {
            foreach (var c in named)
            {
                if (c.Kind == SymKind.Method && c.ParamCount == 0 && !c.IsStatic) method = c;
            }
        }
        return method;
    }

    // The text of a value whose type declares ToString(): what it returns, and the empty text when that is null.
    // The text of a struct is made on a copy (ToString cannot change the value it is the text of), and a null object has the empty text
    private static BoundExpr DeclaredText(BoundExpr value, Symbol method, IlPos? origin, TempSource temps)
    {
        BoundExpr empty = new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, origin);
        if (value.Type.IsValueType)
        {
            BoundExpr on = IlTypes.IsMutableStruct(value.Type) && !Copy.IsFresh(value) ? new BoundCopy(value, value.Type, origin) : value;
            return new BoundBinary(BoundBinaryOp.Coalesce, new BoundCall(on, method, new List<BoundExpr>(), null, null, TypeSym.StringType, origin), empty, TypeSym.StringType, origin);
        }
        var before = new List<BoundStat>();
        var held = temps.Temp(value, before);
        BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), value.Type, origin);
        BoundExpr text = new BoundConditional(new BoundBinary(BoundBinaryOp.RefNe, held, none, TypeSym.BoolType, origin), new BoundCall(held, method, new List<BoundExpr>(), null, null, TypeSym.StringType, origin), empty, TypeSym.StringType, origin);
        return new BoundSequence(before, new BoundBinary(BoundBinaryOp.Coalesce, text, empty, TypeSym.StringType, origin), TypeSym.StringType, origin);
    }

    // A temporary of this builder that has the value, declared in acc
    private int _temps;

    /// <summary>この builder が作った temporary の数。</summary>
    public int Temps => _temps;

    public BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = new LocalSym("__tcs_b" + _temps, value.Type);
        _temps++;
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Origin));
        return new BoundLocal(local, value.Type, value.Origin);
    }

    // The text of a number or of an enum in a format (`{n:F2}`, `n.ToString("F2")`). The format is one the type has
    private BoundExpr? Formatted(Node operand, string format, IlPos origin, string what)
    {
        operand = Unboxed(operand);
        var t = operand.Type;
        if (t == null || !IsPlain(t) || !SameType(NaturalType(operand), t)) return NoExpr(what + " of " + (t != null ? t.Name : "?"));
        var held = IlTypes.UnwrapNullable(t);
        bool named = held.Kind == TypeKind.Enum && IlNames.EnumTypeRef(held) != null && (format == "G" || format == "g" || format == "F" || format == "f" || format == "D" || format == "d");
        if (!named && IlBuiltins.NumberFormatSpec(t, format) == null) return NoExpr(what + " " + format + " of " + t.Name);
        var value = Expr(operand);
        if (value == null) return null;
        if (!SameType(value.Type, t)) return NoExpr(what + " of " + value.Type.Name);
        return new BoundFormat(value, format, TypeSym.StringType, origin);
    }

    // `$"a{x}b"`: the concatenation of its parts, each hole as text. An interpolation of one hole alone is still text: a null string is the empty text
    private BoundExpr? Interpolation(Node interp, IlPos origin)
    {
        if (interp.Type == null || interp.Type.Kind != TypeKind.String) return NoExpr("interpolation of type " + (interp.Type != null ? interp.Type.Name : "?"));
        BoundExpr? result = null;
        int parts = 0;
        bool text = false;
        if (interp.List != null)
        {
            foreach (var content in interp.List)
            {
                BoundExpr? part;
                if (content.Kind == NodeKind.StringLit)
                {
                    part = new BoundLiteral(ConstValue.OfString(content.Text), TypeSym.StringType, origin);
                    text = true;
                }
                else
                {
                    if (content.Kind != NodeKind.InterpHole || content.A == null) return NoExpr("interpolation");
                    var written = Unboxed(content.A);
                    var ht = written.Type != null ? IlTypes.UnwrapNullable(written.Type) : null;
                    // A bool, a string, a char, a Rune and a type that declares ToString() have one text: a format changes nothing
                    bool formatted = content.Text != "" && ht != null && !(ht.Kind == TypeKind.Rune || ht.Kind == TypeKind.Bool || ht.Kind == TypeKind.String || ht.Kind == TypeKind.Char || IlTypes.HasToStringOverride(ht));
                    part = formatted ? Formatted(written, content.Text, origin, "interpolation format") : Text(written, origin, "interpolation of ");
                    if (part == null) return null;
                    if (formatted || written.Type != null && written.Type.Kind != TypeKind.String) text = true;
                    if (content.B != null)
                    {
                        if (!content.B.HasConst || content.B.Const == null || content.B.Const.Kind != ConstKind.Int) return NoExpr("interpolation alignment");
                        part = new BoundPad(part, content.B.Const.I, TypeSym.StringType, origin);
                        text = true;
                    }
                }
                parts++;
                result = result == null ? part : new BoundBinary(BoundBinaryOp.StringConcat, result, part, TypeSym.StringType, origin);
            }
        }
        if (result == null) return new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, origin);
        // One hole that is a string: the concatenation with the empty text makes a null string the empty text
        if (parts == 1 && !text) return new BoundBinary(BoundBinaryOp.StringConcat, new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, origin), result, TypeSym.StringType, origin);
        return result;
    }

    private static bool SameType(TypeSym a, TypeSym b)
    {
        return TypeSym.Same(a.WithoutAnnotation(), b.WithoutAnnotation());
    }

    // The table of built-in binary operators. A uint has the operators of an int (the IL runs both as one integer), and a double those of a float
    private static bool OperatorOf(string text, TypeKind operand, out BoundBinaryOp op)
    {
        op = BoundBinaryOp.IntAdd;
        if (operand == TypeKind.Int || operand == TypeKind.UInt)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.IntAdd; return true;
                case "-": op = BoundBinaryOp.IntSub; return true;
                case "*": op = BoundBinaryOp.IntMul; return true;
                case "/": op = BoundBinaryOp.IntDiv; return true;
                case "%": op = BoundBinaryOp.IntRem; return true;
                case "==": op = BoundBinaryOp.IntEq; return true;
                case "!=": op = BoundBinaryOp.IntNe; return true;
                case "<": op = BoundBinaryOp.IntLt; return true;
                case "<=": op = BoundBinaryOp.IntLe; return true;
                case ">": op = BoundBinaryOp.IntGt; return true;
                case ">=": op = BoundBinaryOp.IntGe; return true;
                case "&": op = BoundBinaryOp.IntAnd; return true;
                case "|": op = BoundBinaryOp.IntOr; return true;
                case "^": op = BoundBinaryOp.IntXor; return true;
                case "<<": op = BoundBinaryOp.IntShl; return true;
                case ">>": op = BoundBinaryOp.IntShr; return true;
            }
        }
        // A char, a byte and a short compare as the integers they are
        if (operand == TypeKind.Char || operand == TypeKind.Byte || operand == TypeKind.Short)
        {
            switch (text)
            {
                case "==": op = BoundBinaryOp.IntEq; return true;
                case "!=": op = BoundBinaryOp.IntNe; return true;
                case "<": op = BoundBinaryOp.IntLt; return true;
                case "<=": op = BoundBinaryOp.IntLe; return true;
                case ">": op = BoundBinaryOp.IntGt; return true;
                case ">=": op = BoundBinaryOp.IntGe; return true;
            }
        }
        if (operand == TypeKind.Float || operand == TypeKind.Double)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.FloatAdd; return true;
                case "-": op = BoundBinaryOp.FloatSub; return true;
                case "*": op = BoundBinaryOp.FloatMul; return true;
                case "/": op = BoundBinaryOp.FloatDiv; return true;
                case "%": op = BoundBinaryOp.FloatRem; return true;
                case "==": op = BoundBinaryOp.FloatEq; return true;
                case "!=": op = BoundBinaryOp.FloatNe; return true;
                case "<": op = BoundBinaryOp.FloatLt; return true;
                case "<=": op = BoundBinaryOp.FloatLe; return true;
                case ">": op = BoundBinaryOp.FloatGt; return true;
                case ">=": op = BoundBinaryOp.FloatGe; return true;
            }
        }
        if (operand == TypeKind.Bool)
        {
            switch (text)
            {
                case "==": op = BoundBinaryOp.BoolEq; return true;
                case "!=": op = BoundBinaryOp.BoolNe; return true;
                case "&&": op = BoundBinaryOp.BoolAnd; return true;
                case "||": op = BoundBinaryOp.BoolOr; return true;
            }
        }
        return false;
    }

    private BoundExpr? Unary(Node u, IlPos origin)
    {
        if (u.Sym != null && u.Sym.Builtin == "")
        {
            var operands = new List<Node>();
            operands.Add(u.A!);
            return UserOperator(u.Sym, operands, u.Type, origin);
        }
        if (IsFoldedBool(u)) return new BoundLiteral(u.Const!, u.Type!, origin);
        // int.MinValue is written as the negation of a literal that is not an int
        if (u.Text == "-" && u.HasConst && u.Const != null && u.Const.Kind == ConstKind.Int && u.Const.I == -2147483647 - 1 && u.Type != null && u.Type.Kind == TypeKind.Int) return new BoundLiteral(u.Const, u.Type, origin);
        var t = u.A!.Type;
        if (t == null || u.Type == null || !IsPlain(t) || !IsPlain(u.Type)) return NoExpr("unary operand");
        if (u.Text == "+") return Expr(u.A);
        var held = IlTypes.UnwrapNullable(t);
        BoundUnaryOp op;
        if (u.Text == "-" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt)) op = _checked && t.Kind == TypeKind.Int ? BoundUnaryOp.IntNegChecked : BoundUnaryOp.IntNeg;
        else if (u.Text == "-" && IsFloat(held)) op = BoundUnaryOp.FloatNeg;
        else if (u.Text == "~" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt || held.Kind == TypeKind.Enum)) op = BoundUnaryOp.IntNot;
        else if (u.Text == "!" && held.Kind == TypeKind.Bool) op = BoundUnaryOp.BoolNot;
        else return NoExpr("operator " + u.Text + " on " + t.Name);
        var e = Expr(u.A);
        if (e == null) return null;
        if (!SameType(e.Type, t)) return NoExpr("operator " + u.Text + " on " + e.Type.Name);
        if (IsNullable(t)) return new BoundLiftedUnary(op, e, u.Type, origin);
        return new BoundUnary(op, e, u.Type, origin);
    }

    // The same number as a value of another type: a constant is the constant of that type
    private static BoundExpr Renumbered(BoundExpr value, BoundConversionKind kind, TypeSym to, IlPos? origin)
    {
        if (value is BoundLiteral number && number.Value.Kind != ConstKind.Null) return new BoundLiteral(number.Value, to, origin);
        return new BoundConversion(kind, value, to, origin);
    }

    private BoundExpr? Conversion(Node conv, IlPos origin)
    {
        var from = conv.A!.Type;
        var to = conv.Type;
        if (from == null || to == null) return NoExpr("conversion");
        string what = "conversion from " + from.Name + " to " + to.Name;
        if (conv.Info == ConvKind.MethodGroup) return MethodGroup(conv, origin);
        if (conv.Info == ConvKind.Identity)
        {
            // null to a reference type: the literal has the type of the place it goes to
            var written = conv.A;
            while (written.Kind == NodeKind.Paren && written.A != null) written = written.A;
            if (written.Kind == NodeKind.NullLit && (IsReference(to) || IsNullable(to))) return new BoundLiteral(new ConstValue(ConstKind.Null), to, origin);
            if (!IsPlain(to)) return NoExpr(what);
            if (SameType(from, to)) return Expr(conv.A);
            // An integer constant where a float is expected is the float the binder folded
            if (conv.HasConst && conv.Const != null && conv.Const.Kind == ConstKind.Float && IsFloat(IlTypes.UnwrapNullable(to)) && IsInteger(IlTypes.UnwrapNullable(NaturalType(conv.A))))
            {
                BoundExpr folded = new BoundLiteral(conv.Const, IlTypes.UnwrapNullable(to), origin);
                return IsNullable(to) ? new BoundConversion(BoundConversionKind.ToNullable, folded, to, origin) : folded;
            }
            // An integer constant where a char, a byte or another integer is expected is the constant the binder folded (C# converts only a constant in the range of the type)
            if (IsInteger(to) && conv.HasConst && conv.Const != null && conv.Const.Kind == ConstKind.Int && IsInteger(from)) return new BoundLiteral(conv.Const, to, origin);
            var inner = Expr(conv.A);
            if (inner == null) return null;
            if (!SameType(inner.Type, from)) return NoExpr("conversion from " + inner.Type.Name + " to " + to.Name);
            // A value where a `T?` is expected is a `T?` that has it
            if (IsNullable(to) && !IsNullable(from) && from.Kind != TypeKind.Object)
            {
                if (SameType(from, to.Elem)) return new BoundConversion(BoundConversionKind.ToNullable, inner, to, origin);
                var held = Widened(inner, to.Elem, origin);
                return held != null ? new BoundConversion(BoundConversionKind.ToNullable, held, to, origin) : NoExpr(what);
            }
            var same = Widened(inner, to, origin);
            if (same != null) return same;
            // A `T?` of one number type where a `T?` of a type that holds it the same way is expected (a `byte?` as an `int?`): the same value
            if (IsNullable(to) && IsNullable(from) && (IsInteger(to.Elem) && IsInteger(from.Elem) || IsFloat(to.Elem) && IsFloat(from.Elem))) return new BoundConversion(BoundConversionKind.Same, inner, to, origin);
            // An enum and an integer where the other is expected (the operand of a compound assignment on an enum): the same number
            if (to.Kind == TypeKind.Enum && IsInteger(from) || IsInteger(to) && from.Kind == TypeKind.Enum) return Renumbered(inner, BoundConversionKind.Integer, to, origin);
            // Any value where an object is expected: a reference is the same object, and a number, a bool, a char, an enum and a `T?` go to a box
            if (to.Kind == TypeKind.Object && !IsFunction(from)) return new BoundConversion(IsReference(from) ? BoundConversionKind.Reference : BoundConversionKind.Box, inner, to, origin);
            // A class to an interface it implements, an interface to one it inherits, a value of a type parameter to what it is limited to:
            // the binder checked that the conversion exists
            if ((IsObject(from) || from.Kind == TypeKind.TypeParam) && IsObject(to)) return new BoundConversion(BoundConversionKind.Reference, inner, to, origin);
            return NoExpr(what);
        }
        if (conv.Info == ConvKind.IntToFloat)
        {
            var target = IlTypes.UnwrapNullable(to);
            if (!IsPlain(to) || !IsFloat(target) || IsNullable(from)) return NoExpr(what);
            var inner = Expr(conv.A);
            if (inner == null) return null;
            BoundExpr number;
            // The conversion of a constant is the constant the binder folded
            if (inner is BoundLiteral lit && lit.Value.Kind == ConstKind.Int) number = new BoundLiteral(ConstValue.OfFloat((float)lit.Value.I), target, origin);
            else if (inner is BoundLiteral flit && flit.Value.Kind == ConstKind.Float) number = new BoundLiteral(flit.Value, target, origin);
            else if (IsFloat(inner.Type)) number = SameType(inner.Type, target) ? inner : new BoundConversion(BoundConversionKind.Same, inner, target, origin);
            else if (IsInteger(inner.Type) || inner.Type.Kind == TypeKind.Enum) number = new BoundConversion(BoundConversionKind.IntToFloat, inner, target, origin);
            else return NoExpr(what);
            return IsNullable(to) ? new BoundConversion(BoundConversionKind.ToNullable, number, to, origin) : number;
        }
        // An `int?` where a `float?` is expected: the value it has as a float
        if (conv.Info == ConvKind.NullableIntToFloat)
        {
            if (!IsNullable(to) || !IsFloat(to.Elem)) return NoExpr(what);
            var inner = Expr(conv.A);
            if (inner == null) return null;
            if (IsNullable(inner.Type)) return IsInteger(inner.Type.Elem) ? new BoundConversion(BoundConversionKind.LiftedIntToFloat, inner, to, origin) : NoExpr(what);
            if (!IsInteger(inner.Type)) return NoExpr(what);
            BoundExpr number = inner is BoundLiteral c && c.Value.Kind == ConstKind.Int ? new BoundLiteral(ConstValue.OfFloat((float)c.Value.I), to.Elem, origin) : new BoundConversion(BoundConversionKind.IntToFloat, inner, to.Elem, origin);
            return new BoundConversion(BoundConversionKind.ToNullable, number, to, origin);
        }
        return NoExpr("conversion " + conv.Info);
    }

    // A number as the same number of a type that holds it as it is: an integer as another integer type (a char or a byte as an int), a float as a double.
    // Null when the two types are not such a pair
    private static BoundExpr? Widened(BoundExpr value, TypeSym to, IlPos? origin)
    {
        var from = value.Type;
        if (SameType(from, to)) return value;
        if (IsInteger(to) && IsInteger(from)) return Renumbered(value, BoundConversionKind.Integer, to, origin);
        if (IsFloat(to) && IsFloat(from)) return Renumbered(value, BoundConversionKind.Same, to, origin);
        return null;
    }

    // `(T)value`: a number as another kind of number, an enum as its number and back, a value in a `T?`, an object as an object of a narrower type.
    // A cast the binder folded is its constant
    private BoundExpr? Cast(Node cast, IlPos origin)
    {
        var target = cast.Type;
        var src = cast.B;
        if (target == null || src == null) return NoExpr("cast");
        // For a cast that is an implicit conversion the binder has converted the operand already: the cast is from the operand as it was written
        if (src.Kind == NodeKind.Conv && src.A != null && (src.Info == ConvKind.Identity || src.Info == ConvKind.IntToFloat || src.Info == ConvKind.NullableIntToFloat)) src = src.A;
        var from = src.Type;
        string what = "cast from " + (from != null ? from.Name : "?") + " to " + target.Name;
        // A cast of null: null is of every type whose values can be null
        var written = src;
        while (written.Kind == NodeKind.Paren && written.A != null) written = written.A;
        if (written.Kind == NodeKind.NullLit && IsReference(target) && !IsFunction(target))
        {
            var to = cast.File.NullableEnabled ? target : target.WithoutAnnotation();
            return new BoundConversion(BoundConversionKind.Cast, new BoundLiteral(new ConstValue(ConstKind.Null), to, origin), to, origin);
        }
        // `(int?)null`: no value, with the type of the cast (a null literal has no type of its own in the IL)
        if (written.Kind == NodeKind.NullLit && IsNullable(target)) return new BoundConversion(BoundConversionKind.Cast, new BoundLiteral(new ConstValue(ConstKind.Null), target, origin), target, origin);
        if (from == null || !IsPlain(target) || !IsPlain(from) || IsFunction(target) || IsFunction(from)) return NoExpr(what);
        if (cast.HasConst && cast.Const != null)
        {
            var c = cast.Const;
            if ((IsInteger(target) || target.Kind == TypeKind.Enum) && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfInt(c.I), target, origin);
            if (IsFloat(target) && c.Kind == ConstKind.Float) return new BoundLiteral(c, target, origin);
        }
        var value = Expr(src);
        if (value == null) return null;
        if (!SameType(value.Type, from)) return NoExpr("cast from " + value.Type.Name + " to " + target.Name);
        // The `?` of the type of a cast is kept only where nullable annotations are on
        var built = CastFor(value, target, IsReference(target) && !cast.File.NullableEnabled ? target.WithoutAnnotation() : target, origin);
        return built != null ? built : NoExpr(what);
    }

    /// <summary>value を型 target の値にする cast (type は、cast の結果に書く型)。その cast が無ければ null。</summary>
    public static BoundExpr? CastFor(BoundExpr value, TypeSym target, TypeSym type, IlPos? origin)
    {
        var from = value.Type;
        if (SameType(from, target) && !IsReference(target)) return value;
        // A `T?` as a T is the value it has (it faults when it has none), and then that value as the type of the cast
        if (IsNullable(from) && !IsNullable(target))
        {
            BoundExpr held = new BoundConversion(BoundConversionKind.FromNullable, value, from.Elem, origin);
            if (SameType(from.Elem, target)) return held;
            if (IsFloat(target) && IsInteger(from.Elem)) return new BoundConversion(BoundConversionKind.IntToFloat, held, target, origin);
            var widened = Widened(held, target, origin);
            return widened != null ? widened : null;
        }
        bool number = IsInteger(from) || from.Kind == TypeKind.Enum;
        // An object as the number it holds
        if ((target.Kind == TypeKind.Int || IsFloat(target)) && (from.Kind == TypeKind.Object || from.Kind == TypeKind.TypeParam || IsObject(from))) return new BoundConversion(BoundConversionKind.Unbox, value, target, origin);
        // A float as an integer goes toward zero, and faults on a value no int has. As a char the int is then checked to be one
        if (IsFloat(from) && IsInteger(target))
        {
            if (target.Kind != TypeKind.Char) return new BoundConversion(BoundConversionKind.FloatToInt, value, target, origin);
            return new BoundConversion(BoundConversionKind.IntToChar, new BoundConversion(BoundConversionKind.FloatToInt, value, TypeSym.IntType, origin), target, origin);
        }
        // An int as a char is checked; a byte is always one
        if (target.Kind == TypeKind.Char && number) return new BoundConversion(from.Kind == TypeKind.Byte ? BoundConversionKind.Integer : BoundConversionKind.IntToChar, value, target, origin);
        if (IsInteger(target) && number) return new BoundConversion(BoundConversionKind.Integer, value, target, origin);
        if (IsFloat(target) && number) return new BoundConversion(BoundConversionKind.IntToFloat, value, target, origin);
        if (IsFloat(target) && IsFloat(from)) return new BoundConversion(BoundConversionKind.Same, value, target, origin);
        // The values of an enum of a 32 bit type are the ints: an enum of a narrower type wraps the number to its range
        if (target.Kind == TypeKind.Enum && number) return new BoundConversion(IlTypes.IntegerBits(IlTypes.EnumUnderlying(target)!) == 32 ? BoundConversionKind.Integer : BoundConversionKind.Narrow, value, target, origin);
        if (IsNullable(target))
        {
            var held = target.Elem;
            if (IsNullable(from))
            {
                if (IsFloat(held) && IsInteger(from.Elem)) return new BoundConversion(BoundConversionKind.LiftedIntToFloat, value, target, origin);
                if (held.Kind == TypeKind.Enum && (IsInteger(from.Elem) || from.Elem.Kind == TypeKind.Enum)) return new BoundConversion(BoundConversionKind.Narrow, value, target, origin);
                return null;
            }
            BoundExpr? inner = null;
            if (SameType(from, held)) inner = value;
            else if (IsFloat(held) && number) inner = new BoundConversion(BoundConversionKind.IntToFloat, value, held, origin);
            else if (held.Kind == TypeKind.Enum && number) inner = new BoundConversion(IlTypes.IntegerBits(IlTypes.EnumUnderlying(held)!) == 32 ? BoundConversionKind.Integer : BoundConversionKind.Narrow, value, held, origin);
            else inner = Widened(value, held, origin);
            if (inner == null) return null;
            return new BoundConversion(BoundConversionKind.ToNullable, inner, target, origin);
        }
        if (target.Kind == TypeKind.Object && !IsReference(from)) return new BoundConversion(BoundConversionKind.Box, value, type, origin);
        // An object as a value of a narrower type, or of a type parameter: a reference, a string, a bool
        bool wide = IsReference(from) || from.Kind == TypeKind.TypeParam;
        if (wide && (IsReference(target) || target.Kind == TypeKind.TypeParam || target.Kind == TypeKind.Bool)) return new BoundConversion(BoundConversionKind.Cast, value, type, origin);
        return null;
    }

    /// <summary>value を、それを保ったまま型 to の値にする変換 (object へ、interface へ)。その変換が無ければ null。</summary>
    public static BoundExpr? WidenedFor(BoundExpr value, TypeSym to, IlPos? origin)
    {
        var from = value.Type;
        if (SameType(from, to)) return value;
        if (to.Kind == TypeKind.Object && !IsFunction(from)) return new BoundConversion(IsReference(from) ? BoundConversionKind.Reference : BoundConversionKind.Box, value, to, origin);
        if (IsObject(from) && IsObject(to)) return new BoundConversion(BoundConversionKind.Reference, value, to, origin);
        return null;
    }

    // The target of an assignment: a local, a field, a static field, a property, or an element of a collection
    private BoundExpr? Target(Node left)
    {
        var x = left;
        while (x.Kind == NodeKind.Paren && x.A != null) x = x.A;
        if (x.Kind != NodeKind.Name && x.Kind != NodeKind.Member && x.Kind != NodeKind.Index) return NoExpr("assignment target " + x.Kind);
        var target = Expr(x);
        if (target == null) return null;
        if (!(target is BoundLocal || target is BoundField || target is BoundStaticField || target is BoundElement || target is BoundProperty)) return NoExpr("assignment target");
        if (target is BoundElement element && IlTypes.IsUtf8Bytes(element.Recv.Type)) return NoExpr("assignment target");
        return target;
    }

    private BoundExpr? Assign(Node assign, IlPos origin)
    {
        // `_ = value`: the value is evaluated and dropped
        if (assign.Text == "=" && assign.A!.Kind == NodeKind.Name && assign.A.Text == "_" && assign.A.Info != RefKind.Local && assign.A.Local == null && assign.A.Sym == null)
        {
            var dropped = Expr(assign.B!);
            if (dropped == null) return null;
            return new BoundAssign(new BoundDiscard(dropped.Type, origin), dropped, dropped.Type, origin);
        }
        var target = Target(assign.A!);
        if (target == null) return null;
        var t = target.Type;
        if (assign.Text == "=")
        {
            if (assign.Sym != null) return NoExpr("user operator");
            var value = Expr(assign.B!);
            if (value == null) return null;
            if (!SameType(value.Type, t)) return NoExpr("assignment of " + value.Type.Name + " to " + t.Name);
            return new BoundAssign(target, value, t, origin);
        }
        // `x op= y` with an operator the program declares
        if (assign.Sym != null)
        {
            var op = assign.Sym;
            if (op.Builtin != "" || op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || IlNames.OperatorName(op.Decl, op) == null || op.Params == null || op.Params.Count != 2)
                return NoExpr("user operator");
            // An operator of a generic type is the one of the type of the target
            var owned = op.Owner.TypeParams.Count > 0 ? t.Args : null;
            if (op.Owner.TypeParams.Count > 0 && (t.Decl != op.Owner || owned == null)) return NoExpr("user operator on " + t.Name);
            if (!SameType(op.Params[0].Type.Subst(owned, null), t) || !SameType(op.Type.Subst(owned, null), t)) return NoExpr("user operator on " + t.Name);
            var operand = Expr(assign.B!);
            if (operand == null) return null;
            var second = op.Params[1].Type.Subst(owned, null);
            if (!SameType(operand.Type, second)) return NoExpr("user operator on " + operand.Type.Name + " for " + second.Name);
            return new BoundCompoundAssign(BoundBinaryOp.IntAdd, target, operand, op, false, t, origin);
        }
        // `x ??= y`: y is evaluated and written only when x is null. The value of the expression is x afterwards (of a `T?`: the T it has)
        if (assign.Text == "??=")
        {
            if (!IsReference(t) && !IsNullable(t)) return NoExpr("assignment ??= on " + t.Name);
            var fallback = Expr(assign.B!);
            if (fallback == null) return null;
            if (IsNullable(t) && SameType(fallback.Type, t.Elem)) fallback = new BoundConversion(BoundConversionKind.ToNullable, fallback, t, origin);
            if (!SameType(fallback.Type, t)) return NoExpr("assignment ??= of " + fallback.Type.Name + " to " + t.Name);
            BoundExpr whole = new BoundCompoundAssign(BoundBinaryOp.Coalesce, target, fallback, null, false, t, origin);
            if (assign.Type != null && IsNullable(t) && SameType(assign.Type, t.Elem)) whole = new BoundConversion(BoundConversionKind.FromNullable, whole, t.Elem, origin);
            return whole;
        }
        // `s += v` on a string is a concatenation
        if (assign.Text == "+=" && t.Kind == TypeKind.String)
        {
            var added = ConcatOperand(assign.B!, origin);
            if (added == null) return null;
            return new BoundCompoundAssign(BoundBinaryOp.StringConcat, target, added, null, false, t, origin);
        }
        string text = "";
        switch (assign.Text)
        {
            case "+=": text = "+"; break;
            case "-=": text = "-"; break;
            case "*=": text = "*"; break;
            case "/=": text = "/"; break;
            case "%=": text = "%"; break;
            case "&=": text = "&"; break;
            case "|=": text = "|"; break;
            case "^=": text = "^"; break;
            case "<<=": text = "<<"; break;
            case ">>=": text = ">>"; break;
        }
        // The operation is the one of the numbers of the target: an integer type and an enum have those of an int, and a `T?` those of T (lifted)
        var held = IlTypes.UnwrapNullable(t);
        BoundBinaryOp found;
        var kind = IsInteger(held) || held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind;
        if (text == "" || !OperatorOf(text, kind, out found)) return NoExpr("assignment " + assign.Text + " on " + t.Name);
        var right = Expr(assign.B!);
        if (right == null) return null;
        var rk = IlTypes.UnwrapNullable(right.Type);
        bool fits = IsFloat(held) ? IsFloat(rk) : (IsInteger(rk) || rk.Kind == TypeKind.Enum);
        if (!fits) return NoExpr("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name);
        if (IsNullable(t) && !IsNullable(right.Type)) right = new BoundConversion(BoundConversionKind.ToNullable, right, TypeSym.NullableOf(right.Type), origin);
        if (!IsNullable(t) && IsNullable(right.Type)) return NoExpr("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name);
        return new BoundCompoundAssign(found, target, right, null, false, t, origin);
    }

    // `x++` and `--x`: x = x + 1. The value of the postfix form is x before the write
    private BoundExpr? Step(Node step, IlPos origin)
    {
        var target = Target(step.A!);
        if (target == null) return null;
        var t = target.Type;
        bool up = step.Text == "++";
        bool old = step.Kind == NodeKind.PostIncDec;
        var held = IlTypes.UnwrapNullable(t);
        BoundExpr one;
        BoundBinaryOp op;
        if (IsInteger(held) || held.Kind == TypeKind.Enum)
        {
            one = new BoundLiteral(ConstValue.OfInt(1), TypeSym.IntType, origin);
            op = up ? BoundBinaryOp.IntAdd : BoundBinaryOp.IntSub;
        }
        else if (IsFloat(held))
        {
            one = new BoundLiteral(ConstValue.OfFloat(1f), TypeSym.FloatType, origin);
            op = up ? BoundBinaryOp.FloatAdd : BoundBinaryOp.FloatSub;
        }
        else return NoExpr("step on " + t.Name);
        if (IsNullable(t)) one = new BoundConversion(BoundConversionKind.ToNullable, one, TypeSym.NullableOf(one.Type), origin);
        return new BoundCompoundAssign(op, target, one, null, old, t, origin);
    }

    // ---- What is read off the syntax ----

    // Syntax position (the same node gets the same IlPos)
    private static IlPos Origin(Node node)
    {
        if (node.IlOrigin == null)
        {
            node.IlOrigin = new IlPos(node.File.Path, node.File.LineOf(node.Pos));
            node.IlOrigin.Col = node.File.ColumnOf(node.Pos);
            node.IlOrigin.Source = node.File;
            node.IlOrigin.Pos = node.Pos;
        }
        return node.IlOrigin;
    }

    // The natural type before conversion (Roslyn's GetTypeInfo(expr).Type). The type of the expression inside the Binder's Conv
    private static TypeSym NaturalType(Node e)
    {
        while (e.Kind == NodeKind.Conv && e.A != null) e = e.A;
        return e.Type ?? TypeSym.ErrorType;
    }

    private static Node StripConv(Node e)
    {
        while (e.Kind == NodeKind.Conv && e.A != null) e = e.A;
        return e;
    }

    private static Node WithoutParens(Node e)
    {
        while (e.Kind == NodeKind.Paren) e = e.A!;
        return e;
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

    // Whether a for is a numeric for: `for (int i = start; i < limit; i++)` (also `<=` and `i += 1`) whose limit does not change and whose body neither writes nor captures i.
    // member is the root of the body the for is in (the limit is looked for in all of it). The variable is the one declarator, its start the initializer, and the limit the right side of the condition
    private static bool IsNumericFor(Node forStmt, Node? member)
    {
        if (forStmt.List == null || forStmt.List.Count != 1 || forStmt.List[0].Kind != NodeKind.LocalDecl) return false;
        var declNode = forStmt.List[0];
        if (declNode.List == null || declNode.List.Count != 1) return false;
        var decl = declNode.List[0];
        // The numeric for wraps the increment at 32 bits and compares as signed: an enum of a narrower type wraps earlier and an enum of uint compares as unsigned
        if (decl.A == null || decl.Local == null || !IncrementsAsInt32(decl.Local.Type)) return false;
        var varName = decl.Text;
        var condNode = forStmt.A != null ? StripConv(forStmt.A) : null;
        if (condNode == null || condNode.Kind != NodeKind.Binary || (condNode.Text != "<" && condNode.Text != "<=")) return false;
        // Only comparisons between ints (a for that widens to float or T? to compare is a general for)
        if (!IsIntValueType(condNode.A!.Type) || !IsIntValueType(condNode.B!.Type)) return false;
        var condLeft = StripConv(condNode.A!);
        if (condLeft.Kind != NodeKind.Name || condLeft.Text != varName) return false;
        if (forStmt.Count2 != 1) return false;
        var inc = forStmt.List2![0];
        bool isIncByOne = (inc.Kind == NodeKind.PostIncDec && inc.Text == "++")
            || (inc.Kind == NodeKind.Assign && inc.Text == "+=" && StripConv(inc.B!).Kind == NodeKind.IntLit && SourceText(StripConv(inc.B!)) == "1");
        if (!isIncByOne) return false;
        // If the increment target is not the loop variable (`for (int i = 0; i < n; j++)`), a general for
        var incTarget = StripConv(inc.A!);
        if (incTarget.Kind != NodeKind.Name || incTarget.Text != varName || incTarget.Local != decl.Local) return false;
        if (!IsLoopInvariantBound(condNode.B!, member)) return false;
        if (IsAssignedWithin(forStmt.B!, varName)) return false;
        if (IsCapturedByLambdaWithin(forStmt.B!, varName)) return false;
        return true;
    }

    // Types whose `++` is the 32 bit signed addition with nothing after it (int, char, an enum of int; T? is not included)
    private static bool IncrementsAsInt32(TypeSym? t)
    {
        if (t == null) return false;
        if (t.Kind == TypeKind.Int || t.Kind == TypeKind.Char) return true;
        var underlying = t.Kind == TypeKind.Enum ? IlTypes.EnumUnderlying(t) : null;
        return underlying != null && underlying.Kind == TypeKind.Int;
    }

    // Types whose IL value is an int (int, char, enum; T? is not included)
    private static bool IsIntValueType(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Int || t.Kind == TypeKind.Char || t.Kind == TypeKind.Enum);
    }

    private static string SourceText(Node n)
    {
        return n.File.Slice(n.Pos, n.End);
    }

    // Whether the upper bound of a for stays unchanged during the for: a constant, or a local variable that nothing writes to.
    // A local variable can also be written from another lambda that captured it, so even for a for inside a lambda the whole member body (including lambdas) is examined
    private static bool IsLoopInvariantBound(Node bound, Node? member)
    {
        var b = StripConv(bound);
        switch (b.Kind)
        {
            case NodeKind.IntLit:
            case NodeKind.CharLit:
                return true;
        }
        if (b.Kind != NodeKind.Name || b.Info != RefKind.Local || member == null) return false;
        return !IsAssignedWithin(member, b.Text);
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
        var t = WithoutParens(StripConv(target));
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

    // ---- Forward declarations ----
}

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

// What the builder has no bound node for, and where it is written
/// <summary>body の temporary を作るもの。</summary>
public interface TempSource
{
    BoundExpr Temp(BoundExpr value, List<BoundStat> acc);
}

public sealed class Refusal
{
    public string What;
    public SourceFile File;
    public int Pos;

    public Refusal(string what, SourceFile file, int pos)
    {
        What = what;
        File = file;
        Pos = pos;
    }
}
