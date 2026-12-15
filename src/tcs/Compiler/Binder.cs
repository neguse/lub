using System.Collections.Generic;

namespace Tcs;

// A body whose flow the session analyses when everything is bound: the body, the syntax of the member it is of and the file it is written in (where a diagnostic about the whole body is reported),
// and for a body that gives a value the name CS0161 shows for it ("" for a body that gives none)
public sealed class FlowBody
{
    public BoundBody Body;
    public SyntaxFile File;
    public Syntax Member;
    public string Giving;

    public FlowBody(BoundBody body, SyntaxFile file, Syntax member, string giving)
    {
        Body = body;
        File = file;
        Member = member;
        Giving = giving;
    }
}

// The body being bound, kept while another one is bound in the middle of it (the value of a const or of an enum member that the constants pass reads before its turn)
sealed class OuterBody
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
    public int Anchor;
}

// The binder: syntax and symbol table → the constants the signatures declare (Constants), then the bound tree of every body of the program (Compilation.Bodies),
// and the diagnostics of binding. This class walks the declarations (the members of each type, the top-level statements) and binds each body with the parts in BinderState:
// expressions (ExprBinder: Synthesize and Check), statements, lookup, overload resolution, conversions, what can be written (Lvalues), constant folding,
// and what the subset leaves out (SubsetChecks). When everything is bound, the flow of each body is analysed (Flow.cs).
// The file of the syntax being bound (BinderState.File) goes with where binding is: entering a type or a member (EnterType), the top-level statements,
// and, in the constants pass, the value of a constant that another one reads (EnumValue, ConstOfField), which put it back after
public sealed class Binder
{
    private readonly Compilation _c;
    private readonly TypeNames _names;
    private readonly BinderState _b;
    // The bound bodies of the program, the output of binding: the constants pass writes the defaults, the binder of the bodies the rest
    private readonly Bodies _bodies;
    /// <summary>flow を解析する body: binder が C# の error を出さずに bind し、bound tree を持つもの。session が全部を bind した後に解析する。</summary>
    public readonly List<FlowBody> Flows = new List<FlowBody>();
    // What the binder refused in the bodies of the program (not of --ref declarations, whose bodies are not output)
    private readonly List<BodyRefusal> _refused = new List<BodyRefusal>();
    // The constants the signatures declare. A binder of the bodies only reads them: the constants pass made every one of them before
    private readonly ConstTable _consts;
    // While the constants pass runs (null in a binder of the bodies): the values it has worked out, which _consts reads,
    // and the constants it is working out, of which reading one again is a cycle (CS0110)
    private readonly Dictionary<Symbol, ConstValue?>? _values;
    private readonly Dictionary<ParamSym, ConstValue?>? _defaults;
    private readonly HashSet<Symbol>? _working;

    /// <summary>body を bind する binder。定数は constants の pass (Constants) が作ったものを読むだけにする。</summary>
    public Binder(Compilation c, TypeNames names, ConstTable consts, Bodies bodies)
    {
        _c = c;
        _names = names;
        _b = new BinderState(c, names, this);
        _consts = consts;
        _bodies = bodies;
    }

    private Binder(Compilation c, TypeNames names, ConstTable consts, Bodies bodies, Dictionary<Symbol, ConstValue?> values, Dictionary<ParamSym, ConstValue?> defaults)
    {
        _c = c;
        _names = names;
        _b = new BinderState(c, names, this);
        _consts = consts;
        _bodies = bodies;
        _values = values;
        _defaults = defaults;
        _working = new HashSet<Symbol>();
    }

    // ---- Constants ----

