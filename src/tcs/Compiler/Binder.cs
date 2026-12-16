using System.Collections.Generic;

namespace Tcs;

// The binder of one program: what binding any of its bodies reads, and nothing that binding writes.
// Binding a body (Bind) is a function of the site, the symbol table and the syntax (Compilation, TypeNames: Declare wrote them, and nothing writes them after),
// and the constants (ConstTable and the bodies of the defaults: the constants pass made them before any body).
// Each bind makes its own state (BinderState, with its parts: expressions in their two directions, statements, lookup, overload resolution, conversions,
// what can be written, constant folding) and gives what it found (BodyBind), so bodies bind in any order, and a body binds to the same result alone or among the others.
// The session puts the results together and gives the bodies to the flow analysis (Flow.cs)
public sealed class Binder : ConstSource
{
    private readonly Compilation _c;
    private readonly TypeNames _names;
    private readonly ConstTable _consts;
    private readonly Dictionary<ParamSym, BoundBody> _defaults;

    /// <summary>program の body を bind する binder。読むのは Declare と定数の pass が作ったもの (defaults は default の値を bind した body) だけ。</summary>
    public Binder(Compilation c, TypeNames names, ConstTable consts, Dictionary<ParamSym, BoundBody> defaults)
    {
        _c = c;
        _names = names;
        _consts = consts;
        _defaults = defaults;
    }

    /// <summary>constants の pass (ConstantsPass)。報告は output に、below は Declare までの診断。</summary>
    public static ConstTable Constants(Compilation c, TypeNames names, Bodies bodies, Reports output, List<Diagnostic> below) => ConstantsPass.Run(c, names, bodies, output, below);

    // ---- One body ----

    /// <summary>site を bind する。状態はこの bind のもので、結果 (BodyBind) のほかには何も書かない。</summary>
    public BodyBind Bind(BodySite site) => new BodyBinder(new BinderState(_c, _names, this, Reports.Of(_c))).Bind(site);

    /// <summary>member m の body の中 (その型、その parameter が見える所) を bind する状態を返す。部品を 1 つずつ呼んで確かめるための入口。</summary>
    public BinderState Enter(Symbol m) => new BodyBinder(new BinderState(_c, _names, this, Reports.Of(_c))).Enter(m);

    // ---- The sites of the program ----

