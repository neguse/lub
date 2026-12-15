using System.Collections.Generic;

namespace Tcs;

// What one bind binds: the initial value of a field or a property, an accessor, the body of a method, an operator or a constructor, the top-level statements of a file,
// or the initial value of a field of the host (a --ref declaration, which the C output reads). Type and Member are what it is of (TopLevel: neither), File the file of top-level statements
public enum SiteKind
{
    Initial,
    Getter,
    Setter,
    Method,
    Ctor,
    TopLevel,
    HostInitial,
    // The body of a member of a refused declaration that nothing can name (TypeDeclSym.RefusedMembers): bound for what it reports, it has no tree
    Refused,
}

// File is the file of top-level statements (its index among the files of the compile)
public sealed record BodySite(SiteKind Kind, TypeDeclSym? Type, Symbol? Member, int File);

// A body whose flow the session analyses: the body, where the member it is of is reported (Offset bytes from At: a diagnostic about the whole body),
// and for a body that gives a value the name CS0161 shows for it ("" for a body that gives none)
public sealed class FlowBody
{
    public readonly BoundBody Body;
    public readonly Anchor At;
    public readonly int Offset;
    public readonly string Giving;

    public FlowBody(BoundBody body, Anchor at, int offset, string giving)
    {
        Body = body;
        At = at;
        Offset = offset;
        Giving = giving;
    }
}

// What binding one site gives, and nothing else is written by it: the bound body (null: the member is written without a body), the locals of its parameters,
// what it reports (its diagnostics, the host and the libraries it names), what it refused (which the session reports when nothing else explains it),
// the body the session gives the flow analysis (null: none), and for top-level statements the type the entry point they are returns.
// It holds no parse and no position in a file: every position is relative to the declaration of the site (or the top-level statements)
public sealed class BodyBind
{
    public readonly BodySite Site;
    public readonly BoundBody? Body;
    public readonly List<LocalSym>? Params;
    public readonly Reported Reports;
    public readonly List<BodyRefusal> Refused;
    public readonly FlowBody? Analyzed;
    public readonly TypeSym? Returns;

    public BodyBind(BodySite site, BoundBody? body, List<LocalSym>? parameters, Reported reports, List<BodyRefusal> refused, FlowBody? analyzed, TypeSym? returns)
    {
        Site = site;
        Body = body;
        Params = parameters;
        Reports = reports;
        Refused = refused;
        Analyzed = analyzed;
        Returns = returns;
    }
}

// The state one bind has outside its parts: where a body begins and ends, the body being bound while the constants pass binds another one in the middle of it,
// and what was refused in the bodies bound. The bind of a site makes one and drops it; the constants pass keeps one for the whole pass
public sealed class BodyBinder
{
    private readonly Compilation _c;
    private readonly BinderState _b;
    // What was refused in the bodies bound (not in those of --ref declarations, whose bodies are not output)
    private readonly List<BodyRefusal> _refused = new List<BodyRefusal>();

    public BodyBinder(BinderState b)
    {
        _c = b.C;
        _b = b;
    }

    public BinderState State => _b;

    // ---- Sites ----