    /// <summary>
    /// constants の pass: program の const の field と enum の member と parameter の default (--ref の宣言と library のものも) の値を、signature の token だけから、
    /// どの body も bind する前に求める。表の診断は、この pass が出したもの。
    /// </summary>
    public static ConstTable Constants(Compilation c, TypeNames names, Bodies bodies)
    {
        int mark = c.Diags.Items.Count;
        var values = new Dictionary<Symbol, ConstValue?>();
        var defaults = new Dictionary<ParamSym, ConstValue?>();
        var consts = new ConstTable(values, defaults, new List<Diagnostic>());
        new Binder(c, names, consts, bodies, values, defaults).BindConstants();
        for (int i = mark; i < c.Diags.Items.Count; i++) consts.Diagnostics.Add(c.Diags.Items[i]);
        return consts;
    }

    private void BindConstants()
    {
        // The values of --ref enums too (a name of a member of one is not a constant, but the stringification name table uses the values)
        foreach (var t in _c.Types)
        {
            if (t.IsEnum) BindEnum(t);
        }
        // A const field whose value another one reads is worked out when it is read first
        foreach (var t in _c.Types)
        {
            if (t.IsEnum) continue;
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Field && m.IsConst) ConstOfField(m);
            }
        }
        foreach (var t in _c.Types)
        {
            if (t.IsEnum) continue;
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Method) BindDefaults(t, m);
            }
            foreach (var ctor in t.Ctors) BindDefaults(t, ctor);
        }
        ReportRefused();
    }

    // The default values written on the parameters of the method, operator or constructor m of t (a record's positional parameters are those of its positional constructor).
    // Each is bound where it is written, as the body that returns it (Bodies.Defaults: the export gives it to the C output), and its value goes to the table.
    // Those of --ref declarations report nothing: those files contain only declarations
    private void BindDefaults(TypeDeclSym t, Symbol m)
    {
        if (m.Params == null) return;
        bool host = _c.File(t.Decl).IsRef;
        foreach (var p in m.Params)
        {
            if (!p.HasDefault) continue;
            int mark = _c.Diags.Items.Count;
            var written = (ParamSyntax)_c.Node(p.Decl!.Value);
            // A positional parameter is written on the type, and its default is bound without the checks of the subset
            bool positional = m.IsPositional && !host;
            if (positional) EnterType(t, null, true);
            else EnterType(t, m, host || m.IsStatic);
            var value = ValueBody(positional ? _c.DeclOf(t) : _c.DeclOf(m)!, written.Default!, p.Type, false, positional, null);
            _bodies.Defaults[p] = _valueBody!;
            var given = _valueBody!.Block != null ? ((BoundReturn)_valueBody.Block.Stats[0]).Value : null;
            if (value.Const != null) _defaults![p] = value.Const;
            // A member of a host enum is not a constant of C#, but the value its declaration gives is the one a call that leaves the argument out passes
            else if (given is BoundConst named) _defaults![p] = named.Value;
            else if (given != null && IsDefaultOfType(written.Default!, _written)) _defaults![p] = null;
            if (host) _c.Diags.Truncate(mark);
            else CheckParameterDefault(written, _written);
        }
    }

    /// <summary>定数 s (const の field、enum の member、組み込みの型の定数) の値。値の無い定数は null。</summary>
    public ConstValue? Constant(Symbol s) => s.Builtin != "" ? Builtins.Constant(s.Builtin) : _consts.Of(s);

    // ---- Whole program ----

    public void BindAll()
    {
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.IsEnum || IsLibrary(t)) continue;
            BindType(t);
        }
        CheckOneTopLevelUnit();
        foreach (var file in _c.Syntax)
        {
            if (file.Root.Statements != null) BindTopLevel(file);
        }
        // The bodies of a library are bound when the program uses it, which the program's own bodies, bound by now, decide (Compilation.UsedLibraries)
        foreach (var t in _c.Types)
        {
            if (!t.IsEnum && IsLibrary(t) && _c.UsedLibraries.Contains(_c.File(t.Decl))) BindType(t);
        }
        // Field initializers of --ref declarations (the C backend uses them for host declarations). These files contain only declarations, so errors are not reported
        foreach (var t in _c.Types)
        {
            if (t.IsRef && !t.IsEnum) BindRefInitials(t);
        }
        ReportRefused();
        // The names of the locals in the IL (pattern variables of one name in one member are told apart)
        foreach (var file in _c.Syntax)
        {
            if (!file.Source.IsRef && (!file.Source.IsLibrary || _c.UsedLibraries.Contains(file.Source))) LocalNames.AssignUnit(file, _b.DeclarationsIn(file), _b.PatternsIn(file));
        }
    }

    private bool IsLibrary(TypeDeclSym t) => _c.File(t.Decl).IsLibrary;

    /// <summary>member m の body の中 (その型、その parameter が見える所) を bind する状態にして、binder の部品を返す。部品を 1 つずつ呼んで確かめるための入口。</summary>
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

    // ---- Bodies ----

    // Starts a body: member is the syntax of the member it is of, and anchor the syntax the body starts with (the block, the expression, the first statement),
    // which the positions of its nodes are relative to. Both are written in the file being bound (BinderState.File)
    private void BeginBody(Syntax? member, Syntax? anchor)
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
        _b.Anchor = anchor != null ? _b.File!.Pos(anchor) : 0;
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
        var body = new BoundBody(_b.Refusals > _b.BodyRefusals ? null : block, _b.Temps.Count, _b.File != null ? _b.File.Source : null, _b.Anchor);
        _b.EndBody();
        body.EntryReferences = _b.Facts.EntryReferences;
        body.Collects = _b.Facts.Collects;
        LocalFacts.Of(body, parameters);
        return body;
    }

    // A refusal of the binder says that its statement has no bound node, so no output can have it. It is reported unless the statement has another error
    // that stops every output, which says so already: C#'s error, or a refusal of the same form where the syntax was read, declared or checked (those decide the same rows the binder does)
    private void ReportRefused()
    {
        var unexplained = new List<Diagnostic>();
        foreach (var r in _refused)
        {
            if (!HasErrorIn(r)) unexplained.Add(r.Diagnostic);
        }
        foreach (var d in unexplained) _c.Diags.Add(d);
    }

    private bool HasErrorIn(BodyRefusal r)
    {
        foreach (var d in _c.Diags.Items)
        {
            if (d.Stops(Outputs.Vm) && d.Stops(Outputs.C) && d.File == r.File && d.Pos >= r.Start && d.Pos < r.End) return true;
        }
        return false;
    }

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

    // What ValueBody bound last, as the body that returns it, and before it was converted to the type of where it goes
    private BoundBody? _valueBody;

    // What ValueBody bound last, before it was converted to the type of where it goes
    private Operand _written;

    // An expression that is not in a body (the initial value of a field, the default value of a parameter), bound as the body that returns it.
    // initializer: `{ a, b }` is the initial value of an array. quiet: what the subset leaves out of it is not looked for
    private Operand ValueBody(Syntax member, ExprSyntax expr, TypeSym type, bool initializer, bool quiet, List<LocalSym>? parameters)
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
            _written = _b.Exprs.Bind(expr, type);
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
    // An error of the subset (TCS) leaves the body bound as C# binds it, and some of them stop only some backends: such a body is checked

    /// <summary>診断の mark 番目から後に、C# の error が出ていないか (body を C# と同じに bind できた)。</summary>
    public bool BoundAsCSharp(int mark) => !_c.Diags.CSharpErrorSince(mark);

    // The flow of the body is analysed when it was bound with no C# error since mark (the number of diagnostics before it was bound).
    // giving is the name of a body that gives a value, as CS0161 shows it ("" for a body that gives none): control must not reach its end
    private void KeepFlow(Syntax member, BoundBody body, int mark, string giving)
    {
        if (body.Block == null || !BoundAsCSharp(mark)) return;
        Flows.Add(new FlowBody(body, _b.File!, member, giving));
    }

    // ---- Declarations ----

    private void BindRefInitials(TypeDeclSym t)
    {
        int mark = _c.Diags.Items.Count;
        foreach (var m in t.Members)
        {
            var decl = _c.DeclOf(m);
            if (decl == null) continue;
            EnterType(t, m, true);
            if (m.Kind == SymKind.Field && decl is VarDeclaratorSyntax field && field.Init != null && !_bodies.Initials.ContainsKey(m))
            {
                ValueBody(decl, field.Init, m.Type, false, false, null);
                _bodies.Initials[m] = _valueBody!;
            }
        }
        _c.Diags.Truncate(mark);
    }

    // The top-level statements are the body of the one entry point, so only one compilation unit may have them.
    // Like C#, each unit that has them is reported at its first statement: none of them takes precedence over the others
    private void CheckOneTopLevelUnit()
    {
        var files = new List<SyntaxFile>();
        foreach (var file in _c.Syntax)
        {
            if (file.Root.Statements != null && file.Root.Statements.Count > 0) files.Add(file);
        }
        if (files.Count < 2) return;
        foreach (var file in files) _c.Error("CS8802", "Only one compilation unit can have top-level statements.", file, file.Root.Statements![0]);
    }

    // Top-level statements (in a static context, outside any type)
    private void BindTopLevel(SyntaxFile file)
    {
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
        foreach (var g in _names.GlobalUsings)
        {
            if (!usings.Contains(g)) usings.Add(g);
        }
        _b.Type = null;
        _b.File = file;
        _b.Scope = new TypeScope(file, "", usings);
        _b.Scope.UsingLevels = new List<string>();
        foreach (var u in usings) _b.Scope.UsingLevels.Add("");
        _b.Scope.Aliases = _names.CollectAliases(unit.Usings, null);
        _b.Member = null;
        _b.Static = true;
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.Depth = 0;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        // If a top-level return returns a value, the entry point returns int (C# rule)
        _b.ReturnType = HasValueReturn(statements) ? TypeSym.IntType : TypeSym.VoidType;
        int mark = _c.Diags.Items.Count;
        // The parser makes no empty list: a file with the list has a first statement
        var body = StatementsBody(unit, statements[0], statements, null);
        _bodies.TopLevel = body;
        _bodies.TopLevelReturn = _b.ReturnType;
        _bodies.TopLevelFile = file.Source;
        KeepFlow(unit, body, mark, "");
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

    // Binding enters the type t, at its member member (null: the type itself), whose syntax is written in the declaration of the type that has it
    private void EnterType(TypeDeclSym t, Symbol? member, bool isStatic)
    {
        _b.Type = t;
        _b.Scope = _names.ScopeOf(t, member);
        _b.File = _b.Scope.File;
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

    private void BindEnum(TypeDeclSym t)
    {
        EnterType(t, null, true);
        Symbol? prev = null;
        foreach (var m in t.Members)
        {
            if (m.Kind != SymKind.EnumMember) continue;
            EnsureEnumValue(m, prev);
            prev = m;
        }
    }

    // Determine the value of m, whose previous member is prev (null for the first member). Binding is in the enum (its file and its scope)
    private void EnsureEnumValue(Symbol m, Symbol? prev)
    {
        if (_consts.Known(m)) return;
        var em = (EnumMemberSyntax)_c.DeclOf(m)!;
        if (em.Value != null)
        {
            _working!.Add(m);
            var outer = Outer();
            BeginBody(em, em.Value);
            var value = _b.Exprs.Check(em.Value, m.Owner!.EnumBase!);
            Restore(outer);
            if (value.Const != null && value.Const.Kind == ConstKind.Int)
            {
                SetConstant(m, ConstValue.OfInt(value.Const.I));
            }
            else
            {
                // A value that is an error (one the parser could not read included) was reported where it is, and is no value to require constant
                if (!value.Type.IsError) _c.Error("CS0133", "The expression being assigned to '" + m.Name + "' must be constant", m.Decl!.Value);
                SetConstant(m, ConstValue.OfInt(0));
            }
        }
        else if (prev == null) SetConstant(m, ConstValue.OfInt(0));
        else if (IsLargestOf(m.Owner!.EnumBase!, _consts.Of(prev)!.I))
        {
            _c.Error("CS0543", "'" + m.Owner.Name + "." + m.Name + "': the enumerator value is too large to fit in its type", m.Decl!.Value);
            SetConstant(m, ConstValue.OfInt(0));
        }
        else SetConstant(m, ConstValue.OfInt(_consts.Of(prev)!.I + 1));
    }

    // The constants pass has worked out the value of the constant s (null: it has none)
    private void SetConstant(Symbol s, ConstValue? value)
    {
        _working!.Remove(s);
        _values![s] = value;
    }

    // The body being bound is set aside while another one is bound
    private OuterBody Outer()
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
        outer.Anchor = _b.Anchor;
        outer.Facts = _b.Facts;
        return outer;
    }

    private void Restore(OuterBody outer)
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
        _b.Anchor = outer.Anchor;
        _b.Facts = outer.Facts;
    }

    // Whether v is the largest value of the integral type t, so that v + 1 does not fit in t. A uint keeps its 32 bits in the int
    private static bool IsLargestOf(TypeSym t, int v)
    {
        if (TypeFacts.IntegerBits(t) < 32) return TypeFacts.WrapInteger(t, v + 1) != v + 1;
        return v == (TypeFacts.IsUnsignedInteger(t) ? -1 : int.MaxValue);
    }

    /// <summary>enum の member m の値 (前の member の値に依るので、constants の pass は enum の先頭から順に決める)。</summary>
    public ConstValue EnumValue(Symbol m)
    {
        if (_consts.Known(m)) return _consts.Of(m)!;
        var saveType = _b.Type;
        var saveScope = _b.Scope;
        var saveFile = _b.File;
        var saveStatic = _b.Static;
        var saveMember = _b.Member;
        var saveLocals = _b.Locals;
        var saveLambda = _b.Lambda;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        Symbol? prev = null;
        _b.Type = m.Owner;
        _b.Scope = _names.ScopeOf(m.Owner!);
        _b.File = _c.FileOf(m.Owner!.Decl);
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        foreach (var o in m.Owner!.Members)
        {
            if (o.Kind != SymKind.EnumMember) continue;
            if (_working!.Contains(o))
            {
                _c.Error("CS0110", "The evaluation of the constant value for '" + o.Name + "' involves a circular definition", o.Decl!.Value);
                SetConstant(o, ConstValue.OfInt(0));
            }
            EnsureEnumValue(o, prev);
            prev = o;
            if (o == m) break;
        }
        _b.Type = saveType;
        _b.Scope = saveScope;
        _b.File = saveFile;
        _b.Static = saveStatic;
        _b.Member = saveMember;
        _b.Locals = saveLocals;
        _b.Lambda = saveLambda;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        return _consts.Of(m)!;
    }

    // The initializer of the field or property m: an instance one reads no instance member (CS0236, CS0027), and in a record it reads the parameters of
    // the positional constructor, which C# puts in scope there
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

    // The parameters of the positional constructor of a record (null for another type), one local each, made once: every initializer reads the same
    // locals, and so the IL of an initializer names the parameters of the constructor that runs it
    private List<LocalSym>? PositionalParams(TypeDeclSym t)
    {
        foreach (var c in t.Ctors)
        {
            if (!c.IsPositional || c.Params == null) continue;
            if (_bodies.Params.TryGetValue(c, out var made)) return made;
            var locals = new List<LocalSym>();
            foreach (var p in c.Params)
            {
                var l = new LocalSym(p.Name, p.Type);
                l.IsParam = true;
                locals.Add(l);
            }
            _bodies.Params[c] = locals;
            return locals;
        }
        return null;
    }

    private void BindType(TypeDeclSym t)
    {
        foreach (var m in t.Members)
        {
            var decl = _c.DeclOf(m);
            if (decl == null) continue;
            int mark = _c.Diags.Items.Count;
            switch (m.Kind)
            {
                case SymKind.Field:
                    if (decl is VarDeclaratorSyntax field && field.Init != null && !m.IsConst)
                    {
                        var positional = EnterInitializer(t, m);
                        ValueBody(decl, field.Init, m.Type, true, false, positional);
                        _b.InstanceFieldInit = false;
                        _bodies.Initials[m] = _valueBody!;
                        KeepFlow(decl, _valueBody!, mark, "");
                    }
                    break;
                case SymKind.Property:
                    {
                        // The positional properties of a record are declared by its parameters, and have no accessors written
                        if (!(decl is PropertySyntax)) break;
                        var property = (PropertySyntax)decl;
                        EnterType(t, m, m.IsStatic);
                        if (property.Get != null)
                        {
                            var getter = BindAccessor(property.Get, m.Type, null);
                            if (getter != null) _bodies.Getters[m] = getter;
                        }
                        if (property.Set != null)
                        {
                            var value = new LocalSym("value", m.Type);
                            value.IsParam = true;
                            var setter = BindAccessor(property.Set, TypeSym.VoidType, value);
                            if (setter != null) _bodies.Setters[m] = setter;
                        }
                        if (property.Init != null)
                        {
                            var positional = EnterInitializer(t, m);
                            mark = _c.Diags.Items.Count;
                            ValueBody(decl, property.Init, m.Type, true, false, positional);
                            _b.InstanceFieldInit = false;
                            _bodies.Initials[m] = _valueBody!;
                            KeepFlow(decl, _valueBody!, mark, "");
                        }
                        break;
                    }
                case SymKind.Method:
                    EnterType(t, m, m.IsStatic);
                    if (decl is MethodSyntax method) BindMethodBody(decl, method.Body, method.Mods, m, m.Type, m.Name);
                    else if (decl is OperatorSyntax op) BindMethodBody(decl, op.Body, op.Mods, m, m.Type, "operator " + op.Op);
                    break;
            }
        }
        foreach (var ctor in t.Ctors)
        {
            // The positional constructor of a record is declared by its parameter list, and has no body written
            var written = _c.DeclOf(ctor);
            if (!(written is CtorSyntax)) continue;
            var decl = (CtorSyntax)written;
            EnterType(t, ctor, false);
            int mark = _c.Diags.Items.Count;
            DeclareParams(decl, ctor);
            // A record with a parameter list is made by its positional constructor, which every other constructor calls
            if (t.RecordParams != null && decl.Init == null) _c.Error("CS8862", "A constructor declared in a type with parameter list must have 'this' constructor initializer.", _b.File!, decl);
            if (decl.Init != null)
            {
                if (decl.Init.Keyword == "base") _c.Refuse(Refusal.Syntax("BaseConstructorInitializer", Reason.Semantic), _b.File!, decl.Init);
                else
                {
                    // `: this(args)` is bound for what it reports
                    BeginBody(decl, decl.Init);
                    _b.Calls.Resolve(t.Ctors, new ArgList(decl.Init, null), null, decl.Init, null);
                }
            }
            if (decl.Body == null) RequireBody(decl, decl.Mods, ctor, t.Name);
            else if (decl.Body.Block != null || decl.Body.Arrow != null)
            {
                _b.ReturnType = TypeSym.VoidType;
                var body = decl.Body.Block != null ? BlockBody(decl, decl.Body.Block, ParamsOf(ctor)) : ExpressionBody(decl, decl.Body.Arrow!, TypeSym.VoidType, ParamsOf(ctor));
                _bodies.Of[ctor] = body;
                KeepFlow(decl, body, mark, "");
            }
        }
    }

    // Gives the body of the accessor, or null for one that is written without a body
    private BoundBody? BindAccessor(AccessorSyntax acc, TypeSym ret, LocalSym? value)
    {
        BoundBody? body = null;
        _b.ReturnType = ret;
        // Inside an init accessor, as in a constructor, readonly fields and init properties can be assigned
        _b.InInitAccessor = acc.Keyword == "init";
        _b.InReadonlyAccessor = (acc.Mods & Mods.Readonly) != 0;
        _b.PushScope();
        if (value != null) _b.DeclareLocal(value, acc, true);
        int mark = _c.Diags.Items.Count;
        if (acc.Body != null && acc.Body.Block != null)
        {
            body = BlockBody(acc, acc.Body.Block, Value(value));
            KeepFlow(acc, body, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Member != null ? _b.Member.Name + ".get" : "get") : "");
        }
        else if (acc.Body != null && acc.Body.Arrow != null)
        {
            body = ExpressionBody(acc, acc.Body.Arrow, ret, Value(value));
            KeepFlow(acc, body, mark, "");
        }
        _b.PopScope();
        _b.InInitAccessor = false;
        _b.InReadonlyAccessor = false;
        return body;
    }

    // A parameter default is evaluated by each call that omits the argument, so C# allows only values with no effects:
    // a constant, default / default(T), or new S() of a value type with no arguments (CS1736)
    // written is the value as bound, before it is converted to the type of the parameter
    private void CheckParameterDefault(ParamSyntax p, Operand written)
    {
        if (written.Const != null || IsDefaultOfType(p.Default!, written) || written.Type.IsError) return;
        _c.Error("CS1736", "Default parameter value for '" + p.Name + "' must be a compile-time constant", _b.File!, p.Default!);
    }

    // Whether the default value e (bound to written) is the default value of its type: `default`, `default(T)`, or `new S()` of a value type with no arguments
    private static bool IsDefaultOfType(ExprSyntax e, Operand written)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        if (e is DefaultSyntax) return true;
        return e is NewSyntax made && written.Type.IsValueType && (made.Args == null || made.Args.Count == 0) && made.Init == null;
    }

    private void DeclareParams(Syntax decl, Symbol m)
    {
        var written = WrittenParams(decl);
        if (written == null || m.Params == null) return;
        var locals = new List<LocalSym>();
        _bodies.Params[m] = locals;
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
    }

    /// <summary>
    /// 引数を省いた呼び出し (位置 at) が渡す、parameter p の default の値 (型 type の node)。値は constants の pass が求めたものを読む。
    /// </summary>
    public BoundExpr ParameterDefault(ParamSym p, TypeSym type, int at)
    {
        // The initial value being bound reads, through the call, the constants the default names: reload runs it again when one of them changes
        var bound = _bodies.Default(p);
        if (bound != null && bound.Reads != null)
        {
            foreach (var s in bound.Reads) _b.Read(s);
        }
        // A default that has no value has an error where it is written
        if (!_consts.HasDefault(p)) return _b.Bad(type, at).E;
        var v = _consts.Default(p);
        if (v == null)
        {
            var zero = BoundTypes.DefaultFor(type, at);
            return zero != null ? zero : _b.Bad(type, at).E;
        }
        if (v.Kind != ConstKind.Null && BoundTypes.IsNullable(type)) return new BoundConversion(BoundConversionKind.ToNullable, new BoundConst(v, type.Elem, at), type, at);
        return new BoundConst(v, type, at);
    }

    /// <summary>subset の外の local function の body。中の API と構文の診断を出すためだけに bind する。</summary>
    public void UnsupportedLocalFunction(MethodSyntax fn)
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
        if (fn.TypeParams != null && _b.Scope != null)
        {
            var tps = new List<string>();
            if (_b.Scope.MethodTypeParams != null)
            {
                foreach (var t in _b.Scope.MethodTypeParams) tps.Add(t);
            }
            foreach (var tp in fn.TypeParams) tps.Add(tp.Name);
            _b.Scope = _b.Scope.WithMethodTypeParams(tps);
        }
        if (fn.Params != null)
        {
            foreach (var p in fn.Params)
            {
                var pt = p.Type != null ? _names.ResolveParamType(p.Type, _b.Scope!) : TypeSym.ErrorType;
                var ls = new LocalSym(p.Name, pt);
                ls.IsParam = true;
                _b.Declare(p, ls, true);
            }
        }
        var ret = _names.ResolveReturnType(fn.Return, _b.Scope!);
        _b.ReturnType = ret;
        // What the body is bound to is dropped: the statement it is declared by has no bound tree
        var stats = new List<BoundStat>();
        if (fn.Body != null && fn.Body.Block != null) _b.Stmts.Block(fn.Body.Block);
        else if (fn.Body != null && fn.Body.Arrow != null)
        {
            if (ret.Kind == TypeKind.Void) _b.Exprs.ExprStatement(fn.Body.Arrow, BoundPos.None, stats);
            else _b.Exprs.Check(fn.Body.Arrow, ret);
        }
        _b.Locals = saveLocals;
        _b.ReturnType = saveReturn;
        _b.Scope = saveScope;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
    }

    // The locals of the parameters of a method, an operator or a constructor (null: it declares none)
    private List<LocalSym>? ParamsOf(Symbol m)
    {
        List<LocalSym>? locals;
        return _bodies.Params.TryGetValue(m, out locals) ? locals : null;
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
    private void BindMethodBody(Syntax decl, BodySyntax? written, int mods, Symbol m, TypeSym ret, string name)
    {
        int mark = _c.Diags.Items.Count;
        DeclareParams(decl, m);
        _b.ReturnType = ret;
        if (written != null && written.Block != null)
        {
            var body = BlockBody(decl, written.Block, ParamsOf(m));
            _bodies.Of[m] = body;
            KeepFlow(decl, body, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Type != null ? _b.Type.Name + "." : "") + m.Name : "");
        }
        else if (written != null && written.Arrow != null)
        {
            var body = ExpressionBody(decl, written.Arrow, ret, ParamsOf(m));
            _bodies.Of[m] = body;
            KeepFlow(decl, body, mark, "");
        }
        else if (written == null && !_b.Type!.IsInterface) RequireBody(decl, mods, m, name);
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
        _c.Error("CS0501", "'" + _b.Type!.Name + "." + name + "(" + string.Join(", ", types) + ")' must declare a body because it is not marked abstract, extern, or partial", _b.File!, decl);
    }

    /// <summary>const の field f の値 (constants の pass は、初めて読まれたときに求める)。</summary>
    public ConstValue? ConstOfField(Symbol f)
    {
        if (_consts.Known(f)) return _consts.Of(f);
        if (_working!.Contains(f))
        {
            _c.Error("CS0110", "The evaluation of the constant value for '" + f.Name + "' involves a circular definition", f.Decl!.Value);
            SetConstant(f, null);
            return null;
        }
        _working!.Add(f);
        ConstValue? found = null;
        var saveType = _b.Type;
        var saveScope = _b.Scope;
        var saveFile = _b.File;
        var saveStatic = _b.Static;
        var saveMember = _b.Member;
        var saveLocals = _b.Locals;
        var saveLambda = _b.Lambda;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        var outer = Outer();
        EnterType(f.Owner!, f, true);
        if (_c.DeclOf(f) is VarDeclaratorSyntax decl && decl.Init != null)
        {
            var value = ValueBody(decl, decl.Init, f.Type, false, false, null);
            _bodies.Initials[f] = _valueBody!;
            if (value.Const != null) found = value.Const;
            // Do not fold double constants (double is outside the subset and already reported at the type; decimal is a type error).
            // A value that is an error (one the parser could not read included) was reported where it is, and is no value to require constant
            else if (f.Type.Kind == TypeKind.Double || f.Type.IsError || !f.Type.CanBeConst || value.Type.IsError) { }
            else _c.Error("CS0133", "The expression being assigned to '" + f.Name + "' must be constant", _b.File!, decl.Init);
        }
        SetConstant(f, found);
        Restore(outer);
        _b.Type = saveType;
        _b.Scope = saveScope;
        _b.File = saveFile;
        _b.Static = saveStatic;
        _b.Member = saveMember;
        _b.Locals = saveLocals;
        _b.Lambda = saveLambda;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        return found;
    }
}
