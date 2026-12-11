using System.Collections.Generic;

namespace Tcs;

// Bound syntax tree → bound tree, for one body. This is the one place that reads what the Binder wrote on the syntax nodes.
// A body with a node this builder does not turn into a bound node yet gives null and the reason (Unsupported): that body is built by IlBuild.
public sealed class BoundBuilder
{
    // Why the body has no bound tree, or "" when it has one
    public string Unsupported = "";

    // The member the body is of: what a numeric for looks through for a write to its limit
    private readonly Node? _member;

    public BoundBuilder(Node? member)
    {
        _member = member;
    }

    public BoundBlock? Body(List<Node>? statements)
    {
        Unsupported = "";
        var stats = new List<BoundStat>();
        if (statements != null)
        {
            foreach (var s in statements)
            {
                if (!Stat(s, stats)) return null;
            }
        }
        return new BoundBlock(stats);
    }

    // The body of a member written as one expression (`=> e`): the return of its value, or for a member that gives none the expression as a statement
    public BoundBlock? ExpressionBody(Node expr, bool returns)
    {
        Unsupported = "";
        var stats = new List<BoundStat>();
        if (!ExpressionStats(expr, returns ? null : TypeSym.VoidType, IlBuild.Origin(expr), stats)) return null;
        return new BoundBlock(stats);
    }