    /// <summary>site を bind する。結果は BodyBind だけで、ほかの所には何も書かない。</summary>
    public BodyBind Bind(BodySite site)
    {
        BoundBody? body = null;
        List<LocalSym>? parameters = null;
        FlowBody? flow = null;
        TypeSym? returns = null;
        var t = site.Type;
        var m = site.Member;
        Site(site);
        switch (site.Kind)
        {
            case SiteKind.Initial:
                {
                    var decl = _c.DeclOf(m!)!;
                    var init = decl is VarDeclaratorSyntax field ? field.Init! : ((PropertySyntax)decl).Init!;
                    var positional = EnterInitializer(t!, m!);
                    ValueBody(decl, init, m!.Type, true, false, positional);
                    _b.InstanceFieldInit = false;
                    body = _valueBody;
                    flow = KeepFlow(decl, body!, "");
                    break;
                }
            case SiteKind.Getter:
            case SiteKind.Setter:
                {
                    var property = (PropertySyntax)_c.DeclOf(m!)!;
                    EnterType(t!, m, m!.IsStatic);
                    if (site.Kind == SiteKind.Getter) body = BindAccessor(property.Get!, m.Type, null, out flow);
                    else
                    {
                        var value = new LocalSym("value", m.Type);
                        value.IsParam = true;
                        body = BindAccessor(property.Set!, TypeSym.VoidType, value, out flow);
                    }
                    break;
                }
            case SiteKind.Method:
                {
                    var decl = _c.DeclOf(m!)!;
                    EnterType(t!, m, m!.IsStatic);
                    if (decl is MethodSyntax method) body = BindMethodBody(decl, method.Body, method.Mods, m, m.Type, m.Name, out parameters, out flow);
                    else if (decl is OperatorSyntax op) body = BindMethodBody(decl, op.Body, op.Mods, m, m.Type, "operator " + op.Op, out parameters, out flow);
                    break;
                }
            case SiteKind.Ctor:
                body = BindCtor(t!, m!, out parameters, out flow);
                break;
            case SiteKind.Refused:
                {
                    var decl = _c.DeclOf(m!)!;
                    EnterType(t!, m, m!.IsStatic);
                    if (decl is CtorSyntax ctor) BindMethodBody(decl, ctor.Body, ctor.Mods, m, TypeSym.VoidType, t!.Name, out parameters, out flow);
                    else if (decl is DestructorSyntax destructor) BindMethodBody(decl, destructor.Body, destructor.Mods, m, TypeSym.VoidType, "~" + t!.Name, out parameters, out flow);
                    else if (decl is IndexerSyntax indexer) BindIndexer(indexer, m);
                    else if (_c.Member(m.Decl!.Value) is EventSyntax ev)
                    {
                        // The add and remove accessors of an event, each with the handler (`value`) of the event's type
                        if (ev.Add != null) BindAccessor(ev.Add, TypeSym.VoidType, Handler(m), out _);
                        if (ev.Remove != null) BindAccessor(ev.Remove, TypeSym.VoidType, Handler(m), out _);
                    }
                    parameters = null;
                    break;
                }
            case SiteKind.TopLevel:
                body = BindTopLevel(site.File, out flow);
                returns = _b.ReturnType;
                break;
            case SiteKind.HostInitial:
                {
                    var decl = (VarDeclaratorSyntax)_c.DeclOf(m!)!;
                    EnterType(t!, m, true);
                    ValueBody(decl, decl.Init!, m!.Type, false, false, null);
                    body = _valueBody;
                    // The files of --ref declarations contain only declarations, so what binding their initial values finds is not reported
                    _b.Out.Diags.Truncate(0);
                    break;
                }
        }
        NameLocals(site);
        return new BodyBind(site, body, parameters, _b.Out.Taken(), _refused, flow, returns);
    }

    // What the bind reports is at positions relative to the declaration of the site, or to the top-level statements of its file: what the bind gives is the same
    // wherever an edit outside them moves them
    private void Site(BodySite site)
    {
        if (site.Kind == SiteKind.TopLevel)
        {
            var file = _c.Syntax[site.File];
            var statements = file.Root.Statements!;
            _b.Out.Site(new Anchor(AnchorKind.Statements, site.File, 0, 0), file.Tokens.Start[statements[0].First], file.End(statements[statements.Count - 1]));
            return;
        }
        var d = site.Member!.Decl!.Value;
        var decl = _c.Member(d);
        var written = _c.FileOf(d);
        _b.Out.Site(new Anchor(AnchorKind.Site, d.File, d.Ordinal, 0), written.Tokens.Start[decl.First], written.End(decl));
    }

    // The names of the locals the site declares (LocalNames), in the member it is written in. The locals of --ref declarations are not output
    private void NameLocals(BodySite site)
    {
        if (site.Kind == SiteKind.HostInitial) return;
        if (site.Kind == SiteKind.TopLevel)
        {
            var file = _c.Syntax[site.File];
            LocalNames.AssignBody(file, file.Root, file.Root.Statements, _b.DeclarationsIn(file), _b.PatternsIn(file));
            return;
        }
        var decl = site.Member!.Decl!.Value;
        var written = _c.FileOf(decl);
        LocalNames.AssignBody(written, _c.Member(decl), null, _b.DeclarationsIn(written), _b.PatternsIn(written));
    }

    // ---- Bodies ----