    /// <summary>program の source (--ref と library でないもの) の site を、宣言の順に: 型ごとの member と constructor、次に file ごとの top-level の文。</summary>
    public List<BodySite> ProgramSites()
    {
        var sites = new List<BodySite>();
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.IsEnum || IsLibrary(t)) continue;
            TypeSites(t, sites);
        }
        for (int i = 0; i < _c.Syntax.Count; i++)
        {
            if (_c.Syntax[i].Root.Statements != null) sites.Add(new BodySite(SiteKind.TopLevel, null, null, i));
        }
        return sites;
    }

    /// <summary>program が使う library (used) の型の site。どれを使うかは program の body の bind が決めるので、その後に bind する。</summary>
    public List<BodySite> LibrarySites(HashSet<SourceFile> used)
    {
        var sites = new List<BodySite>();
        foreach (var t in _c.Types)
        {
            if (!t.IsEnum && IsLibrary(t) && used.Contains(_c.File(t.Decl))) TypeSites(t, sites);
        }
        return sites;
    }

    /// <summary>--ref の宣言の field の初期値 (C の出力が host の宣言に使う)。const の field の値は定数の pass が bind した。</summary>
    public List<BodySite> HostSites()
    {
        var sites = new List<BodySite>();
        foreach (var t in _c.Types)
        {
            if (!t.IsRef || t.IsEnum) continue;
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Field && !m.IsConst && !m.IsEvent && _c.DeclOf(m) is VarDeclaratorSyntax field && field.Init != null) sites.Add(new BodySite(SiteKind.HostInitial, t, m, -1));
            }
        }
        return sites;
    }

    private bool IsLibrary(TypeDeclSym t) => _c.File(t.Decl).IsLibrary;

    // The sites of the members of t, in the order they are declared, then of its constructors
    private void TypeSites(TypeDeclSym t, List<BodySite> sites)
    {
        foreach (var m in t.Members)
        {
            var decl = _c.DeclOf(m);
            if (decl == null) continue;
            switch (m.Kind)
            {
                case SymKind.Field:
                    if (decl is VarDeclaratorSyntax field && field.Init != null && !m.IsConst) sites.Add(new BodySite(SiteKind.Initial, t, m, -1));
                    break;
                case SymKind.Property:
                    // The positional properties of a record are declared by its parameters, and have no accessors written
                    if (decl is PropertySyntax property)
                    {
                        if (property.Get != null) sites.Add(new BodySite(SiteKind.Getter, t, m, -1));
                        if (property.Set != null) sites.Add(new BodySite(SiteKind.Setter, t, m, -1));
                        if (property.Init != null) sites.Add(new BodySite(SiteKind.Initial, t, m, -1));
                    }
                    break;
                case SymKind.Method:
                    sites.Add(new BodySite(SiteKind.Method, t, m, -1));
                    break;
            }
        }
        // The positional constructor of a record is declared by its parameter list, and has no body written
        foreach (var ctor in t.Ctors)
        {
            if (_c.DeclOf(ctor) is CtorSyntax) sites.Add(new BodySite(SiteKind.Ctor, t, ctor, -1));
        }
        foreach (var m in t.RefusedMembers) sites.Add(new BodySite(SiteKind.Refused, t, m, -1));
    }

    // The top-level statements are the body of the one entry point, so only one compilation unit may have them.
    // Like C#, each unit that has them is reported at its first statement: none of them takes precedence over the others
    /// <summary>top-level の文を持つ compilation unit が 2 つ以上なら、その全部を into に報告する。</summary>
    public void OneTopLevelUnit(Reports into)
    {
        var files = new List<int>();
        for (int i = 0; i < _c.Syntax.Count; i++)
        {
            var statements = _c.Syntax[i].Root.Statements;
            if (statements != null && statements.Count > 0) files.Add(i);
        }
        if (files.Count < 2) return;
        foreach (var i in files) into.Error("CS8802", "Only one compilation unit can have top-level statements.", new Anchor(AnchorKind.Statements, i, 0, 0), 0);
    }

    // ---- What was refused ----

    // A refusal of the binder says that its statement has no bound node, so no output can have it. It is reported unless the statement has another error
    // that stops every output, which says so already: C#'s error, or a refusal of the same form where the syntax was read, declared or checked (those decide the same rows the binder does).
    // One that has no node because of an error reported already (Failed) is reported only when no error stops every output: then nothing said why
    /// <summary>refused のうち、診断 diags のどれも説明しないもの。refused の位置は places (この compile の parse) で求める。</summary>
    public static List<Remark> ReportRefused(List<BodyRefusal> refused, List<Diagnostic> diags, DeclPlaces places)
    {
        bool stopped = false;
        foreach (var d in diags)
        {
            if (Stops(d)) stopped = true;
        }
        var unexplained = new List<Remark>();
        foreach (var r in refused)
        {
            if (!(r.Failed && stopped) && !HasErrorIn(diags, r, places)) unexplained.Add(r.Remark);
        }
        return unexplained;
    }

    private static bool Stops(Diagnostic d) => d.Stops(Outputs.Vm) && d.Stops(Outputs.C);

    private static bool HasErrorIn(List<Diagnostic> diags, BodyRefusal r, DeclPlaces places)
    {
        var file = places.File(r.At);
        int at = places.Pos(r.At);
        foreach (var d in diags)
        {
            if (Stops(d) && d.File == file && d.Pos >= at + r.Start && d.Pos < at + r.End) return true;
        }
        return false;
    }

    // ---- The constants a body reads (the constants pass made every one of them) ----

    public ConstValue? Constant(Symbol s) => s.Builtin != "" ? Builtins.Constant(s.Builtin) : _consts.Of(s);

    public ConstValue EnumValue(Symbol m) => _consts.Of(m)!;

    public ConstValue? ConstOfField(Symbol f) => _consts.Of(f);

    public bool HasDefault(ParamSym p) => _consts.HasDefault(p);

    public ConstValue? Default(ParamSym p) => _consts.Default(p);

    public BoundBody? DefaultBody(ParamSym p)
    {
        BoundBody? body;
        return _defaults.TryGetValue(p, out body) ? body : null;
    }
}
