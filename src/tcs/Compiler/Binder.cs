using System.Collections.Generic;

namespace Tcs;

// A body whose flow is analysed when everything is bound: the body, the syntax of the member it is of and the file it is written in (where a diagnostic about the whole body is reported),
// for a body that gives a value the name CS0161 shows for it ("" for a body that gives none), and the out parameters it assigns before it returns
sealed class FlowBody
{
    public BoundBody Body;
    public SyntaxFile File;
    public Syntax Member;
    public string Giving;
    public List<LocalSym>? Outs;

    public FlowBody(BoundBody body, SyntaxFile file, Syntax member, string giving, List<LocalSym>? outs)
    {
        Body = body;
        File = file;
        Member = member;
        Giving = giving;
        Outs = outs;
    }
}

// The body being bound, kept while another one is bound in the middle of it (the value of a const or of an enum member that is read before its turn)
sealed class OuterBody
{
    public List<BodyRefusal>? Refused;
    public Syntax? Statement;
    public SyntaxFile? StatementFile;
    public bool RefusedHere;
    public int Refusals;
    public int BodyRefusals;
    public Syntax? At;
    public List<LocalSym> Temps = new List<LocalSym>();
    public List<BoundStat>? Declared;
    public Syntax? MemberSyntax;
    public int ChainPos;
    public int Anchor;
}

// The binder: syntax and symbol table → the bound tree of every body of the program (Compilation.Bodies), and the diagnostics of binding.
// This class walks the declarations (the members of each type, the top-level statements) and binds each body with the parts in BinderState:
// expressions (ExprBinder: Synthesize and Check), statements, lookup, overload resolution, conversions, what can be written (Lvalues), constants,
// and what the subset leaves out (SubsetChecks). When everything is bound, the flow of each body is analysed (Flow.cs).
// The file of the syntax being bound (BinderState.File) goes with where binding is: entering a type or a member (EnterType), the top-level statements,
// and the value of a member or a parameter that is bound from somewhere else (EnumValue, ConstOfField, ParameterDefault), which put it back after
public sealed class Binder
{
    private readonly Compilation _c;
    private readonly Declarer _d;
    private readonly BinderState _b;
    private readonly List<FlowBody> _flows = new List<FlowBody>();
    // What the binder refused in the bodies of the program (not of --ref declarations, whose bodies are not output)
    private readonly List<BodyRefusal> _refused = new List<BodyRefusal>();

    public Binder(Compilation c, Declarer d)
    {
        _c = c;
        _d = d;
        _b = new BinderState(c, d, this);
    }

    // ---- Whole program ----