    // Starts a body: member is the syntax of the member it is of, and anchor the syntax the body starts with (the block, the expression, the first statement),
    // which the positions of its nodes are relative to. Both are written in the file being bound (BinderState.File)
    public void BeginBody(Syntax? member, Syntax? anchor)
    {
        _b.Refused = null;
        _b.Statement = null;
        _b.RefusedHere = false;
        _b.BodyRefusals = _b.Refusals;
        _b.At = null;
        _b.Temps.Clear();
        _b.Declared = null;
        _b.MemberSyntax = member;
        _b.ChainPos = BoundPos.None;
        _b.BodyPos = anchor != null ? _b.File!.Pos(anchor) : 0;
        int start = 0;
        _b.BodyWhere = anchor != null ? _b.Out.Where(_b.File!, anchor, out start) : new Anchor(AnchorKind.None, -1, -1, 0);
        _b.BodyStart = start;
        _b.Facts = new BodyFacts();
        _b.Exprs.Reset();
    }

    // The body that was bound: it has a bound tree when nothing in it was refused, and what was refused is reported.
    // parameters are the parameters of the member it is the body of (null: none); the facts of its locals are written now (LocalFacts)
    private BoundBody EndBody(BoundBlock block, List<LocalSym>? parameters)
    {
        if (_b.Refused != null && _b.MemberSyntax != null && !_b.File!.Source.IsRef)
        {
            foreach (var r in _b.Refused) _refused.Add(r);
        }
        var body = new BoundBody(_b.Refusals > _b.BodyRefusals ? null : block, _b.Temps.Count, _b.BodyWhere, _b.BodyStart);
        _b.EndBody();
        body.EntryReferences = _b.Facts.EntryReferences;
        body.Collects = _b.Facts.Collects;
        LocalFacts.Of(body, parameters);
        return body;
    }

    /// <summary>bind した body で断ったもの (--ref の宣言の body のものは除く)。報告するかは compile の全部の診断で決める (Binder.ReportRefused)。</summary>
    public List<BodyRefusal> Refused => _refused;

    // The statements of a body. Each statement of the body is bound, also after one was refused: every statement that has no bound tree is reported
    private BoundBody StatementsBody(Syntax member, Syntax anchor, List<StmtSyntax>? statements, List<LocalSym>? parameters)
    {
        BeginBody(member, anchor);
        var stats = new List<BoundStat>();
        if (statements != null)
        {
            _b.Stmts.DeclareRefusedFunctions(statements);
            foreach (var s in statements)
            {
                _b.RefusedHere = false;
                _b.Statement = s;
                _b.Stmts.Statement(s, stats);
            }
        }
        return EndBody(new BoundBlock(stats), parameters);
    }

    // The body of a member written as a block
    private BoundBody BlockBody(Syntax member, BlockSyntax block, List<LocalSym>? parameters)
    {
        _b.PushScope();
        var body = StatementsBody(member, block, block.Stmts, parameters);
        _b.PopScope();
        return body;
    }

    // The body of a member written as one expression (`=> e`): the return of its value (converted to the type ret), or for a member that gives none the expression as a statement
    private BoundBody ExpressionBody(Syntax member, ExprSyntax expr, TypeSym ret, List<LocalSym>? parameters)
    {
        BeginBody(member, expr);
        _b.At = expr;
        _b.Statement = expr;
        var origin = _b.Pos(expr);
        var stats = new List<BoundStat>();
        if (ret.Kind == TypeKind.Void) _b.Exprs.ExprStatement(expr, origin, stats);
        else
        {
            var value = _b.Exprs.Check(expr, ret);
            stats.Add(new BoundReturn(_b.Val(value, expr), origin));
        }
        // The locals the expression declares (`out var`, the variable of a pattern) are locals of that body
        if (_b.Declared != null)
        {
            for (int i = 0; i < _b.Declared.Count; i++) stats.Insert(i, _b.Declared[i]);
        }
        return EndBody(new BoundBlock(stats), parameters);
    }

    // What ValueBody bound last, as the body that returns it
    private BoundBody? _valueBody;

    public BoundBody ValueBodyMade => _valueBody!;

    // What ValueBody bound last, before it was converted to the type of where it goes
    private Operand _written;

    public Operand Written => _written;