    // An expression that is not in a body: the initial value of a field, the default value of a parameter.
    // place is the type of where the value goes (null when it is not known: a null literal has no type of its own)
    public BoundExpr? Value(Node expr, TypeSym? place)
    {
        Unsupported = "";
        if (expr.Kind == NodeKind.NullLit)
        {
            if (place == null || !IsReference(place) && !IsNullable(place)) return NoExpr("null for " + (place != null ? place.Name : "?"));
            return new BoundLiteral(new ConstValue(ConstKind.Null), place, IlBuild.Origin(expr));
        }
        var outer = _declared;
        _declared = new List<BoundStat>();
        var value = Expr(expr);
        // A local declared by an expression that is not in a body has no body to be a local of
        if (value != null && _declared.Count > 0) value = NoExpr("declaration outside a body");
        _declared = outer;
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
        if (Unsupported == "") Unsupported = what;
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
        var origin = IlBuild.Origin(stmt);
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
                        acc.Add(new BoundLocalDecl(v.Local, init, IlBuild.LocalDisplayType(stmt, v.Local.Type), origin));
                    }
                    return true;
                }
            case NodeKind.ExprStmt:
                return ExprStat(stmt.A!, origin, acc);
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
        var at = IlBuild.Origin(e);
        BoundExpr? built;
        if (e.Kind == NodeKind.Assign) built = Assign(e, at);
        else if (e.Kind == NodeKind.PostIncDec || e.Kind == NodeKind.PreIncDec) built = Step(e, at);
        // `new C();` runs the constructor and drops the object
        else if (e.Kind == NodeKind.Call || e.Kind == NodeKind.New) built = Expr(e);
        else return No("expression statement " + e.Kind);
        if (built == null) return false;
        acc.Add(new BoundExprStat(built, origin));
        return true;
    }

    // `for (init; cond; step) body`: a counting loop when IlBuild.IsNumericFor shows it is one, or else the init, then a while with the step, in a scope when the init declares
    private bool For(Node f, IlPos origin, List<BoundStat> acc)
    {
        if (IlBuild.IsNumericFor(f, _member)) return Count(f, origin, acc);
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

    // A numeric for over an int: the variable, its start and its limit are where IlBuild.IsNumericFor found them
    private bool Count(Node f, IlPos origin, List<BoundStat> acc)
    {
        var decl = f.List![0].List![0];
        var compare = IlBuild.StripConv(f.A!);
        var local = decl.Local!;
        if (local.Type.Kind != TypeKind.Int) return No("for over " + local.Type.Name);
        var start = Expr(decl.A!);
        if (start == null) return false;
        var limit = Expr(compare.B!);
        if (limit == null) return false;
        if (start.Type.Kind != TypeKind.Int || limit.Type.Kind != TypeKind.Int) return No("for from " + start.Type.Name + " to " + limit.Type.Name);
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
        if (f.List != null && f.List.Count > 0) return No("foreach deconstruction");
        if (f.D != null) return No("foreach with a conversion");
        var ct = f.B!.Type;
        string over = "foreach over " + (ct != null ? ct.Name : "?");
        if (ct == null) return No(over);
        var local = f.Local;
        BoundExpr? collection;
        if (IlTypes.IsDictCollection(ct))
        {
            if (f.Info != ForeachKind.Array) return No(over);
            collection = DictionaryPart(f.B);
            if (collection == null) return false;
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

    // `d.Keys` and `d.Values`: a copy of the keys or of the values of a Dictionary. It is built only where the copy is what is used:
    // the collection of a foreach, the source of a new List
    private BoundExpr? DictionaryPart(Node part)
    {
        var x = part;
        while (x.Kind == NodeKind.Paren && x.A != null) x = x.A;
        var s = x.Sym;
        var t = x.Type;
        if (x.Kind != NodeKind.Member || x.Value == 1 || x.CondChain || s == null || t == null || x.A == null || x.A.Info == RefKind.Type || x.Info != RefKind.Property) return NoExpr("keys or values of a Dictionary");
        if (!(s.Builtin == "Dict.Keys" && t.Kind == TypeKind.KeyCollection) && !(s.Builtin == "Dict.Values" && t.Kind == TypeKind.ValueCollection)) return NoExpr("keys or values of a Dictionary");
        var dt = x.A.Type;
        if (dt == null || dt.Kind != TypeKind.Dict || !IsCollection(dt) || t.Args == null || t.Args.Count != 2 || !SameType(t.Arg(0), dt.Arg(0)) || !SameType(t.Arg(1), dt.Arg(1))) return NoExpr("keys or values of " + (dt != null ? dt.Name : "?"));
        var recv = Expr(x.A);
        if (recv == null) return null;
        if (!SameType(recv.Type, dt)) return NoExpr("keys or values of " + recv.Type.Name);
        return new BoundBuiltinMember(recv, s, t, IlBuild.Origin(x));
    }

    // ---- Decisions over one input: is, switch ----

    // The input of a decision, with the type the patterns were bound for
    private BoundExpr? DecisionInput(Node input)
    {
        var built = Expr(input);
        if (built == null) return null;
        if (!SameType(IlBuild.NaturalType(input), built.Type)) return NoExpr("pattern on a converted input");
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
            pattern = new BoundTypePattern(p.Type, IlBuild.Origin(p));
            if (named)
            {
                if (!SameType(p.Local!.Type, p.Type)) return NoCase("pattern variable");
                local = p.Local;
            }
        }
        else if (p.Kind == NodeKind.PatProp && p.Local != null)
        {
            pattern = Property(p, input);
            if (pattern == null) return null;
            if (named)
            {
                if (!IsObject(p.Local.Type) || !SameType(p.Local.Type, p.A != null ? p.Type! : input)) return NoCase("pattern variable");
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

    // Whether an input of this type has a test for being of the type target: an object of the program or any object, for a class or an interface;
    // any object, for a string
    private static bool IsTested(TypeSym input, TypeSym target)
    {
        if (IsObject(target)) return IsObject(input) || input.Kind == TypeKind.Object;
        return target.Kind == TypeKind.String && !target.Annotated && input.Kind == TypeKind.Object;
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

    // A pattern on an input of the type given. A pattern has a variable only in the root position (Case)
    private BoundPattern? Pattern(Node p, TypeSym input)
    {
        var origin = IlBuild.Origin(p);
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
                    BoundBinaryOp op;
                    if (p.Text != "<" && p.Text != "<=" && p.Text != ">" && p.Text != ">=" || !OperatorOf(p.Text, input.Kind, out op)) return NoPattern("pattern " + p.Text + " on " + input.Name);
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
                    // The right side of `and` after a type is bound for an input of that type: it is not tested on the input as it is
                    if (p.Kind == NodeKind.PatAnd && (p.A!.Kind == NodeKind.PatType || p.A.Kind == NodeKind.PatDecl) && (p.A.Type == null || !SameType(p.A.Type, input))) return NoPattern("pattern after a type pattern");
                    var left = Pattern(p.A!, input);
                    if (left == null) return null;
                    var right = Pattern(p.B!, input);
                    if (right == null) return null;
                    if (p.Kind == NodeKind.PatAnd) return new BoundAndPattern(left, right, origin);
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

    // The constant of a constant or relational pattern, of the type of the input. null has the type of the input
    private BoundLiteral? PatternConstant(Node value, TypeSym input)
    {
        var origin = IlBuild.Origin(value);
        var c = value.HasConst ? value.Const : null;
        var x = value;
        while (x.Kind == NodeKind.Paren && x.A != null) x = x.A;
        if (x.Kind == NodeKind.NullLit) c = new ConstValue(ConstKind.Null);
        if (c == null || !IsPlain(input))
        {
            No("pattern constant on " + input.Name);
            return null;
        }
        if (c.Kind == ConstKind.Null)
        {
            if (IsReference(input)) return new BoundLiteral(c, input, origin);
        }
        else if (value.Type != null && SameType(value.Type, input))
        {
            if ((input.Kind == TypeKind.Int || input.Kind == TypeKind.Char || input.Kind == TypeKind.Byte) && c.Kind == ConstKind.Int) return new BoundLiteral(c, input, origin);
            if (input.Kind == TypeKind.Enum && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfInt(c.I), input, origin);
            if (input.Kind == TypeKind.Float && c.Kind == ConstKind.Float) return new BoundLiteral(c, input, origin);
            if (input.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundLiteral(c, input, origin);
            if (input.Kind == TypeKind.String && c.Kind == ConstKind.String) return new BoundLiteral(c, input, origin);
        }
        No("pattern constant " + c.Kind + " on " + input.Name);
        return null;
    }

    // A property pattern `T { A: p, B: q }` or `{ A: p }` on an object: each member is a field or a property with a get accessor of the class the pattern tests
    private BoundPattern? Property(Node p, TypeSym input)
    {
        var origin = IlBuild.Origin(p);
        TypeSym? target = p.A != null ? p.Type : null;
        var holder = target != null ? target : input;
        if (!IsObject(input) && !(input.Kind == TypeKind.Object && target != null) || !IsObject(holder)) return NoPattern("property pattern on " + input.Name);
        var members = new List<BoundMemberPattern>();
        if (p.List != null)
        {
            foreach (var sub in p.List)
            {
                var s = sub.Sym;
                if (sub.Text == "" || s == null || s.IsStatic || s.Builtin != "" || sub.A == null || sub.Type == null || !IsPlain(sub.Type)) return NoPattern("property pattern member");
                if (s.Owner == null || s.Owner != holder.Decl) return NoPattern("property pattern member of another type");
                bool accessed = sub.Info == RefKind.Property && IsAccessed(s);
                if (!accessed && (sub.Info != RefKind.Field && sub.Info != RefKind.Property || !IsStorage(s) || holder.Kind != TypeKind.Class)) return NoPattern("property pattern member: " + NotStorage(s));
                if (accessed && !s.HasGetter) return NoPattern("property pattern member");
                var inner = Pattern(sub.A, sub.Type);
                if (inner == null) return null;
                members.Add(new BoundMemberPattern(s, accessed, sub.Type, inner));
            }
        }
        return new BoundPropertyPattern(target, members, origin);
    }

    // The statements of a switch section, without the break that ends it. A block in a section is its statements
    private bool SectionStats(List<Node> statements, bool ends, List<BoundStat> acc)
    {
        for (int i = 0; i < statements.Count; i++)
        {
            var stmt = statements[i];
            bool last = ends && i == statements.Count - 1;
            if (last && stmt.Kind == NodeKind.Break) continue;
            if (stmt.Kind == NodeKind.Block)
            {
                if (stmt.List != null && !SectionStats(stmt.List, last, acc)) return false;
                continue;
            }
            if (!Stat(stmt, acc)) return false;
        }
        return true;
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
                if (section.List2 != null && !SectionStats(section.List2, true, body)) return false;
                sections.Add(new BoundSwitchSection(cases, isDefault, new BoundBlock(body)));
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
        if (t == null || t.ContainsTypeParam()) return false;
        switch (t.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
            case TypeKind.String:
            // A char and a byte are integers: a value of one is read, written, compared, converted to int and written as text. Arithmetic on one is on its int
            case TypeKind.Char:
            case TypeKind.Byte:
            // The bytes of a string: a value that is never null and never changes
            case TypeKind.Utf8Bytes:
            // Any object, or a number, a bool, a char or an enum in a box
            case TypeKind.Object:
                return true;
            case TypeKind.Class:
            case TypeKind.Interface:
                return t.Decl != null && !t.Decl.IsRef;
            case TypeKind.Enum:
                return t.Decl != null && !IlTypes.IsUIntEnum(t);
            // A value or nothing: `T?` of an int, a float, a bool or an enum
            case TypeKind.Nullable:
                return t.Args != null && t.Args.Count == 1 && (t.Elem.Kind == TypeKind.Int || t.Elem.Kind == TypeKind.Float || t.Elem.Kind == TypeKind.Bool || t.Elem.Kind == TypeKind.Enum) && IsPlain(t.Elem);
            case TypeKind.Array:
            case TypeKind.List:
            case TypeKind.Queue:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem);
            // A function value is not an element of a HashSet or a key of a Dictionary: those are found by the identity of the value
            case TypeKind.HashSet:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem) && t.Elem.Kind != TypeKind.Delegate;
            case TypeKind.Dict:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1)) && t.Arg(0).Kind != TypeKind.Delegate;
            // A pair of a key and a value of a Dictionary: a value that is never null and never changes
            case TypeKind.KeyValuePair:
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

    // A type of the elements of a collection: a `T?` is not one here
    private static bool IsElement(TypeSym? t)
    {
        return IsPlain(t) && t!.Kind != TypeKind.Nullable;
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

    // A type whose values are references that == compares by identity (a record class compares its fields, and a string its text)
    private static bool IsIdentity(TypeSym t)
    {
        return t.Kind == TypeKind.Object || IsObject(t) && !(t.Decl != null && t.Decl.IsRecord);
    }

    private static bool IsObject(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface) && IsPlain(t);
    }

    // A type whose values can be null: a string, an object of the program, a collection, an object, a function value
    private static bool IsReference(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.String || t.Kind == TypeKind.Object || IsObject(t) || IsCollection(t) || IsFunction(t));
    }

    private static bool IsFunction(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Delegate && IsPlain(t);
    }

    // A type whose values go to an object in a box (the binder stops the box of any other value)
    private static bool IsBoxed(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Int || t.Kind == TypeKind.Float || t.Kind == TypeKind.Bool);
    }

    // ---- Expressions ----

    private BoundExpr? Expr(Node e)
    {
        var origin = IlBuild.Origin(e);
        if (e.CondChain) return NoExpr("conditional access");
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
                if (e.Const == null || e.Type == null || e.Type.Kind != TypeKind.Int) return NoExpr("literal");
                return new BoundLiteral(e.Const, e.Type, origin);
            case NodeKind.FloatLit:
                if (e.Const == null || e.Type == null || e.Type.Kind != TypeKind.Float) return NoExpr("literal");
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
                if (!IsObject(e.Type)) return NoExpr("this of type " + (e.Type != null ? e.Type.Name : "?"));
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
                    // `as` to a class is not in the IL IlBuild makes: only an interface is tried here
                    if (to == null || !IsObject(to) || to.Kind != TypeKind.Interface || e.A == null) return NoExpr("as " + (to != null ? to.Name : "?"));
                    var tried = Expr(e.A);
                    if (tried == null) return null;
                    if (!IsObject(tried.Type) && tried.Type.Kind != TypeKind.Object) return NoExpr("as on " + tried.Type.Name);
                    return new BoundConversion(BoundConversionKind.As, tried, to, origin);
                }
            case NodeKind.SwitchExpr:
                return SwitchValue(e, origin);
            case NodeKind.Lambda:
                return Lambda(e, origin);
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

    // A field as storage: a field, or an auto property (which is its field)
    private static bool IsStorage(Symbol? s)
    {
        if (s == null || s.IsConst || s.Owner == null || s.Owner.IsRef || s.Owner.IsStruct || s.Owner.IsInterface) return false;
        if (s.Owner.TypeParams.Count > 0) return false;
        if (s.Kind == SymKind.Field) return true;
        return s.Kind == SymKind.Property && !IlBuild.IsCustomProperty(s);
    }

    // A const field is its value: an int, a float, a bool or a string
    private BoundExpr? Constant(Symbol s, TypeSym? type, IlPos origin)
    {
        var c = s.ConstVal!;
        if (type != null && s.Type.Kind == type.Kind)
        {
            if ((type.Kind == TypeKind.Int || type.Kind == TypeKind.Char || type.Kind == TypeKind.Byte) && c.Kind == ConstKind.Int) return new BoundLiteral(c, type, origin);
            if (type.Kind == TypeKind.Float && c.Kind == ConstKind.Float) return new BoundLiteral(c, type, origin);
            // A float const written as an integer
            if (type.Kind == TypeKind.Float && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfFloat((float)c.I), type, origin);
            if (type.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundLiteral(c, type, origin);
            if (type.Kind == TypeKind.String && c.Kind == ConstKind.String) return new BoundLiteral(c, type, origin);
        }
        return NoExpr("const of type " + s.Type.Name);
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
        if (s.Owner.IsRef) return "member of a host type";
        if (s.Owner.IsStruct) return "member of a struct";
        if (s.Owner.IsInterface) return "property of an interface";
        if (s.Owner.TypeParams.Count > 0) return "member of a generic type";
        return "property with an accessor";
    }

    // A property whose accessors are methods of a class or an interface the program declares
    private static bool IsAccessed(Symbol? s)
    {
        if (s == null || s.Kind != SymKind.Property || s.IsConst || s.Builtin != "" || !IlBuild.IsCustomProperty(s)) return false;
        return s.Owner != null && !s.Owner.IsRef && !s.Owner.IsStruct && s.Owner.TypeParams.Count == 0;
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
                if (s!.IsStatic) return new BoundProperty(null, s, id.Type!, origin);
                if (s.Owner!.IsInterface) return NoExpr(NotStorage(s));
                return new BoundProperty(new BoundThis(s.Owner.SelfType(), origin), s, id.Type!, origin);
            }
            if (!IsStorage(s)) return NoExpr(NotStorage(s));
            if (s!.IsStatic) return new BoundStaticField(s, id.Type!, origin);
            return new BoundField(new BoundThis(s.Owner!.SelfType(), origin), s, id.Type!, origin);
        }
        return NoExpr("name");
    }

    private BoundExpr? Member(Node ma, IlPos origin)
    {
        if (ma.Value == 1) return NoExpr("conditional access");
        var s = ma.Sym;
        if (ma.Info != RefKind.Type && IsConstant(s)) return Constant(s!, ma.Type, origin);
        if (!IsPlain(ma.Type)) return NoExpr("member of type " + (ma.Type != null ? ma.Type.Name : "?"));
        if (s != null && s.Kind == SymKind.EnumMember && s.ConstVal != null) return new BoundLiteral(ConstValue.OfInt(s.ConstVal.I), ma.Type!, origin);
        if (s != null && s.Builtin != "") return BuiltinMember(ma, s, origin);
        if (ma.Info != RefKind.Field && ma.Info != RefKind.Property) return NoExpr(ma.Info == RefKind.MethodGroup ? "method group" : "member");
        if (ma.Info == RefKind.Property && IsAccessed(s))
        {
            if (s!.IsStatic) return new BoundProperty(null, s, ma.Type!, origin);
            if (ma.A == null || !IsObject(ma.A.Type)) return NoExpr("member receiver");
            var owner = Expr(ma.A);
            if (owner == null) return null;
            return new BoundProperty(owner, s, ma.Type!, origin);
        }
        if (!IsStorage(s)) return NoExpr(NotStorage(s));
        if (s!.IsStatic) return new BoundStaticField(s, ma.Type!, origin);
        if (ma.A == null || !IsObject(ma.A.Type) || ma.A.Type!.Kind != TypeKind.Class) return NoExpr("member receiver");
        var recv = Expr(ma.A);
        if (recv == null) return null;
        return new BoundField(recv, s, ma.Type!, origin);
    }

    // The Count of a collection, the Length of an array and of a Utf8Bytes
    private BoundExpr? BuiltinMember(Node ma, Symbol s, IlPos origin)
    {
        if (ma.Info != RefKind.Property || s.Kind != SymKind.Property || s.IsStatic || ma.A == null || ma.A.Info == RefKind.Type) return NoExpr("builtin member " + s.Builtin);
        var rt = ma.A.Type;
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
        if (ea.Value == 1) return NoExpr("conditional access");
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
        var origin = IlBuild.Origin(x);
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

    // The arguments of a call, each of the type of its parameter. An omitted argument is the default value of its parameter, a constant.
    // The place of an out argument goes to outs (a call that takes none passes null)
    private List<BoundExpr>? Args(Node call, List<ParamSym>? parameters, List<TypeSym>? typeArgs, List<BoundExpr>? outs)
    {
        int count = call.List != null ? call.List.Count : 0;
        if (parameters == null || parameters.Count < count)
        {
            No("call arguments");
            return null;
        }
        var args = new List<BoundExpr>();
        for (int i = 0; i < parameters.Count; i++)
        {
            var a = i < count ? call.List![i] : null;
            var p = parameters[i];
            var type = typeArgs != null ? p.Type.Subst(typeArgs, null) : p.Type;
            if (p.IsOut && outs != null && a != null && a.A != null && !p.IsThis)
            {
                var place = OutPlace(a, type);
                if (place == null) return null;
                outs.Add(place);
                continue;
            }
            if (a != null && a.Flags != 0 || p.IsByRef || p.IsOut || p.IsThis || a != null && a.A == null)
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
            var arg = a != null ? Expr(a.A!) : DefaultValue(p.Default!, type);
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

    // The default value of a parameter, where a call omits the argument: a constant of the type of the parameter
    private BoundExpr? DefaultValue(Node value, TypeSym type)
    {
        if (value.Kind == NodeKind.NullLit && (IsReference(type) || IsNullable(type))) return new BoundLiteral(new ConstValue(ConstKind.Null), type, IlBuild.Origin(value));
        var built = Expr(value);
        if (built == null) return null;
        if (!(built is BoundLiteral)) return NoExpr("call with omitted arguments");
        return built;
    }

    // A method of a built-in type called on a value: `list.Add(x)`. Only the methods whose IL is one call of the runtime with the receiver and the arguments
    private BoundExpr? BuiltinCall(Node call, Symbol m, IlPos origin)
    {
        if ((call.Info != CallKind.Builtin && call.Info != CallKind.Method) || m.Kind != SymKind.Method || call.Text == "with") return NoExpr("call");
        if (call.Value == 1) return NoExpr("conditional call");
        var callee = call.A!;
        if (IlBuild.OutBuiltinCallee(m) != "") return OutBuiltinCall(call, m, origin);
        if (m.IsStatic) return StaticBuiltinCall(call, m, origin);
        if (callee.Kind != NodeKind.Member || callee.Value == 1 || callee.A == null || callee.A.Info == RefKind.Type) return NoExpr("call receiver");
        // ToString() of a number, a bool, a char and an enum is the text of the value. Of a string it is the string, and it faults on null
        switch (m.Builtin)
        {
            case "Int.ToString":
            case "Float.ToString":
            case "Bool.ToString":
            case "Char.ToString":
            case "Enum.ToString":
                if (call.Count != 0 || callee.A.Type == null || callee.A.Type.Kind == TypeKind.String) return NoExpr("builtin " + m.Builtin);
                return Text(callee.A, origin, "builtin " + m.Builtin + " on ");
            case "String.ToString":
                {
                    if (call.Count != 0 || callee.A.Type == null || callee.A.Type.Kind != TypeKind.String) return NoExpr("builtin " + m.Builtin);
                    var text = Expr(callee.A);
                    if (text == null) return null;
                    return new BoundNonNull(text, text.Type, origin);
                }
        }
        if (IlBuild.BoundBuiltinCallee(m) == "") return NoExpr("builtin " + m.Builtin);
        var rt = callee.A.Type;
        if (rt == null || !IsPlain(rt) || BuiltinOwner(rt) == "" || m.BuiltinOwner != BuiltinOwner(rt)) return NoExpr("builtin " + m.Builtin + " on " + (rt != null ? rt.Name : "?"));
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        if (call.Type.Kind != TypeKind.Void && !SameType(call.Type, m.Type.Subst(rt.Args, null))) return NoExpr("call of type " + call.Type.Name);
        var recv = Expr(callee.A);
        if (recv == null) return null;
        var args = Args(call, m.Params, rt.Args, null);
        if (args == null) return null;
        // A method that calls a function it is given (a comparison, a predicate) finds a null one where it is given
        string runtime = IlBuild.BoundBuiltinCallee(m);
        for (int i = 0; i < args.Count; i++)
        {
            if (IsFunction(args[i].Type) && !(args[i] is BoundLambda) && !(args[i] is BoundMethodGroup) && IlBuiltins.TakesFunction(runtime, i + 1)) args[i] = new BoundNonNull(args[i], args[i].Type, args[i].Origin);
        }
        // A char argument of a string method is the string of that one character
        if (m.Builtin.StartsWith("String.") && m.Builtin.EndsWith("Char"))
        {
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i].Type.Kind == TypeKind.Char) args[i] = new BoundConversion(BoundConversionKind.CharToText, args[i], TypeSym.StringType, args[i].Origin);
            }
        }
        return new BoundBuiltinCall(recv, m, args, call.Type, origin);
    }

    // A static method of a built-in type, called on the name of the type: `Console.WriteLine(x)`, `string.Join(sep, list)`, `char.IsDigit(c)`, `MathF.Sqrt(x)`
    private BoundExpr? StaticBuiltinCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (callee.Kind != NodeKind.Member || callee.Value == 1 || callee.A == null || callee.A.Info != RefKind.Type) return NoExpr("builtin " + m.Builtin);
        // On a TinySystem facade the function of the runtime has another name
        var on = callee.A.Type;
        if (on == null || on.Kind == TypeKind.StaticRef && on.Name.StartsWith("TinySystem.")) return NoExpr("builtin " + m.Builtin + " of a facade");
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type)) || !SameType(call.Type, m.Type)) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        if (m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write")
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
            return new BoundBuiltinCall(null, m, printed, call.Type, origin);
        }
        if (IlBuild.IsJoin(m) && call.Count == 2) return Join(call, m, origin);
        if (IlBuild.BoundBuiltinCallee(m) == "" && !IlBuild.IsJoin(m)) return NoExpr("builtin " + m.Builtin);
        var args = Args(call, m.Params, null, null);
        if (args == null) return null;
        // No static method built here calls a function it is given
        foreach (var a in args)
        {
            if (IsFunction(a.Type)) return NoExpr("builtin " + m.Builtin + " with a function");
        }
        return new BoundBuiltinCall(null, m, args, call.Type, origin);
    }

    // What Console.WriteLine writes for an argument: an integer and a string are written as they are, and any other value as its text.
    // The argument is the value converted to object; the text is made from the value before that conversion
    private BoundExpr? PrintOperand(Node arg, IlPos origin)
    {
        var inner = arg;
        if (arg.Kind == NodeKind.Conv && arg.Info == ConvKind.Identity && arg.A != null && arg.Type != null && arg.Type.WithoutAnnotation().Kind == TypeKind.Object) inner = arg.A;
        var t = inner.Type;
        if (t == null || inner.Kind == NodeKind.Conv) return NoExpr("print of a converted value");
        if (t.Kind != TypeKind.Int && t.Kind != TypeKind.Byte && t.Kind != TypeKind.String) return Text(inner, origin, "print of ");
        var value = Expr(inner);
        if (value == null) return null;
        if (!SameType(value.Type, t)) return NoExpr("print of " + value.Type.Name);
        return value;
    }

    // `string.Join(separator, values)`: values is a List or an array whose elements have a text (a string, a number, a bool, a char, an enum)
    private BoundExpr? Join(Node call, Symbol m, IlPos origin)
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
        if (vt == null || !IsCollection(vt) || vt.Kind != TypeKind.List && vt.Kind != TypeKind.Array) return NoExpr("builtin " + m.Builtin + " of " + (vt != null ? vt.Name : "?"));
        var elem = IlBuild.JoinElement(vt);
        if (elem == null || IlBuild.JoinKind(elem) == null && IlBuild.EnumTypeRef(elem) == null) return NoExpr("builtin " + m.Builtin + " of " + vt.Name);
        var values = Expr(joined);
        if (values == null) return null;
        if (!SameType(values.Type, vt)) return NoExpr("builtin " + m.Builtin + " of " + values.Type.Name);
        var args = new List<BoundExpr>();
        args.Add(separator);
        args.Add(values);
        return new BoundBuiltinCall(null, m, args, call.Type!, origin);
    }

    // A built-in method that gives a second value through an out parameter: `d.TryGetValue(key, out v)`, `int.TryParse(s, out n)`, `float.TryParse(s, out f)`
    private BoundExpr? OutBuiltinCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (call.Type == null || call.Type.Kind != TypeKind.Bool || call.Count != 2 || m.Params == null || m.Params.Count != 2 || !m.Params[1].IsOut) return NoExpr("builtin " + m.Builtin);
        if (callee.Kind != NodeKind.Member || callee.Value == 1 || callee.A == null) return NoExpr("call receiver");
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
        var args = Args(call, m.Params, typeArgs, outs);
        if (args == null) return null;
        if (args.Count != 1 || outs.Count != 1) return NoExpr("builtin " + m.Builtin);
        return new BoundOutCall(new BoundBuiltinCall(recv, m, args, call.Type, origin), outs, call.Type, origin);
    }

    // `new C(args)` of a class the program declares, and a new empty List, Dictionary, HashSet or Queue
    private BoundExpr? New(Node creation, IlPos origin)
    {
        var t = creation.Type;
        if (t == null) return NoExpr("new");
        int count = creation.List != null ? creation.List.Count : 0;
        // `new List<T> { a, b }`: a List of these elements
        if (creation.B != null)
        {
            bool empty = creation.B.List == null || creation.B.List.Count == 0;
            if (creation.Info != NewKind.List || count != 0 || t.Kind != TypeKind.List || !IsCollection(t) || creation.B.Kind != NodeKind.CollectionInit && !empty) return NoExpr("initializer of " + t.Name);
            return Items(creation.B.List, t, origin);
        }
        // `new List<T>(source)`: a List of the elements of a List or an array of T, or of the keys or the values of a Dictionary
        if (creation.Info == NewKind.ListCopy)
        {
            if (count != 1 || t.Kind != TypeKind.List || !IsCollection(t)) return NoExpr("new of " + t.Name);
            var a = creation.List![0];
            if (a.Flags != 0 || a.A == null) return NoExpr("new of " + t.Name);
            var st = IlBuild.NaturalType(a.A);
            BoundExpr? source;
            if (IlTypes.IsDictCollection(st))
            {
                if (!SameType(st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Arg(1), t.Elem)) return NoExpr("new of " + t.Name + " from " + st.Name);
                source = DictionaryPart(IlBuild.StripConv(a.A));
            }
            else
            {
                if (st.Kind != TypeKind.List && st.Kind != TypeKind.Array || !IsCollection(st) || !SameType(st.Elem, t.Elem)) return NoExpr("new of " + t.Name + " from " + st.Name);
                source = Expr(IlBuild.StripConv(a.A));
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
        if (creation.Info != NewKind.Class || t.Kind != TypeKind.Class || !IsObject(t)) return NoExpr("new of " + t.Name);
        // A generic class takes the default values of its type arguments as hidden arguments
        if (t.Decl!.TypeParams.Count > 0 || IlTypes.PassesTypeArgDefaults(t.Decl)) return NoExpr("new of a generic class");
        var ctor = creation.Sym;
        if (ctor == null)
        {
            if (count != 0) return NoExpr("call arguments");
            return new BoundNew(null, new List<BoundExpr>(), t, origin);
        }
        if (ctor.Kind != SymKind.Ctor || ctor.Builtin != "" || ctor.Owner != t.Decl) return NoExpr("constructor");
        var args = Args(creation, ctor.Params, null, null);
        if (args == null) return null;
        return new BoundNew(ctor, args, t, origin);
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
            if (na.B != null || at == null || at.Kind != TypeKind.Array || !IsCollection(at) || at.Elem.Kind == TypeKind.Char || at.Elem.Kind == TypeKind.Byte) return NoExpr("array initializer");
            return Items(na.C.List, at, origin);
        }
        if (na.B == null || at == null || at.Kind != TypeKind.Array || !IsCollection(at)) return NoExpr("new array");
        // The default value of a char and of a byte element is an int in the IL, which does not go to a place of char or of byte
        if (at.Elem.Kind == TypeKind.Char || at.Elem.Kind == TypeKind.Byte) return NoExpr("new array of " + at.Elem.Name);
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
        if (call.Info == CallKind.Extension) return NoExpr("call of an extension method");
        if (call.Info != CallKind.Method || m == null || m.Kind != SymKind.Method || m.Builtin != "") return NoExpr("call");
        if (call.Value == 1) return NoExpr("conditional call");
        var owner = m.Owner;
        if (owner == null) return NoExpr("callee");
        if (owner.IsRef) return HostCall(call, m, origin);
        if (owner.IsStruct) return NoExpr("call of a method of a struct");
        if (owner.TypeParams.Count > 0 || m.TypeParams != null) return NoExpr("call of a generic method");
        if (m.IsExtension) return NoExpr("call of an extension method");
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        var outs = new List<BoundExpr>();
        var args = Args(call, m.Params, null, outs);
        if (args == null) return null;
        var callee = call.A!;
        BoundExpr? recv = null;
        if (!m.IsStatic)
        {
            if (callee.Kind == NodeKind.Name) recv = new BoundThis(owner.SelfType(), origin);
            else if (callee.Kind == NodeKind.Member && callee.Value != 1 && callee.A != null && IsObject(callee.A.Type))
            {
                recv = Expr(callee.A);
                if (recv == null) return null;
            }
            else return NoExpr("call receiver");
        }
        else if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info == RefKind.Type)) return NoExpr("static callee");
        var built = new BoundCall(recv, m, args, call.Type, origin);
        if (outs.Count == 0) return built;
        return new BoundOutCall(built, outs, call.Type, origin);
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

    // A static method of a class of the program where a function value is expected, with the parameters and the result of that type
    private BoundExpr? MethodGroup(Node conv, IlPos origin)
    {
        var type = conv.Type;
        var named = conv.A!;
        var m = named.Sym;
        if (type == null || !IsFunction(type)) return NoExpr("method group of type " + (type != null ? type.Name : "?"));
        if ((named.Kind != NodeKind.Name && named.Kind != NodeKind.Member) || named.Info != RefKind.MethodGroup || m == null || m.Kind != SymKind.Method) return NoExpr("method group");
        if (!m.IsStatic || m.Builtin != "" || m.IsExtension || m.HasOut || m.TypeParams != null || named.TypeArgs != null) return NoExpr("method group");
        var owner = m.Owner;
        // A method of a generic class takes the default values of the type arguments as hidden arguments
        if (owner == null || owner.IsRef || owner.IsStruct || owner.TypeParams.Count > 0 || IlTypes.PassesTypeArgDefaults(owner)) return NoExpr("method group of " + (owner != null ? owner.Name : "?"));
        // A method whose result is of a narrower type than the function value gives is a function that calls it and converts
        bool sameResult = type.Ret!.Kind == TypeKind.Void ? m.Type.Kind == TypeKind.Void : m.Type.Kind != TypeKind.Void && TypeSym.Same(type.Ret, m.Type);
        if (!sameResult || m.Params == null || m.Params.Count != type.Args!.Count) return NoExpr("method group of another signature");
        for (int i = 0; i < m.Params.Count; i++)
        {
            var p = m.Params[i];
            if (p.IsOut || p.IsByRef || p.IsThis || !SameType(p.Type, type.Args[i])) return NoExpr("method group of another signature");
        }
        return new BoundMethodGroup(m, type, origin);
    }

    // `f(args)`: a call of a function value, each argument of the type of its parameter
    private BoundExpr? Invoke(Node call, IlPos origin)
    {
        var callee = call.A!;
        if (call.Value == 1 || callee.Kind == NodeKind.Member && callee.Value == 1) return NoExpr("conditional call");
        var ft = callee.Type;
        if (ft == null || !IsFunction(ft)) return NoExpr("call of a delegate of type " + (ft != null ? ft.Name : "?"));
        // A property with an accessor named without a receiver is not called this way by IlBuild
        if (callee.Kind == NodeKind.Name && callee.Sym != null && callee.Sym.Kind == SymKind.Property && IlBuild.IsCustomProperty(callee.Sym)) return NoExpr("call of a delegate property");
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
        if (t == null || !IsObject(t) || t.Kind != TypeKind.Class || !t.Decl!.IsRecord || copied.A == null || copied.Value == 1) return NoExpr("with on " + (t != null ? t.Name : "?"));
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

    // A call of a static method the host declares (a --ref type), with every argument given
    private BoundExpr? HostCall(Node call, Symbol m, IlPos origin)
    {
        var callee = call.A!;
        if (!m.IsStatic || m.HasOut || m.TypeParams != null || m.IsExtension || m.Owner!.TypeParams.Count > 0 || m.Owner.IsStruct) return NoExpr("call of a method of a host type");
        if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info == RefKind.Type)) return NoExpr("static callee");
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type)) || !SameType(call.Type, m.Type)) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        // An omitted argument of a host method is not filled in here
        if (m.Params == null || call.Count != m.Params.Count) return NoExpr("call of a method of a host type with omitted arguments");
        var args = Args(call, m.Params, null, null);
        if (args == null) return null;
        return new BoundCall(null, m, args, call.Type, origin);
    }

    private BoundExpr? Binary(Node bin, IlPos origin)
    {
        if (bin.Sym != null && bin.Sym.Builtin == "") return NoExpr("user operator");
        var lt = bin.A!.Type;
        var rt = bin.B!.Type;
        if (lt == null || rt == null || bin.Type == null) return NoExpr("binary operands");
        // A constant integer remainder is the value the binder folded: C# folds int.MinValue % -1 to 0, while the remainder at run time faults on it (il-spec §5)
        if (bin.Text == "%" && bin.HasConst && bin.Const != null && bin.Const.Kind == ConstKind.Int && bin.Type.Kind == TypeKind.Int) return new BoundLiteral(bin.Const, bin.Type, origin);
        bool equality = bin.Text == "==" || bin.Text == "!=";
        // `x == null`: the literal has the type of the other operand
        if (equality && (lt.Kind == TypeKind.Null) != (rt.Kind == TypeKind.Null))
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            if (!IsReference(other) && !IsNullable(other)) return NoExpr("operator " + bin.Text + " on " + other.Name + " and null");
            var value = Expr(lt.Kind == TypeKind.Null ? bin.B : bin.A);
            if (value == null) return null;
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
        if (lt.Kind != rt.Kind || !IsPlain(bin.Type) || !IsPlain(lt) || !IsPlain(rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
        if (bin.Text == "??")
        {
            if (!IsReference(lt) || !SameType(lt, rt) || !SameType(bin.Type, lt)) return NoExpr("operator ?? on " + lt.Name + " and " + rt.Name);
            var first = Expr(bin.A);
            if (first == null) return null;
            var second = Expr(bin.B);
            if (second == null) return null;
            if (!SameType(first.Type, lt) || !SameType(second.Type, lt)) return NoExpr("operator ?? on " + first.Type.Name + " and " + second.Type.Name);
            return new BoundBinary(BoundBinaryOp.Coalesce, first, second, bin.Type, origin);
        }
        BoundBinaryOp op;
        if (equality && (IsObject(lt) || lt.Kind == TypeKind.Object))
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            // Two records of one class are compared by their members
            if (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord) op = bin.Text == "==" ? BoundBinaryOp.RecordEq : BoundBinaryOp.RecordNe;
            else if (!IsIdentity(lt) || !IsIdentity(rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            else op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // Two collections of one type are the same when they are the same object
        else if (equality && IsCollection(lt))
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        else if (equality && lt.Kind == TypeKind.Enum)
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
        }
        else if (equality && lt.Kind == TypeKind.String) op = bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe;
        else if (!OperatorOf(bin.Text, lt.Kind, out op)) return NoExpr("operator " + bin.Text + " on " + lt.Name);
        if (_checked && bin.Type.Kind == TypeKind.Int)
        {
            if (op == BoundBinaryOp.IntAdd) op = BoundBinaryOp.IntAddChecked;
            else if (op == BoundBinaryOp.IntSub) op = BoundBinaryOp.IntSubChecked;
            else if (op == BoundBinaryOp.IntMul) op = BoundBinaryOp.IntMulChecked;
        }
        var l = Expr(bin.A);
        if (l == null) return null;
        var r = Expr(bin.B);
        if (r == null) return null;
        return new BoundBinary(op, l, r, bin.Type, origin);
    }

    // An operand of a string concatenation, as a string
    private BoundExpr? ConcatOperand(Node operand, IlPos origin)
    {
        return Text(operand, origin, "operator + on string and ");
    }

    // The text of a value (BoundConversionKind): a string is its own text, and a value of another type is converted. what starts the reason when the type has no text here
    private BoundExpr? Text(Node operand, IlPos origin, string what)
    {
        var t = operand.Type;
        if (t == null || !SameType(IlBuild.NaturalType(operand), t)) return NoExpr(what + "a converted operand");
        var kind = BoundConversionKind.IntToText;
        switch (t.Kind)
        {
            case TypeKind.String: break;
            case TypeKind.Int:
            case TypeKind.Byte:
                kind = BoundConversionKind.IntToText;
                break;
            case TypeKind.Float: kind = BoundConversionKind.FloatToText; break;
            case TypeKind.Bool: kind = BoundConversionKind.BoolToText; break;
            case TypeKind.Char: kind = BoundConversionKind.CharToText; break;
            case TypeKind.Enum:
                // The names of the members are in the metadata of the enum
                if (!IsPlain(t) || IlBuild.EnumTypeRef(t) == null) return NoExpr(what + t.Name);
                kind = BoundConversionKind.EnumToText;
                break;
            default: return NoExpr(what + t.Name);
        }
        var value = Expr(operand);
        if (value == null) return null;
        if (!SameType(value.Type, t)) return NoExpr(what + value.Type.Name);
        if (t.Kind == TypeKind.String) return value;
        return new BoundConversion(kind, value, TypeSym.StringType, origin);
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
                    if (content.Text != "") return NoExpr("interpolation format");
                    if (content.B != null) return NoExpr("interpolation alignment");
                    part = Text(content.A, origin, "interpolation of ");
                    if (content.A.Type != null && content.A.Type.Kind != TypeKind.String) text = true;
                }
                if (part == null) return null;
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

    // The table of built-in binary operators
    private static bool OperatorOf(string text, TypeKind operand, out BoundBinaryOp op)
    {
        op = BoundBinaryOp.IntAdd;
        if (operand == TypeKind.Int)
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
        // A char and a byte compare as the integers they are
        if (operand == TypeKind.Char || operand == TypeKind.Byte)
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
        if (operand == TypeKind.Float)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.FloatAdd; return true;
                case "-": op = BoundBinaryOp.FloatSub; return true;
                case "*": op = BoundBinaryOp.FloatMul; return true;
                case "/": op = BoundBinaryOp.FloatDiv; return true;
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
        if (u.Sym != null && u.Sym.Builtin == "") return NoExpr("user operator");
        // int.MinValue is written as the negation of a literal that is not an int
        if (u.Text == "-" && u.HasConst && u.Const != null && u.Const.Kind == ConstKind.Int && u.Const.I == -2147483647 - 1 && u.Type != null && u.Type.Kind == TypeKind.Int) return new BoundLiteral(u.Const, u.Type, origin);
        var t = u.A!.Type;
        if (t == null || u.Type == null || u.Type.Kind != t.Kind) return NoExpr("unary operand");
        BoundUnaryOp op;
        if (u.Text == "-" && t.Kind == TypeKind.Int) op = _checked ? BoundUnaryOp.IntNegChecked : BoundUnaryOp.IntNeg;
        else if (u.Text == "-" && t.Kind == TypeKind.Float) op = BoundUnaryOp.FloatNeg;
        else if (u.Text == "~" && t.Kind == TypeKind.Int) op = BoundUnaryOp.IntNot;
        else if (u.Text == "!" && t.Kind == TypeKind.Bool) op = BoundUnaryOp.BoolNot;
        else return NoExpr("operator " + u.Text + " on " + t.Name);
        var e = Expr(u.A);
        if (e == null) return null;
        return new BoundUnary(op, e, u.Type, origin);
    }

    private BoundExpr? Conversion(Node conv, IlPos origin)
    {
        var from = conv.A!.Type;
        var to = conv.Type;
        if (from == null || to == null) return NoExpr("conversion");
        if (conv.Info == ConvKind.Identity)
        {
            // null to a reference type: the literal has the type of the place it goes to
            if (conv.A.Kind == NodeKind.NullLit && (IsReference(to) || IsNullable(to))) return new BoundLiteral(new ConstValue(ConstKind.Null), to, origin);
            if (IsPlain(to) && SameType(from, to)) return Expr(conv.A);
            // A value where a `T?` is expected is a `T?` that has it
            if (IsNullable(to) && SameType(from, to.Elem))
            {
                var held = Expr(conv.A);
                if (held == null) return null;
                if (!SameType(held.Type, to.Elem)) return NoExpr("conversion from " + held.Type.Name + " to " + to.Name);
                return new BoundConversion(BoundConversionKind.ToNullable, held, to, origin);
            }
            // An integer constant where a float is expected is the float the binder folded
            if (conv.HasConst && conv.Const != null && conv.Const.Kind == ConstKind.Float && to.Kind == TypeKind.Float && IlBuild.NaturalType(conv.A).Kind == TypeKind.Int)
                return new BoundLiteral(conv.Const, to, origin);
            // A char or a byte where an int is expected is the same number
            if (to.Kind == TypeKind.Int && (from.Kind == TypeKind.Char || from.Kind == TypeKind.Byte))
            {
                var small = Expr(conv.A);
                if (small == null) return null;
                if (!SameType(small.Type, from)) return NoExpr("conversion from " + small.Type.Name + " to " + to.Name);
                if (small is BoundLiteral number) return new BoundLiteral(number.Value, to, origin);
                return new BoundConversion(BoundConversionKind.Integer, small, to, origin);
            }
            // An integer constant where a char or a byte is expected is the constant the binder folded (C# converts only a constant in the range of the type)
            if ((to.Kind == TypeKind.Char || to.Kind == TypeKind.Byte) && conv.HasConst && conv.Const != null && conv.Const.Kind == ConstKind.Int && (from.Kind == TypeKind.Int || from.Kind == TypeKind.Char || from.Kind == TypeKind.Byte))
                return new BoundLiteral(conv.Const, to, origin);
            // Any value where an object is expected: a reference is the same object, and a number and a bool go to a box
            if (to.Kind == TypeKind.Object && IsPlain(to) && (IsReference(from) && !IsFunction(from) || IsBoxed(from)))
            {
                var boxed = Expr(conv.A);
                if (boxed == null) return null;
                if (!SameType(boxed.Type, from)) return NoExpr("conversion from " + boxed.Type.Name + " to " + to.Name);
                return new BoundConversion(IsBoxed(from) ? BoundConversionKind.Box : BoundConversionKind.Reference, boxed, to, origin);
            }
            // A class to an interface it implements, an interface to one it inherits: the binder checked that the conversion exists
            if (IsObject(from) && IsObject(to) && to.Kind == TypeKind.Interface)
            {
                var narrow = Expr(conv.A);
                if (narrow == null) return null;
                if (!SameType(narrow.Type, from)) return NoExpr("conversion from " + narrow.Type.Name + " to " + to.Name);
                return new BoundConversion(BoundConversionKind.Reference, narrow, to, origin);
            }
            return NoExpr("conversion from " + from.Name + " to " + to.Name);
        }
        if (conv.Info == ConvKind.MethodGroup) return MethodGroup(conv, origin);
        if (conv.Info == ConvKind.IntToFloat && from.Kind == TypeKind.Int && to.Kind == TypeKind.Float)
        {
            var inner = Expr(conv.A);
            if (inner == null) return null;
            // The conversion of a constant is the constant the binder folded
            if (inner is BoundLiteral lit) return new BoundLiteral(ConstValue.OfFloat((float)lit.Value.I), to, origin);
            return new BoundConversion(BoundConversionKind.IntToFloat, inner, to, origin);
        }
        return NoExpr("conversion " + conv.Info);
    }

    // `(T)value`: a number as another kind of number, an enum as its number and back, an object as an object of a narrower type.
    // A cast the binder folded is its constant
    private BoundExpr? Cast(Node cast, IlPos origin)
    {
        var target = cast.Type;
        var src = cast.B;
        if (target == null || src == null) return NoExpr("cast");
        // For a cast that is an implicit conversion the binder has converted the operand already: the cast is from the operand as it was written
        if (src.Kind == NodeKind.Conv && src.A != null && (src.Info == ConvKind.Identity || src.Info == ConvKind.IntToFloat)) src = src.A;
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
        if (from == null || !IsPlain(target) || !IsPlain(from) || IsFunction(target) || IsFunction(from)) return NoExpr(what);
        if (cast.HasConst && cast.Const != null)
        {
            var c = cast.Const;
            if ((target.Kind == TypeKind.Int || target.Kind == TypeKind.Char || target.Kind == TypeKind.Byte || target.Kind == TypeKind.Enum) && c.Kind == ConstKind.Int) return new BoundLiteral(ConstValue.OfInt(c.I), target, origin);
            if (target.Kind == TypeKind.Float && c.Kind == ConstKind.Float) return new BoundLiteral(c, target, origin);
        }
        var value = Expr(src);
        if (value == null) return null;
        if (!SameType(value.Type, from)) return NoExpr("cast from " + value.Type.Name + " to " + target.Name);
        if (SameType(from, target) && !IsReference(target)) return value;
        var kind = BoundConversionKind.Cast;
        var type = target;
        if (target.Kind == TypeKind.Int && (from.Kind == TypeKind.Char || from.Kind == TypeKind.Byte || from.Kind == TypeKind.Enum)) kind = BoundConversionKind.Integer;
        else if (target.Kind == TypeKind.Int && from.Kind == TypeKind.Float) kind = BoundConversionKind.FloatToInt;
        else if (target.Kind == TypeKind.Float && from.Kind == TypeKind.Int) kind = BoundConversionKind.IntToFloat;
        else if (target.Kind == TypeKind.Char && from.Kind == TypeKind.Byte) kind = BoundConversionKind.Integer;
        else if (target.Kind == TypeKind.Char && from.Kind == TypeKind.Int) kind = BoundConversionKind.IntToChar;
        // The values of an enum of a 32 bit type are the ints: an enum of a narrower type wraps the int to its range
        else if (target.Kind == TypeKind.Enum && from.Kind == TypeKind.Int && IlTypes.IntegerBits(IlTypes.EnumUnderlying(target)!) == 32) kind = BoundConversionKind.Integer;
        else if (target.Kind == TypeKind.Object && IsBoxed(from)) kind = BoundConversionKind.Box;
        else if (IsReference(target) && IsReference(from))
        {
            // The `?` of the type of a cast is kept only where nullable annotations are on
            if (!cast.File.NullableEnabled) type = target.WithoutAnnotation();
        }
        else return NoExpr(what);
        return new BoundConversion(kind, value, type, origin);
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
        if (assign.Sym != null) return NoExpr("user operator");
        var target = Target(assign.A!);
        if (target == null) return null;
        var t = target.Type;
        if (assign.Text == "=")
        {
            var value = Expr(assign.B!);
            if (value == null) return null;
            if (!SameType(value.Type, t)) return NoExpr("assignment of " + value.Type.Name + " to " + t.Name);
            return new BoundAssign(target, value, t, origin);
        }
        // `s += v` on a string is a concatenation
        if (assign.Text == "+=" && t.Kind == TypeKind.String)
        {
            var added = ConcatOperand(assign.B!, origin);
            if (added == null) return null;
            return new BoundCompoundAssign(BoundBinaryOp.StringConcat, target, added, false, t, origin);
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
        BoundBinaryOp op;
        if (text == "" || !OperatorOf(text, t.Kind, out op)) return NoExpr("assignment " + assign.Text + " on " + t.Name);
        var right = Expr(assign.B!);
        if (right == null) return null;
        if (right.Type.Kind != t.Kind) return NoExpr("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name);
        return new BoundCompoundAssign(op, target, right, false, t, origin);
    }

    // `x++` and `--x`: x = x + 1. The value of the postfix form is x before the write
    private BoundExpr? Step(Node step, IlPos origin)
    {
        var target = Target(step.A!);
        if (target == null) return null;
        var t = target.Type;
        bool up = step.Text == "++";
        bool old = step.Kind == NodeKind.PostIncDec;
        if (t.Kind == TypeKind.Int) return new BoundCompoundAssign(up ? BoundBinaryOp.IntAdd : BoundBinaryOp.IntSub, target, new BoundLiteral(ConstValue.OfInt(1), t, origin), old, t, origin);
        if (t.Kind == TypeKind.Float) return new BoundCompoundAssign(up ? BoundBinaryOp.FloatAdd : BoundBinaryOp.FloatSub, target, new BoundLiteral(ConstValue.OfFloat(1f), t, origin), old, t, origin);
        return NoExpr("step on " + t.Name);
    }
}