    public void BindAll()
    {
        // Also determine the values of --ref enums (the referencing side looks them up by name instead of folding them to values, but the stringification name table uses the values)
        foreach (var t in _c.Types)
        {
            if (t.IsEnum) BindEnum(t);
        }
        // A const field is bound when it is first read. Binding them all first keeps that from happening inside a trial binding, which drops what it reports
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.IsEnum) continue;
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Field && m.IsConst && m.Decl != null) ConstOfField(m);
            }
        }
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.IsEnum) continue;
            BindType(t);
        }
        CheckOneTopLevelUnit();
        foreach (var file in _c.Syntax)
        {
            if (file.Root.Statements != null) BindTopLevel(file);
        }
        // Parameter default values and field initializers of --ref declarations (the C backend uses them for host declarations). These files contain only declarations, so errors are not reported
        foreach (var t in _c.Types)
        {
            if (t.IsRef && !t.IsEnum) BindRefDefaults(t);
        }
        CheckFlow();
        _b.Checks.Program();
        ReportRefused();
        // The names of the locals in the IL (pattern variables of one name in one member are told apart)
        foreach (var file in _c.Syntax)
        {
            if (!file.Source.IsRef) LocalNames.AssignUnit(file, _b.DeclarationsIn(file), _b.PatternsIn(file));
        }
    }

    /// <summary>member m の body の中 (その型、その parameter が見える所) を bind する状態にして、binder の部品を返す。部品を 1 つずつ呼んで確かめるための入口。</summary>
    public BinderState Enter(Symbol m)
    {
        EnterType(m.Owner!, m, m.IsStatic);
        BeginBody(m.Decl, m.Decl);
        _b.ReturnType = m.Type;
        var written = WrittenParams(m.Decl);
        if (written != null && m.Params != null && (m.Kind == SymKind.Method || m.Kind == SymKind.Ctor))
        {
            for (int i = 0; i < written.Count && i < m.Params.Count; i++)
            {
                var local = new LocalSym(m.Params[i].Name, m.Params[i].Type);
                local.IsParam = true;
                local.IsOut = m.Params[i].IsOut;
                _b.DeclareLocal(local, written[i]);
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
        _b.StatementFile = null;
        _b.RefusedHere = false;
        _b.BodyRefusals = _b.Refusals;
        _b.At = null;
        _b.Temps.Clear();
        _b.Declared = null;
        _b.MemberSyntax = member;
        _b.ChainPos = BoundPos.None;
        _b.Anchor = anchor != null ? _b.File!.Pos(anchor) : 0;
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
                _b.StatementFile = _b.File;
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
        _b.StatementFile = _b.File;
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
        _b.StatementFile = _b.File;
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

    // The flow analysis (Flow.cs) of every body that has a bound tree: one the binder reported no C# error in, and that has nothing the bound tree has no node for.
    // A body without one has an error already (the binder's, or the unsupported syntax the compile reports for what was refused), and gets its flow diagnostics when that is fixed.
    // An error of the subset (TCS) leaves the body bound as C# binds it, and some of them stop only some backends: such a body is checked
    private void CheckFlow()
    {
        var found = new Diagnostics();
        var flow = new Flow(found);
        foreach (var body in _flows)
        {
            var block = body.Body.Block!;
            flow.Body(block, body.Outs);
            bool end = Reach.EndReachable(block, found);
            InFile(found, body.Body);
            if (!end) continue;
            if (body.Giving != "") _c.Error("CS0161", "'" + body.Giving + "': not all code paths return a value", body.File, body.Member);
            if (body.Outs != null)
            {
                foreach (var o in body.Outs)
                {
                    if (!flow.AssignedAtEnd(o)) _c.Error("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", body.File, body.Member);
                }
            }
        }
        _flows.Clear();
    }

    // Flow and Reach say where in the body a diagnostic is (BoundPos.None for nowhere): each goes to the diagnostics of the compile at that position of the file of the body
    private void InFile(Diagnostics found, BoundBody body)
    {
        foreach (var d in found.Items)
        {
            if (d.Pos != BoundPos.None && body.File != null) _c.Diags.Error(d.Code, d.Message, body.File, body.Anchor + d.Pos);
            else _c.Diags.Error(d.Code, d.Message, null, 0);
        }
        found.Truncate(0);
    }

    /// <summary>診断の mark 番目から後に、C# の error が出ていないか (body を C# と同じに bind できた)。</summary>
    public bool BoundAsCSharp(int mark) => !_c.Diags.CSharpErrorSince(mark);

    // The flow of the body is analysed when it was bound with no C# error since mark (the number of diagnostics before it was bound).
    // giving is the name of a body that gives a value, as CS0161 shows it ("" for a body that gives none): control must not reach its end
    private void KeepFlow(Syntax member, BoundBody body, int mark, string giving, bool outs)
    {
        if (body.Block == null || !BoundAsCSharp(mark)) return;
        _flows.Add(new FlowBody(body, _b.File!, member, giving, outs ? _b.Outs : null));
    }

    // ---- Declarations ----

    private void BindRefDefaults(TypeDeclSym t)
    {
        int mark = _c.Diags.Items.Count;
        foreach (var m in t.Members)
        {
            var decl = m.Decl;
            if (decl == null) continue;
            EnterType(t, m, true);
            var written = WrittenParams(decl);
            if ((m.Kind == SymKind.Method || m.Kind == SymKind.Ctor) && written != null && m.Params != null)
            {
                for (int i = 0; i < written.Count && i < m.Params.Count; i++)
                {
                    var p = written[i];
                    if (p.Default == null || _c.Bodies.Defaults.ContainsKey(m.Params[i])) continue;
                    ValueBody(decl, p.Default, m.Params[i].Type, false, false, null);
                    _c.Bodies.Defaults[m.Params[i]] = _valueBody!;
                }
            }
            else if (m.Kind == SymKind.Field && decl is VarDeclaratorSyntax field && field.Init != null && !_c.Bodies.Initials.ContainsKey(m))
            {
                ValueBody(decl, field.Init, m.Type, false, false, null);
                _c.Bodies.Initials[m] = _valueBody!;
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
        foreach (var g in _d.GlobalUsings)
        {
            if (!usings.Contains(g)) usings.Add(g);
        }
        _b.Type = null;
        _b.File = file;
        _b.Scope = new TypeScope(file, "", usings);
        _b.Scope.UsingLevels = new List<string>();
        foreach (var u in usings) _b.Scope.UsingLevels.Add("");
        _b.Scope.Aliases = _d.CollectAliases(unit.Usings, null);
        _b.Member = null;
        _b.Static = true;
        _b.Locals = new LocalScope(null);
        _b.Outs = null;
        _b.Lambda = null;
        _b.Depth = 0;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        // If a top-level return returns a value, the entry point returns int (C# rule)
        _b.ReturnType = HasValueReturn(statements) ? TypeSym.IntType : TypeSym.VoidType;
        int mark = _c.Diags.Items.Count;
        // The parser makes no empty list: a file with the list has a first statement
        var body = StatementsBody(unit, statements[0], statements, null);
        _c.Bodies.TopLevel = body;
        _c.Bodies.TopLevelReturn = _b.ReturnType;
        _c.Bodies.TopLevelFile = file.Source;
        KeepFlow(unit, body, mark, "", true);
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

    // Binding enters the type t, at its member member (null: the type itself), whose syntax is written in the file of the member or of the type
    private void EnterType(TypeDeclSym t, Symbol? member, bool isStatic)
    {
        _b.Type = t;
        _b.Scope = _d.ScopeOf(t);
        _b.File = member != null && member.DeclFile != null ? member.DeclFile : t.Syntax;
        _b.Member = member;
        _b.Static = isStatic;
        _b.Locals = new LocalScope(null);
        _b.Outs = null;
        _b.Lambda = null;
        _b.Depth = 0;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        if (member != null && member.TypeParams != null)
        {
            List<bool>? flags = null;
            if (member.Decl is MethodSyntax method && method.TypeParams != null)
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
        if (m.ConstVal != null) return;
        var em = (EnumMemberSyntax)m.Decl!;
        if (em.Value != null)
        {
            m.ConstState = 1;
            var outer = Outer();
            BeginBody(em, em.Value);
            var value = _b.Exprs.Check(em.Value, m.Owner!.EnumBase!);
            Restore(outer);
            if (value.Const != null && value.Const.Kind == ConstKind.Int)
            {
                m.ConstVal = ConstValue.OfInt(value.Const.I);
            }
            else
            {
                _c.Error("CS0133", "The expression being assigned to '" + m.Name + "' must be constant", m.DeclFile!, em);
                m.ConstVal = ConstValue.OfInt(0);
            }
        }
        else if (prev == null) m.ConstVal = ConstValue.OfInt(0);
        else if (IsLargestOf(m.Owner!.EnumBase!, prev.ConstVal!.I))
        {
            _c.Error("CS0543", "'" + m.Owner.Name + "." + m.Name + "': the enumerator value is too large to fit in its type", m.DeclFile!, em);
            m.ConstVal = ConstValue.OfInt(0);
        }
        else m.ConstVal = ConstValue.OfInt(prev.ConstVal.I + 1);
        m.ConstState = 2;
    }

    // The body being bound is set aside while another one is bound
    private OuterBody Outer()
    {
        var outer = new OuterBody();
        outer.Refused = _b.Refused;
        outer.Statement = _b.Statement;
        outer.StatementFile = _b.StatementFile;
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
        return outer;
    }

    private void Restore(OuterBody outer)
    {
        _b.Refused = outer.Refused;
        _b.Statement = outer.Statement;
        _b.StatementFile = outer.StatementFile;
        _b.RefusedHere = outer.RefusedHere;
        _b.Refusals = outer.Refusals;
        _b.BodyRefusals = outer.BodyRefusals;
        _b.At = outer.At;
        _b.Temps = outer.Temps;
        _b.Declared = outer.Declared;
        _b.MemberSyntax = outer.MemberSyntax;
        _b.ChainPos = outer.ChainPos;
        _b.Anchor = outer.Anchor;
    }

    // Whether v is the largest value of the integral type t, so that v + 1 does not fit in t. A uint keeps its 32 bits in the int
    private static bool IsLargestOf(TypeSym t, int v)
    {
        if (IlTypes.IntegerBits(t) < 32) return IlTypes.WrapInteger(t, v + 1) != v + 1;
        return v == (IlTypes.IsUnsignedInteger(t) ? -1 : int.MaxValue);
    }

    /// <summary>enum の member m の値 (前の member の値に依るので、enum の先頭から順に決める)。</summary>
    public ConstValue EnumValue(Symbol m)
    {
        if (m.ConstVal != null) return m.ConstVal;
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
        _b.Scope = _d.ScopeOf(m.Owner!);
        _b.File = m.Owner!.Syntax;
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        foreach (var o in m.Owner!.Members)
        {
            if (o.Kind != SymKind.EnumMember) continue;
            if (o.ConstState == 1 && o.ConstVal == null)
            {
                _c.Error("CS0110", "The evaluation of the constant value for '" + o.Name + "' involves a circular definition", o.DeclFile!, o.Decl!);
                o.ConstVal = ConstValue.OfInt(0);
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
        return m.ConstVal!;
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
        for (int i = 0; i < positional.Count; i++) _b.DeclareLocal(positional[i], t.Decl.Positional!.Params![i]);
        return positional;
    }

    // The parameters of the positional constructor of a record (null for another type), one local each, made once: every initializer reads the same
    // locals, and so the IL of an initializer names the parameters of the constructor that runs it
    private List<LocalSym>? PositionalParams(TypeDeclSym t)
    {
        foreach (var c in t.Ctors)
        {
            if (!c.IsPositional || c.Params == null) continue;
            if (_c.Bodies.Params.TryGetValue(c, out var made)) return made;
            var locals = new List<LocalSym>();
            foreach (var p in c.Params)
            {
                var l = new LocalSym(p.Name, p.Type);
                l.IsParam = true;
                locals.Add(l);
            }
            _c.Bodies.Params[c] = locals;
            return locals;
        }
        return null;
    }

    private void BindType(TypeDeclSym t)
    {
        foreach (var m in t.Members)
        {
            var decl = m.Decl;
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
                        _c.Bodies.Initials[m] = _valueBody!;
                        KeepFlow(decl, _valueBody!, mark, "", false);
                    }
                    else if (m.IsConst) ConstOfField(m);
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
                            if (getter != null) _c.Bodies.Getters[m] = getter;
                        }
                        if (property.Set != null)
                        {
                            var value = new LocalSym("value", m.Type);
                            value.IsParam = true;
                            var setter = BindAccessor(property.Set, TypeSym.VoidType, value);
                            if (setter != null) _c.Bodies.Setters[m] = setter;
                        }
                        if (property.Init != null)
                        {
                            var positional = EnterInitializer(t, m);
                            mark = _c.Diags.Items.Count;
                            ValueBody(decl, property.Init, m.Type, true, false, positional);
                            _b.InstanceFieldInit = false;
                            _c.Bodies.Initials[m] = _valueBody!;
                            KeepFlow(decl, _valueBody!, mark, "", false);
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
        if (t.RecordParams != null && t.Decl.Positional != null)
        {
            // Default values of record positional parameters
            EnterType(t, null, true);
            for (int i = 0; i < t.RecordParams.Count; i++)
            {
                var pn = t.Decl.Positional.Params![i];
                if (pn.Default != null)
                {
                    // The default value of a positional parameter is bound without the checks
                    ValueBody(t.Decl, pn.Default, t.RecordParams[i].Type, false, true, null);
                    _c.Bodies.Defaults[t.RecordParams[i]] = _valueBody!;
                    CheckParameterDefault(pn, _written);
                }
            }
        }
        foreach (var ctor in t.Ctors)
        {
            // The positional constructor of a record is declared by its parameter list, and has no body written
            if (!(ctor.Decl is CtorSyntax)) continue;
            var decl = (CtorSyntax)ctor.Decl;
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
            if (decl.Body != null)
            {
                _b.ReturnType = TypeSym.VoidType;
                var body = decl.Body.Block != null ? BlockBody(decl, decl.Body.Block, ParamsOf(ctor)) : ExpressionBody(decl, decl.Body.Arrow!, TypeSym.VoidType, ParamsOf(ctor));
                _c.Bodies.Of[ctor] = body;
                KeepFlow(decl, body, mark, "", true);
            }
            else RequireBody(decl, decl.Mods, ctor, t.Name);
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
        if (value != null) _b.DeclareLocal(value, acc);
        int mark = _c.Diags.Items.Count;
        if (acc.Body != null && acc.Body.Block != null)
        {
            body = BlockBody(acc, acc.Body.Block, Value(value));
            KeepFlow(acc, body, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Member != null ? _b.Member.Name + ".get" : "get") : "", true);
        }
        else if (acc.Body != null && acc.Body.Arrow != null)
        {
            body = ExpressionBody(acc, acc.Body.Arrow, ret, Value(value));
            KeepFlow(acc, body, mark, "", true);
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
        var e = p.Default!;
        while (e is ParenSyntax paren) e = paren.Inner;
        if (written.Const != null || e is DefaultSyntax || written.Type.IsError) return;
        if (e is NewSyntax made && written.Type.IsValueType && (made.Args == null || made.Args.Count == 0) && made.Init == null) return;
        _c.Error("CS1736", "Default parameter value for '" + p.Name + "' must be a compile-time constant", _b.File!, p.Default!);
    }

    private void DeclareParams(Syntax decl, Symbol m)
    {
        var written = WrittenParams(decl);
        if (written == null || m.Params == null) return;
        var locals = new List<LocalSym>();
        _c.Bodies.Params[m] = locals;
        for (int i = 0; i < written.Count; i++)
        {
            var p = written[i];
            var ls = new LocalSym(p.Name, m.Params[i].Type);
            locals.Add(ls);
            ls.IsParam = true;
            ls.IsOut = m.Params[i].IsOut;
            if (ls.IsOut)
            {
                // An out parameter is not assigned where the body starts, and the body assigns it before it returns
                BinderState.Track(ls);
                if (_b.Outs == null) _b.Outs = new List<LocalSym>();
                _b.Outs.Add(ls);
            }
            _b.Declare(p, ls);
            if (p.Default != null)
            {
                ValueBody(decl, p.Default, m.Params[i].Type, false, false, null);
                _c.Bodies.Defaults[m.Params[i]] = _valueBody!;
                CheckParameterDefault(p, _written);
            }
        }
    }

    /// <summary>method m の parameter p の default の値 (木の node)。引数を省いた呼び出しが、その場に書いた引数と同じに bind する。</summary>
    public BoundExpr ParameterDefault(Symbol? m, ParamSym p, int at)
    {
        var saveFixed = _b.Fixed;
        _b.Fixed = at;
        var saveType = _b.Type;
        var saveScope = _b.Scope;
        var saveFile = _b.File;
        var saveStatic = _b.Static;
        var saveMember = _b.Member;
        var saveLocals = _b.Locals;
        var saveLambda = _b.Lambda;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        var saveOuts = _b.Outs;
        var saveDepth = _b.Depth;
        var saveInit = _b.InstanceFieldInit;
        int mark = _c.Diags.Items.Count;
        if (m != null && m.Owner != null) EnterType(m.Owner, m, true);
        // The value is written in the declaration of the parameter, which may be in another file than the call
        _b.File = p.DefaultFile;
        _b.Outs = saveOuts;
        _b.InstanceFieldInit = false;
        _b.Quiet++;
        var value = _b.Exprs.Check(p.Default!, p.Type);
        _b.Quiet--;
        _c.Diags.Truncate(mark);
        // What the value has no node for is refused where it is written
        var given = _b.Val(value, p.Default!);
        _b.Type = saveType;
        _b.Scope = saveScope;
        _b.File = saveFile;
        _b.Static = saveStatic;
        _b.Member = saveMember;
        _b.Locals = saveLocals;
        _b.Lambda = saveLambda;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        _b.Depth = saveDepth;
        _b.InstanceFieldInit = saveInit;
        _b.Fixed = saveFixed;
        return given;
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
                var pt = p.Type != null ? _d.ResolveParamType(p.Type, _b.Scope!) : TypeSym.ErrorType;
                var ls = new LocalSym(p.Name, pt);
                ls.IsParam = true;
                _b.Declare(p, ls);
            }
        }
        var ret = _d.ResolveReturnType(fn.Return, _b.Scope!);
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
        return _c.Bodies.Params.TryGetValue(m, out locals) ? locals : null;
    }

    // The parameter of a set accessor as the parameters of its body (null: a get accessor)
    private static List<LocalSym>? Value(LocalSym? value)
    {
        if (value == null) return null;
        var r = new List<LocalSym>();
        r.Add(value);
        return r;
    }

    // The body of a method or an operator (decl), with the modifiers written on it and the name a diagnostic about a missing body shows
    private void BindMethodBody(Syntax decl, BodySyntax? written, int mods, Symbol m, TypeSym ret, string name)
    {
        int mark = _c.Diags.Items.Count;
        DeclareParams(decl, m);
        _b.ReturnType = ret;
        if (written != null && written.Block != null)
        {
            var body = BlockBody(decl, written.Block, ParamsOf(m));
            _c.Bodies.Of[m] = body;
            KeepFlow(decl, body, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_b.Type != null ? _b.Type.Name + "." : "") + m.Name : "", true);
        }
        else if (written != null && written.Arrow != null)
        {
            var body = ExpressionBody(decl, written.Arrow, ret, ParamsOf(m));
            _c.Bodies.Of[m] = body;
            KeepFlow(decl, body, mark, "", true);
        }
        else if (!_b.Type!.IsInterface) RequireBody(decl, mods, m, name);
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

    /// <summary>const の field f の値。</summary>
    public ConstValue? ConstOfField(Symbol f)
    {
        if (f.ConstState == 2) return f.ConstVal;
        if (f.ConstState == 1)
        {
            _c.Error("CS0110", "The evaluation of the constant value for '" + f.Name + "' involves a circular definition", f.DeclFile!, f.Decl!);
            f.ConstState = 2;
            return null;
        }
        f.ConstState = 1;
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
        if (f.Decl is VarDeclaratorSyntax decl && decl.Init != null)
        {
            var value = ValueBody(decl, decl.Init, f.Type, false, false, null);
            _c.Bodies.Initials[f] = _valueBody!;
            if (value.Const != null) f.ConstVal = value.Const;
            // Do not fold double constants (double is outside the subset and already reported at the type; decimal is a type error)
            else if (f.Type.Kind == TypeKind.Double || f.Type.IsError || !f.Type.CanBeConst) { }
            else _c.Error("CS0133", "The expression being assigned to '" + f.Name + "' must be constant", _b.File!, decl.Init);
        }
        f.ConstState = 2;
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
        return f.ConstVal;
    }
}