    // An expression that is not in a body (the initial value of a field, the default value of a parameter), bound as the body that returns it.
    // initializer: `{ a, b }` is the initial value of an array. quiet: what the subset leaves out of it is not looked for
    public Operand ValueBody(Syntax member, ExprSyntax expr, TypeSym type, bool initializer, bool quiet, List<LocalSym>? parameters)
    {
        BeginBody(member, expr);
        _b.At = expr;
        _b.Statement = expr;
        var outerReads = _b.Reads;
        _b.Reads = new List<Symbol>();
        if (quiet) _b.Quiet++;
        Operand value;
        if (initializer && expr is ArrayInitSyntax elements)
        {
            value = _b.News.ArrayInitializer(elements, type);
            _written = value;
        }
        else
        {
            _written = _b.Exprs.Synthesize(expr, type);
            value = _b.Conv.Coerce(_written, type, expr);
        }
        if (quiet) _b.Quiet--;
        var given = _b.Val(value, expr);
        // A local declared by an expression that is not in a body has no body to be a local of
        if (_b.Declared != null) _b.Refuse("declaration outside a body", expr);
        var stats = new List<BoundStat>();
        stats.Add(new BoundReturn(given, given.Pos));
        var body = EndBody(new BoundBlock(stats), parameters);
        body.Const = value.Const;
        body.Reads = _b.Reads;
        _b.Reads = outerReads;
        _valueBody = body;
        return value;
    }

    // ---- Flow ----

    // The flow analysis (Flow.cs) is of every body that has a bound tree: one the binder reported no C# error in, and that has nothing the bound tree has no node for.
    // A body without one has an error already (the binder's, or the unsupported syntax the compile reports for what was refused), and gets its flow diagnostics when that is fixed.
    // An error of the subset (TCS) leaves the body bound as C# binds it, and some of them stop only some backends: such a body is checked.
    // giving is the name of a body that gives a value, as CS0161 shows it ("" for a body that gives none): control must not reach its end
    private FlowBody? KeepFlow(Syntax member, BoundBody body, string giving)
    {
        if (body.Block == null || _b.Out.Diags.CSharpErrorSince(0)) return null;
        int offset;
        var at = _b.Out.Where(_b.File!, member, out offset);
        return new FlowBody(body, at, offset, giving);
    }

    // ---- Where binding is ----

    // Binding enters the type t, at its member member (null: the type itself), whose syntax is written in the declaration of the type that has it
    public void EnterType(TypeDeclSym t, Symbol? member, bool isStatic)
    {
        _b.Type = t;
        _b.Scope = _b.TypeNames.ScopeOf(t, member);
        _b.File = _c.Syntax[_b.Scope.File];
        _b.Member = member;
        _b.Static = isStatic;
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.Depth = 0;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        if (member != null && member.TypeParams != null)
        {
            List<bool>? flags = null;
            if (_c.DeclOf(member) is MethodSyntax method && method.TypeParams != null)
            {
                flags = new List<bool>();
                for (int i = 0; i < method.TypeParams.Count; i++) flags.Add((Constraints.Flags(method.TypeParams, method.Constraints, i) & 2) != 0);
            }
            _b.Scope = _b.Scope.WithMethodTypeParams(member.TypeParams, flags);
        }
    }

    /// <summary>member m の body の中 (その型、その parameter が見える所) を bind する状態にする。部品を 1 つずつ呼んで確かめるための入口。</summary>
    public BinderState Enter(Symbol m)
    {
        EnterType(m.Owner!, m, m.IsStatic);
        var decl = _c.DeclOf(m);
        BeginBody(decl, decl);
        _b.ReturnType = m.Type;
        var written = WrittenParams(decl);
        if (written != null && m.Params != null && (m.Kind == SymKind.Method || m.Kind == SymKind.Ctor))
        {
            for (int i = 0; i < written.Count && i < m.Params.Count; i++)
            {
                var local = new LocalSym(m.Params[i].Name, m.Params[i].Type);
                local.IsParam = true;
                local.IsOut = m.Params[i].IsOut;
                _b.DeclareLocal(local, written[i], true);
            }
        }
        return _b;
    }

    // The parameters a declaration writes: of a method, an operator, a constructor, or the positional constructor of a record (null: none)
    private static List<ParamSyntax>? WrittenParams(Syntax? decl)
    {
        if (decl is MethodSyntax method) return method.Params;
        if (decl is OperatorSyntax op) return op.Params;
        if (decl is CtorSyntax ctor) return ctor.Params;
        if (decl is ParamListSyntax positional) return positional.Params;
        return null;
    }

    // The initializer of the field or property m: an instance one reads no instance member (CS0236, CS0027), and in a record it reads the parameters of
    // the positional constructor, which C# puts in scope there.
    // Gives those parameters (null: none)
    private List<LocalSym>? EnterInitializer(TypeDeclSym t, Symbol m)
    {
        EnterType(t, m, m.IsStatic);
        _b.InstanceFieldInit = !m.IsStatic;
        var positional = m.IsStatic ? null : PositionalParams(t);
        if (positional == null) return null;
        // The parameters are written in the declaration of the type, as the member is
        var written = _c.DeclOf(t).Positional!.Params!;
        for (int i = 0; i < positional.Count; i++) _b.DeclareLocal(positional[i], written[i], true);
        return positional;
    }

    // The parameters of the positional constructor of a record (null for another type), as locals of the initial value being bound.
    // Each initial value has its own: the IL of an initializer names the parameters of the constructor that runs it by their names, which are the names written
    private static List<LocalSym>? PositionalParams(TypeDeclSym t)
    {
        foreach (var c in t.Ctors)
        {
            if (!c.IsPositional || c.Params == null) continue;
            var locals = new List<LocalSym>();
            foreach (var p in c.Params)
            {
                var l = new LocalSym(p.Name, p.Type);
                l.IsParam = true;
                locals.Add(l);
            }
            return locals;
        }
        return null;
    }

    // ---- Members ----

    // A constructor: its initializer, which is bound for what it reports, and its body. Gives the body (null: none written)
    private BoundBody? BindCtor(TypeDeclSym t, Symbol ctor, out List<LocalSym>? parameters, out FlowBody? flow)
    {
        parameters = null;
        flow = null;
        var decl = (CtorSyntax)_c.DeclOf(ctor)!;
        EnterType(t, ctor, false);
        parameters = DeclareParams(decl, ctor);
        // A record with a parameter list is made by its positional constructor, which every other constructor calls
        if (t.RecordParams != null && decl.Init == null) _b.Error("CS8862", "A constructor declared in a type with parameter list must have 'this' constructor initializer.", decl);
        if (decl.Init != null)
        {
            _b.Calls.RefuseNamedArguments(decl.Init.Args);
            if (decl.Init.Keyword == "base") _b.Out.Refuse(Refusal.Syntax("BaseConstructorInitializer", Reason.Semantic), _b.File!, decl.Init);
            else
            {
                // `: this(args)` is bound for what it reports
                BeginBody(decl, decl.Init);
                _b.Calls.Resolve(t.Ctors, new ArgList(decl.Init, null), null, decl.Init, null);
            }
        }
        if (decl.Body == null)
        {
            RequireBody(decl, decl.Mods, ctor, t.Name);
            return null;
        }
        if (decl.Body.Block == null && decl.Body.Arrow == null) return null;
        _b.ReturnType = TypeSym.VoidType;
        var body = decl.Body.Block != null ? BlockBody(decl, decl.Body.Block, parameters) : ExpressionBody(decl, decl.Body.Arrow!, TypeSym.VoidType, parameters);
        flow = KeepFlow(decl, body, "");
        return body;
    }

    // Gives the body of the accessor, or null for one that is written without a body
    // The accessors of an indexer, which the declaration table refused, in the scope of its parameters: get gives its type, and set takes `value` of it
    private void BindIndexer(IndexerSyntax indexer, Symbol m)
    {
        _b.PushScope();
        if (indexer.Params != null)
        {
            for (int i = 0; i < indexer.Params.Count && i < m.ParamCount; i++)
            {
                var local = new LocalSym(m.Params![i].Name, m.Params[i].Type);
                local.IsParam = true;
                _b.Declare(indexer.Params[i], local, true);
            }
        }
        if (indexer.Get != null) BindAccessor(indexer.Get, m.Type, null, out _);
        if (indexer.Set != null) BindAccessor(indexer.Set, TypeSym.VoidType, Handler(m), out _);
        _b.PopScope();
    }

    // The parameter `value` of a set or an add or remove accessor of m
    private static LocalSym Handler(Symbol m)
    {
        var value = new LocalSym("value", m.Type);
        value.IsParam = true;
        return value;
    }

    private BoundBody? BindAccessor(AccessorSyntax acc, TypeSym ret, LocalSym? value, out FlowBody? flow)
    {
        flow = null;
        BoundBody? body = null;
        _b.ReturnType = ret;
        // Inside an init accessor, as in a constructor, readonly fields and init properties can be assigned
        _b.InInitAccessor = acc.Keyword == "init";
        _b.InReadonlyAccessor = (acc.Mods & Mods.Readonly) != 0;
        _b.PushScope();
        if (value != null) _b.DeclareLocal(value, acc, true);
        if (acc.Body != null && acc.Body.Block != null)
        {
            body = BlockBody(acc, acc.Body.Block, Value(value));
            flow = KeepFlow(acc, body, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Member != null ? _b.Member.Name + ".get" : "get") : "");
        }
        else if (acc.Body != null && acc.Body.Arrow != null)
        {
            body = ExpressionBody(acc, acc.Body.Arrow, ret, Value(value));
            flow = KeepFlow(acc, body, "");
        }
        _b.PopScope();
        _b.InInitAccessor = false;
        _b.InReadonlyAccessor = false;
        return body;
    }

    // The parameter of a set accessor as the parameters of its body (null: a get accessor)
    private static List<LocalSym>? Value(LocalSym? value)
    {
        if (value == null) return null;
        var r = new List<LocalSym>();
        r.Add(value);
        return r;
    }

    // The body of a method or an operator (decl), with the modifiers written on it and the name a diagnostic about a member without a body shows.
    // A body that is missing (BodySyntax) has nothing to bind, and its member is not one written without a body
    private BoundBody? BindMethodBody(Syntax decl, BodySyntax? written, int mods, Symbol m, TypeSym ret, string name, out List<LocalSym>? parameters, out FlowBody? flow)
    {
        flow = null;
        parameters = DeclareParams(decl, m);
        _b.ReturnType = ret;
        if (written != null && written.Block != null)
        {
            var body = BlockBody(decl, written.Block, parameters);
            flow = KeepFlow(decl, body, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Type != null ? _b.Type.Name + "." : "") + m.Name : "");
            return body;
        }
        if (written != null && written.Arrow != null)
        {
            var body = ExpressionBody(decl, written.Arrow, ret, parameters);
            flow = KeepFlow(decl, body, "");
            return body;
        }
        if (written == null && !_b.Type!.IsInterface) RequireBody(decl, mods, m, name);
        return null;
    }

    // The locals of the parameters of a method, an operator or a constructor, in its body (null: it declares none)
    private List<LocalSym>? DeclareParams(Syntax decl, Symbol m)
    {
        var written = WrittenParams(decl);
        if (written == null || m.Params == null) return null;
        var locals = new List<LocalSym>();
        for (int i = 0; i < written.Count; i++)
        {
            var p = written[i];
            var ls = new LocalSym(p.Name, m.Params[i].Type);
            locals.Add(ls);
            ls.IsParam = true;
            ls.IsOut = m.Params[i].IsOut;
            // An out parameter is not assigned where the body starts, and the body assigns it before it returns
            if (ls.IsOut) BinderState.Track(ls);
            _b.Declare(p, ls, true);
        }
        return locals;
    }

    // A method, operator or constructor of a class or struct declares a body unless it is abstract, extern or partial (CS0501).
    // abstract and partial are outside the subset and reported as such; an interface method and a --ref host declaration need no body
    private void RequireBody(Syntax decl, int mods, Symbol m, string name)
    {
        if ((mods & (Mods.Abstract | Mods.Extern | Mods.Partial)) != 0) return;
        var types = new List<string>();
        if (m.Params != null)
        {
            foreach (var p in m.Params) types.Add(p.Type.Display());
        }
        _b.Error("CS0501", "'" + _b.Type!.Name + "." + name + "(" + string.Join(", ", types) + ")' must declare a body because it is not marked abstract, extern, or partial", decl);
    }

    // ---- Top-level statements ----

    // Top-level statements (in a static context, outside any type) of the file at index
    private BoundBody BindTopLevel(int index, out FlowBody? flow)
    {
        var file = _c.Syntax[index];
        var unit = file.Root;
        var statements = unit.Statements!;
        var usings = new List<string>();
        if (unit.Usings != null)
        {
            foreach (var u in unit.Usings)
            {
                if (u.Alias == "") usings.Add(u.Name);
            }
        }
        foreach (var g in _b.TypeNames.GlobalUsings)
        {
            if (!usings.Contains(g)) usings.Add(g);
        }
        _b.Type = null;
        _b.File = file;
        _b.Scope = new TypeScope(index, "", usings);
        _b.Scope.UsingLevels = new List<string>();
        foreach (var u in usings) _b.Scope.UsingLevels.Add("");
        _b.Scope.Aliases = _b.TypeNames.CollectAliases(unit.Usings, null);
        _b.Member = null;
        _b.Static = true;
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.Depth = 0;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        // If a top-level return returns a value, the entry point returns int (C# rule)
        _b.ReturnType = HasValueReturn(statements) ? TypeSym.IntType : TypeSym.VoidType;
        // The parser makes no empty list: a file with the list has a first statement
        var body = StatementsBody(unit, statements[0], statements, null);
        flow = KeepFlow(unit, body, "");
        return body;
    }

    // Whether there is a return with a value anywhere in the statement list (excluding inside lambdas)
    private static bool HasValueReturn(List<StmtSyntax> stmts)
    {
        foreach (var st in stmts)
        {
            if (HasValueReturnIn(st)) return true;
        }
        return false;
    }

    private static bool HasValueReturnIn(Syntax n)
    {
        if (n is LambdaSyntax) return false;
        if (n is ReturnSyntax r) return r.Value != null;
        bool found = false;
        SyntaxNodes.Each(n, c =>
        {
            if (!found && HasValueReturnIn(c)) found = true;
        });
        return found;
    }

    // ---- Default values of parameters (the constants pass) ----

    // A parameter default is evaluated by each call that omits the argument, so C# allows only values with no effects:
    // a constant, default / default(T), or new S() of a value type with no arguments (CS1736)
    // written is the value as bound, before it is converted to the type of the parameter
    public void CheckParameterDefault(ParamSyntax p, Operand written)
    {
        if (written.Const != null || IsDefaultOfType(p.Default!, written) || written.Type.IsError) return;
        _b.Error("CS1736", "Default parameter value for '" + p.Name + "' must be a compile-time constant", p.Default!);
    }

    // Whether the default value e (bound to written) is the default value of its type: `default`, `default(T)`, or `new S()` of a value type with no arguments
    public static bool IsDefaultOfType(ExprSyntax e, Operand written)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        if (e is DefaultSyntax) return true;
        return e is NewSyntax made && written.Type.IsValueType && (made.Args == null || made.Args.Count == 0) && made.Init == null;
    }

    // ---- The body being bound while another is bound in the middle of it (the constants pass) ----

    /// <summary>bind している body を脇に置き、別の body を bind できるようにする (定数の pass が、順の来る前の定数を読むとき)。</summary>
    public OuterBody Outer()
    {
        var outer = new OuterBody();
        outer.Refused = _b.Refused;
        outer.Statement = _b.Statement;
        outer.RefusedHere = _b.RefusedHere;
        outer.Refusals = _b.Refusals;
        outer.BodyRefusals = _b.BodyRefusals;
        outer.At = _b.At;
        var temps = outer.Temps;
        outer.Temps = _b.Temps;
        _b.Temps = temps;
        outer.Declared = _b.Declared;
        outer.MemberSyntax = _b.MemberSyntax;
        outer.ChainPos = _b.ChainPos;
        outer.BodyPos = _b.BodyPos;
        outer.BodyWhere = _b.BodyWhere;
        outer.BodyStart = _b.BodyStart;
        outer.Facts = _b.Facts;
        return outer;
    }

    public void Restore(OuterBody outer)
    {
        _b.Refused = outer.Refused;
        _b.Statement = outer.Statement;
        _b.RefusedHere = outer.RefusedHere;
        _b.Refusals = outer.Refusals;
        _b.BodyRefusals = outer.BodyRefusals;
        _b.At = outer.At;
        _b.Temps = outer.Temps;
        _b.Declared = outer.Declared;
        _b.MemberSyntax = outer.MemberSyntax;
        _b.ChainPos = outer.ChainPos;
        _b.BodyPos = outer.BodyPos;
        _b.BodyWhere = outer.BodyWhere;
        _b.BodyStart = outer.BodyStart;
        _b.Facts = outer.Facts;
    }
}

// The body being bound, kept while another one is bound in the middle of it (the value of a const or of an enum member that the constants pass reads before its turn)
public sealed class OuterBody
{
    public List<BodyRefusal>? Refused;
    public Syntax? Statement;
    public bool RefusedHere;
    public int Refusals;
    public int BodyRefusals;
    public Syntax? At;
    public List<LocalSym> Temps = new List<LocalSym>();
    public List<BoundStat>? Declared;
    public Syntax? MemberSyntax;
    public BodyFacts Facts = new BodyFacts();
    public int ChainPos;
    public int BodyPos;
    public Anchor BodyWhere;
    public int BodyStart;
}
