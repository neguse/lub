using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Kinds of name and member references (Info of Name / Member)
public static class RefKind
{
    public const int None = 0;
    public const int Local = 1;
    public const int Field = 2;
    public const int Property = 3;
    public const int MethodGroup = 4;
    public const int Type = 5;
    public const int Namespace = 6;
    public const int EnumMember = 7;
    public const int Error = 8;
}

// Kinds of calls (Info of Call)
public static class CallKind
{
    public const int Method = 1;
    public const int Builtin = 2;
    public const int Delegate = 3;
    public const int Extension = 4;
    public const int Nameof = 5;
}

// Kinds of new (Info of New)
public static class NewKind
{
    public const int Class = 1;
    public const int List = 2;
    public const int ListCopy = 3;
    public const int Dict = 4;
    public const int HashSet = 5;
    public const int Queue = 6;
    public const int Utf8Bytes = 7;
    public const int Struct = 8;
    public const int Random = 9;
    public const int TypeParam = 10;
}

// Kinds of conversions (Info of Conv)
public static class ConvKind
{
    public const int Identity = 0;
    public const int IntToFloat = 1;
    public const int FloatToInt = 2;
    public const int IntToChar = 3;
    public const int CastClass = 4;
    public const int CastInterface = 5;
    public const int NullableValue = 6;
    public const int Unbox = 7;
    public const int MethodGroup = 8;
    public const int UnboxFloat = 9;
    public const int UnboxBool = 10;
    public const int UnboxString = 11;
    // int? → float? (null stays null)
    public const int NullableIntToFloat = 12;
}

// Kinds of foreach (Info of Foreach)
public static class ForeachKind
{
    public const int List = 1;
    public const int Array = 2;
    public const int Dict = 3;
    public const int HashSet = 4;
    public const int Queue = 5;
    public const int Runes = 6;
    public const int ListView = 7;
}

sealed class LocalScope
{
    public Dictionary<string, LocalSym> Vars = new Dictionary<string, LocalSym>();
    // The declarations of this scope and of its closed nested scopes that have not clashed with another one, as their nodes by name.
    // A local's scope is its whole block, so a later declaration in this scope still clashes with those of the nested scopes
    public Dictionary<string, List<Node>> Unclashed = new Dictionary<string, List<Node>>();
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
sealed class LambdaFrame
{
    public TypeSym? Ret;
    public List<Node> Returns = new List<Node>();
    public bool Infer;
    // This lambda or an enclosing one is static, so this is not available
    public bool Static;
}

// Where a break or continue being bound can jump
enum JumpTarget
{
    // No enclosing statement to jump to (CS0139). A local function body starts with none: it does not see the statements around it
    None,
    // An enclosing statement of the same function body
    Here,
    // Only a statement around an enclosing lambda, which control cannot leave (CS1632)
    OutsideLambda,
}

// A body the binder bound with no error, kept until everything is bound: the builder reads what the binding of other members writes
// (the default value of a parameter a call omits)
public sealed class BoundBody
{
    // What the builder looks through for the writes of a local (BoundBuilder)
    public Node Member;
    // The statements of the body, or the one expression that is it
    public List<Node>? Statements;
    public Node? Expression;
    // For an expression: whether the body gives its value (false: the expression is a statement)
    public bool Returns;
    // For an expression that is not in a body (an initial value): the type of where the value goes
    public TypeSym? Place;
    // For statements that give a value: the name CS0161 shows for the body ("" for a body that gives none)
    public string Giving = "";
    // The out parameters of the member (null: none): the body assigns each before it returns
    public List<LocalSym>? Outs;

    public BoundBody(Node member)
    {
        Member = member;
    }
}

public sealed class Binder
{
    // The Specializer binds closed copies of bodies that were checked as written: it binds without the checks
    public bool Checks = true;
    private readonly List<BoundBody> _bodies = new List<BoundBody>();
    // The out parameters of the member being bound (null: none)
    private List<LocalSym>? _outs;
    private readonly Compilation _c;
    private readonly Declarer _d;
    private TypeDeclSym? _type;
    private TypeScope? _scope;
    private bool _static;
    private bool _inInitAccessor;
    private bool _inReadonlyAccessor;

    // Whether inside an instance field / auto property initializer (instance members and this cannot be used)
    private bool _instanceFieldInit;
    // Whether inside unchecked(...) (no CS0220 for overflow in constant expressions)
    private bool _unchecked;
    private Symbol? _member;
    private LocalScope? _locals;
    private TypeSym _returnType = TypeSym.VoidType;
    private LambdaFrame? _lambda;
    // Binding the argument of nameof, which reads only names: it captures no local and does not use this
    private bool _nameof;
    private int _depth;
    // Where a break (the innermost enclosing loop or switch) and a continue (the innermost enclosing loop) jump
    private JumpTarget _breakTarget;
    private JumpTarget _continueTarget;

    public Binder(Compilation c, Declarer d)
    {
        _c = c;
        _d = d;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    private void Unsupported(string what, Node at) => _c.Error("TCS1001", "unsupported syntax: " + what, at);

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
        foreach (var unit in _c.Units)
        {
            if (unit.List2 != null) BindTopLevel(unit);
        }
        // Parameter default values and field initializers of --ref declarations (the C backend uses them for host declarations). These files contain only declarations, so errors are not reported
        foreach (var t in _c.Types)
        {
            if (t.IsRef && !t.IsEnum) BindRefDefaults(t);
        }
        CheckFlow();
        CheckProgram();
    }

    // ---- Flow ----

    // The flow analysis (Flow.cs) of every body that has a bound tree: one the binder reported no C# error in, and that the builder builds.
    // A body without one has an error already (the binder's, or the unsupported syntax the compile reports for what the builder refuses), and gets its flow diagnostics when that is fixed.
    // An error of the subset (TCS) leaves the body bound as C# binds it, and some of them stop only some backends: such a body is checked
    private void CheckFlow()
    {
        var flow = new Flow(_c.Diags);
        foreach (var body in _bodies)
        {
            var builder = new BoundBuilder(body.Member);
            BoundBlock? bound = null;
            if (body.Expression == null) bound = builder.Body(body.Statements);
            else if (body.Place == null) bound = builder.ExpressionBody(body.Expression, body.Returns);
            else
            {
                var value = builder.Value(body.Expression, body.Place);
                if (value != null)
                {
                    var stats = new List<BoundStat>();
                    stats.Add(new BoundReturn(value, value.Origin));
                    bound = new BoundBlock(stats);
                }
            }
            if (bound == null) continue;
            flow.Body(bound, body.Outs);
            if (!flow.EndReachable) continue;
            if (body.Giving != "") Error("CS0161", "'" + body.Giving + "': not all code paths return a value", body.Member);
            if (body.Outs != null)
            {
                foreach (var o in body.Outs)
                {
                    if (!flow.AssignedAtEnd(o)) Error("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", body.Member);
                }
            }
        }
        _bodies.Clear();
    }

    // A local that is not assigned where it is declared (no initializer, the variable of a pattern, `out var`) is tracked by the flow analysis (Flow).
    // A struct or a tuple can be assigned member by member, so it is not tracked
    private static void Track(LocalSym l)
    {
        var t = l.Type;
        if (!(t.Decl != null && t.Decl.IsStruct) && t.Kind != TypeKind.Tuple && t.Kind != TypeKind.KeyValuePair) l.Tracked = true;
    }

    // The local a declaration declares. The body of a lambda is bound more than once (once to try a delegate type, and again for the one chosen),
    // and a name bound the first time is not always bound again (a member access keeps a receiver that is bound): the declaration keeps the symbol
    // it made first, so that every name that refers to the local has the same one
    private static LocalSym LocalOf(Node declaration, string name, TypeSym type)
    {
        var l = declaration.Local;
        if (l == null) return new LocalSym(name, type);
        l.Type = type;
        l.IsConst = false;
        l.ConstVal = null;
        l.Tracked = false;
        return l;
    }

    // Whether the body being bound gets its flow checked
    private bool FlowChecked(int mark) => Checks && BoundAsCSharp(mark);

    // Whether no C# error was reported since `mark` (the number of diagnostics before the body was bound): the body is bound as C# binds it
    private bool BoundAsCSharp(int mark)
    {
        var items = _c.Diags.Items;
        for (int i = mark; i < items.Count; i++)
        {
            if (items[i].IsError && items[i].Code.StartsWith("CS")) return false;
        }
        return true;
    }

    // giving is the name of a body that gives a value, as CS0161 shows it ("" for a body that gives none): control must not reach its end
    private void CheckStatements(Node member, List<Node>? statements, int mark, string giving)
    {
        if (!FlowChecked(mark)) return;
        var body = new BoundBody(member);
        body.Statements = statements;
        body.Giving = giving;
        body.Outs = _outs;
        _bodies.Add(body);
    }

    // Whether control reaches the end of the block body of a lambda (mark: the number of diagnostics before it was bound).
    // A body with no bound tree (see CheckFlow) counts as one whose end is reached
    private bool EndReachable(Node block, int mark)
    {
        if (!BoundAsCSharp(mark)) return true;
        var bound = new BoundBuilder(null).Body(block.List);
        if (bound == null) return true;
        // What the flow reports is dropped here: the body is checked as part of the body it is in
        var flow = new Flow(new Diagnostics());
        flow.Body(bound, null);
        return flow.EndReachable;
    }

    private void CheckExpression(Node member, Node expression, bool returns, int mark)
    {
        if (!FlowChecked(mark)) return;
        var body = new BoundBody(member);
        body.Expression = expression;
        body.Returns = returns;
        body.Outs = _outs;
        _bodies.Add(body);
    }

    private void CheckInitializer(Node member, Node expression, TypeSym place, int mark)
    {
        if (!FlowChecked(mark)) return;
        var body = new BoundBody(member);
        body.Expression = expression;
        body.Place = place;
        _bodies.Add(body);
    }

    private void BindRefDefaults(TypeDeclSym t)
    {
        int mark = _c.Diags.Items.Count;
        foreach (var m in t.Members)
        {
            var decl = m.Decl;
            if (decl == null) continue;
            EnterType(t, m, true);
            if ((m.Kind == SymKind.Method || m.Kind == SymKind.Ctor) && decl.List != null && m.Params != null)
            {
                for (int i = 0; i < decl.List.Count && i < m.Params.Count; i++)
                {
                    var p = decl.List[i];
                    if (p.B != null && p.B.Type == null)
                    {
                        p.B = BindValue(p.B, m.Params[i].Type);
                        m.Params[i].Default = p.B;
                    }
                }
            }
            else if (m.Kind == SymKind.Field && decl.Kind == NodeKind.VarDeclarator && decl.A != null && decl.A.Type == null)
                decl.A = BindValue(decl.A, m.Type);
        }
        _c.Diags.Truncate(mark);
    }

    // The top-level statements are the body of the one entry point, so only one compilation unit may have them.
    // Like C#, each unit that has them is reported at its first statement: none of them takes precedence over the others
    private void CheckOneTopLevelUnit()
    {
        var units = new List<Node>();
        foreach (var unit in _c.Units)
        {
            if (unit.List2 != null && unit.List2.Count > 0) units.Add(unit);
        }
        if (units.Count < 2) return;
        foreach (var unit in units) Error("CS8802", "Only one compilation unit can have top-level statements.", unit.List2![0]);
    }

    // Top-level statements (in a static context, outside any type)
    private void BindTopLevel(Node unit)
    {
        var usings = new List<string>();
        if (unit.List != null)
        {
            foreach (var n in unit.List)
            {
                if (n.Kind == NodeKind.Using && n.D == null) usings.Add(n.Text);
            }
        }
        foreach (var g in _d.GlobalUsings)
        {
            if (!usings.Contains(g)) usings.Add(g);
        }
        _type = null;
        _scope = new TypeScope(unit.File, "", usings);
        _scope.UsingLevels = new List<string>();
        foreach (var u in usings) _scope.UsingLevels.Add("");
        _scope.Aliases = _d.CollectAliases(unit, null);
        _member = null;
        _static = true;
        _locals = new LocalScope(null);
        _outs = null;
        _lambda = null;
        _depth = 0;
        _breakTarget = JumpTarget.None;
        _continueTarget = JumpTarget.None;
        // If a top-level return returns a value, the entry point returns int (C# rule)
        _returnType = HasValueReturn(unit.List2!) ? TypeSym.IntType : TypeSym.VoidType;
        // The export reads the return type of the entry point from the unit
        unit.Type = _returnType;
        int mark = _c.Diags.Items.Count;
        foreach (var st in unit.List2!) BindStatement(st);
        CheckStatements(unit, unit.List2, mark, "");
    }

    // Whether there is a return with a value anywhere in the statement list (excluding inside lambdas)
    private static bool HasValueReturn(List<Node> stmts)
    {
        foreach (var st in stmts)
        {
            if (HasValueReturnIn(st)) return true;
        }
        return false;
    }

    private static bool HasValueReturnIn(Node? n)
    {
        if (n == null || n.Kind == NodeKind.Lambda) return false;
        if (n.Kind == NodeKind.Return) return n.A != null;
        if (HasValueReturnIn(n.A) || HasValueReturnIn(n.B) || HasValueReturnIn(n.C) || HasValueReturnIn(n.D)) return true;
        if (n.List != null && HasValueReturn(n.List)) return true;
        if (n.List2 != null && HasValueReturn(n.List2)) return true;
        return n.List3 != null && HasValueReturn(n.List3);
    }

    private void EnterType(TypeDeclSym t, Symbol? member, bool isStatic)
    {
        _type = t;
        _scope = _d.ScopeOf(t);
        _member = member;
        _static = isStatic;
        _locals = new LocalScope(null);
        _outs = null;
        _lambda = null;
        _depth = 0;
        _breakTarget = JumpTarget.None;
        _continueTarget = JumpTarget.None;
        if (member != null && member.TypeParams != null)
        {
            List<bool>? flags = null;
            if (member.Decl != null && member.Decl.List2 != null)
            {
                flags = new List<bool>();
                foreach (var tpn in member.Decl.List2) flags.Add((tpn.Value & 2) != 0);
            }
            _scope = _scope.WithMethodTypeParams(member.TypeParams, flags);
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

    // Determine the value of m, whose previous member is prev (null for the first member)
    private void EnsureEnumValue(Symbol m, Symbol? prev)
    {
        if (m.ConstVal != null) return;
        var em = m.Decl!;
        if (em.A != null)
        {
            m.ConstState = 1;
            em.A = BindValue(em.A, m.Owner!.EnumBase!);
            if (em.A.HasConst && em.A.Const!.Kind == ConstKind.Int)
            {
                m.ConstVal = ConstValue.OfInt(em.A.Const.I);
            }
            else
            {
                Error("CS0133", "The expression being assigned to '" + m.Name + "' must be constant", em);
                m.ConstVal = ConstValue.OfInt(0);
            }
        }
        else if (prev == null) m.ConstVal = ConstValue.OfInt(0);
        else if (IsLargestOf(m.Owner!.EnumBase!, prev.ConstVal!.I))
        {
            Error("CS0543", "'" + m.Owner.Name + "." + m.Name + "': the enumerator value is too large to fit in its type", em);
            m.ConstVal = ConstValue.OfInt(0);
        }
        else m.ConstVal = ConstValue.OfInt(prev.ConstVal.I + 1);
        m.ConstState = 2;
    }

    // Whether v is the largest value of the integral type t, so that v + 1 does not fit in t. A uint keeps its 32 bits in the int
    private static bool IsLargestOf(TypeSym t, int v)
    {
        if (IlTypes.IntegerBits(t) < 32) return IlTypes.WrapInteger(t, v + 1) != v + 1;
        return v == (IlTypes.IsUnsignedInteger(t) ? -1 : int.MaxValue);
    }

    // Value of an enum member (it depends on the previous member's value, so values are determined in order from the start of the enum)
    private ConstValue EnumValue(Symbol m)
    {
        if (m.ConstVal != null) return m.ConstVal;
        var saveType = _type;
        var saveScope = _scope;
        var saveStatic = _static;
        var saveMember = _member;
        var saveLocals = _locals;
        var saveLambda = _lambda;
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        Symbol? prev = null;
        _type = m.Owner;
        _scope = _d.ScopeOf(m.Owner!);
        _locals = new LocalScope(null);
        _lambda = null;
        _breakTarget = JumpTarget.None;
        _continueTarget = JumpTarget.None;
        foreach (var o in m.Owner!.Members)
        {
            if (o.Kind != SymKind.EnumMember) continue;
            if (o.ConstState == 1 && o.ConstVal == null)
            {
                Error("CS0110", "The evaluation of the constant value for '" + o.Name + "' involves a circular definition", o.Decl!);
                o.ConstVal = ConstValue.OfInt(0);
            }
            EnsureEnumValue(o, prev);
            prev = o;
            if (o == m) break;
        }
        _type = saveType;
        _scope = saveScope;
        _static = saveStatic;
        _member = saveMember;
        _locals = saveLocals;
        _lambda = saveLambda;
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
        return m.ConstVal!;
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
                    if (decl.A != null && !m.IsConst)
                    {
                        EnterType(t, m, m.IsStatic);
                        _instanceFieldInit = !m.IsStatic && !t.IsRecord;
                        decl.A = BindInitializer(decl.A, m.Type);
                        _instanceFieldInit = false;
                        CheckInitializer(decl, decl.A, m.Type, mark);
                    }
                    else if (m.IsConst) ConstOfField(m);
                    break;
                case SymKind.Property:
                    if (decl.Kind != NodeKind.Property) break;
                    EnterType(t, m, m.IsStatic);
                    if (decl.B != null) BindAccessor(decl.B, m.Type, null);
                    if (decl.C != null)
                    {
                        var value = new LocalSym("value", m.Type);
                        value.IsParam = true;
                        BindAccessor(decl.C, TypeSym.VoidType, value);
                    }
                    if (decl.D != null)
                    {
                        EnterType(t, m, m.IsStatic);
                        _instanceFieldInit = !m.IsStatic && !t.IsRecord;
                        mark = _c.Diags.Items.Count;
                        decl.D = BindInitializer(decl.D, m.Type);
                        _instanceFieldInit = false;
                        CheckInitializer(decl, decl.D, m.Type, mark);
                    }
                    break;
                case SymKind.Method:
                    EnterType(t, m, m.IsStatic);
                    BindMethodBody(decl, m, m.Type);
                    break;
            }
        }
        if (t.RecordParams != null && t.Decl.A != null)
        {
            // Default values of record positional parameters
            EnterType(t, null, true);
            for (int i = 0; i < t.RecordParams.Count; i++)
            {
                var pn = t.Decl.A.Item(i);
                if (pn.B != null)
                {
                    // The default value of a positional parameter is bound without the checks
                    _quiet++;
                    pn.B = BindValue(pn.B, t.RecordParams[i].Type);
                    _quiet--;
                    CheckParameterDefault(pn);
                    t.RecordParams[i].Default = pn.B;
                }
            }
        }
        foreach (var ctor in t.Ctors)
        {
            var decl = ctor.Decl!;
            if (decl.Kind != NodeKind.Ctor) continue;
            EnterType(t, ctor, false);
            int mark = _c.Diags.Items.Count;
            DeclareParams(decl, ctor);
            if (decl.D != null)
            {
                if (decl.D.Text == "base") Unsupported("BaseConstructorInitializer", decl.D);
                else
                {
                    var target = ResolveCall(t.Ctors, decl.D, null, decl.D);
                    decl.D.Sym = target;
                }
            }
            if (decl.B != null)
            {
                _returnType = TypeSym.VoidType;
                BindBlock(decl.B);
                CheckStatements(decl, decl.B.List, mark, "");
            }
            else if (decl.C != null)
            {
                _returnType = TypeSym.VoidType;
                decl.C = BindExprStatementExpr(decl.C);
                CheckExpression(decl, decl.C, false, mark);
            }
            else RequireBody(decl, ctor, t.Name);
        }
    }

    private Node BindInitializer(Node init, TypeSym type)
    {
        if (init.Kind == NodeKind.ArrayInit) return BindArrayInit(init, type);
        return BindValue(init, type);
    }

    private void BindAccessor(Node acc, TypeSym ret, LocalSym? value)
    {
        _returnType = ret;
        // Inside an init accessor, as in a constructor, readonly fields and init properties can be assigned
        _inInitAccessor = acc.Text == "init";
        _inReadonlyAccessor = acc.Has(Mods.Readonly);
        PushScope();
        if (value != null) DeclareLocal(value, acc);
        int mark = _c.Diags.Items.Count;
        if (acc.A != null)
        {
            BindBlock(acc.A);
            CheckStatements(acc, acc.A.List, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_member != null ? _member.Name + ".get" : "get") : "");
        }
        else if (acc.B != null)
        {
            if (ret.Kind == TypeKind.Void) acc.B = BindExprStatementExpr(acc.B);
            else acc.B = BindValue(acc.B, ret);
            CheckExpression(acc, acc.B, ret.Kind != TypeKind.Void, mark);
        }
        PopScope();
        _inInitAccessor = false;
        _inReadonlyAccessor = false;
    }

    // The file has `using TinySystem;` and does not have `using System;`
    private bool UsesTinySystemOnly(SourceFile file)
    {
        if (file.Id < 0 || file.Id >= _c.Units.Count) return false;
        int u = UsingFlags(_c.Units[file.Id]);
        return (u & 1) != 0 && (u & 2) == 0;
    }

    private static int UsingFlags(Node container)
    {
        int r = 0;
        if (container.List == null) return r;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Using)
            {
                if (n.Text == "TinySystem") r = r | 1;
                if (n.Text == "System") r = r | 2;
            }
            else if (n.Kind == NodeKind.Namespace) r = r | UsingFlags(n);
        }
        return r;
    }

    // A parameter default is evaluated by each call that omits the argument, so C# allows only values with no effects:
    // a constant, default / default(T), or new S() of a value type with no arguments (CS1736)
    private void CheckParameterDefault(Node p)
    {
        var e = p.B!;
        while (e.Kind == NodeKind.Conv || e.Kind == NodeKind.Paren) e = e.A!;
        if (e.HasConst || e.Kind == NodeKind.DefaultLit || e.Type != null && e.Type.IsError) return;
        if (e.Kind == NodeKind.New && e.Type != null && e.Type.IsValueType && (e.List == null || e.List.Count == 0) && e.B == null) return;
        Error("CS1736", "Default parameter value for '" + p.Text + "' must be a compile-time constant", p.B!);
    }

    private void DeclareParams(Node decl, Symbol m)
    {
        if (decl.List == null || m.Params == null) return;
        for (int i = 0; i < decl.List.Count; i++)
        {
            var p = decl.List[i];
            var ls = new LocalSym(p.Text, m.Params[i].Type);
            ls.IsParam = true;
            ls.IsOut = m.Params[i].IsOut;
            if (ls.IsOut)
            {
                // An out parameter is not assigned where the body starts, and the body assigns it before it returns
                Track(ls);
                if (_outs == null) _outs = new List<LocalSym>();
                _outs.Add(ls);
            }
            p.Local = ls;
            DeclareLocal(ls, p);
            if (p.B != null)
            {
                p.B = BindValue(p.B, m.Params[i].Type);
                CheckParameterDefault(p);
                // A call that omits the argument builds this value: it has the conversion to the type of the parameter
                m.Params[i].Default = p.B;
            }
        }
    }

    // Body of a local function outside the subset. Bound only to report the API and syntax diagnostics inside it
    private void BindUnsupportedLocalFunction(Node fn)
    {
        var saveLocals = _locals;
        var saveReturn = _returnType;
        var saveScope = _scope;
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        _locals = new LocalScope(_locals);
        // Names inside a local function can hide outer locals, as in lambdas (C# 8)
        _locals.IsLambda = true;
        _breakTarget = JumpTarget.None;
        _continueTarget = JumpTarget.None;
        if (fn.List2 != null && _scope != null)
        {
            var tps = new List<string>();
            if (_scope.MethodTypeParams != null)
            {
                foreach (var t in _scope.MethodTypeParams) tps.Add(t);
            }
            foreach (var tp in fn.List2) tps.Add(tp.Text);
            _scope = _scope.WithMethodTypeParams(tps);
        }
        if (fn.List != null)
        {
            foreach (var p in fn.List)
            {
                var pt = p.A != null ? _d.ResolveParamType(p.A, _scope!) : TypeSym.ErrorType;
                var ls = new LocalSym(p.Text, pt);
                ls.IsParam = true;
                p.Local = ls;
                DeclareLocal(ls, p);
            }
        }
        var ret = fn.A != null ? _d.ResolveReturnType(fn.A, _scope!) : TypeSym.VoidType;
        _returnType = ret;
        if (fn.B != null) BindBlock(fn.B);
        else if (fn.C != null)
        {
            if (ret.Kind == TypeKind.Void) fn.C = BindExprStatementExpr(fn.C);
            else fn.C = BindValue(fn.C, ret);
        }
        _locals = saveLocals;
        _returnType = saveReturn;
        _scope = saveScope;
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
    }

    private void BindMethodBody(Node decl, Symbol m, TypeSym ret)
    {
        int mark = _c.Diags.Items.Count;
        DeclareParams(decl, m);
        _returnType = ret;
        if (decl.B != null)
        {
            BindBlock(decl.B);
            CheckStatements(decl, decl.B.List, mark, ret.Kind != TypeKind.Void && !ret.IsError ? (_type != null ? _type.Name + "." : "") + m.Name : "");
        }
        else if (decl.C != null)
        {
            if (ret.Kind == TypeKind.Void) decl.C = BindExprStatementExpr(decl.C);
            else decl.C = BindValue(decl.C, ret);
            CheckExpression(decl, decl.C, ret.Kind != TypeKind.Void, mark);
        }
        else if (!_type!.IsInterface) RequireBody(decl, m, decl.Kind == NodeKind.OperatorDecl ? "operator " + decl.Text : m.Name);
    }

    // A method, operator or constructor of a class or struct declares a body unless it is abstract, extern or partial (CS0501).
    // abstract and partial are outside the subset and reported as such; an interface method and a --ref host declaration need no body
    private void RequireBody(Node decl, Symbol m, string name)
    {
        if (decl.Has(Mods.Abstract) || decl.Has(Mods.Extern) || decl.Has(Mods.Partial)) return;
        var types = new List<string>();
        if (m.Params != null)
        {
            foreach (var p in m.Params) types.Add(p.Type.Display());
        }
        Error("CS0501", "'" + _type!.Name + "." + name + "(" + string.Join(", ", types) + ")' must declare a body because it is not marked abstract, extern, or partial", decl);
    }

    // Value of a const field
    private ConstValue? ConstOfField(Symbol f)
    {
        if (f.ConstState == 2) return f.ConstVal;
        if (f.ConstState == 1)
        {
            Error("CS0110", "The evaluation of the constant value for '" + f.Name + "' involves a circular definition", f.Decl!);
            f.ConstState = 2;
            return null;
        }
        f.ConstState = 1;
        var saveType = _type;
        var saveScope = _scope;
        var saveStatic = _static;
        var saveMember = _member;
        var saveLocals = _locals;
        var saveLambda = _lambda;
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        EnterType(f.Owner!, f, true);
        var decl = f.Decl!;
        if (decl.A != null)
        {
            decl.A = BindValue(decl.A, f.Type);
            if (decl.A.HasConst) f.ConstVal = decl.A.Const;
            // Do not fold double constants (double is outside the subset and already reported at the type; decimal is a type error)
            else if (f.Type.Kind == TypeKind.Double || f.Type.IsError || !f.Type.CanBeConst) { }
            else Error("CS0133", "The expression being assigned to '" + f.Name + "' must be constant", decl.A);
        }
        f.ConstState = 2;
        _type = saveType;
        _scope = saveScope;
        _static = saveStatic;
        _member = saveMember;
        _locals = saveLocals;
        _lambda = saveLambda;
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
        return f.ConstVal;
    }

    // ---- Local variable scopes ----

    private void PushScope()
    {
        _locals = new LocalScope(_locals);
    }

    private void PopScope()
    {
        var closed = _locals!;
        _locals = closed.Parent;
        // Names inside a lambda may hide the locals outside it (C# 8), so its declarations clash with nothing outside it
        if (closed.IsLambda || _locals == null) return;
        foreach (var kv in closed.Unclashed)
        {
            if (_locals.Unclashed.TryGetValue(kv.Key, out var into))
            {
                foreach (var at in kv.Value) into.Add(at);
            }
            else _locals.Unclashed[kv.Key] = kv.Value;
        }
    }

    private void DeclareLocal(LocalSym l, Node at)
    {
        if (Checking(at)) CheckDoubleLocal(l, at);
        if (l.Name == "_") return;
        CheckClash(l.Name, at);
        // Avoid names IL refers to by their bare name (LocalNames.IsReserved) and global type names (IL refers to types by name).
        // A renamed name must not collide with other identifiers in the file
        string ln = l.Name;
        if (LocalNames.IsReserved(ln) || _c.TypeIlNames.Contains(ln))
        {
            ln = ln + "_";
            while (LocalNames.IsReserved(ln) || _c.TypeIlNames.Contains(ln) || at.File.Identifiers.Contains(ln)) ln = ln + "_";
        }
        l.IlName = ln;
        l.Depth = _depth;
        _locals!.Vars[l.Name] = l;
    }

    // A declaration clashes with the nearest declaration of the same name in a scope that contains it, whichever comes first (CS0128 / CS0136).
    // The check stops after the scope of a lambda's own parameters, which its body is nested in, and each declaration is reported once
    private void CheckClash(string name, Node at)
    {
        var s = _locals;
        while (s != null)
        {
            if (s.Vars.ContainsKey(name))
            {
                if (s == _locals) Error("CS0128", "A local variable or function named '" + name + "' is already defined in this scope", at);
                else EnclosingNameError(name, at);
                return;
            }
            if (s.IsLambda) break;
            s = s.Parent;
        }
        // The current scope has no earlier declaration of the name, so the ones recorded under it are in closed nested scopes
        if (_locals!.Unclashed.TryGetValue(name, out var nested))
        {
            foreach (var n in nested) EnclosingNameError(name, n);
            nested.Clear();
        }
        else
        {
            nested = new List<Node>();
            _locals.Unclashed[name] = nested;
        }
        nested.Add(at);
    }

    private void EnclosingNameError(string name, Node at) => Error("CS0136", "A local or parameter named '" + name + "' cannot be declared in this scope because that name is used in an enclosing local scope to define a local or parameter", at);

    // The local named name, seen from the current scope. A lambda that uses a local of an enclosing scope captures it.
    // An out parameter is the caller's variable, which a lambda may outlive, so a lambda cannot use it (CS1628, reported at `at`)
    // A static lambda captures nothing, so it cannot use an outer local or parameter other than a constant (CS8820)
    // nameof reads only the name, so a lookup inside it captures nothing
    private LocalSym? LookupLocal(string name, Node? at)
    {
        var s = _locals;
        bool crossedLambda = false;
        bool crossedStatic = false;
        while (s != null)
        {
            if (s.Vars.TryGetValue(name, out var l))
            {
                if (crossedLambda && !_nameof)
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

    // ---- Statements ----

    private void BindBlock(Node b)
    {
        PushScope();
        if (b.List != null) BindStatements(b.List);
        PopScope();
    }

    private void BindStatements(List<Node> stmts)
    {
        foreach (var st in stmts) BindStatement(st);
    }

    private void BindEmbedded(Node s)
    {
        // An embedded statement has its own scope
        if (s.Kind == NodeKind.Block)
        {
            BindBlock(s);
            return;
        }
        PushScope();
        BindStatement(s);
        PopScope();
    }

    private void BindStatement(Node s)
    {
        switch (s.Kind)
        {
            case NodeKind.Block:
                BindBlock(s);
                return;
            case NodeKind.Empty:
                break;
            case NodeKind.Unsupported:
                if (s.A != null && s.A.Kind == NodeKind.Method) BindUnsupportedLocalFunction(s.A);
                break;
            case NodeKind.LocalDecl:
                BindLocalDecl(s);
                break;
            case NodeKind.DeconstructDecl:
                BindDeconstructDecl(s);
                break;
            case NodeKind.DeconstructAssign:
                BindDeconstructAssign(s, s.A!);
                break;
            case NodeKind.ExprStmt:
                s.A = BindExprStatementExpr(s.A!);
                break;
            case NodeKind.If:
                s.A = BindCondition(s.A!);
                BindEmbedded(s.B!);
                if (s.C != null) BindEmbedded(s.C);
                break;
            case NodeKind.While:
                {
                    var saveBreak = _breakTarget;
                    var saveContinue = _continueTarget;
                    _breakTarget = JumpTarget.Here;
                    _continueTarget = JumpTarget.Here;
                    PushScope();
                    s.A = BindCondition(s.A!);
                    _depth++;
                    BindEmbedded(s.B!);
                    _depth--;
                    PopScope();
                    _breakTarget = saveBreak;
                    _continueTarget = saveContinue;
                    break;
                }
            case NodeKind.DoWhile:
                {
                    var saveBreak = _breakTarget;
                    var saveContinue = _continueTarget;
                    _breakTarget = JumpTarget.Here;
                    _continueTarget = JumpTarget.Here;
                    // The body is nested in the scope of the condition's variables, as in while
                    PushScope();
                    _depth++;
                    BindEmbedded(s.B!);
                    _depth--;
                    s.A = BindCondition(s.A!);
                    PopScope();
                    _breakTarget = saveBreak;
                    _continueTarget = saveContinue;
                    break;
                }
            case NodeKind.For:
                BindFor(s);
                break;
            case NodeKind.Foreach:
                BindForeach(s);
                break;
            case NodeKind.Break:
                CheckJumpTarget(_breakTarget, s);
                break;
            case NodeKind.Continue:
                CheckJumpTarget(_continueTarget, s);
                break;
            case NodeKind.Return:
                BindReturn(s);
                break;
            case NodeKind.Switch:
                BindSwitch(s);
                break;
            default:
                Error("CS1002", "Unexpected statement", s);
                break;
        }
    }

    private Node BindCondition(Node e) => BindValue(e, TypeSym.BoolType);

    private void CheckJumpTarget(JumpTarget target, Node s)
    {
        if (target == JumpTarget.None) Error("CS0139", "No enclosing loop out of which to break or continue", s);
        else if (target == JumpTarget.OutsideLambda) Error("CS1632", "Control cannot leave the body of an anonymous method or lambda expression", s);
    }

    private void BindReturn(Node s)
    {
        if (_lambda != null)
        {
            if (_lambda.Infer)
            {
                if (s.A != null) BindExpr(s.A, null);
                _lambda.Returns.Add(s);
                return;
            }
            if (s.A == null) return;
            if (_lambda.Ret == null || _lambda.Ret.Kind == TypeKind.Void)
            {
                s.A = BindExprStatementExpr(s.A);
                return;
            }
            s.A = BindValue(s.A, _lambda.Ret);
            return;
        }
        if (s.A == null)
        {
            if (_returnType.Kind != TypeKind.Void) Error("CS0126", "An object of a type convertible to '" + _returnType.Display() + "' is required", s);
            return;
        }
        if (_returnType.Kind == TypeKind.Void)
        {
            Error("CS0127", "Since the method returns void, a return keyword must not be followed by an object expression", s);
            BindExpr(s.A, null);
            return;
        }
        s.A = BindValue(s.A, _returnType);
    }

    private void BindLocalDecl(Node s)
    {
        bool isVar = s.A!.Kind == NodeKind.TypeName && s.A.Text == "var" && s.A.List == null && s.A.A == null && _d.LookupTypeByName("var", 0, _scope!) == null;
        TypeSym? declared = isVar ? null : _d.ResolveType(s.A, _scope!);
        if (s.Has(Mods.Const) && isVar) Error("CS0822", "Implicitly-typed variables cannot be constant", s.A);
        else if (s.Has(Mods.Const) && declared != null && !declared.CanBeConst)
            Error("CS0283", "The type '" + declared.Display() + "' cannot be declared const", s.A);
        foreach (var v in s.List!)
        {
            int mark = _found.Count;
            TypeSym t;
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
                    BindExpr(v.A, null);
                    t = v.A.Type!;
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
                if (v.A != null) v.A = BindInitializer(v.A, t);
            }
            var l = LocalOf(v, v.Text, t);
            if (s.Has(Mods.Const))
            {
                l.IsConst = true;
                if (v.A == null) Error("CS0145", "A const field requires a value to be provided", v);
                else if (v.A.HasConst) l.ConstVal = v.A.Const;
                else if (t.Kind != TypeKind.Double && !t.IsError && t.CanBeConst) Error("CS0133", "The expression being assigned to '" + v.Text + "' must be constant", v);
            }
            if (v.A == null && !l.IsConst) Track(l);
            v.Local = l;
            // The declarator is written before its initializer
            _declMark = mark;
            DeclareLocal(l, v);
            _declMark = -1;
        }
    }



    // var (a, b) = expr: split into the record's positional parameters
    private void BindDeconstructDecl(Node s)
    {
        BindExpr(s.A!, null);
        var t = TupleViewOf(s.A!.Type!);
        if (t.Kind == TypeKind.Tuple)
        {
            if (t.Args!.Count != s.Count) Error("CS8132", "Cannot deconstruct a tuple of '" + t.Args.Count + "' elements into '" + s.Count + "' variables", s);
            for (int i = 0; i < s.Count; i++)
            {
                var nm = s.Item(i);
                var lt = i < t.Args.Count ? t.Args[i] : TypeSym.ErrorType;
                var l = LocalOf(nm, nm.Text, lt);
                nm.Local = l;
                nm.Sym = TupleElement(t, "Item" + (i + 1));
                DeclareLocal(l, nm);
            }
            return;
        }
        List<ParamSym>? ps = t.Decl != null ? t.Decl.RecordParams : null;
        if (ps == null)
        {
            if (!t.IsError) Unsupported("deconstruction of " + t.Display(), s);
            ps = new List<ParamSym>();
        }
        if (ps.Count != s.Count && !t.IsError)
            Error("CS8130", "Cannot deconstruct a record of " + ps.Count + " elements into " + s.Count + " variables", s);
        for (int i = 0; i < s.Count; i++)
        {
            var nm = s.Item(i);
            var lt = i < ps.Count ? ps[i].Type.Subst(t.Args, null) : TypeSym.ErrorType;
            var l = LocalOf(nm, nm.Text, lt);
            nm.Local = l;
            if (i < ps.Count) nm.Sym = t.Decl!.Lookup(ps[i].Name)![0];
            DeclareLocal(l, nm);
        }
    }

    // (a, var b, (c, d)) = value
    private void BindDeconstructAssign(Node targets, Node value)
    {
        // Value: if it is a tuple expression, convert each element to the deconstruction target's type
        if (value.Kind == NodeKind.Tuple && value.Count == targets.Count)
        {
            var expected = new TypeSym(TypeKind.Tuple, "tuple");
            expected.Args = new List<TypeSym>();
            bool allKnown = true;
            for (int i = 0; i < targets.Count; i++)
            {
                var tt = TargetType(targets.Item(i));
                if (tt == null) allKnown = false;
                expected.Args.Add(tt ?? TypeSym.ErrorType);
            }
            if (allKnown) BindTupleTo(value, expected);
            else BindExpr(value, null);
        }
        else BindExpr(value, null);
        var vt = TupleViewOf(value.Type!);
        List<TypeSym>? elems = null;
        if (vt.Kind == TypeKind.Tuple) elems = vt.Args;
        else if (vt.Decl != null && vt.Decl.RecordParams != null)
        {
            elems = new List<TypeSym>();
            foreach (var p in vt.Decl.RecordParams) elems.Add(p.Type.Subst(vt.Args, null));
        }
        else if (!vt.IsError) Unsupported("deconstruction of " + vt.Display(), targets);
        if (elems != null && elems.Count != targets.Count) Error("CS8132", "Cannot deconstruct into " + targets.Count + " variables", targets);
        targets.Type = vt;
        if (Checking(targets)) CheckDouble(targets);
        for (int i = 0; i < targets.Count; i++)
        {
            var tgt = targets.Item(i);
            var et = elems != null && i < elems.Count ? elems[i] : TypeSym.ErrorType;
            BindDeconstructTarget(tgt, et);
        }
    }

    // Type of a deconstruction target (the declared type for a declaration, the expression type for an expression, null for var)
    private TypeSym? TargetType(Node t)
    {
        if (t.Kind == NodeKind.PatDecl)
        {
            bool isVar = t.A!.Kind == NodeKind.TypeName && t.A.Text == "var" && t.A.List == null && t.A.A == null;
            if (isVar) return null;
            return _d.ResolveType(t.A, _scope!);
        }
        if (t.Kind == NodeKind.PatDiscard) return null;
        if (t.Kind == NodeKind.DeconstructAssign) return null;
        int save = _c.Diags.Items.Count;
        return null;
    }

    private void BindTupleTo(Node value, TypeSym expected)
    {
        BindTuple(value, expected);
    }

    private void BindDeconstructTarget(Node tgt, TypeSym et)
    {
        switch (tgt.Kind)
        {
            case NodeKind.PatDiscard:
                tgt.Type = et;
                if (Checking(tgt)) CheckDouble(tgt);
                return;
            case NodeKind.PatDecl:
                {
                    bool isVar = tgt.A!.Kind == NodeKind.TypeName && tgt.A.Text == "var" && tgt.A.List == null && tgt.A.A == null;
                    var lt = isVar ? et : _d.ResolveType(tgt.A, _scope!);
                    if (!isVar && !IsImplicitlyConvertible(et, lt)) Error("CS0029", "Cannot implicitly convert type '" + et.Display() + "' to '" + lt.Display() + "'", tgt);
                    var l = LocalOf(tgt, tgt.Text, lt);
                    tgt.Local = l;
                    tgt.Type = lt;
                    DeclareLocal(l, tgt);
                    return;
                }
            case NodeKind.DeconstructAssign:
                {
                    // Nested: deconstruct the value's element further
                    et = TupleViewOf(et);
                    if (et.Kind != TypeKind.Tuple || et.Args!.Count != tgt.Count)
                    {
                        if (!et.IsError) Unsupported("nested deconstruction of " + et.Display(), tgt);
                        return;
                    }
                    tgt.Type = et;
                    if (Checking(tgt)) CheckDouble(tgt);
                    for (int i = 0; i < tgt.Count; i++) BindDeconstructTarget(tgt.Item(i), et.Args[i]);
                    return;
                }
        }
        BindExpr(tgt, null);
        CheckAssignable(tgt);
        if (!IsImplicitlyConvertible(et, tgt.Type!)) Error("CS0029", "Cannot implicitly convert type '" + et.Display() + "' to '" + tgt.Type!.Display() + "'", tgt);
    }

    // The initializers, the condition and the iterators are inside the loop, as its body is: a break or continue in a lambda there jumps out of the lambda
    private void BindFor(Node s)
    {
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        _breakTarget = JumpTarget.Here;
        _continueTarget = JumpTarget.Here;
        PushScope();
        if (s.List != null)
        {
            foreach (var init in s.List)
            {
                if (init.Kind == NodeKind.LocalDecl) BindLocalDecl(init);
                else init.A = BindExprStatementExpr(init.A!);
            }
        }
        if (s.A != null) s.A = BindCondition(s.A);
        _depth++;
        BindEmbedded(s.B!);
        _depth--;
        // The update expression runs after the body, so it is bound after the body (CS0165 is decided after seeing the body's assignments).
        // Its variables are in a scope of their own that the body is not in
        if (s.List2 != null)
        {
            PushScope();
            for (int i = 0; i < s.List2.Count; i++) s.List2[i] = BindExprStatementExpr(s.List2[i]);
            PopScope();
        }
        PopScope();
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
    }

    private void BindForeach(Node s)
    {
        int mark = _found.Count;
        BindExpr(s.B!, null);
        var ct = s.B!.Type!;
        TypeSym elem = TypeSym.ErrorType;
        switch (ct.Kind)
        {
            case TypeKind.List:
                elem = ct.Elem;
                s.Info = s.B.Kind == NodeKind.Call && s.B.Sym != null && s.B.Sym.Builtin == "String.EnumerateRunes" ? ForeachKind.Runes : ForeachKind.List;
                break;
            case TypeKind.Array:
                elem = ct.Elem;
                s.Info = ForeachKind.Array;
                break;
            case TypeKind.KeyCollection:
                elem = ct.Arg(0);
                s.Info = ForeachKind.Array;
                break;
            case TypeKind.ValueCollection:
                elem = ct.Arg(1);
                s.Info = ForeachKind.Array;
                break;
            case TypeKind.Dict:
                elem = TypeSym.Generic2(TypeKind.KeyValuePair, "KeyValuePair", ct.Arg(0), ct.Arg(1));
                s.Info = ForeachKind.Dict;
                break;
            case TypeKind.HashSet:
                elem = ct.Elem;
                s.Info = ForeachKind.HashSet;
                break;
            case TypeKind.Queue:
                elem = ct.Elem;
                s.Info = ForeachKind.Queue;
                break;
            case TypeKind.String:
                Error("TCS1002", "unsupported API: string.GetEnumerator" + StringApiHint("GetEnumerator"), s.B);
                break;
            case TypeKind.Error:
                break;
            default:
                Error("CS1579", "foreach statement cannot operate on variables of type '" + ct.Display() + "'", s.B);
                break;
        }
        PushScope();
        if (s.List != null)
        {
            // foreach (var (k, v) in dict) and sequences of tuples
            elem = TupleViewOf(elem);
            bool tupleElems = elem.Kind == TypeKind.Tuple && ct.Kind != TypeKind.Dict;
            if (ct.Kind != TypeKind.Dict && !tupleElems) Unsupported("foreach deconstruction", s);
            for (int i = 0; i < s.List.Count; i++)
            {
                var nm = s.List[i];
                TypeSym lt;
                if (tupleElems)
                {
                    lt = i < elem.Args!.Count ? elem.Args[i] : TypeSym.ErrorType;
                    nm.Sym = TupleElement(elem, "Item" + (i + 1));
                    if (nm.A != null)
                    {
                        var declared = _d.ResolveType(nm.A, _scope!);
                        if (!IsImplicitlyConvertible(lt, declared)) Error("CS0029", "Cannot implicitly convert type '" + lt.Display() + "' to '" + declared.Display() + "'", nm);
                        lt = declared;
                    }
                }
                else lt = i == 0 && ct.Kind == TypeKind.Dict ? ct.Arg(0) : ct.Kind == TypeKind.Dict ? ct.Arg(1) : TypeSym.ErrorType;
                var l = LocalOf(nm, nm.Text, lt);
                nm.Local = l;
                DeclareLocal(l, nm);
            }
            if (tupleElems) s.Value = 7;
        }
        else
        {
            TypeSym vt = elem;
            bool isVar = s.A!.Kind == NodeKind.TypeName && s.A.Text == "var" && s.A.List == null && s.A.A == null;
            s.D = null;
            if (!isVar)
            {
                vt = _d.ResolveType(s.A, _scope!);
                if (!IsExplicitlyConvertible(elem, vt)) Error("CS0030", "Cannot convert type '" + elem.Display() + "' to '" + vt.Display() + "'", s);
                else if (!TypeSym.Same(elem, vt) && !elem.IsError && !vt.IsError) s.D = ElementConversion(s, elem, vt);
            }
            var l = LocalOf(s, s.Text, vt);
            s.Local = l;
            // The variable is written before the collection
            _declMark = mark;
            DeclareLocal(l, s);
            _declMark = -1;
        }
        // The collection is outside the loop: only a break or continue in the body jumps to it
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        _breakTarget = JumpTarget.Here;
        _continueTarget = JumpTarget.Here;
        _depth++;
        BindEmbedded(s.C!);
        _depth--;
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
        PopScope();
    }

    // The value of a foreach iteration variable: a cast that explicitly converts the element to the type of the variable (the same conversion as C#'s foreach; checked with the same rules as a cast).
    // The element is an unnamed local, and the IL names it as the iteration temp
    private Node ElementConversion(Node s, TypeSym elem, TypeSym vt)
    {
        var item = new Node(NodeKind.Name, s.File, s.Pos);
        item.Local = new LocalSym("", elem);
        item.Info = RefKind.Local;
        item.Type = elem;
        var cast = new Node(NodeKind.Cast, s.File, s.Pos);
        cast.End = s.End;
        cast.B = item;
        ConvertExplicitly(cast, vt);
        if (Checking(cast)) CheckCast(cast);
        return cast;
    }

    private void BindSwitch(Node s)
    {
        BindExpr(s.A!, null);
        var gt = s.A!.Type!;
        if (gt.Kind == TypeKind.Lambda || gt.Kind == TypeKind.MethodGroup) Error("CS8119", "The switch expression must be a value", s.A);
        // A break in the sections (labels and guards included) jumps to the switch; the governing expression is outside it
        var saveBreak = _breakTarget;
        _breakTarget = JumpTarget.Here;
        foreach (var sec in s.List!)
        {
            PushScope();
            foreach (var label in sec.List!)
            {
                if (label.Kind != NodeKind.CaseLabel) continue;
                label.A = BindPattern(label.A!, gt);
                CheckPattern(label.A, gt);
            }
            foreach (var label in sec.List!)
            {
                if (label.Kind == NodeKind.CaseLabel && label.B != null) label.B = BindCondition(label.B);
            }
            if (sec.List2 != null) BindStatements(sec.List2);
            PopScope();
        }
        _breakTarget = saveBreak;
    }

    // The part of an expression holding a struct value that keeps it from being a writable variable: a value (property, call), a readonly field that cannot be written here,
    // or the `this` of a readonly member (the `this` node, or the field that is read through an implicit `this`).
    // null when it is one: local, parameter, writable this, field of a struct variable, class field, array element
    private Node? NonWritableStructSource(Node r)
    {
        switch (r.Kind)
        {
            case NodeKind.This:
                return ThisIsReadonly() ? r : null;
            case NodeKind.Paren:
                return NonWritableStructSource(r.A!);
            case NodeKind.Name:
            case NodeKind.Member:
                if (r.Info == RefKind.Local) return null;
                if (r.Info == RefKind.Field)
                {
                    var f = r.Sym!;
                    // A struct in a readonly field is part of the field, so its members are as readonly as the field
                    if (f.IsReadonly && !CanAssignReadonly(f)) return r;
                    if (f.IsStatic || f.Owner == null || !f.Owner.IsStruct) return null;
                    if (r.Kind == NodeKind.Name) return ThisIsReadonly() ? r : null;
                    return r.A != null ? NonWritableStructSource(r.A) : r;
                }
                return r.Info != RefKind.Property && r.Info != RefKind.MethodGroup ? null : r;
            case NodeKind.Index:
                return r.A != null && r.A.Type != null && r.A.Type.Kind == TypeKind.Array ? null : r;
            case NodeKind.Call:
                return r;
        }
        return null;
    }

    private static string ValueSourceName(Node r)
    {
        if ((r.Kind == NodeKind.Member || r.Kind == NodeKind.Name) && r.Sym != null) return (r.Sym.Owner != null ? r.Sym.Owner.Name + "." : "") + r.Sym.Name;
        if (r.Kind == NodeKind.Call && r.Sym != null) return r.Sym.Name + "()";
        return "expression";
    }

    // Member of a host (--ref) enum. It is a constant in C#, but the host holds the value, so it is not folded to a constant
    private static bool IsHostEnumMember(Node e)
    {
        if (e.Kind == NodeKind.Conv && e.A != null) return IsHostEnumMember(e.A);
        return e.Info == RefKind.EnumMember && e.Sym != null && e.Sym.Owner != null && e.Sym.Owner.IsRef;
    }

    private static bool IsInstanceMember(List<Symbol> members)
    {
        foreach (var m in members)
        {
            if (m.IsStatic || m.IsConst || m.Kind == SymKind.EnumMember) return false;
        }
        return true;
    }

    // Expression statements: only assignments, calls, ++ / --, and new are allowed
    private Node BindExprStatementExpr(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.Assign:
            case NodeKind.Call:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
            case NodeKind.New:
            // Expressions outside the subset (throw expressions, await, etc.; already reported by syntax)
            case NodeKind.Unsupported:
                break;
            default:
                if (ReportedAt(e)) break;
                Error("CS0201", "Only assignment, call, increment, decrement, and new object expressions can be used as a statement", e);
                break;
        }
        BindExpr(e, null);
        return e;
    }

    // ---- Expressions ----

    // Bind an expression and, if there is a target, return the node implicitly converted to that type
    private Node BindValue(Node e, TypeSym target)
    {
        BindExpr(e, target);
        return Coerce(e, target);
    }

    private static Node MakeConv(Node e, TypeSym to, int kind)
    {
        var c = new Node(NodeKind.Conv, e.File, e.Pos);
        c.End = e.End;
        c.A = e;
        c.Type = to;
        c.Info = kind;
        return c;
    }

    // Implicit conversion. Reports a diagnostic if it cannot convert
    private Node Coerce(Node e, TypeSym to)
    {
        bool text = _textValue;
        _textValue = false;
        var from = e.Type!;
        if (from.IsError || to.IsError) return e;
        if (to.Kind == TypeKind.Delegate && (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup))
        {
            if (from.Kind == TypeKind.Lambda)
            {
                BindLambda(e, to);
                return e;
            }
            return ConvertMethodGroup(e, to);
        }
        if (TypeSym.Same(from, to)) return e;
        // A target-typed conditional expression converts each arm to the target (not the whole expression)
        if (e.Kind == NodeKind.Conditional && e.TargetTyped && to.IsNullable && !to.IsError)
        {
            var bArm = e.B!.Kind == NodeKind.Conv && e.B.A != null ? e.B.A : e.B;
            var cArm = e.C!.Kind == NodeKind.Conv && e.C.A != null ? e.C.A : e.C;
            if (IsImplicitlyConvertible(bArm.Type!, to) && IsImplicitlyConvertible(cArm.Type!, to))
            {
                e.B = Coerce(bArm, to);
                e.C = Coerce(cArm, to);
                e.Type = to;
                return e;
            }
        }
        if (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup)
        {
            Error("CS1660", "Cannot convert " + from.Display() + " to type '" + to.Display() + "' because it is not a delegate type", e);
            return e;
        }
        int kind = ImplicitKind(e, from, to);
        if (kind < 0)
        {
            // Conversion to a tuple with different element types (implicitly convertible in C#, but backends do not map it)
            if (e.Kind != NodeKind.Tuple && IsTupleElementConvertible(from, to)) Error("TCS1001", "unsupported syntax: TupleConversion", e);
            else if (IsExplicitlyConvertible(from, to))
                Error("CS0266", "Cannot implicitly convert type '" + from.Display() + "' to '" + to.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
            else Error("CS0029", "Cannot implicitly convert type '" + from.Display() + "' to '" + to.Display() + "'", e);
            return e;
        }
        // Fold constant conversions
        if (e.HasConst)
        {
            var folded = FoldConversion(e.Const!, from, to);
            if (folded != null)
            {
                var c = MakeConv(e, to, ConvKind.Identity);
                c.HasConst = true;
                c.Const = folded;
                if (Checking(c)) CheckConverted(c, text);
                return c;
            }
        }
        var conv = MakeConv(e, to, kind);
        if (Checking(conv)) CheckConverted(conv, text);
        return conv;
    }

    private ConstValue? FoldConversion(ConstValue v, TypeSym from, TypeSym to)
    {
        if (to.Kind == TypeKind.Float && v.Kind == ConstKind.Int) return ConstValue.OfFloat(IntToFloat(v.I));
        if (to.Kind == TypeKind.Nullable)
        {
            if (v.Kind == ConstKind.Null) return v;
            return FoldConversion(v, from, to.Elem);
        }
        if (v.Kind == ConstKind.Int && to.Kind == TypeKind.Enum) return EnumConst(v, to);
        if (v.Kind == ConstKind.Int && (to.Kind == TypeKind.Int || to.Kind == TypeKind.Byte || to.Kind == TypeKind.Char || to.Kind == TypeKind.UInt || to.Kind == TypeKind.Short || to.Kind == TypeKind.Long)) return v;
        if (v.Kind == ConstKind.Float && to.Kind == TypeKind.Float) return v;
        if (v.Kind == ConstKind.String && to.Kind == TypeKind.String) return v;
        if (v.Kind == ConstKind.Bool && to.Kind == TypeKind.Bool) return v;
        if (v.Kind == ConstKind.Null && to.IsNullable) return v;
        return null;
    }

    private static float IntToFloat(int i) => i;

    // An integer constant converted to an enum: wraps the value into the range of the underlying type (C#'s unchecked conversion; a value in range is unchanged)
    private static ConstValue EnumConst(ConstValue v, TypeSym to)
    {
        var b = IlTypes.EnumUnderlying(to);
        if (b == null) return v;
        int wrapped = IlTypes.WrapInteger(b, v.I);
        return wrapped == v.I ? v : ConstValue.OfInt(wrapped);
    }

    // Kind of implicit conversion. -1 if there is none
    private int ImplicitKind(Node? e, TypeSym from, TypeSym to)
    {
        if (TypeSym.Same(from, to)) return ConvKind.Identity;
        if (from.IsError || to.IsError) return ConvKind.Identity;
        if (from.Kind == TypeKind.Null)
        {
            if (to.IsNullable || to.Kind == TypeKind.TypeParam) return ConvKind.Identity;
            return -1;
        }
        // Constant int → byte / narrow integer types other than char
        if (e != null && e.HasConst && e.Const!.Kind == ConstKind.Int && from.Kind == TypeKind.Int)
        {
            int v = e.Const.I;
            if (to.Kind == TypeKind.Byte && v >= 0 && v <= 255) return ConvKind.Identity;
            if (to.Kind == TypeKind.Short && IlTypes.WrapInteger(to, v) == v) return ConvKind.Identity;
            if (to.Kind == TypeKind.UInt && v >= 0) return ConvKind.Identity;
            if (to.Kind == TypeKind.Enum && v == 0) return ConvKind.Identity;
        }
        int num = NumericImplicit(from, to);
        if (num >= 0) return num;
        // tcs relaxation: implicit conversion between enums and integers (except char)
        if (from.Kind == TypeKind.Enum && to.IsIntegral && to.Kind != TypeKind.Char) return ConvKind.Identity;
        if (to.Kind == TypeKind.Enum && from.IsIntegral && from.Kind != TypeKind.Char) return ConvKind.Identity;
        if (to.Kind == TypeKind.Nullable)
        {
            if (from.Kind == TypeKind.Nullable)
            {
                // Lifted conversion (int? → float?)
                int lifted = ImplicitKind(null, from.Elem, to.Elem);
                if (lifted == ConvKind.Identity) return ConvKind.Identity;
                if (lifted == ConvKind.IntToFloat) return ConvKind.NullableIntToFloat;
                return -1;
            }
            int inner = ImplicitKind(e, from, to.Elem);
            if (inner >= 0) return inner;
            return -1;
        }
        if (to.Kind == TypeKind.Object) return ConvKind.Identity;
        if (from.Kind == TypeKind.TypeParam)
        {
            var cs = ConstraintsOf(from);
            if (cs != null)
            {
                foreach (var c in cs)
                {
                    if (ImplicitKind(null, c, to) >= 0) return ConvKind.Identity;
                }
            }
            return -1;
        }
        if (to.Kind == TypeKind.Interface)
        {
            if (from.Decl != null && to.Decl != null && from.Decl.Implements(to.Decl)) return ConvKind.Identity;
            return -1;
        }
        // From a derived host (--ref) data class to its base (the same value in IL)
        if (from.Decl != null && to.Decl != null && from.Decl.BaseClass != null && from.Decl.DerivesFrom(to.Decl)) return ConvKind.Identity;
        if (from.Kind == TypeKind.Tuple && to.Kind == TypeKind.Tuple && from.Args!.Count == to.Args!.Count)
        {
            for (int i = 0; i < from.Args.Count; i++)
            {
                if (ImplicitKind(null, from.Args[i], to.Args[i]) != ConvKind.Identity) return -1;
            }
            return ConvKind.Identity;
        }
        return -1;
    }

    // sbyte, short and ushort share Kind Short and are told apart by name: char converts to ushort but not to sbyte or short, byte to short and ushort but not to sbyte, and only ushort converts to uint
    private static int NumericImplicit(TypeSym from, TypeSym to)
    {
        switch (from.Kind)
        {
            case TypeKind.Int:
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                if (to.Kind == TypeKind.Long) return ConvKind.Identity;
                break;
            case TypeKind.Char:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.UInt || to.Kind == TypeKind.Long || to.Kind == TypeKind.Short && IlTypes.IsUnsignedInteger(to)) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Byte:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.UInt || to.Kind == TypeKind.Short && IlTypes.IntegerBits(to) == 16 || to.Kind == TypeKind.Long) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Short:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.Long || to.Kind == TypeKind.UInt && IlTypes.IsUnsignedInteger(from)) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.UInt:
                if (to.Kind == TypeKind.Long) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Long:
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Float:
                if (to.Kind == TypeKind.Double) return ConvKind.Identity;
                break;
        }
        return -1;
    }

    private bool IsImplicitlyConvertible(TypeSym from, TypeSym to) => ImplicitKind(null, from, to) >= 0;

    // Tuples with the same number of elements, each implicitly convertible
    private bool IsTupleElementConvertible(TypeSym from, TypeSym to)
    {
        if (from.Kind != TypeKind.Tuple || to.Kind != TypeKind.Tuple || from.Args == null || to.Args == null || from.Args.Count != to.Args.Count) return false;
        for (int i = 0; i < from.Args.Count; i++)
        {
            if (!TypeSym.Same(from.Args[i], to.Args[i]) && ImplicitKind(null, from.Args[i], to.Args[i]) < 0 && !IsTupleElementConvertible(from.Args[i], to.Args[i])) return false;
        }
        return true;
    }

    private bool IsExplicitlyConvertible(TypeSym from, TypeSym to)
    {
        if (IsImplicitlyConvertible(from, to)) return true;
        if (from.IsNumeric && to.IsNumeric) return true;
        if (from.Kind == TypeKind.Enum && to.IsIntegral || from.IsIntegral && to.Kind == TypeKind.Enum) return true;
        if (from.Kind == TypeKind.Object || from.Kind == TypeKind.Interface || from.Kind == TypeKind.TypeParam) return true;
        if (to.Kind == TypeKind.Interface && from.Kind == TypeKind.Class) return true;
        if (from.Kind == TypeKind.Nullable && TypeSym.Same(from.Elem, to)) return true;
        if (from.Kind == TypeKind.Nullable && IsExplicitlyConvertible(from.Elem, to)) return true;
        return false;
    }

    // Bind and set Type. expected is the type for target-typed expressions (lambda, null, new(), etc.).
    // What the subset leaves out of the construct is reported once it is bound
    private void BindExpr(Node e, TypeSym? expected)
    {
        int mark = _found.Count;
        BindKind(e, expected);
        if (!Checking(e)) return;
        int parts = _found.Count;
        CheckKind(e);
        // What is found about a construct goes before what was found about its parts
        if (parts > mark && _found.Count > parts) MoveFound(parts, mark);
    }

    private void CheckKind(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.IntLit: CheckIntLit(e); break;
            case NodeKind.Call: CheckCall(e); break;
            case NodeKind.New: CheckNew(e); break;
            case NodeKind.NewArray: CheckCollectionNull(e); break;
            case NodeKind.Unary: CheckUnary(e); break;
            case NodeKind.PreIncDec:
            case NodeKind.PostIncDec:
                CheckIncDec(e);
                break;
            case NodeKind.Binary: CheckBinary(e); break;
            case NodeKind.Assign: CheckAssign(e); break;
            case NodeKind.Cast: CheckCast(e); break;
            case NodeKind.As: CheckAs(e); break;
            case NodeKind.Is: CheckPattern(e.B!, e.A!.Type); break;
            case NodeKind.SwitchExpr:
                foreach (var arm in e.List!) CheckPattern(arm.A!, e.A!.Type);
                break;
            // A conversion is checked where it is made (Coerce) and a lambda where it gets its delegate type (BindLambda)
            case NodeKind.Conv:
            case NodeKind.Lambda:
                return;
        }
        CheckBound(e);
    }

    private void BindKind(Node e, TypeSym? expected)
    {
        switch (e.Kind)
        {
            case NodeKind.IntLit: BindIntLit(e); return;
            case NodeKind.FloatLit: BindFloatLit(e); return;
            case NodeKind.StringLit:
                e.Type = TypeSym.StringType;
                e.HasConst = true;
                e.Const = ConstValue.OfString(e.Text);
                return;
            case NodeKind.CharLit:
                e.Type = TypeSym.CharType;
                e.HasConst = true;
                e.Const = ConstValue.OfInt(e.Value);
                return;
            case NodeKind.BoolLit:
                e.Type = TypeSym.BoolType;
                e.HasConst = true;
                e.Const = ConstValue.OfBool(e.Value != 0);
                return;
            case NodeKind.NullLit:
                e.Type = TypeSym.NullType;
                e.HasConst = true;
                e.Const = new ConstValue(ConstKind.Null);
                return;
            case NodeKind.DefaultLit: BindDefault(e, expected); return;
            case NodeKind.InterpString: BindInterp(e); return;
            case NodeKind.Name: BindName(e); return;
            case NodeKind.Member: BindMember(e); return;
            case NodeKind.Call: BindCall(e); return;
            case NodeKind.Index: BindIndex(e); return;
            case NodeKind.New: BindNew(e, expected); return;
            case NodeKind.NewArray: BindNewArray(e, expected); return;
            case NodeKind.CollectionExpr: BindCollectionExpr(e, expected); return;
            case NodeKind.Unary: BindUnary(e); return;
            case NodeKind.PreIncDec:
            case NodeKind.PostIncDec:
                BindIncDec(e);
                return;
            case NodeKind.Binary: BindBinary(e, expected); return;
            case NodeKind.Assign: BindAssign(e); return;
            case NodeKind.Conditional: BindConditional(e, expected); return;
            case NodeKind.Is: BindIs(e); return;
            case NodeKind.As: BindAs(e); return;
            case NodeKind.Cast: BindCast(e); return;
            case NodeKind.Lambda:
                if (expected != null && expected.Kind == TypeKind.Delegate)
                {
                    BindLambda(e, expected);
                    return;
                }
                e.Type = TypeSym.LambdaType;
                return;
            case NodeKind.This:
                if (_static || _type == null)
                {
                    Error("CS0026", "Keyword 'this' is not valid in a static property, static method, or static field initializer", e);
                    e.Type = TypeSym.ErrorType;
                    return;
                }
                if (_instanceFieldInit) Error("CS0027", "Keyword 'this' is not available in the current context", e);
                CheckThisInLambda(e);
                e.Type = _type.SelfType();
                return;
            case NodeKind.SwitchExpr: BindSwitchExpr(e, expected); return;
            case NodeKind.Paren:
                BindExpr(e.A!, expected);
                e.Type = e.A!.Type;
                e.HasConst = e.A.HasConst;
                e.Const = e.A.Const;
                return;
            case NodeKind.Tuple:
                BindTuple(e, expected);
                return;
            case NodeKind.Checked:
                {
                    // Constant expressions inside unchecked(...) do not treat overflow as an error (checked(...) restores it)
                    bool saveUnchecked = _unchecked;
                    bool saveChecked = _checkedOps;
                    _unchecked = e.Value == 0;
                    _checkedOps = e.Value == 1;
                    BindExpr(e.A!, expected);
                    _unchecked = saveUnchecked;
                    _checkedOps = saveChecked;
                }
                e.Type = e.A!.Type;
                e.HasConst = e.A.HasConst;
                e.Const = e.A.Const;
                return;
            case NodeKind.Typeof:
                e.Type = TypeSym.ErrorType;
                return;
            case NodeKind.Conv:
                return;
            case NodeKind.ArrayInit:
                Error("CS0622", "Can only use array initializer expressions to assign to array types", e);
                e.Type = TypeSym.ErrorType;
                return;
        }
        Error("CS1525", "Invalid expression term", e);
        e.Type = TypeSym.ErrorType;
    }

    // (a, b): a tuple of the element types. If there is a target tuple type, convert the elements to its types
    private void BindTuple(Node e, TypeSym? expected)
    {
        var t = new TypeSym(TypeKind.Tuple, "tuple");
        t.Args = new List<TypeSym>();
        t.Names = new List<string>();
        bool target = expected != null && expected.Kind == TypeKind.Tuple && expected.Args!.Count == e.Count;
        for (int i = 0; i < e.Count; i++)
        {
            if (target) e.List![i] = BindValue(e.Item(i), expected!.Args![i]);
            else BindExpr(e.Item(i), null);
            var et = e.Item(i).Type!;
            if (et.Kind == TypeKind.Null || et.Kind == TypeKind.Lambda || et.Kind == TypeKind.MethodGroup)
            {
                Error("CS8135", "Tuple with " + e.Count + " elements cannot be converted to type 'object'", e.Item(i));
                et = TypeSym.ErrorType;
            }
            t.Args.Add(et);
            string name = e.List2 != null && i < e.List2.Count ? e.List2[i].Text : "";
            if (name == "" && !target)
            {
                // Inferred element names (a / b in var t = (a, b))
                var el = e.Item(i);
                if (el.Kind == NodeKind.Name) name = el.Text;
                else if (el.Kind == NodeKind.Member) name = el.Text;
                // ItemN and Rest are not inferred as element names (C# rule)
                if (IsReservedTupleName(name)) name = "";
            }
            t.Names.Add(name);
        }
        // 8 or more elements is TupleArity (Compliance stops it at the syntax level)
        e.Type = target ? expected! : t;
    }

    // Symbol of a tuple element (can be looked up by name or by ItemN; the IL field is ItemN)
    private static Symbol? TupleElement(TypeSym t, string name)
    {
        for (int i = 0; i < t.Args!.Count; i++)
        {
            string item = "Item" + (i + 1);
            bool named = t.Names != null && i < t.Names.Count && t.Names[i] == name;
            if (name == item || named)
            {
                var s = new Symbol(SymKind.Field, item, t.Args[i]);
                return s;
            }
        }
        return null;
    }

    private void BindIntLit(Node e)
    {
        string t = e.Text;
        var u = new TinySystem.Text.Utf8Bytes(t);
        int n = u.Length;
        // suffix: at most one U and one L, in either order. A repeated letter stays with the digits, which reject it (CS1013)
        bool unsigned = false;
        bool isLong = false;
        while (n > 0)
        {
            int c = u[n - 1];
            if ((c == 'u' || c == 'U') && !unsigned) unsigned = true;
            else if ((c == 'l' || c == 'L') && !isLong) isLong = true;
            else break;
            n--;
        }
        int value = 0;
        bool overflow = false;
        bool hex = n > 2 && u[0] == '0' && (u[1] == 'x' || u[1] == 'X');
        bool bin = n > 2 && u[0] == '0' && (u[1] == 'b' || u[1] == 'B');
        bool big = false;
        bool exactMin = false;
        if (hex || bin)
        {
            int bits = 0;
            int bitsPer = hex ? 4 : 1;
            for (int i = 2; i < n; i++)
            {
                int d = hex ? Lexer.HexValue(u[i]) : u[i] - '0';
                if (d < 0 || !hex && d > 1)
                {
                    Error("CS1013", "Invalid number", e);
                    break;
                }
                if (bits == 0 && d == 0) continue;
                bits += bitsPer;
                if (bits > 32) overflow = true;
                value = (value << bitsPer) | d;
            }
            if (value < 0) big = true;
        }
        else
        {
            // Decimal literals go up to the uint range (4294967295). Values above int are uint, and the value maps to 32-bit two's complement
            // (2147483648 is int.MinValue if it is the operand of unary -). Computed with int only
            int high = 0;
            int low = 0;
            int digits = 0;
            for (int i = 0; i < n; i++)
            {
                int d = u[i] - '0';
                if (d < 0 || d > 9)
                {
                    Error("CS1013", "Invalid number", e);
                    break;
                }
                if (digits == 0 && d == 0) continue;
                digits++;
                if (digits > 10)
                {
                    overflow = true;
                    break;
                }
                // (high, low) = (upper digits, lower 5 digits)
                low = low * 10 + d;
                high = high * 10 + low / 100000;
                low = low % 100000;
            }
            if (!overflow)
            {
                // 4294967295 = 42949 * 100000 + 67295
                if (high > 42949 || high == 42949 && low > 67295) overflow = true;
                else if (high > 21474 || high == 21474 && low >= 83648)
                {
                    // 2^31 or more: 2^31 = 21474 * 100000 + 83648. Compute w = v - 2^31 without overflow and add it to int.MinValue
                    big = true;
                    int w1 = (high - 21474) * 50000;
                    int w = w1 + (low - 83648 + w1);
                    value = -2147483647 - 1 + w;
                    // Exactly 2147483648 (int.MinValue if it is the operand of unary -)
                    if (w == 0) exactMin = true;
                }
                else value = high * 100000 + low;
            }
        }
        if (overflow || isLong)
        {
            Error("TCS1001", "unsupported syntax: integer literal out of the int / uint range", e);
        }
        e.HasConst = true;
        e.Const = ConstValue.OfInt(value);
        e.Type = unsigned || big ? TypeSym.UIntType : TypeSym.IntType;
        // An L literal is long (in overload resolution, as in .NET, it does not match int overloads)
        if (isLong && !overflow) e.Type = TypeSym.LongType;
        if (exactMin) e.Info = 1;
    }

    private void BindFloatLit(Node e)
    {
        string t = e.Text;
        var u = new TinySystem.Text.Utf8Bytes(t);
        int last = u[u.Length - 1];
        string digits = t;
        if (last == 'f' || last == 'F')
        {
            digits = u.Slice(0, u.Length - 1).ToString();
        }
        else
        {
            if (last == 'd' || last == 'D' || last == 'm' || last == 'M') digits = u.Slice(0, u.Length - 1).ToString();
            // Reject decimal and double literals (tcs numbers are i32 and f32)
            if (last == 'm' || last == 'M') Error("TCS1001", "unsupported syntax: DecimalLiteral", e);
            else Error("TCS1001", "unsupported syntax: DoubleLiteral (write a float literal with the f suffix)", e);
        }
        float v = 0f;
        if (!float.TryParse(digits, out v)) Error("CS1013", "Invalid number", e);
        // Parsing rounds a value too large for float to infinity; one too small rounds to 0, which C# accepts
        else if ((last == 'f' || last == 'F') && v > float.MaxValue) Error("CS0594", "Floating-point constant is outside the range of type 'float'", e);
        e.HasConst = true;
        e.Const = ConstValue.OfFloat(v);
        e.Type = TypeSym.FloatType;
    }

    private void BindDefault(Node e, TypeSym? expected)
    {
        TypeSym t;
        if (e.A != null) t = _d.ResolveType(e.A, _scope!);
        else if (expected != null) t = expected;
        else
        {
            Error("CS8716", "There is no target type for the default literal", e);
            t = TypeSym.ErrorType;
        }
        e.Type = t;
        var c = DefaultConst(t);
        if (c != null)
        {
            e.HasConst = true;
            e.Const = c;
        }
    }

    private static ConstValue? DefaultConst(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.TypeParam:
                // The default value of a type argument is determined by the runtime descriptor
                return null;
            case TypeKind.Int:
            case TypeKind.Char:
            case TypeKind.Byte:
            case TypeKind.UInt:
            case TypeKind.Short:
            case TypeKind.Enum:
                return ConstValue.OfInt(0);
            case TypeKind.Float:
                return ConstValue.OfFloat(0f);
            case TypeKind.Bool:
                return ConstValue.OfBool(false);
        }
        if (t.IsNullable) return new ConstValue(ConstKind.Null);
        return null;
    }

    // As in C# 10, the interpolated string is a constant when every hole is a non-null string constant with no alignment or format
    private void BindInterp(Node e)
    {
        bool constant = true;
        string folded = "";
        if (e.List != null)
        {
            foreach (var part in e.List)
            {
                if (part.Kind != NodeKind.InterpHole) folded += part.Text;
                else
                {
                    BindExpr(part.A!, null);
                    CheckStringifiable(part.A!);
                    // Alignment must be a literal (or a negative literal) (expressions cannot be embedded in the format string)
                    if (part.B != null && !(part.B.Kind == NodeKind.IntLit || part.B.Kind == NodeKind.Unary && part.B.Text == "-" && part.B.A != null && part.B.A.Kind == NodeKind.IntLit))
                        Error("TCS1001", "unsupported syntax: NonConstantAlignment", part);
                    // Format precision must be digits only
                    if (part.Text != null && IsMalformedFormatSpecifier(part.Text)) Error("TCS1001", "unsupported syntax: MalformedFormatSpecifier", part);
                    // Formats that cannot be mapped (custom formats such as "0.00", C, P, etc.) are rejected rather than silently producing a different string
                    else if (part.Text != null && part.Text != "" && !IsSupportedHoleFormat(part.A!.Type!, part.Text))
                        Error("TCS1001", "unsupported syntax: UnsupportedFormatSpecifier(" + part.Text + ")", part);
                    if (part.B != null) part.B = BindValue(part.B, TypeSym.IntType);
                    if (part.B != null && !part.B.HasConst) Error("CS0150", "A constant value is expected", part.B);
                    if (part.B == null && part.Text == "" && part.A!.HasConst && part.A.Const!.Kind == ConstKind.String) folded += part.A.Const.S;
                    else constant = false;
                }
            }
        }
        e.Type = TypeSym.StringType;
        if (constant)
        {
            e.HasConst = true;
            e.Const = ConstValue.OfString(folded);
        }
    }

    // Whether an interpolation hole's format can be mapped to the same string as .NET. bool / string / char / Rune and types with ToString do not use the format (.NET also ignores it unless the type is IFormattable)
    private static bool IsSupportedHoleFormat(TypeSym type, string format)
    {
        var t = IlTypes.UnwrapNullable(type);
        if (t.Kind == TypeKind.Bool || t.Kind == TypeKind.String || t.Kind == TypeKind.Char || IlTypes.IsRune(t)) return true;
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface) return true;
        if (t.Kind == TypeKind.Enum) return format == "G" || format == "g" || format == "F" || format == "f" || format == "D" || format == "d";
        if (IlTypes.IsFloating(t)) return IsSupportedNumberFormat(format, true);
        if (IlTypes.IsIntegral(t)) return IsSupportedNumberFormat(format, false);
        return false;
    }

    // Standard numeric formats for which the runtime (String.FormatFloat / String.FormatInt) produces the same string as .NET. Precision is up to 9 digits
    public static bool IsSupportedNumberFormat(string format, bool isFloat)
    {
        var u = new Utf8Bytes(format);
        if (u.Length == 0 || u.Length > 10) return false;
        for (int i = 1; i < u.Length; i++)
        {
            if (u[i] < '0' || u[i] > '9') return false;
        }
        int c = u[0];
        if (c == 'G' || c == 'g' || c == 'E' || c == 'e' || c == 'F' || c == 'f' || c == 'N' || c == 'n' || c == 'R' || c == 'r') return true;
        return !isFloat && (c == 'D' || c == 'd' || c == 'X' || c == 'x');
    }

    private static bool IsMalformedFormatSpecifier(string format)
    {
        var u = new Utf8Bytes(format);
        if (u.Length <= 1) return false;
        int c0 = u[0];
        if (!(c0 == 'F' || c0 == 'f' || c0 == 'N' || c0 == 'n' || c0 == 'D' || c0 == 'd' || c0 == 'X' || c0 == 'x' || c0 == 'E' || c0 == 'e' || c0 == 'G' || c0 == 'g' || c0 == 'R' || c0 == 'r')) return false;
        for (int i = 1; i < u.Length; i++)
        {
            if (u[i] < '0' || u[i] > '9') return true;
        }
        return false;
    }

    private void CheckStringifiable(Node e)
    {
        var t = e.Type!;
        if (t.Kind == TypeKind.Void) Error("CS0029", "Cannot implicitly convert type 'void' to 'object'", e);
        if (t.Kind == TypeKind.Lambda || t.Kind == TypeKind.MethodGroup) Error("CS0428", "Cannot convert method group to non-delegate type 'object'", e);
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface)
        {
            if (!HasToString(t)) Error("TCS1001", "unsupported syntax: UnsupportedToString(" + t.FullDisplay() + ")", e);
        }
        if (t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.Array || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue || t.Kind == TypeKind.Delegate || t.Kind == TypeKind.Tuple)
            Error("TCS1001", "unsupported syntax: UnsupportedToString(" + t.FullDisplay() + ")", e);
        if (t.Kind == TypeKind.Utf8Bytes) Error("TCS1001", "unsupported syntax: Utf8Bytes in string conversion (call ToString())", e);
    }

    private static bool HasToString(TypeSym t)
    {
        if (t.Decl == null) return false;
        var list = t.Decl.Lookup("ToString");
        if (list == null) return false;
        foreach (var m in list)
        {
            if (m.Kind == SymKind.Method && m.ParamCount == 0 && m.Decl != null && m.Decl.Has(Mods.Override)) return true;
        }
        return false;
    }

    // A type argument known to be a reference type (where T : class, or a class type constraint). == becomes a reference comparison
    private bool IsReferenceTypeParam(TypeSym tp)
    {
        if (tp.Kind != TypeKind.TypeParam || tp.IsStructParam) return false;
        var cs = ConstraintsOf(tp);
        if (cs != null)
        {
            foreach (var c in cs)
            {
                if (c.Kind == TypeKind.Class) return true;
            }
        }
        if (tp.IsMethodParam)
            return _member != null && _member.TypeParamClass != null && tp.Index < _member.TypeParamClass.Count && _member.TypeParamClass[tp.Index];
        var t = _type;
        while (t != null)
        {
            if (tp.Index < t.TypeParams.Count && t.TypeParams[tp.Index] == tp.Name)
                return tp.Index < t.TypeParamClass.Count && t.TypeParamClass[tp.Index];
            t = t.Outer;
        }
        return false;
    }

    // Constraints of a type argument (a type argument of the current method or type)
    private List<TypeSym>? ConstraintsOf(TypeSym tp)
    {
        if (tp.Kind != TypeKind.TypeParam) return null;
        if (tp.IsMethodParam)
        {
            if (_member != null && _member.TypeParamConstraints != null && tp.Index < _member.TypeParamConstraints.Count) return _member.TypeParamConstraints[tp.Index];
            return null;
        }
        var t = _type;
        while (t != null)
        {
            if (tp.Index < t.TypeParams.Count && t.TypeParams[tp.Index] == tp.Name && tp.Index < t.TypeParamConstraints.Count) return t.TypeParamConstraints[tp.Index];
            t = t.Outer;
        }
        return null;
    }

    // ---- Names ----

    private void BindName(Node e)
    {
        string name = e.Text;
        if (e.Value == 1)
        {
            // Built-in type names, as in int.Parse
            e.Info = RefKind.Type;
            e.Type = PredefStatic(name, e);
            return;
        }
        if (e.List == null)
        {
            var l = LookupLocal(name, e);
            if (l != null)
            {
                e.Info = RefKind.Local;
                e.Local = l;
                e.Type = l.Type;
                if (l.IsConst && l.ConstVal != null)
                {
                    e.HasConst = true;
                    e.Const = l.ConstVal;
                }
                return;
            }
        }
        // args of top-level statements (command-line arguments are not mapped to the VM / C)
        if (_type == null && name == "args" && e.List == null)
        {
            Error("TCS1001", "unsupported syntax: TopLevelArgs", e);
            e.Info = RefKind.Error;
            e.Type = TypeSym.ErrorType;
            return;
        }
        // Type members (own and enclosing types)
        var cur = _type;
        while (cur != null)
        {
            var members = cur.Lookup(name);
            if (members != null)
            {
                BindMemberRef(e, null, cur, members, cur == _type ? !_static : false, true);
                if (_instanceFieldInit && cur == _type && IsInstanceMember(members))
                    Error("CS0236", "A field initializer cannot reference the non-static field, method, or property '" + cur.Name + "." + name + "'", e);
                return;
            }
            cur = cur.Outer;
        }
        // Types
        var tsym = _d.LookupTypeByName(name, e.List == null ? 0 : e.List.Count, _scope!);
        if (tsym != null)
        {
            e.Info = RefKind.Type;
            e.Type = tsym.Decl != null && e.List != null ? TypeSym.OfDecl(tsym.Decl, TypeArgsOf(e)) : tsym;
            return;
        }
        // Static members of using static types
        foreach (var usingType in _d.StaticUsingTypes(_scope!))
        {
            var sms = usingType.Lookup(name);
            if (sms == null) continue;
            var statics = new List<Symbol>();
            foreach (var sm in sms)
            {
                if (sm.IsStatic || sm.IsConst || sm.Kind == SymKind.EnumMember) statics.Add(sm);
            }
            if (statics.Count == 0) continue;
            BindMemberRef(e, null, usingType, statics, false, true);
            return;
        }
        var st = Declarer.BuiltinVisible(name, _scope!) ? Builtins.StaticType(name) : null;
        // In a file with only `using TinySystem;`, Math is TinySystem.Math (facade)
        if (st != null && name == "Math" && UsesTinySystemOnly(e.File)) st = new TypeSym(TypeKind.StaticRef, "TinySystem.Math");
        if (st != null)
        {
            e.Info = RefKind.Type;
            e.Type = st;
            return;
        }
        var bt = Declarer.BuiltinVisible(name, _scope!) ? _d.BuiltinType(name, TypeArgsOf(e), e, null) : null;
        if (bt != null)
        {
            e.Info = RefKind.Type;
            e.Type = bt;
            return;
        }
        // An unqualified ToString() inside a type is object.ToString (stringifying a type that does not override ToString is outside the subset)
        if (name == "ToString" && e.List == null && _type != null && !_static)
        {
            Error("TCS1001", "unsupported syntax: UnsupportedToString(" + _type.SelfType().FullDisplay() + ")", e);
            e.Info = RefKind.Error;
            e.Type = TypeSym.ErrorType;
            return;
        }
        // BCL types that exist in .NET but not in the subset (member references report TCS1002)
        string? bclKey = _d.BclTypeKey(name, e.List == null ? 0 : e.List.Count, _scope!);
        if (bclKey != null)
        {
            e.Info = RefKind.Type;
            e.Type = TypeSym.Bcl(bclKey);
            return;
        }
        // namespace
        if (_c.Namespaces.Contains(name) || name == "System" || name == "TinySystem")
        {
            e.Info = RefKind.Namespace;
            e.Type = TypeSym.ErrorType;
            return;
        }
        Error("CS0103", "The name '" + name + "' does not exist in the current context", e);
        e.Info = RefKind.Error;
        e.Type = TypeSym.ErrorType;
    }

    private List<TypeSym>? TypeArgsOf(Node e)
    {
        if (e.List == null) return null;
        var args = new List<TypeSym>();
        foreach (var a in e.List) args.Add(_d.ResolveType(a, _scope!));
        return args;
    }

    private TypeSym PredefStatic(string name, Node at)
    {
        switch (name)
        {
            case "int": return new TypeSym(TypeKind.StaticRef, "int.static");
            case "float": return new TypeSym(TypeKind.StaticRef, "float.static");
            case "string": return new TypeSym(TypeKind.StaticRef, "string.static");
            case "char": return new TypeSym(TypeKind.StaticRef, "char.static");
            case "bool": return new TypeSym(TypeKind.StaticRef, "bool.static");
            case "object": return new TypeSym(TypeKind.StaticRef, "object.static");
        }
        Error("TCS1002", "unsupported API: " + name, at);
        return TypeSym.ErrorType;
    }

    // this of a struct is a copy of the receiver, which a lambda may outlive, so a lambda inside a struct cannot use it or its instance members (CS1673)
    // A static lambda has no this (CS8821); nameof reads only the name, so there it may name this
    private void CheckThisInLambda(Node at)
    {
        if (_lambda == null || _type == null || _static) return;
        if (_type.IsStruct) Error("CS1673", "Anonymous methods, lambda expressions, query expressions, and local functions inside structs cannot access instance members of 'this'. Consider copying 'this' to a local variable outside the anonymous method, lambda expression, query expression, or local function and using the local instead.", at);
        else if (_lambda.Static && !_nameof) Error("CS8821", "A static anonymous function cannot contain a reference to 'this' or 'base'.", at);
    }

    // Member reference (if receiver is null, implicit this or static)
    private void BindMemberRef(Node e, Node? receiver, TypeDeclSym owner, List<Symbol> members, bool instanceOk, bool implicitThis)
    {
        var first = members[0];
        if (first.Kind == SymKind.Method)
        {
            e.Info = RefKind.MethodGroup;
            e.Cands = members;
            e.Type = TypeSym.MethodGroupType;
            return;
        }
        e.Sym = first;
        if (first.Kind == SymKind.EnumMember)
        {
            e.Info = RefKind.EnumMember;
            e.Type = first.Type;
            // The host holds the values of host (--ref) enums (they may not be numbers). They are referenced by name instead of being folded to constants
            if (!owner.IsRef)
            {
                e.HasConst = true;
                e.Const = EnumValue(first);
            }
            return;
        }
        if (first.Kind == SymKind.Field)
        {
            e.Info = RefKind.Field;
            e.Type = first.Type;
            if (first.IsConst)
            {
                var cv = ConstOfField(first);
                if (cv != null)
                {
                    e.HasConst = true;
                    e.Const = cv;
                }
            }
        }
        else
        {
            e.Info = RefKind.Property;
            e.Type = first.Type;
        }
        if (implicitThis && !first.IsStatic && !instanceOk)
        {
            Error("CS0120", "An object reference is required for the non-static field, method, or property '" + owner.Name + "." + first.Name + "'", e);
        }
        else if (implicitThis && !first.IsStatic && !_nameof) CheckThisInLambda(e);
        if (first.Owner != null && first.Owner.TypeParams.Count > 0 && receiver != null && receiver.Type != null)
        {
            e.Type = first.Type.Subst(receiver.Type.Args, null);
        }
    }

    private void BindMember(Node e)
    {
        var recv = e.A!;
        int diagMark = _c.Diags.Items.Count;
        bool recvFresh = recv.Type == null;
        if (recv.Type == null) BindExpr(recv, null);
        string name = e.Text;
        if (e.Value == 1)
        {
            BindConditionalMember(e);
            return;
        }
        var rt = recv.Type!;
        if (recv.Info == RefKind.Namespace && (recv.Kind == NodeKind.Name || recv.Kind == NodeKind.Member))
        {
            string ns = NamespaceText(recv);
            string full = ns + "." + name;
            if (_c.TypesByFullName.TryGetValue(full, out var td))
            {
                e.Info = RefKind.Type;
                e.Type = TypeSym.OfDecl(td, TypeArgsOf(e));
                return;
            }
            TypeSym? st;
            if (ns == "TinySystem" && name == "List") st = new TypeSym(TypeKind.StaticRef, "TinySystem.List");
            else if (ns == "TinySystem" && name == "Math") st = new TypeSym(TypeKind.StaticRef, "TinySystem.Math");
            else if (ns == "TinySystem" && name == "String") st = new TypeSym(TypeKind.StaticRef, "TinySystem.String");
            else if (ns == "TinySystem" && name == "Dict") st = new TypeSym(TypeKind.StaticRef, "TinySystem.Dict");
            else st = Builtins.StaticType(name);
            if (st != null)
            {
                e.Info = RefKind.Type;
                e.Type = st;
                return;
            }
            var bt = _d.BuiltinType(name, TypeArgsOf(e), e, ns);
            if (bt != null)
            {
                e.Info = RefKind.Type;
                e.Type = bt;
                return;
            }
            string bclKey = ns + "." + Declarer.BclMetadataName(name, e.List == null ? 0 : e.List.Count);
            if (BclCatalog.TypeDisplay(bclKey) != null)
            {
                e.Info = RefKind.Type;
                e.Type = TypeSym.Bcl(bclKey);
                return;
            }
            e.Info = RefKind.Namespace;
            e.Type = TypeSym.ErrorType;
            return;
        }
        if (rt.IsError)
        {
            // Member of a BCL type not in the subset
            if (rt.IsBcl)
            {
                string? owner = Builtins.BclMemberOwner(rt.BclKey, name);
                if (owner == null) owner = BclCatalog.TypeDisplay(rt.BclKey);
                if (owner != null) Error("TCS1002", "unsupported API: " + owner + "." + name, e);
                // The value is a BCL one too (passing it to a built-in call selects a different .NET overload)
                e.Type = TypeSym.Bcl("");
                e.Info = RefKind.Error;
                return;
            }
            e.Type = TypeSym.ErrorType;
            e.Info = RefKind.Error;
            return;
        }
        if (recv.Kind == NodeKind.Name && recv.Info != RefKind.Type && rt.Decl != null && rt.Decl.Name == recv.Text && IsStaticMemberOf(rt.Decl, name))
        {
            // Color Color rule (C# §12.8.7.2): for a value whose type has the same name as the value, static members of the type are looked up from the type
            recv.Info = RefKind.Type;
            recv.Sym = null;
            recv.Local = null;
            recv.HasConst = false;
            // The diagnostic for referring to an instance member in a static context (CS0120) is withdrawn, since it is read as the type
            if (recvFresh) _c.Diags.Truncate(diagMark);
        }
        bool isStatic = recv.Info == RefKind.Type;
        LookupMemberOn(e, recv, RecvType(recv), name, isStatic);
        Chain(e, recv);
    }

    // Whether name in t is a static member (const, enum member, or a method whose overloads are all static) or a nested type
    private static bool IsStaticMemberOf(TypeDeclSym t, string name)
    {
        foreach (var nested in t.Nested)
        {
            if (nested.Name == name) return true;
        }
        var ms = t.Lookup(name);
        if (ms == null) return false;
        foreach (var m in ms)
        {
            if (!m.IsStatic && !m.IsConst && m.Kind != SymKind.EnumMember) return false;
        }
        return true;
    }

    private static bool HasInheritedMember(TypeDeclSym t, string name)
    {
        foreach (var i in t.Interfaces)
        {
            if (i.Decl != null && (i.Decl.Lookup(name) != null || HasInheritedMember(i.Decl, name))) return true;
        }
        return false;
    }

    private static string NamespaceText(Node n)
    {
        if (n.Kind == NodeKind.Name) return n.Text;
        return NamespaceText(n.A!) + "." + n.Text;
    }

    // string is UTF-8; only .NET is UTF-16. Diagnostics for members that deal with positions mention the replacement
    private static string StringApiHint(string name)
    {
        switch (name)
        {
            case "this[]": return " (use new Utf8Bytes(s)[i] from TinySystem.Text, or foreach over s.EnumerateRunes())";
            case "Length": return " (use s.RuneCount() or new Utf8Bytes(s).Length from TinySystem.Text)";
            case "Substring": return " (use s.RuneSubstring(start, count) or Utf8Bytes.Slice from TinySystem.Text)";
            case "IndexOf": return " (use Contains or Split, or scan new Utf8Bytes(s) from TinySystem.Text)";
            case "GetEnumerator": return " (foreach over a string: use s.EnumerateRunes(), or scan new Utf8Bytes(s) from TinySystem.Text)";
        }
        return "";
    }

    // Members of object (the subset maps only ToString)
    private static bool IsObjectMemberName(string name) =>
        name == "Equals" || name == "GetHashCode" || name == "GetType" || name == "ReferenceEquals" || name == "MemberwiseClone";

    // If name on the receiver's type is a member that exists in .NET but not in the subset, the display name of the BCL type that declares it (null otherwise)
    private string? BclOwnerOf(TypeSym rt, bool isStatic, string name)
    {
        // Members of object: records have their own Equals / GetHashCode, and structs have ValueType's
        if (IsObjectMemberName(name) && rt.Kind != TypeKind.TypeParam)
        {
            if (rt.Decl != null && rt.Decl.IsRecord && (name == "Equals" || name == "GetHashCode")) return rt.Decl.FullName;
            if (rt.Decl != null && rt.Decl.IsStruct && (name == "Equals" || name == "GetHashCode")) return "System.ValueType";
            if (rt.Kind != TypeKind.String && rt.Kind != TypeKind.Int && rt.Kind != TypeKind.Float && rt.Kind != TypeKind.Char && rt.Kind != TypeKind.List
                && rt.Kind != TypeKind.Dict && rt.Kind != TypeKind.Array && rt.Kind != TypeKind.Enum) return "object";
        }
        string? key = Builtins.BclKey(Builtins.OwnerKey(rt, isStatic));
        if (rt.Kind == TypeKind.Enum && !isStatic) key = "System.Enum";
        if (key != null)
        {
            string? owner = Builtins.BclMemberOwner(key, name);
            if (owner != null) return owner;
        }
        // Extension methods from using System.Linq (System.Linq.Enumerable)
        if (!isStatic && _scope != null && _scope.Usings.Contains("System.Linq") && IsSequence(rt))
            return BclCatalog.MemberOwner("System.Linq.Enumerable", name);
        return null;
    }

    // A ValueTuple struct closed by C backend monomorphization (`ValueTuple_of_int_float`) is deconstructed the same as a tuple (elements are Item1 ...)
    internal static TypeSym TupleViewOf(TypeSym t)
    {
        if (t.Decl == null || !t.Decl.IsStruct || !t.Decl.Decl.File.IsLibrary || !t.Decl.Name.StartsWith("ValueTuple_of_")) return t;
        var view = new TypeSym(TypeKind.Tuple, "tuple");
        view.Args = new List<TypeSym>();
        view.Names = new List<string>();
        for (int i = 1; i <= 7; i++)
        {
            var f = t.Decl.Lookup("Item" + i);
            if (f == null) break;
            view.Args.Add(f[0].Type);
            view.Names.Add("");
        }
        return view;
    }

    private static bool IsReservedTupleName(string name)
    {
        if (name == "Rest") return true;
        var u = new Utf8Bytes(name);
        if (u.Length < 5 || !name.StartsWith("Item")) return false;
        for (int i = 4; i < u.Length; i++)
        {
            if (u[i] < '0' || u[i] > '9') return false;
        }
        return u[4] != '0';
    }

    // If the name of a built-in method (or a TinySystem.Linq extension method) exists in the .NET BCL, the display name of the type that declares it
    private string? BclOverloadOwner(Symbol m, Node call)
    {
        if (m.Builtin != "")
        {
            string? key = Builtins.BclKey(m.BuiltinOwner);
            if (key != null) return Builtins.BclMemberOwner(key, m.Name);
            return null;
        }
        // With using System.Linq, overloads missing from TinySystem.Linq belong to System.Linq.Enumerable
        if (m.IsExtension && _scope != null && _scope.Usings.Contains("System.Linq") && call.Count > 0)
        {
            var first = call.Item(0).A;
            if (first != null && first.Type != null && IsSequence(first.Type)) return BclCatalog.MemberOwner("System.Linq.Enumerable", m.Name);
        }
        return null;
    }

    private static bool IsNumberFormatConstant(Node arg, bool isFloat)
    {
        if (!arg.HasConst || arg.Const == null || arg.Const.Kind != ConstKind.String) return false;
        return arg.Const.S == "" || IsSupportedNumberFormat(arg.Const.S, isFloat);
    }

    private static bool IsEnumFormatConstant(Node arg)
    {
        if (!arg.HasConst || arg.Const == null || arg.Const.Kind != ConstKind.String) return false;
        string f = arg.Const.S;
        return f == "G" || f == "g" || f == "F" || f == "f" || f == "D" || f == "d";
    }

    // Element type of Dictionary Keys / Values (null for anything else)
    private static TypeSym? CollectionElement(Node? e)
    {
        if (e == null || e.Type == null || e.Type.Args == null || e.Type.Args.Count < 2) return null;
        if (e.Type.Kind == TypeKind.KeyCollection) return e.Type.Args[0];
        if (e.Type.Kind == TypeKind.ValueCollection) return e.Type.Args[1];
        return null;
    }

    private static bool AnyBclArg(Node call)
    {
        for (int i = 0; i < call.Count; i++)
        {
            var a = call.Item(i).A;
            if (a != null && a.Type != null && a.Type.IsBcl) return true;
        }
        return false;
    }

    private static bool IsSequence(TypeSym t) =>
        t.Kind == TypeKind.List || t.Kind == TypeKind.Array || t.Kind == TypeKind.Dict || t.Kind == TypeKind.HashSet
        || t.Kind == TypeKind.Queue || t.Kind == TypeKind.String || t.Kind == TypeKind.KeyCollection || t.Kind == TypeKind.ValueCollection;

    private void LookupMemberOn(Node e, Node recv, TypeSym rt, string name, bool isStatic)
    {
        if (rt.Kind == TypeKind.Tuple && !isStatic)
        {
            var el = TupleElement(rt, name);
            if (el != null)
            {
                e.Sym = el;
                e.Info = RefKind.Field;
                e.Type = el.Type;
                return;
            }
        }
        if (rt.Kind == TypeKind.TypeParam && !isStatic)
        {
            // Members of a type argument are looked up in the constraint types
            var cs = ConstraintsOf(rt);
            if (cs != null)
            {
                foreach (var c in cs)
                {
                    if (c.Decl != null && (c.Decl.Lookup(name) != null || HasInheritedMember(c.Decl, name)))
                    {
                        LookupMemberOn(e, recv, c, name, false);
                        return;
                    }
                }
                // Members of BCL interface constraints not in the subset (IComparable<T> etc.)
                foreach (var c in cs)
                {
                    if (!c.IsBcl) continue;
                    string? owner = Builtins.BclMemberOwner(c.BclKey, name);
                    if (owner == null) continue;
                    Error("TCS1002", "unsupported API: " + owner + "." + name, e);
                    e.Type = TypeSym.Bcl("");
                    e.Info = RefKind.Error;
                    return;
                }
            }
        }
        if (rt.Decl != null)
        {
            var members = rt.Decl.Lookup(name);
            if (members != null)
            {
                var first = members[0];
                // A const field and an enum member are static too
                bool memberStatic = first.IsStatic || first.IsConst || first.Kind == SymKind.EnumMember;
                if (first.Kind != SymKind.Method && memberStatic != isStatic)
                {
                    if (isStatic) Error("CS0120", "An object reference is required for the non-static field, method, or property '" + rt.Decl.Name + "." + name + "'", e);
                    else Error("CS0176", "Member '" + rt.Decl.Name + "." + name + "' cannot be accessed with an instance reference; qualify it with a type name instead", e);
                }
                BindMemberRef(e, recv, rt.Decl, members, true, false);
                return;
            }
            if (isStatic)
            {
                foreach (var nested in rt.Decl.Nested)
                {
                    if (nested.Name == name)
                    {
                        e.Info = RefKind.Type;
                        e.Type = TypeSym.OfDecl(nested, TypeArgsOf(e));
                        return;
                    }
                }
            }
            if (!isStatic && name == "ToString")
            {
                // Stringifying a class / record / struct / interface that does not override ToString (C# writes the type name or the record's members)
                if (rt.Kind != TypeKind.Enum)
                {
                    Error("TCS1001", "unsupported syntax: UnsupportedToString(" + rt.FullDisplay() + ")", e);
                    e.Info = RefKind.MethodGroup;
                    e.Cands = Builtins.Lookup(TypeSym.ObjectType, name, false);
                    e.Type = TypeSym.MethodGroupType;
                    return;
                }
                var obj = Builtins.Lookup(TypeSym.ObjectType, name, false);
                if (obj != null && !rt.IsValueType || rt.Kind == TypeKind.Enum)
                {
                    var list = Builtins.Lookup(rt.Kind == TypeKind.Enum ? new TypeSym(TypeKind.Enum, "enum") : TypeSym.ObjectType, name, false)!;
                    e.Info = RefKind.MethodGroup;
                    e.Cands = list;
                    e.Type = TypeSym.MethodGroupType;
                    return;
                }
            }
            if (rt.Kind == TypeKind.Interface && !isStatic)
            {
                // Members of inherited interfaces
                foreach (var bi in rt.Decl.Interfaces)
                {
                    if (bi.Decl != null && (bi.Decl.Lookup(name) != null || HasInheritedMember(bi.Decl, name)))
                    {
                        LookupMemberOn(e, recv, bi, name, false);
                        return;
                    }
                }
            }
        }
        var builtins = Builtins.Lookup(rt, name, isStatic);
        if (builtins != null)
        {
            var first = builtins[0];
            if (first.Kind == SymKind.Method)
            {
                e.Info = RefKind.MethodGroup;
                e.Cands = builtins;
                e.Type = TypeSym.MethodGroupType;
                return;
            }
            e.Sym = first;
            e.Info = first.Kind == SymKind.Field ? RefKind.Field : RefKind.Property;
            e.Type = first.Type.Subst(rt.Args, null);
            if (first.IsConst && first.ConstVal != null)
            {
                e.HasConst = true;
                e.Const = first.ConstVal;
            }
            return;
        }
        // Extension methods
        if (!isStatic && _c.Extensions.TryGetValue(name, out var exts))
        {
            e.Info = RefKind.MethodGroup;
            e.Cands = exts;
            e.Type = TypeSym.MethodGroupType;
            e.ExtGroup = true;
            return;
        }
        if (rt.Kind == TypeKind.String && name == "Length")
        {
            Error("TCS1002", "unsupported API: string.Length" + StringApiHint("Length"), e);
            e.Type = TypeSym.ErrorType;
            return;
        }
        string? bclOwner = BclOwnerOf(rt, isStatic, name);
        if (bclOwner != null) Error("TCS1002", "unsupported API: " + bclOwner + "." + name + (bclOwner == "string" ? StringApiHint(name) : ""), e);
        else Error("CS1061", "'" + rt.Display() + "' does not contain a definition for '" + name + "'", e);
        e.Info = RefKind.Error;
        e.Type = TypeSym.ErrorType;
        // For BCL members whose value type is known, keep the type so the following expression can be checked too (.Length of string.Empty etc.)
        if (bclOwner == "string" && name == "Empty") e.Type = TypeSym.StringType;
    }

    // a?.b: null if the receiver is null. A value-type member becomes T?
    private void BindConditionalMember(Node e)
    {
        var recv = e.A!;
        var rt = recv.Type!;
        if (rt.IsError)
        {
            e.Type = TypeSym.ErrorType;
            return;
        }
        if (!rt.IsNullable)
        {
            Error("CS0023", "Operator '?' cannot be applied to operand of type '" + rt.Display() + "'", e);
        }
        var inner = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
        LookupMemberOn(e, recv, inner, e.Text, false);
        if (recv.CondChain) recv.CondTop = false;
        e.CondChain = true;
        e.CondTop = true;
        Lift(e);
    }

    // Lift the type of an expression inside a ?. chain (value types become T?)
    private static void Lift(Node e)
    {
        var t = e.Type!;
        e.Type2 = t;
        // A method group is not a value (Call's Info is a CallKind, so it is not compared)
        if (e.Kind != NodeKind.Call && e.Info == RefKind.MethodGroup) return;
        if (t.IsValueType && t.Kind != TypeKind.Nullable && t.Kind != TypeKind.Void) e.Type = TypeSym.NullableOf(t);
    }

    // Type of the receiver (inside a ?. chain, the type before lifting)
    private static TypeSym RecvType(Node recv)
    {
        if (recv.CondChain && recv.Type2 != null) return recv.Type2;
        return recv.Type!;
    }

    // If the receiver is a ?. chain, add this expression to the chain too
    private static void Chain(Node e, Node recv)
    {
        if (!recv.CondChain) return;
        recv.CondTop = false;
        e.CondChain = true;
        e.CondTop = true;
        Lift(e);
    }

    // ---- Calls ----

    private void BindCall(Node e)
    {
        if (e.Text == "with")
        {
            // record with: clone, then update the members
            BindExpr(e.A!, null);
            var wt = e.A!.Type!;
            if (!wt.IsError && (wt.Decl == null || !wt.Decl.IsRecord && !wt.Decl.IsStruct))
                Error("CS8858", "The receiver type '" + wt.Display() + "' is not a valid record type and is not a struct type", e);
            e.Type = wt;
            if (e.B != null && !wt.IsError) BindObjectInitializer(e.B, wt);
            return;
        }
        if (IsNameofOperator(e))
        {
            BindNameof(e);
            return;
        }
        var callee = e.A!;
        bool receiverBound = false;
        if (callee.Kind == NodeKind.Member && callee.Text == "Invoke" && callee.List == null)
        {
            // d.Invoke(x) and d?.Invoke(x) are delegate invocations
            BindExpr(callee.A!, null);
            if (callee.A!.Type!.Kind == TypeKind.Delegate)
            {
                e.Value = callee.Value;
                e.A = callee.A;
                callee = e.A;
            }
            // Invoke is a member of something else: binding the member binds its receiver a second time
            else receiverBound = true;
        }
        if (callee.Type == null)
        {
            if (receiverBound) _quiet++;
            BindExpr(callee, null);
            if (receiverBound) _quiet--;
        }
        // list.Count(pred): for a member that cannot be called (a property), look for an extension method
        if (callee.Kind == NodeKind.Member && (callee.Info == RefKind.Field || callee.Info == RefKind.Property) && callee.Type != null && callee.Type.Kind != TypeKind.Delegate
            && _c.Extensions.TryGetValue(callee.Text, out var extCands))
        {
            callee.Info = RefKind.MethodGroup;
            callee.Cands = extCands;
            callee.Sym = null;
            callee.HasConst = false;
            callee.Type = TypeSym.MethodGroupType;
            callee.ExtGroup = true;
        }
        var ct = callee.Type!;
        if (callee.Info == RefKind.MethodGroup && callee.Cands != null)
        {
            Node? receiver = callee.Kind == NodeKind.Member ? callee.A : null;
            bool conditional = callee.CondChain;
            TypeSym? recvType = receiver != null ? RecvType(receiver) : null;
            if (callee.Kind == NodeKind.Member && callee.Value == 1 && recvType != null && recvType.Kind == TypeKind.Nullable) recvType = recvType.Elem;
            bool isExt = callee.ExtGroup;
            var cands = callee.Cands;
            Symbol? m;
            if (isExt)
            {
                if (callee.List != null) _explicitTypeArgs = TypeArgsOf(callee);
                var extRecv = receiver!;
                if (extRecv.CondChain && extRecv.Type2 != null)
                {
                    // A receiver inside a ?. chain is passed with its type before lifting
                    extRecv = MakeConv(extRecv, extRecv.Type2, ConvKind.Identity);
                }
                else if (callee.Value == 1 && extRecv.Type != null && extRecv.Type.Kind == TypeKind.Nullable)
                {
                    // x?.Ext(): the extension method receives the value inside the T?
                    var unwrapped = MakeConv(extRecv, extRecv.Type.Elem, ConvKind.Identity);
                    extRecv = unwrapped;
                }
                m = ResolveExtension(cands, e, extRecv, callee);
                e.Info = CallKind.Extension;
            }
            else
            {
                var explicitArgs = callee.List != null ? TypeArgsOf(callee) : null;
                _explicitTypeArgs = explicitArgs;
                int diagMark = _c.Diags.Items.Count;
                int foundMark = _found.Count;
                int mainMark = _mainRefs.Count;
                m = ResolveCall(cands, e, recvType, callee);
                if (m != null && m.Builtin != "") e.Info = CallKind.Builtin;
                // Enum.ToString formats are only the constants "G" / "F" / "D" (lowercase too)
                if (m != null && m.Builtin == "Enum.ToStringFormat" && !IsEnumFormatConstant(e.Item(0).A!))
                    Error("TCS1002", "unsupported API: System.Enum.ToString", receiver != null ? receiver : e);
                // Numeric ToString(format) accepts only constant standard formats (same as interpolation formats)
                else if (m != null && (m.Builtin == "Float.ToStringFormat" || m.Builtin == "Int.ToStringFormat") && !IsNumberFormatConstant(e.Item(0).A!, m.Builtin == "Float.ToStringFormat"))
                    Error("TCS1002", "unsupported API: " + (m.Builtin == "Float.ToStringFormat" ? "float" : "int") + ".ToString", receiver != null ? receiver : e);
                else e.Info = CallKind.Method;
                // If no instance method applies, look for extension methods (C# §12.8.10.3)
                if (m == null && receiver != null && receiver.Info != RefKind.Type && callee.Kind == NodeKind.Member && callee.Value != 1
                    && _c.Extensions.TryGetValue(callee.Text, out var fallback) && AnyVisibleExtension(fallback))
                {
                    _c.Diags.Truncate(diagMark);
                    // The arguments are bound again: what the first binding noted about them goes with its diagnostics
                    while (_found.Count > foundMark) _found.RemoveAt(_found.Count - 1);
                    while (_mainRefs.Count > mainMark) _mainRefs.RemoveAt(_mainRefs.Count - 1);
                    callee.Cands = fallback;
                    callee.ExtGroup = true;
                    _explicitTypeArgs = explicitArgs;
                    m = ResolveExtension(fallback, e, receiver, callee);
                    e.Info = CallKind.Extension;
                    isExt = true;
                }
            }
            e.Sym = m;
            if (m == null)
            {
                e.Type = TypeSym.ErrorType;
                return;
            }
            if (m.Owner != null && !m.IsStatic && receiver == null && _static && !isExt)
            {
                Error("CS0120", "An object reference is required for the non-static field, method, or property '" + m.Owner.Name + "." + m.Name + "'", callee);
            }
            else if (m.Owner != null && !m.IsStatic && receiver == null && !isExt) CheckThisInLambda(callee);
            if (receiver != null && receiver.Info == RefKind.Type && !m.IsStatic && !isExt)
            {
                Error("CS0120", "An object reference is required for the non-static field, method, or property '" + m.Name + "'", callee);
            }
            if (receiver != null && receiver.Info != RefKind.Type && m.IsStatic && m.Builtin == "" && !isExt)
            {
                Error("CS0176", "Member '" + m.Name + "' cannot be accessed with an instance reference; qualify it with a type name instead", callee);
            }
            var ret = m.Type;
            ret = ret.Subst(recvType != null ? recvType.Args : null, e.TypeArgs);
            if (m.Builtin == "Delegate.Invoke" && recvType != null) ret = recvType.Ret!;
            e.Type = ret;
            if (conditional)
            {
                callee.CondTop = false;
                e.CondChain = true;
                e.CondTop = true;
                Lift(e);
            }
            return;
        }
        if (ct.Kind == TypeKind.Delegate)
        {
            e.Info = CallKind.Delegate;
            var ps = ct.Args!;
            int n = e.Count;
            if (n != ps.Count) Error("CS1593", "Delegate '" + ct.Display() + "' does not take " + n + " arguments", e);
            for (int i = 0; i < n; i++)
            {
                var arg = e.Item(i);
                if (i < ps.Count) arg.A = BindValue(arg.A!, ps[i]);
                else BindExpr(arg.A!, null);
                arg.Type = arg.A!.Type;
                if (Checking(arg)) CheckDouble(arg);
            }
            e.Type = ct.Ret;
            // d?.Invoke(): a ?. chain (a value-type return value becomes T?)
            if (e.Value == 1)
            {
                if (callee.CondChain) callee.CondTop = false;
                e.CondChain = true;
                e.CondTop = true;
                Lift(e);
            }
            else Chain(e, callee);
            return;
        }
        if (callee.Info == RefKind.Namespace) Error("CS0234", "The type or namespace name '" + callee.Text + "' does not exist in the namespace", callee);
        else if (!ct.IsError) Error("CS0149", "Method name expected", callee);
        if (e.List != null)
        {
            foreach (var a in e.List)
            {
                if (a.A != null && a.A.Kind != NodeKind.PatDecl && a.A.Kind != NodeKind.PatDiscard) BindExpr(a.A, null);
            }
        }
        e.Type = TypeSym.ErrorType;
    }

    // nameof is not a keyword, so nameof(x) is also a call of the simple name nameof.
    // It is the nameof operator only when it has one plain argument and the name, looked up as invoked, finds nothing (C# §12.8.23).
    // A verbatim @nameof is never the operator: @ makes it an identifier with no contextual meaning (§6.4.3).
    // A lookup for an invocation drops members that cannot be invoked (§12.5.1), so only a local, a method, or a field or property of delegate type makes it an ordinary call
    private bool IsNameofOperator(Node call)
    {
        var callee = call.A!;
        if (callee.Kind != NodeKind.Name || callee.Text != "nameof" || callee.Verbatim || callee.List != null || call.Count != 1 || call.Item(0).Flags != 0) return false;
        if (LookupLocal("nameof", null) != null) return false;
        var t = _type;
        while (t != null)
        {
            if (HasInvocable(t.Lookup("nameof"), false)) return false;
            t = t.Outer;
        }
        foreach (var usingType in _d.StaticUsingTypes(_scope!))
        {
            if (HasInvocable(usingType.Lookup("nameof"), true)) return false;
        }
        return true;
    }

    // Whether the members include one that can be invoked: a method, or a field or property of delegate type (using static imports only static ones)
    private static bool HasInvocable(List<Symbol>? members, bool staticOnly)
    {
        if (members == null) return false;
        foreach (var m in members)
        {
            if (staticOnly && !m.IsStatic) continue;
            if (m.Kind == SymKind.Method || (m.Kind == SymKind.Field || m.Kind == SymKind.Property) && m.Type.Kind == TypeKind.Delegate) return true;
        }
        return false;
    }

    // The argument is bound first, and its form is checked only when it binds without a C# error (as Roslyn does),
    // so an error in the expression itself is reported instead of CS8081 / CS8082 / CS8084
    private void BindNameof(Node e)
    {
        var arg = e.Item(0).A!;
        var nonName = NonNamePart(arg, true);
        int save = _c.Diags.Items.Count;
        // A target-typed expression (a lambda, default, new(), []) is never a name, and nameof gives it no target to bind to
        if (!IsTargetTyped(arg))
        {
            var saveNameof = _nameof;
            _nameof = true;
            BindExpr(arg, null);
            _nameof = saveNameof;
        }
        // nameof only reads the name and does not call the API (BCL members not in the subset can be written too)
        var kept = new List<Diagnostic>();
        bool bindError = false;
        for (int i = save; i < _c.Diags.Items.Count; i++)
        {
            var d = _c.Diags.Items[i];
            if (d.Code == "TCS1002") continue;
            kept.Add(d);
            if (d.IsError && d.Code.StartsWith("CS")) bindError = true;
        }
        _c.Diags.Truncate(save);
        foreach (var d in kept)
        {
            _c.Diags.Items.Add(d);
            if (d.IsError) _c.Diags.ErrorCount++;
        }
        if (!bindError)
        {
            if (nonName == arg) Error("CS8081", "Expression does not have a name.", arg);
            else if (nonName != null) Error("CS8082", "Sub-expression cannot be used in an argument to nameof.", nonName);
            else if (arg.Type!.Kind == TypeKind.MethodGroup && arg.List != null) Error("CS8084", "Type parameters are not allowed on a method group as an argument to 'nameof'.", arg);
            else if (arg.ExtGroup)
            {
                // The receiver's type has no member of this name, so the name is only that of extension methods, which nameof cannot name.
                // When none of them accepts the receiver, the name is not found at all
                var recvType = RecvType(arg.A!);
                if (AnyExtensionAccepts(arg.Cands!, recvType)) Error("CS8093", "Extension method groups are not allowed as an argument to 'nameof'.", arg);
                else Error("CS1061", "'" + recvType.Display() + "' does not contain a definition for '" + arg.Text + "'", arg);
            }
        }
        e.Info = CallKind.Nameof;
        e.Type = TypeSym.StringType;
        e.HasConst = true;
        e.Const = ConstValue.OfString(nonName == null ? arg.Text : "");
    }

    // The part of a nameof argument that keeps it from having the form of a name (C# §12.8.23), or null if it has that form.
    // A name is a simple name, or a member access whose receiver is a name, this, or a predefined type. With `!` or ?. it is not a name
    private static Node? NonNamePart(Node e, bool top)
    {
        if (e.NullForgiving || IsConditionalAccess(e)) return e;
        switch (e.Kind)
        {
            case NodeKind.Name:
                // A predefined type (int of int.MaxValue) is a Name with Value = 1, and it names nothing on its own
                return top && e.Value == 1 ? e : null;
            case NodeKind.Member:
                return NonNamePart(e.A!, false);
            case NodeKind.This:
                return top ? e : null;
        }
        return e;
    }

    // Whether the expression is a ?. / ?[ chain: C# makes the whole chain after the first ?. one conditional access, which is not a member access
    private static bool IsConditionalAccess(Node e)
    {
        for (var n = e; n.Kind == NodeKind.Member || n.Kind == NodeKind.Index || n.Kind == NodeKind.Call; n = n.A!)
        {
            if (n.Kind != NodeKind.Call && n.Value == 1) return true;
        }
        return false;
    }

    // Whether an argument is an expression whose type is not determined on its own (target-typed)
    private static bool IsTargetTyped(Node a)
    {
        switch (a.Kind)
        {
            case NodeKind.Lambda:
            case NodeKind.NullLit:
            case NodeKind.CollectionExpr:
                return true;
            case NodeKind.DefaultLit:
                return a.A == null;
            case NodeKind.New:
                return a.A == null;
            case NodeKind.Paren:
                return IsTargetTyped(a.A!);
        }
        return false;
    }

    // Bind arguments first (target-typed expressions later)
    private void PreBindArgs(Node call)
    {
        if (call.List == null) return;
        foreach (var arg in call.List)
        {
            var a = arg.A!;
            if (arg.Has(Mods.Out))
            {
                if (a.Kind == NodeKind.PatDecl)
                {
                    bool isVar = a.A!.Kind == NodeKind.TypeName && a.A.Text == "var" && a.A.List == null && a.A.A == null;
                    a.Type = isVar ? null : _d.ResolveType(a.A, _scope!);
                }
                else if (a.Kind == NodeKind.PatDiscard)
                {
                    a.Type = null;
                }
                else
                {
                    BindExpr(a, null);
                    CheckAssignable(a);
                }
                continue;
            }
            if (arg.Has(Mods.Ref) || arg.Has(Mods.In)) Unsupported(arg.Has(Mods.Ref) ? "RefArgument" : "InArgument", arg);
            if (!IsTargetTyped(a)) BindExpr(a, null);
        }
    }

    // Whether argument a can be passed to parameter type p
    private bool ArgApplicable(Node arg, TypeSym p, bool isOut)
    {
        var a = arg.A!;
        if (isOut != arg.Has(Mods.Out)) return false;
        if (isOut)
        {
            if (a.Kind == NodeKind.PatDiscard) return true;
            if (a.Kind == NodeKind.PatDecl) return a.Type == null || TypeSym.Same(a.Type, p) || p.ContainsTypeParam();
            return a.Type == null || TypeSym.Same(a.Type, p) || a.Type.IsError || p.ContainsTypeParam();
        }
        if (IsTargetTyped(a))
        {
            // IsTargetTyped looks through every pair of parentheses, so the kind is read the same way: PreBindArgs left this argument unbound, and it has no type to fall back on
            var k = a;
            while (k.Kind == NodeKind.Paren) k = k.A!;
            switch (k.Kind)
            {
                case NodeKind.Lambda:
                    if (p.Kind == TypeKind.TypeParam) return true;
                    if (p.Kind != TypeKind.Delegate || p.Args!.Count != k.Count) return false;
                    return LambdaFits(k, p);
                case NodeKind.NullLit:
                    return p.IsNullable || p.Kind == TypeKind.TypeParam;
                case NodeKind.CollectionExpr:
                    return p.Kind == TypeKind.List || p.Kind == TypeKind.Array || p.Kind == TypeKind.HashSet || p.Kind == TypeKind.TypeParam;
                case NodeKind.DefaultLit:
                    return true;
                case NodeKind.New:
                    return p.Kind == TypeKind.Class || p.Kind == TypeKind.Struct || p.Kind == TypeKind.List || p.Kind == TypeKind.Dict || p.Kind == TypeKind.HashSet || p.Kind == TypeKind.Queue;
            }
        }
        var t = a.Type!;
        if (t.Kind == TypeKind.MethodGroup)
        {
            if (p.Kind == TypeKind.TypeParam) return true;
            if (p.Kind != TypeKind.Delegate) return false;
            return a.Cands == null || FindMethodForDelegate(a.Cands, p) != null || p.ContainsTypeParam();
        }
        if (p.ContainsTypeParam()) return true;
        return ImplicitKind(a, t, p) >= 0;
    }

    // Overload resolution. Binds the call's arguments (Arg) and converts them to the chosen method's parameter types
    // Type arguments given explicitly in the call (M<int>(x)). Valid only during ResolveCall
    private List<TypeSym>? _explicitTypeArgs;

    private Symbol? ResolveCall(List<Symbol> cands, Node call, TypeSym? recvType, Node at)
    {
        var explicitArgs = _explicitTypeArgs;
        _explicitTypeArgs = null;
        PreBindArgs(call);
        int n = call.Count;
        var applicable = new List<Symbol>();
        var inferred = new List<List<TypeSym>?>();
        foreach (var m in cands)
        {
            if (m.Kind != SymKind.Method && m.Kind != SymKind.Ctor) continue;
            if (n > m.ParamCount || n < m.RequiredParamCount) continue;
            List<TypeSym>? margs = null;
            if (explicitArgs != null)
            {
                if (m.TypeParams == null || m.TypeParams.Count != explicitArgs.Count) continue;
                margs = explicitArgs;
            }
            else if (m.TypeParams != null || HasMethodTypeParam(m))
            {
                margs = InferTypeArgs(m, call, recvType);
                if (margs == null) continue;
            }
            bool ok = true;
            for (int i = 0; i < n; i++)
            {
                var p = m.Params![i];
                var pt = p.Type.Subst(recvType != null ? recvType.Args : null, margs);
                if (!ArgApplicable(call.Item(i), pt, p.IsOut))
                {
                    ok = false;
                    break;
                }
            }
            if (!ok) continue;
            applicable.Add(m);
            inferred.Add(margs);
        }
        if (applicable.Count == 0)
        {
            string name = cands.Count > 0 ? cands[0].Name : "?";
            if (cands.Count > 0 && cands[0].Kind == SymKind.Ctor) name = cands[0].Owner != null ? cands[0].Owner!.Name : "?";
            bool anyArity = false;
            foreach (var m in cands)
            {
                if (n <= m.ParamCount && n >= m.RequiredParamCount) anyArity = true;
            }
            // An overload of a built-in method that is not in the subset (it exists in .NET)
            string? bclOwner = cands.Count > 0 ? BclOverloadOwner(cands[0], call) : null;
            // Passing Dictionary Keys / Values to string.Join: if the element type cannot be stringified, report that diagnostic first
            var joinElem = cands.Count > 0 && cands[0].Builtin.StartsWith("String.Join") && n == 2 ? CollectionElement(call.Item(1).A) : null;
            if (joinElem != null && (joinElem.Kind == TypeKind.Class || joinElem.Kind == TypeKind.Struct || joinElem.Kind == TypeKind.Interface))
                Error("TCS1001", "unsupported syntax: UnsupportedToString(" + joinElem.FullDisplay() + ")", call.Item(1).A!);
            else if (bclOwner != null) Error("TCS1002", "unsupported API: " + bclOwner + "." + cands[0].Name, at);
            else if (!anyArity) Error("CS1501", "No overload for method '" + name + "' takes " + n + " arguments", at);
            else Error("CS1503", "Argument type mismatch for '" + name + "'", at);
            BindRemainingArgs(call);
            return null;
        }
        int best = 0;
        for (int i = 1; i < applicable.Count; i++)
        {
            int cmp = Better(applicable[i], applicable[best], call, recvType, inferred[i], inferred[best]);
            if (cmp > 0) best = i;
        }
        // Ambiguity check
        for (int i = 0; i < applicable.Count; i++)
        {
            if (i == best) continue;
            if (Better(applicable[best], applicable[i], call, recvType, inferred[best], inferred[i]) <= 0)
            {
                Error("CS0121", "The call is ambiguous between the following methods or properties: '" + applicable[best].Name + "'", at);
                break;
            }
        }
        var chosen = applicable[best];
        // A built-in call that passes a BCL value not in the subset (StringComparison.Ordinal, Comparer<T>.Default, etc.) is a different .NET overload
        if (AnyBclArg(call))
        {
            string? bclOwner = BclOverloadOwner(chosen, call);
            if (bclOwner != null) Error("TCS1002", "unsupported API: " + bclOwner + "." + chosen.Name, at);
        }
        call.TypeArgs = inferred[best];
        ApplyArgs(chosen, call, recvType, inferred[best]);
        return chosen;
    }

    private static bool HasMethodTypeParam(Symbol m)
    {
        if (m.Params == null) return false;
        foreach (var p in m.Params)
        {
            if (ContainsMethodParam(p.Type)) return true;
        }
        return ContainsMethodParam(m.Type);
    }

    private static bool ContainsMethodParam(TypeSym t)
    {
        if (t.Kind == TypeKind.TypeParam) return t.IsMethodParam;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (ContainsMethodParam(a)) return true;
            }
        }
        if (t.Ret != null) return ContainsMethodParam(t.Ret);
        return false;
    }

    private void BindRemainingArgs(Node call)
    {
        if (call.List == null) return;
        foreach (var arg in call.List)
        {
            var a = arg.A!;
            if (a.Type == null && a.Kind != NodeKind.PatDecl && a.Kind != NodeKind.PatDiscard && a.Kind != NodeKind.Lambda)
            {
                BindExpr(a, null);
            }
            if (a.Kind == NodeKind.PatDecl)
            {
                var l = LocalOf(a, a.Text, a.Type ?? TypeSym.ErrorType);
                Track(l);
                a.Local = l;
                DeclareLocal(l, a);
            }
        }
    }

    // 1 if a is better than b, -1 if worse, 0 if undecided
    private int Better(Symbol a, Symbol b, Node call, TypeSym? recvType, List<TypeSym>? ia, List<TypeSym>? ib)
    {
        int n = call.Count;
        bool aBetter = false;
        bool bBetter = false;
        for (int i = 0; i < n; i++)
        {
            var arg = call.Item(i).A!;
            var pa = a.Params![i].Type.Subst(recvType != null ? recvType.Args : null, ia);
            var pb = b.Params![i].Type.Subst(recvType != null ? recvType.Args : null, ib);
            if (TypeSym.Same(pa, pb)) continue;
            int c = BetterConversion(arg, pa, pb);
            if (c > 0) aBetter = true;
            else if (c < 0) bBetter = true;
        }
        if (aBetter && !bBetter) return 1;
        if (bBetter && !aBetter) return -1;
        if (aBetter && bBetter) return 0;
        // Non-generic is better
        bool ag = ia != null;
        bool bg = ib != null;
        if (!ag && bg) return 1;
        if (ag && !bg) return -1;
        // The one whose declared parameter type is not a type argument is more specific (Pick(T) and Pick(string) in G<string>)
        int ta = 0;
        int tb = 0;
        for (int i = 0; i < n; i++)
        {
            if (a.Params![i].Type.ContainsTypeParam()) ta++;
            if (b.Params![i].Type.ContainsTypeParam()) tb++;
        }
        if (ta < tb) return 1;
        if (tb < ta) return -1;
        // Not using omitted arguments is better
        bool aDefaults = a.ParamCount > n;
        bool bDefaults = b.ParamCount > n;
        if (!aDefaults && bDefaults) return 1;
        if (aDefaults && !bDefaults) return -1;
        return 0;
    }

    private int BetterConversion(Node arg, TypeSym t1, TypeSym t2)
    {
        var s = arg.Type;
        if (s != null && !IsTargetTyped(arg))
        {
            if (TypeSym.Same(s, t1)) return 1;
            if (TypeSym.Same(s, t2)) return -1;
        }
        if (arg.Kind == NodeKind.Lambda && t1.Kind == TypeKind.Delegate && t2.Kind == TypeKind.Delegate)
        {
            // A delegate that returns a value is better than one that returns nothing. Inferred lambda return type X: Func<.., X> is better; otherwise the better conversion between the return types
            if (t1.Ret == null || t2.Ret == null || TypeSym.Same(t1.Ret, t2.Ret)) return 0;
            if (t2.Ret.Kind == TypeKind.Void) return 1;
            if (t1.Ret.Kind == TypeKind.Void) return -1;
            var x = LambdaReturnFor(arg, t1);
            if (x != null)
            {
                bool s1 = TypeSym.Same(x, t1.Ret);
                bool s2 = TypeSym.Same(x, t2.Ret);
                if (s1 && !s2) return 1;
                if (s2 && !s1) return -1;
            }
            bool r12 = IsImplicitlyConvertible(t1.Ret, t2.Ret);
            bool r21 = IsImplicitlyConvertible(t2.Ret, t1.Ret);
            if (r12 && !r21) return 1;
            if (r21 && !r12) return -1;
            return 0;
        }
        bool t1to2 = IsImplicitlyConvertible(t1, t2);
        bool t2to1 = IsImplicitlyConvertible(t2, t1);
        if (t1to2 && !t2to1) return 1;
        if (t2to1 && !t1to2) return -1;
        return 0;
    }

    // Maximum index + 1 of the method type arguments appearing in the type (at least at)
    private static int MethodParamCount(TypeSym t, int at)
    {
        if (t.Kind == TypeKind.TypeParam && t.IsMethodParam && t.Index + 1 > at) at = t.Index + 1;
        if (t.Args != null)
        {
            foreach (var a in t.Args) at = MethodParamCount(a, at);
        }
        if (t.Ret != null) at = MethodParamCount(t.Ret, at);
        return at;
    }

    // Infer method type arguments from the arguments. null if they cannot be inferred
    private List<TypeSym>? InferTypeArgs(Symbol m, Node call, TypeSym? recvType)
    {
        int count = m.TypeParams != null ? m.TypeParams.Count : 1;
        if (m.TypeParams == null)
        {
            // Built-in generic methods (string.Join<T>, <TKey, TValue> of TinySystem.Dict): number of type arguments in the parameters and return value
            count = MethodParamCount(m.Type, 0);
            if (m.Params != null)
            {
                foreach (var p in m.Params) count = MethodParamCount(p.Type, count);
            }
            if (count == 0) count = 1;
        }
        var result = new List<TypeSym?>();
        for (int i = 0; i < count; i++) result.Add(null);
        int n = call.Count;
        // Phase 1: arguments other than lambdas
        for (int i = 0; i < n && i < m.ParamCount; i++)
        {
            var a = call.Item(i).A!;
            if (IsTargetTyped(a) || a.Type == null) continue;
            if (call.Item(i).Has(Mods.Out)) continue;
            var pt = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
            Unify(pt, a.Type, result);
        }
        // Phase 2: return types of lambdas and method groups
        for (int i = 0; i < n && i < m.ParamCount; i++)
        {
            var a = call.Item(i).A!;
            if (a.Type != null && a.Type.Kind == TypeKind.MethodGroup && a.Cands != null)
            {
                var mpt = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
                if (mpt.Kind != TypeKind.Delegate || mpt.Ret == null || !ContainsMethodParam(mpt.Ret)) continue;
                var ps2 = new List<TypeSym>();
                bool ready2 = true;
                foreach (var pa in mpt.Args!)
                {
                    var s2 = SubstPartial(pa, result);
                    if (s2 == null)
                    {
                        ready2 = false;
                        break;
                    }
                    ps2.Add(s2);
                }
                if (!ready2) continue;
                foreach (var cm in a.Cands)
                {
                    if (cm.ParamCount != ps2.Count || cm.TypeParams != null) continue;
                    bool same = true;
                    for (int k = 0; k < ps2.Count; k++)
                    {
                        if (!TypeSym.Same(cm.Params![k].Type, ps2[k])) same = false;
                    }
                    if (!same) continue;
                    Unify(mpt.Ret, cm.Type, result);
                    break;
                }
                continue;
            }
            if (a.Kind != NodeKind.Lambda) continue;
            var pt = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
            if (pt.Kind != TypeKind.Delegate || pt.Ret == null) continue;
            if (!ContainsMethodParam(pt.Ret)) continue;
            // Whether the parameter types are fixed
            bool ready = true;
            var ps = new List<TypeSym>();
            foreach (var pa in pt.Args!)
            {
                var s = SubstPartial(pa, result);
                if (s == null)
                {
                    ready = false;
                    break;
                }
                ps.Add(s);
            }
            if (!ready || ps.Count != a.Count) continue;
            var retType = InferLambdaReturn(a, ps);
            if (retType != null) Unify(pt.Ret, retType, result);
        }
        var final = new List<TypeSym>();
        foreach (var r in result)
        {
            if (r == null) return null;
            final.Add(r);
        }
        return final;
    }

    private TypeSym? SubstPartial(TypeSym t, List<TypeSym?> inferred)
    {
        if (t.Kind == TypeKind.TypeParam && t.IsMethodParam)
        {
            if (t.Index < inferred.Count) return inferred[t.Index];
            return null;
        }
        if (!ContainsMethodParam(t)) return t;
        var args = new List<TypeSym>();
        foreach (var r in inferred)
        {
            if (r == null) return null;
            args.Add(r);
        }
        return t.Subst(null, args);
    }

    private static void Unify(TypeSym p, TypeSym a, List<TypeSym?> result)
    {
        if (p.Kind == TypeKind.TypeParam && p.IsMethodParam)
        {
            if (p.Index < result.Count && result[p.Index] == null && a.Kind != TypeKind.Null) result[p.Index] = a;
            return;
        }
        if (p.Args != null && a.Args != null && p.Kind == a.Kind && p.Args.Count == a.Args.Count)
        {
            for (int i = 0; i < p.Args.Count; i++) Unify(p.Args[i], a.Args[i], result);
        }
        if (p.Ret != null && a.Ret != null) Unify(p.Ret, a.Ret, result);
    }

    // Return type when the lambda is bound with the delegate's parameter types (VoidType for void, null if unknown or if the body fits every return type)
    private TypeSym? LambdaReturnFor(Node lambda, TypeSym del)
    {
        if (del.Args == null || del.Args.Count != lambda.Count) return null;
        foreach (var a in del.Args)
        {
            if (a.ContainsTypeParam()) return null;
        }
        return InferLambdaReturn(lambda, del.Args);
    }

    // Whether the lambda can be converted to this delegate (whether the return type matches)
    private bool LambdaFits(Node lambda, TypeSym del)
    {
        if (del.Ret == null || del.Ret.ContainsTypeParam()) return true;
        var x = LambdaReturnFor(lambda, del);
        if (x == null || x.IsError) return true;
        if (del.Ret.Kind == TypeKind.Void)
        {
            // An expression body must be an expression that can be an expression statement (a call etc.). A block must have no value in its returns
            if (lambda.A != null) return IsStatementExpression(lambda.A);
            return x.Kind == TypeKind.Void;
        }
        if (x.Kind == TypeKind.Void) return false;
        if (x.Kind == TypeKind.Null) return del.Ret.IsNullable;
        return ImplicitKind(_trialBody != null && _trialBody.HasConst ? _trialBody : null, x, del.Ret) >= 0;
    }

    private static bool IsStatementExpression(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.Assign:
            case NodeKind.Call:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
            case NodeKind.New:
                return true;
        }
        return false;
    }

    // The expression body of the lambda the last trial bound (null for a block body): what LambdaFits reads the constant of
    private Node? _trialBody;

    // Trial-bind the lambda body to find its return type. The trial binds a copy, so the lambda stays as written and its diagnostics are discarded:
    // the binding that converts the lambda to its delegate type binds every expression of the body
    private TypeSym? InferLambdaReturn(Node lambda, List<TypeSym> ps)
    {
        int save = _c.Diags.Items.Count;
        var del = TypeSym.Delegate(ps, TypeSym.ErrorType);
        var trial = lambda.CloneTree();
        // A lambda that was bound before has the conversions the binder put in its body: the copy has what they convert, to be bound again
        if (lambda.Type != null && lambda.Type.Kind == TypeKind.Delegate) DropConversions(trial);
        _quiet++;
        var t = BindLambdaInfer(trial, del, true);
        _quiet--;
        _trialBody = trial.A;
        _c.Diags.Truncate(save);
        return t;
    }

    private static Node? WithoutConversion(Node? n)
    {
        while (n != null && n.Kind == NodeKind.Conv) n = n.A;
        if (n != null) DropConversions(n);
        return n;
    }

    private static void DropConversions(Node n)
    {
        n.A = WithoutConversion(n.A);
        n.B = WithoutConversion(n.B);
        n.C = WithoutConversion(n.C);
        n.D = WithoutConversion(n.D);
        DropConversions(n.List);
        DropConversions(n.List2);
        DropConversions(n.List3);
    }

    private static void DropConversions(List<Node>? list)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++) list[i] = WithoutConversion(list[i])!;
    }

    private Symbol? ResolveExtension(List<Symbol> cands, Node call, Node receiver, Node at)
    {
        // Resolve with the receiver as the first argument
        var recvArg = new Node(NodeKind.Arg, receiver.File, receiver.Pos);
        recvArg.A = receiver;
        var args = new List<Node>();
        args.Add(recvArg);
        if (call.List != null)
        {
            foreach (var a in call.List) args.Add(a);
        }
        var temp = new Node(NodeKind.Call, call.File, call.Pos);
        temp.List = args;
        var visible = new List<Symbol>();
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace)) visible.Add(c);
        }
        visible = InnermostExtensions(visible, receiver.Type);
        if (visible.Count == 0)
        {
            Error("CS1061", "'" + receiver.Type!.Display() + "' does not contain a definition for '" + cands[0].Name + "'", at);
            BindRemainingArgs(call);
            return null;
        }
        var m = ResolveCall(visible, temp, null, at);
        call.TypeArgs = temp.TypeArgs;
        // Undo the receiver conversion
        call.B = recvArg.A;
        return m;
    }

    private bool AnyVisibleExtension(List<Symbol> cands)
    {
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace)) return true;
        }
        return false;
    }

    // Whether the extension method's first parameter accepts a receiver of type recv. A first parameter with a type parameter accepts any receiver
    private bool ExtensionAccepts(Symbol ext, TypeSym recv)
    {
        if (ext.Params == null || ext.Params.Count == 0) return false;
        var pt = ext.Params[0].Type;
        return pt.ContainsTypeParam() || IsImplicitlyConvertible(recv, pt);
    }

    private bool AnyExtensionAccepts(List<Symbol> cands, TypeSym recv)
    {
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace) && ExtensionAccepts(c, recv)) return true;
        }
        return false;
    }

    // C# searches extension methods from the innermost namespace scope outward, and stops at the first set that has a candidate accepting the receiver.
    // Within one scope, it looks first at the set of types declared in that namespace, then at the set of types imported by the usings written in that namespace.
    // Arguments other than the receiver are not checked, so when the inner set's candidates do not match the arguments, it is an error (where C# would move outward)
    private List<Symbol> InnermostExtensions(List<Symbol> visible, TypeSym? recv)
    {
        if (visible.Count < 2 || recv == null) return visible;
        string level = _scope!.Namespace;
        while (true)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var group = new List<Symbol>();
                bool accepts = false;
                foreach (var c in visible)
                {
                    string ns = c.Owner!.Namespace;
                    if (pass == 0 ? ns != level : !ImportedAt(ns, level)) continue;
                    group.Add(c);
                    if (ExtensionAccepts(c, recv)) accepts = true;
                }
                if (accepts) return group;
            }
            if (level == "") break;
            level = Declarer.ParentNamespace(level);
        }
        return visible;
    }

    // Whether a using written in the namespace at level (the compilation unit is "") imports ns
    private bool ImportedAt(string ns, string level)
    {
        var levels = _scope!.UsingLevels;
        for (int i = 0; i < _scope.Usings.Count; i++)
        {
            string at = levels != null && i < levels.Count ? levels[i] : "";
            if (at == level && _scope.Usings[i] == ns) return true;
        }
        return false;
    }

    private bool IsNamespaceVisible(string ns)
    {
        if (ns == "") return true;
        string cur = _scope!.Namespace;
        while (true)
        {
            if (cur == ns) return true;
            if (cur == "") break;
            cur = Declarer.ParentNamespace(cur);
        }
        foreach (var u in _scope.Usings)
        {
            if (u == ns) return true;
        }
        return false;
    }

    // Convert the arguments to the chosen method's parameters
    private void ApplyArgs(Symbol m, Node call, TypeSym? recvType, List<TypeSym>? margs)
    {
        int n = call.Count;
        for (int i = 0; i < n; i++)
        {
            var arg = call.Item(i);
            var p = m.Params![i];
            var pt = p.Type.Subst(recvType != null ? recvType.Args : null, margs);
            var a = arg.A!;
            if (p.IsOut)
            {
                if (a.Kind == NodeKind.PatDecl)
                {
                    var lt = a.Type ?? pt;
                    var l = LocalOf(a, a.Text, lt);
                    Track(l);
                    a.Local = l;
                    a.Type = lt;
                    DeclareLocal(l, a);
                }
                else if (a.Kind == NodeKind.PatDiscard)
                {
                    a.Type = pt;
                    if (Checking(a)) CheckDouble(a);
                }
                arg.Type = pt;
                if (Checking(arg)) CheckDouble(arg);
                continue;
            }
            // An argument that is bound already is only converted (rebinding is exponentially slow in nesting depth)
            if (a.Type == null) BindExpr(a, pt);
            // Console.WriteLine writes its arguments as text
            _textValue = m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write";
            arg.A = Coerce(a, pt);
            _textValue = false;
            arg.Type = pt;
            if (Checking(arg)) CheckDouble(arg);
        }
    }

    private void CheckAssignable(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.Name:
            case NodeKind.Member:
                if (e.Info == RefKind.Local)
                {
                    if (e.Local!.IsConst) Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
                    return;
                }
                if (e.Info == RefKind.Field)
                {
                    var f = e.Sym!;
                    if (f.IsConst || f.Builtin != "") Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
                    else if (f.IsReadonly && !CanAssignReadonly(f))
                        Error("CS0191", "A readonly field cannot be assigned to (except in a constructor or init-only setter of the type in which the field is defined or a variable initializer)", e);
                    else CheckStructMemberReceiver(e);
                    return;
                }
                if (e.Info == RefKind.Property)
                {
                    var p = e.Sym!;
                    bool initContext = _member != null && (_member.Kind == SymKind.Ctor || _inInitAccessor) && p.Owner == _type;
                    if (!p.HasSetter && !((p.IsAuto || p.IsInit) && initContext))
                        Error("CS0200", "Property or indexer '" + p.Name + "' cannot be assigned to -- it is read only", e);
                    else CheckStructMemberReceiver(e);
                    return;
                }
                if (e.Info == RefKind.Error) return;
                break;
            case NodeKind.Index:
                if (e.A!.Type != null && e.A.Type.Kind == TypeKind.Utf8Bytes) break;
                return;
            case NodeKind.Paren:
                CheckAssignable(e.A!);
                return;
        }
        if (e.Type != null && e.Type.IsError) return;
        Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
    }

    // A readonly field can be written in a constructor or init accessor of its type, and in its own initializer
    private bool CanAssignReadonly(Symbol f)
    {
        return _member != null && (_member.Kind == SymKind.Ctor || _member == f || _inInitAccessor) && f.Owner == _type;
    }

    // Writing an instance member of a struct writes the struct that holds it (unless it goes through a readonly setter), so that struct has to be a writable variable.
    // Checked after the member itself, as C# reports the member's own error first
    private void CheckStructMemberReceiver(Node e)
    {
        if (e.Sym!.IsStatic || e.Sym.Owner == null || !e.Sym.Owner.IsStruct) return;
        if (e.Info == RefKind.Property && HasReadonlySetter(e.Sym)) return;
        // A member named without a receiver is a member of `this`
        if (e.Kind == NodeKind.Name)
        {
            if (ThisIsReadonly()) Error("CS1604", "Cannot assign to '" + e.Sym.Name + "' because it is read-only", e);
            return;
        }
        var source = NonWritableStructSource(e.A!);
        if (source == null) return;
        if (source.Info == RefKind.Field && source.Sym!.IsReadonly)
        {
            if (source.Sym.IsStatic) Error("CS1650", "Fields of static readonly field '" + ValueSourceName(source) + "' cannot be assigned to (except in a static constructor or a variable initializer)", e);
            else Error("CS1648", "Members of readonly field '" + ValueSourceName(source) + "' cannot be modified (except in a constructor or a variable initializer)", e);
            return;
        }
        // The readonly `this`, or a field read through it without a receiver
        if (source.Kind == NodeKind.This || source.Kind == NodeKind.Name && source.Info == RefKind.Field)
        {
            Error("CS1604", "Cannot assign to '" + MemberAccessText(e) + "' because it is read-only", e);
            return;
        }
        // Members of a struct value returned by a property or method cannot be modified
        Error("CS1612", "Cannot modify the return value of '" + ValueSourceName(e.A!) + "' because it is not a variable", e);
    }

    // Whether `this` is a readonly variable in the member being bound: an instance method, property or accessor that is readonly itself or belongs to a readonly struct.
    // A constructor and an init accessor write `this`
    private bool ThisIsReadonly()
    {
        if (_type == null || !_type.IsStruct || _static || _member == null || _inInitAccessor) return false;
        if (_member.Kind != SymKind.Method && _member.Kind != SymKind.Property) return false;
        return _type.Decl.Has(Mods.Readonly) || _member.Decl != null && _member.Decl.Has(Mods.Readonly) || _inReadonlyAccessor;
    }

    // The text of a chain of member accesses as C# names it in a diagnostic, like this.N.X
    private static string MemberAccessText(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.This:
                return "this";
            case NodeKind.Paren:
                return MemberAccessText(e.A!);
            case NodeKind.Member:
                return MemberAccessText(e.A!) + "." + e.Sym!.Name;
        }
        return e.Sym!.Name;
    }

    // A setter that C# does not let change `this`, so calling it does not write the struct: a property of a readonly struct, a readonly property, or a readonly set accessor
    private static bool HasReadonlySetter(Symbol p)
    {
        if (p.Owner != null && p.Owner.Decl.Has(Mods.Readonly)) return true;
        var d = p.Decl;
        return d != null && d.Kind == NodeKind.Property && (d.Has(Mods.Readonly) || d.C != null && d.C.Has(Mods.Readonly));
    }

    // Method matching a delegate signature (same parameter types; return value the same or a reference conversion)
    private Symbol? FindMethodForDelegate(List<Symbol> cands, TypeSym del)
    {
        foreach (var m in cands)
        {
            if (m.ParamCount != del.Args!.Count || m.TypeParams != null) continue;
            bool ok = true;
            for (int i = 0; i < m.ParamCount; i++)
            {
                if (!TypeSym.Same(m.Params![i].Type, del.Args[i]) || m.Params[i].IsOut) ok = false;
            }
            if (!ok) continue;
            if (!TypeSym.Same(m.Type, del.Ret!) && !(del.Ret!.Kind == TypeKind.Void) && !(m.Type.IsReferenceLike && IsImplicitlyConvertible(m.Type, del.Ret))) continue;
            return m;
        }
        return null;
    }

    // Convert a method group to a delegate
    private Node ConvertMethodGroup(Node e, TypeSym del)
    {
        var cands = e.Cands;
        if (cands == null)
        {
            Error("CS0428", "Cannot convert method group to non-delegate type", e);
            return e;
        }
        Symbol? found = FindMethodForDelegate(cands, del);
        if (found == null && e.List != null)
        {
            // A generic method with explicit type arguments, like Pick<int>
            var targs = TypeArgsOf(e)!;
            foreach (var m in cands)
            {
                if (m.TypeParams == null || m.TypeParams.Count != targs.Count || m.ParamCount != del.Args!.Count) continue;
                bool ok = true;
                for (int i = 0; i < m.ParamCount; i++)
                {
                    if (!TypeSym.Same(m.Params![i].Type.Subst(null, targs), del.Args[i])) ok = false;
                }
                if (ok && (TypeSym.Same(m.Type.Subst(null, targs), del.Ret!) || del.Ret!.Kind == TypeKind.Void))
                {
                    found = m;
                    e.TypeArgs = targs;
                    break;
                }
            }
        }
        if (found == null)
        {
            Error("CS0123", "No overload for '" + cands[0].Name + "' matches delegate '" + del.Display() + "'", e);
            return e;
        }
        // TinySystem.Text methods are intrinsics and have no function value
        if (found.Builtin != "" && (found.Builtin.StartsWith("Runes.") || found.Builtin.StartsWith("Utf8Bytes.") || found.BuiltinOwner == "Utf8Bytes"))
            Error("TCS1001", "unsupported syntax: TextApiMethodGroup", e);
        else if (found.Builtin != "") Unsupported("method group of a library method", e);
        // Instance method values (bound closures) are not mapped
        else if (!found.IsStatic && found.Kind == SymKind.Method) Error("TCS1001", "unsupported syntax: InstanceMethodGroup", e);
        // The name of a method has its symbol from here on: what CheckBound looks at is looked at again
        e.Sym = found;
        var c = MakeConv(e, del, ConvKind.MethodGroup);
        if (Checking(e))
        {
            CheckBound(e);
            CheckDouble(c);
        }
        return c;
    }

    // ---- lambda ----

    private void BindLambda(Node e, TypeSym del)
    {
        BindLambdaInfer(e, del, false);
        e.Type = del;
        if (Checking(e)) CheckBound(e);
    }

    // If del's Ret is ErrorType and infer is set, infer and return the return type.
    // VoidType means the body returns no value, so it fits only a delegate that returns nothing; null means no type is known, and the body may fit any delegate.
    private TypeSym? BindLambdaInfer(Node e, TypeSym del, bool infer)
    {
        var ps = del.Args!;
        if (e.Count != ps.Count)
        {
            Error("CS1593", "Delegate '" + del.Display() + "' does not take " + e.Count + " arguments", e);
            return null;
        }
        var saveLambda = _lambda;
        var saveDepth = _depth;
        var saveBreak = _breakTarget;
        var saveContinue = _continueTarget;
        var frame = new LambdaFrame();
        frame.Ret = infer ? null : del.Ret;
        frame.Infer = infer;
        frame.Static = e.Has(Mods.Static) || (saveLambda != null && saveLambda.Static);
        _lambda = frame;
        _depth = 0;
        _breakTarget = AcrossLambda(_breakTarget);
        _continueTarget = AcrossLambda(_continueTarget);
        PushScope();
        _locals!.IsLambda = true;
        _locals.IsStatic = e.Has(Mods.Static);
        for (int i = 0; i < e.Count; i++)
        {
            var p = e.Item(i);
            var pt = ps[i];
            if (p.A != null)
            {
                var declared = _d.ResolveParamType(p.A, _scope!);
                if (!TypeSym.Same(declared, pt) && !declared.IsError && !pt.IsError && !infer) Error("CS1678", "Parameter " + (i + 1) + " is declared as type '" + declared.Display() + "' but should be '" + pt.Display() + "'", p);
                pt = declared;
            }
            var l = LocalOf(p, p.Text, pt);
            l.IsParam = true;
            p.Local = l;
            DeclareLocal(l, p);
        }
        TypeSym? result = null;
        if (e.A != null)
        {
            // The variables an expression body declares are in a scope nested in that of the parameters, as the locals of a block body are
            PushScope();
            if (infer)
            {
                BindExpr(e.A, null);
                result = e.A.Type;
            }
            else if (del.Ret!.Kind == TypeKind.Void)
            {
                e.A = BindExprStatementExpr(e.A);
            }
            else
            {
                e.A = BindValue(e.A, del.Ret);
            }
            PopScope();
        }
        else if (e.B != null)
        {
            int mark = _c.Diags.Items.Count;
            BindBlock(e.B);
            if (infer)
            {
                bool returnsValue = false;
                foreach (var r in frame.Returns)
                {
                    if (r.A == null) continue;
                    returnsValue = true;
                    if (r.A.Type != null && r.A.Type.Kind != TypeKind.Null)
                    {
                        result = r.A.Type;
                        break;
                    }
                }
                // A body with no return statement and an unreachable end never hands back control, so it fits every return type and stays null
                if (!returnsValue && (frame.Returns.Count > 0 || EndReachable(e.B, mark))) result = TypeSym.VoidType;
            }
        }
        PopScope();
        _lambda = saveLambda;
        _depth = saveDepth;
        _breakTarget = saveBreak;
        _continueTarget = saveContinue;
        return result;
    }

    // A jump target seen from a lambda body: control cannot leave the body
    private static JumpTarget AcrossLambda(JumpTarget t) => t == JumpTarget.None ? JumpTarget.None : JumpTarget.OutsideLambda;

    // ---- Indexers ----

    private void BindIndex(Node e)
    {
        BindExpr(e.A!, null);
        var rt = RecvType(e.A!);
        if (e.Value == 1)
        {
            if (!rt.IsNullable && !rt.IsError) Error("CS0023", "Operator '?' cannot be applied to operand of type '" + rt.Display() + "'", e);
            if (rt.Kind == TypeKind.Nullable) rt = rt.Elem;
        }
        if (e.Count != 1)
        {
            Error("CS0022", "Wrong number of indices inside []", e);
            e.Type = TypeSym.ErrorType;
            return;
        }
        var idx = e.Item(0);
        switch (rt.Kind)
        {
            case TypeKind.List:
            case TypeKind.Array:
                e.List![0] = BindValue(idx, TypeSym.IntType);
                e.Type = rt.Elem;
                IndexChain(e);
                return;
            case TypeKind.Dict:
                e.List![0] = BindValue(idx, rt.Arg(0));
                e.Type = rt.Arg(1);
                IndexChain(e);
                return;
            case TypeKind.Utf8Bytes:
                e.List![0] = BindValue(idx, TypeSym.IntType);
                e.Type = TypeSym.ByteType;
                IndexChain(e);
                return;
            case TypeKind.String:
                Error("TCS1002", "unsupported API: string.this[]" + StringApiHint("this[]"), e);
                BindExpr(idx, null);
                e.Type = TypeSym.ErrorType;
                return;
            case TypeKind.Error:
                BindExpr(idx, null);
                e.Type = TypeSym.ErrorType;
                return;
        }
        Error("CS0021", "Cannot apply indexing with [] to an expression of type '" + rt.Display() + "'", e);
        BindExpr(idx, null);
        e.Type = TypeSym.ErrorType;
    }

    private static void IndexChain(Node e)
    {
        if (e.Value == 1)
        {
            if (e.A!.CondChain) e.A.CondTop = false;
            e.CondChain = true;
            e.CondTop = true;
            Lift(e);
        }
        else Chain(e, e.A!);
    }

    // ---- new ----

    private void BindNew(Node e, TypeSym? expected)
    {
        // Anonymous type creation expressions (outside the subset; already reported by syntax)
        if (e.Value == 3)
        {
            e.Type = TypeSym.ErrorType;
            return;
        }
        TypeSym t;
        if (e.A != null)
        {
            t = _d.ResolveType(e.A, _scope!);
            if (t.Kind == TypeKind.Nullable)
            {
                BindNewNullable(e, t);
                return;
            }
            // A written T? that did not resolve to Nullable<T> is a nullable reference type (or a type parameter not known to be a struct)
            if (e.A.Kind == NodeKind.NullableType && !t.IsError) Error("CS8628", "Cannot use a nullable reference type in object creation.", e);
        }
        // A target-typed new() whose target is T? creates a T
        else if (expected != null) t = expected.Kind == TypeKind.Nullable ? expected.Elem : expected;
        else
        {
            Error("CS8754", "There is no target type for 'new()'", e);
            t = TypeSym.ErrorType;
        }
        e.Type = t;
        int n = e.Count;
        switch (t.Kind)
        {
            case TypeKind.Class:
            case TypeKind.Struct:
                {
                    var decl = t.Decl!;
                    if (decl.IsStatic) Error("CS0712", "Cannot create an instance of the static class '" + decl.Name + "'", e);
                    if (decl.IsInterface) Error("CS0144", "Cannot create an instance of the abstract type or interface '" + decl.Name + "'", e);
                    e.Info = t.Kind == TypeKind.Struct ? NewKind.Struct : NewKind.Class;
                    if (decl.Ctors.Count == 0)
                    {
                        if (n > 0) Error("CS1729", "'" + decl.Name + "' does not contain a constructor that takes " + n + " arguments", e);
                        PreBindArgs(e);
                    }
                    else
                    {
                        if (n == 0 && t.Kind == TypeKind.Struct)
                        {
                            // A struct with no arguments is the default value (or the parameterless constructor if there is one)
                            Symbol? zero = null;
                            foreach (var c in decl.Ctors)
                            {
                                if (c.ParamCount == 0) zero = c;
                            }
                            e.Sym = zero;
                        }
                        else e.Sym = ResolveCall(decl.Ctors, e, t, e);
                    }
                    break;
                }
            case TypeKind.List:
                if (n == 0) e.Info = NewKind.List;
                else if (n == 1)
                {
                    BindExpr(e.Item(0).A!, null);
                    var st = e.Item(0).A!.Type!;
                    if (st.Kind == TypeKind.Int)
                    {
                        Error("TCS1002", "unsupported API: System.Collections.Generic.List<T>", e);
                    }
                    else if (st.Kind == TypeKind.List || st.Kind == TypeKind.Array || st.Kind == TypeKind.KeyCollection || st.Kind == TypeKind.ValueCollection)
                    {
                        var se = st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Kind == TypeKind.ValueCollection ? st.Arg(1) : st.Elem;
                        if (!TypeSym.Same(se, t.Elem)) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "' to 'List<" + t.Elem.Display() + ">'", e);
                        e.Info = NewKind.ListCopy;
                    }
                    else if (!st.IsError) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "'", e);
                }
                else Error("CS1729", "'List<T>' does not contain a constructor that takes " + n + " arguments", e);
                break;
            case TypeKind.Dict:
                e.Info = NewKind.Dict;
                if (n != 0) Error("TCS1002", "unsupported API: System.Collections.Generic.Dictionary<TKey, TValue>", e);
                break;
            case TypeKind.HashSet:
                e.Info = NewKind.HashSet;
                if (n != 0) Error("TCS1002", "unsupported API: System.Collections.Generic.HashSet<T>", e);
                break;
            case TypeKind.Queue:
                e.Info = NewKind.Queue;
                if (n != 0) Error("TCS1002", "unsupported API: System.Collections.Generic.Queue<T>", e);
                break;
            case TypeKind.Utf8Bytes:
                e.Info = NewKind.Utf8Bytes;
                if (n == 0) e.Value = 2;
                else if (n != 1) Error("CS1729", "'Utf8Bytes' does not contain a constructor that takes " + n + " arguments", e);
                else e.Item(0).A = BindValue(e.Item(0).A!, TypeSym.StringType);
                break;
            case TypeKind.Random:
                e.Info = NewKind.Random;
                if (n > 1) Error("CS1729", "'Random' does not contain a constructor that takes " + n + " arguments", e);
                else if (n == 1) e.Item(0).A = BindValue(e.Item(0).A!, TypeSym.IntType);
                break;
            case TypeKind.Error:
                PreBindArgs(e);
                break;
            case TypeKind.Delegate:
                // Delegate creation expressions (`new Action<int>(M)`, `new D(lambda)`, `new D(d)`) are the same as converting the argument to the delegate
                if (n == 1 && e.B == null && e.Item(0).Text == "")
                {
                    var value = BindValue(e.Item(0).A!, t);
                    e.Kind = NodeKind.Paren;
                    e.A = value;
                    e.List = null;
                    e.Type = t;
                    return;
                }
                PreBindArgs(e);
                Error("CS1729", "'" + t.Display() + "' does not contain a constructor that takes " + n + " arguments", e);
                break;
            case TypeKind.TypeParam:
                // new T() (where T : new())
                e.Info = NewKind.TypeParam;
                if (n != 0) Error("CS0417", "'" + t.Name + "': cannot provide arguments when creating an instance of a variable type", e);
                break;
            default:
                {
                    // new T() for numeric, bool, char, and enum types is the default value (same as default(T))
                    var zero = n == 0 && e.B == null && !t.IsNullable ? DefaultConst(t) : null;
                    if (zero != null)
                    {
                        e.Kind = NodeKind.DefaultLit;
                        e.A = null;
                        e.List = null;
                        e.Type = t;
                        e.HasConst = true;
                        e.Const = zero;
                        return;
                    }
                    // object and string constructors (`new object()`, `new string(chars)`) exist in .NET but are outside the subset
                    if (t.Kind == TypeKind.Object || t.Kind == TypeKind.String)
                    {
                        PreBindArgs(e);
                        Error("TCS1002", "unsupported API: " + t.Display(), e);
                        break;
                    }
                    Error("CS0143", "The type '" + t.Display() + "' has no constructors defined", e);
                    break;
                }
        }
        if (e.B != null) BindObjectInitializer(e.B, t);
    }

    // new T?() is the T? without a value, and new T?(v) holds v. Nullable<T> has one constructor, which takes a T by value, and no members to initialize.
    // The argument stays converted to T (not T?): the IL wraps it as the constructor does
    private void BindNewNullable(Node e, TypeSym t)
    {
        e.Type = t;
        int n = e.Count;
        if (n > 1)
        {
            PreBindArgs(e);
            Error("CS1729", "'" + t.Display() + "' does not contain a constructor that takes " + n + " arguments", e);
        }
        else if (n == 1)
        {
            var arg = e.Item(0);
            if (arg.Has(Mods.Ref) || arg.Has(Mods.Out) || arg.Has(Mods.In))
            {
                PreBindArgs(e);
                Error("CS1615", "Argument 1 may not be passed with the '" + (arg.Has(Mods.Ref) ? "ref" : arg.Has(Mods.Out) ? "out" : "in") + "' keyword", arg);
            }
            else
            {
                BindExpr(arg.A!, t.Elem);
                var from = arg.A!.Type!;
                if (!from.IsError && ImplicitKind(arg.A, from, t.Elem) < 0) Error("CS1503", "Argument 1: cannot convert from '" + from.Display() + "' to '" + t.Elem.Display() + "'", arg.A);
                else arg.A = Coerce(arg.A, t.Elem);
            }
        }
        if (e.B != null) BindObjectInitializer(e.B, t);
    }

    private void BindObjectInitializer(Node init, TypeSym t)
    {
        if (init.Kind == NodeKind.ObjectInit)
        {
            // with { } and new T { } have no members
            if (init.List == null) return;
            // Each member is set at most once in one initializer (CS1912)
            var initialized = new List<Symbol>();
            foreach (var item in init.List)
            {
                if (item.Kind == NodeKind.MemberInit)
                {
                    Symbol? member = null;
                    if (t.Decl != null)
                    {
                        var list = t.Decl.Lookup(item.Text);
                        if (list != null) member = list[0];
                    }
                    if (member == null || member.Kind != SymKind.Field && member.Kind != SymKind.Property)
                    {
                        if (!t.IsError) Error("CS0117", "'" + t.Display() + "' does not contain a definition for '" + item.Text + "'", item);
                        BindExpr(item.A!, null);
                        continue;
                    }
                    if (member.IsStatic) Error("CS1914", "Static field or property '" + member.Name + "' cannot be assigned in an object initializer", item);
                    if (initialized.Contains(member)) Error("CS1912", "Duplicate initialization of member '" + member.Name + "'", item);
                    else initialized.Add(member);
                    bool nestedInit = item.A!.Kind == NodeKind.ObjectInit || item.A.Kind == NodeKind.CollectionInit;
                    if (member.Kind == SymKind.Property && !member.HasSetter && !member.IsInit && !nestedInit) Error("CS0200", "Property or indexer '" + member.Name + "' cannot be assigned to -- it is read only", item);
                    item.Sym = member;
                    var mt = member.Type.Subst(t.Args, null);
                    item.Type = mt;
                    if (Checking(item)) CheckDouble(item);
                    if (item.A!.Kind == NodeKind.ObjectInit || item.A.Kind == NodeKind.CollectionInit)
                    {
                        // Nested initializer: initializes the existing member's object / collection
                        item.Value = 1;
                        BindObjectInitializer(item.A, mt);
                    }
                    else item.A = BindValue(item.A, mt);
                }
                else
                {
                    // [k] = v
                    if (t.Kind != TypeKind.Dict)
                    {
                        Unsupported("index initializer", item);
                        continue;
                    }
                    item.A = BindValue(item.A!, t.Arg(0));
                    item.B = BindValue(item.B!, t.Arg(1));
                }
            }
            if (t.Kind == TypeKind.Dict || t.Kind == TypeKind.List) init.Info = 1;
            return;
        }
        // Collection initializers
        if (init.List == null) return;
        for (int i = 0; i < init.List.Count; i++)
        {
            var item = init.List[i];
            if (t.Kind == TypeKind.List || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue)
            {
                if (item.Kind == NodeKind.ArrayInit)
                {
                    // { x } holds the arguments of one Add call, and Add of these collections takes one argument: the element is x itself
                    if (item.Count == 0)
                    {
                        Error("CS1920", "Element initializer cannot be empty", item);
                        continue;
                    }
                    if (item.Count != 1)
                    {
                        foreach (var arg in item.List!) BindExpr(arg, null);
                        Error("CS1501", "No overload for method 'Add' takes " + item.Count + " arguments", item);
                        continue;
                    }
                    item = item.Item(0);
                }
                init.List[i] = BindValue(item, t.Elem);
                if (t.Kind == TypeKind.Queue) Unsupported("Queue initializer", item);
            }
            else if (t.Kind == TypeKind.Dict)
            {
                if (item.Kind != NodeKind.ArrayInit || item.Count != 2)
                {
                    Error("CS7036", "Dictionary initializer element must be { key, value }", item);
                    continue;
                }
                item.List![0] = BindValue(item.Item(0), t.Arg(0));
                item.List[1] = BindValue(item.Item(1), t.Arg(1));
            }
            else if (!t.IsError)
            {
                Error("CS1922", "Cannot initialize type '" + t.Display() + "' with a collection initializer", init);
                break;
            }
        }
    }

    private void BindNewArray(Node e, TypeSym? expected)
    {
        TypeSym elem;
        if (e.A != null) elem = _d.ResolveType(e.A, _scope!);
        else if (expected != null && expected.Kind == TypeKind.Array) elem = expected.Elem;
        else
        {
            // new[] { ... }: from the element types
            elem = TypeSym.ErrorType;
            if (e.C != null && e.C.List != null && e.C.List.Count > 0)
            {
                BindExpr(e.C.List[0], null);
                elem = e.C.List[0].Type!;
                _boundElement = e.C.List[0];
            }
        }
        e.Type = TypeSym.ArrayOf(elem);
        if (e.B != null) e.B = BindValue(e.B, TypeSym.IntType);
        if (e.C != null) BindArrayElements(e.C, elem);
        _boundElement = null;
        if (e.B != null && e.B.HasConst && e.B.Const!.Kind == ConstKind.Int && e.B.Const.I < 0)
            Error("CS0248", "Cannot create an array with a negative size", e.B);
        else if (e.B != null && e.C != null)
        {
            // n in new T[n] { ... } is a constant equal to the number of elements
            if (!e.B.HasConst) Error("CS0150", "A constant value is expected", e.B);
            else if (e.B.Const!.Kind == ConstKind.Int && e.B.Const.I != e.C.Count) Error("CS0847", "An array initializer of length '" + e.B.Const.I + "' is expected", e.C);
        }
    }

    private Node BindArrayInit(Node init, TypeSym t)
    {
        if (t.Kind != TypeKind.Array && Reported(init.File, "MultiDimensionalArray"))
        {
            BindArrayElements(init, t);
            init.Type = TypeSym.ArrayOf(t);
            return init;
        }
        if (t.Kind != TypeKind.Array)
        {
            if (!t.IsError) Error("CS0622", "Can only use array initializer expressions to assign to array types", init);
            init.Type = TypeSym.ErrorType;
            return init;
        }
        BindArrayElements(init, t.Elem);
        init.Type = t;
        return init;
    }

    // The first element of `new[] { ... }`, which BindNewArray bound to find the element type: BindArrayElements binds it a second time
    private Node? _boundElement;

    private void BindArrayElements(Node init, TypeSym elem)
    {
        if (init.List == null) return;
        for (int i = 0; i < init.List.Count; i++)
        {
            // For a multidimensional array initializer (`{{0, 1}, {2, 3}}`; multidimensional arrays are outside the subset and already reported at the type), only the element values are checked
            var x = init.List[i];
            if (x.Kind == NodeKind.ArrayInit && elem.Kind != TypeKind.Array && Reported(x.File, "MultiDimensionalArray"))
            {
                BindArrayElements(x, elem);
                continue;
            }
            bool again = x == _boundElement;
            if (again) _quiet++;
            init.List[i] = BindValue(x, elem);
            if (again) _quiet--;
        }
        init.Type = TypeSym.ArrayOf(elem);
        if (Checking(init)) CheckDouble(init);
    }

    // Whether out-of-subset syntax (TCS1001) has already been reported at e's position (a skipped expression remains as a null literal)
    private bool ReportedAt(Node e)
    {
        foreach (var d in _c.Diags.Items)
        {
            if (d.File == e.File && d.Pos == e.Pos && d.Code == "TCS1001") return true;
        }
        return false;
    }

    // Whether what has already been reported as out-of-subset syntax (TCS1001) in file
    private bool Reported(SourceFile file, string what)
    {
        foreach (var d in _c.Diags.Items)
        {
            if (d.File == file && d.Code == "TCS1001" && d.Message.Contains(what)) return true;
        }
        return false;
    }

    private void BindCollectionExpr(Node e, TypeSym? expected)
    {
        if (expected == null || expected.Kind != TypeKind.List && expected.Kind != TypeKind.Array)
        {
            if (expected == null) Error("CS9176", "There is no target type for the collection expression", e);
            else if (!expected.IsError) Unsupported("collection expression of type " + expected.Display(), e);
            e.Type = expected ?? TypeSym.ErrorType;
            if (e.List != null)
            {
                foreach (var x in e.List) BindExpr(x, null);
            }
            return;
        }
        e.Type = expected;
        if (e.List == null) return;
        for (int i = 0; i < e.List.Count; i++) e.List[i] = BindValue(e.List[i], expected.Elem);
    }

    // ---- Operators ----

    private void BindUnary(Node e)
    {
        string op = e.Text;
        if (op == "-" && e.A!.Kind == NodeKind.IntLit)
        {
            BindExpr(e.A, null);
            if (e.A.Info == 1)
            {
                // -2147483648
                e.Type = TypeSym.IntType;
                e.HasConst = true;
                e.Const = ConstValue.OfInt(-2147483647 - 1);
                e.A.Type = TypeSym.IntType;
                return;
            }
        }
        else BindExpr(e.A!, null);
        var t = e.A!.Type!;
        if (t.IsError)
        {
            e.Type = t;
            return;
        }
        if (t.Kind == TypeKind.Nullable && (op == "-" || op == "!" || op == "~" || op == "+"))
        {
            // Lifted unary operators
            var inner = op == "!" ? TypeSym.BoolType : Promote(t.Elem);
            if (inner != null && (op != "!" || t.Elem.Kind == TypeKind.Bool))
            {
                e.A = Coerce(e.A, TypeSym.NullableOf(inner));
                e.Type = TypeSym.NullableOf(inner);
                e.Info = 4;
                return;
            }
        }
        switch (op)
        {
            case "!":
                e.A = Coerce(e.A, TypeSym.BoolType);
                e.Type = TypeSym.BoolType;
                if (e.A.HasConst && e.A.Const!.Kind == ConstKind.Bool)
                {
                    e.HasConst = true;
                    e.Const = ConstValue.OfBool(!e.A.Const.B);
                }
                return;
            case "-":
            case "+":
                {
                    if (t.Decl != null)
                    {
                        var op1 = FindUserOperator(t, op == "-" ? "op_UnaryNegation" : "op_UnaryPlus", 1);
                        if (op1 != null)
                        {
                            e.Sym = op1;
                            e.Type = op1.Type;
                            return;
                        }
                    }
                    var pt = Promote(t);
                    if (pt == null)
                    {
                        Error("CS0023", "Operator '" + op + "' cannot be applied to operand of type '" + t.Display() + "'", e);
                        e.Type = TypeSym.ErrorType;
                        return;
                    }
                    e.A = Coerce(e.A, pt);
                    e.Type = pt;
                    if (e.A.HasConst)
                    {
                        e.HasConst = true;
                        if (pt.Kind == TypeKind.Float) e.Const = ConstValue.OfFloat(op == "-" ? -e.A.Const!.F : e.A.Const!.F);
                        else
                        {
                            int v = e.A.Const!.I;
                            if (op == "-" && v == -2147483647 - 1 && pt.Kind == TypeKind.Int && !_unchecked)
                                Error("CS0220", "The operation overflows at compile time in checked mode", e);
                            e.Const = ConstValue.OfInt(op == "-" ? unchecked(-v) : v);
                        }
                    }
                    return;
                }
            case "~":
                {
                    if (t.Kind == TypeKind.Enum)
                    {
                        e.Type = t;
                        return;
                    }
                    var pt = Promote(t);
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0023", "Operator '~' cannot be applied to operand of type '" + t.Display() + "'", e);
                        e.Type = TypeSym.ErrorType;
                        return;
                    }
                    e.A = Coerce(e.A, pt);
                    e.Type = pt;
                    if (e.A.HasConst)
                    {
                        e.HasConst = true;
                        e.Const = ConstValue.OfInt(~e.A.Const!.I);
                    }
                    return;
                }
        }
        Error("CS0023", "Operator '" + op + "' cannot be applied", e);
        e.Type = TypeSym.ErrorType;
    }

    // Type of unary / binary numeric promotion
    private static TypeSym? Promote(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Char:
            case TypeKind.Byte:
            case TypeKind.Short:
                return TypeSym.IntType;
            case TypeKind.UInt:
                return TypeSym.UIntType;
            case TypeKind.Float:
                return TypeSym.FloatType;
            case TypeKind.Long:
                return TypeSym.LongType;
            case TypeKind.Double:
                return TypeSym.DoubleType;
        }
        return null;
    }

    private void BindIncDec(Node e)
    {
        BindExpr(e.A!, null);
        CheckAssignable(e.A!);
        var t = e.A!.Type!;
        e.Type = t;
        if (t.IsError) return;
        if (t.IsNumeric || t.Kind == TypeKind.Enum) return;
        if (t.Kind == TypeKind.Nullable && t.Elem.IsNumeric)
        {
            e.Info = 4;
            return;
        }
        Error("CS0023", "Operator '" + e.Text + "' cannot be applied to operand of type '" + t.Display() + "'", e);
    }

    // Overload resolution for user-defined binary operators (from the candidates of both types, the one with the better conversion)
    private Symbol? ResolveUserOperator(string name, Node a, Node b, TypeSym lt, TypeSym rt)
    {
        var cands = new List<Symbol>();
        AddOperatorCands(lt, name, cands);
        if (rt.Decl != lt.Decl) AddOperatorCands(rt, name, cands);
        Symbol? best = null;
        List<TypeSym>? bestArgs = null;
        foreach (var c in cands)
        {
            if (c.ParamCount != 2) continue;
            // For operators of a generic type, substitute the type's type arguments into the parameters
            var ownerArgs = c.Owner == lt.Decl ? lt.Args : c.Owner == rt.Decl ? rt.Args : null;
            var p0 = c.Params![0].Type.Subst(ownerArgs, null);
            var p1 = c.Params[1].Type.Subst(ownerArgs, null);
            if (ImplicitKind(a, lt, p0) < 0 || ImplicitKind(b, rt, p1) < 0) continue;
            if (best == null)
            {
                best = c;
                bestArgs = ownerArgs;
            }
            else
            {
                int c1 = BetterConversion(a, p0, best.Params![0].Type.Subst(bestArgs, null));
                int c2 = BetterConversion(b, p1, best.Params[1].Type.Subst(bestArgs, null));
                if (c1 >= 0 && c2 >= 0 && (c1 > 0 || c2 > 0))
                {
                    best = c;
                    bestArgs = ownerArgs;
                }
            }
        }
        _operatorOwnerArgs = bestArgs;
        return best;
    }

    // Type arguments of the type of the operator chosen by ResolveUserOperator
    private List<TypeSym>? _operatorOwnerArgs;

    private static void AddOperatorCands(TypeSym t, string name, List<Symbol> into)
    {
        if (t.Decl == null) return;
        var list = t.Decl.Lookup(name);
        if (list == null) return;
        foreach (var m in list) into.Add(m);
    }

    private Symbol? FindUserOperator(TypeSym t, string name, int arity)
    {
        if (t.Decl == null) return null;
        var list = t.Decl.Lookup(name);
        if (list == null) return null;
        foreach (var m in list)
        {
            if (m.ParamCount == arity) return m;
        }
        return null;
    }

    // Whether e is the default literal without a type; parentheses around it leave it the same literal, as in C#
    private static bool IsDefaultLiteral(Node e)
    {
        while (e.Kind == NodeKind.Paren) e = e.A!;
        return e.Kind == NodeKind.DefaultLit && e.A == null;
    }

    private void BindBinary(Node e, TypeSym? expected)
    {
        string op = e.Text;
        if (op == "??")
        {
            BindCoalesce(e, expected);
            return;
        }
        if (op == "&&" || op == "||")
        {
            e.A = BindValue(e.A!, TypeSym.BoolType);
            e.B = BindValue(e.B!, TypeSym.BoolType);
            e.Type = TypeSym.BoolType;
            if (e.A.HasConst && e.B.HasConst && e.A.Const!.Kind == ConstKind.Bool && e.B.Const!.Kind == ConstKind.Bool)
            {
                e.HasConst = true;
                e.Const = ConstValue.OfBool(op == "&&" ? e.A.Const.B && e.B.Const.B : e.A.Const.B || e.B.Const.B);
            }
            return;
        }
        // == default / != default: the type of default comes from the other operand
        if ((op == "==" || op == "!=") && IsDefaultLiteral(e.A!))
        {
            BindExpr(e.B!, null);
            BindExpr(e.A!, e.B!.Type);
        }
        else if ((op == "==" || op == "!=") && IsDefaultLiteral(e.B!))
        {
            BindExpr(e.A!, null);
            BindExpr(e.B!, e.A!.Type);
        }
        else
        {
            BindExpr(e.A!, null);
            BindExpr(e.B!, null);
        }
        var lt = e.A!.Type!;
        var rt = e.B!.Type!;
        if (lt.IsError || rt.IsError)
        {
            e.Type = op == "==" || op == "!=" || op == "<" || op == ">" || op == "<=" || op == ">=" ? TypeSym.BoolType : TypeSym.ErrorType;
            return;
        }
        // Delegate combination (multicast) is not mapped
        if ((op == "+" || op == "-") && lt.Kind == TypeKind.Delegate && (rt.Kind == TypeKind.Delegate || rt.Kind == TypeKind.MethodGroup || rt.Kind == TypeKind.Lambda))
        {
            Unsupported("DelegateCombine", e);
            e.Type = lt;
            return;
        }
        // User-defined operators (choose the one that matches the arguments from the operators of both operand types)
        if (lt.Decl != null && lt.Kind != TypeKind.Interface && lt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Interface && rt.Kind != TypeKind.Enum)
        {
            var cand = ResolveUserOperator("op_" + Declarer.OperatorName(op, 2), e.A, e.B, lt, rt);
            if (cand != null)
            {
                var oa = _operatorOwnerArgs;
                e.A = Coerce(e.A, cand.Params![0].Type.Subst(oa, null));
                e.B = Coerce(e.B, cand.Params[1].Type.Subst(oa, null));
                e.Sym = cand;
                e.Type = cand.Type.Subst(oa, null);
                return;
            }
        }
        switch (op)
        {
            case "+":
                if (lt.Kind == TypeKind.String || rt.Kind == TypeKind.String)
                {
                    CheckStringifiable(e.A);
                    CheckStringifiable(e.B);
                    e.Type = TypeSym.StringType;
                    e.Info = 1;
                    if (e.A.HasConst && e.B.HasConst && e.A.Const!.Kind == ConstKind.String && e.B.Const!.Kind == ConstKind.String)
                    {
                        e.HasConst = true;
                        e.Const = ConstValue.OfString(e.A.Const.S + e.B.Const.S);
                    }
                    return;
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(e.B, rt, lt))
                {
                    e.B = Coerce(e.B, lt.Decl!.EnumBase!);
                    e.Type = lt;
                    return;
                }
                if (rt.Kind == TypeKind.Enum && ConvertsToEnumBase(e.A, lt, rt))
                {
                    e.A = Coerce(e.A, rt.Decl!.EnumBase!);
                    e.Type = rt;
                    return;
                }
                if (lt.Kind == TypeKind.Delegate && rt.Kind == TypeKind.Delegate)
                {
                    Unsupported("DelegateCombine", e);
                    e.Type = lt;
                    return;
                }
                BindArithmetic(e, lt, rt);
                return;
            case "-":
                if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum)
                {
                    // E - E is the difference in the base type; two different enum types have no subtraction
                    if (!TypeSym.Same(lt, rt)) Error("CS0019", "Operator '-' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                    e.Type = lt.Decl!.EnumBase!;
                    return;
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(e.B, rt, lt))
                {
                    e.B = Coerce(e.B, lt.Decl!.EnumBase!);
                    e.Type = lt;
                    return;
                }
                BindArithmetic(e, lt, rt);
                return;
            case "*":
            case "/":
            case "%":
                BindArithmetic(e, lt, rt);
                return;
            case "<<":
            case ">>":
                {
                    var pl = Promote(lt);
                    if ((lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) && TryLifted(e, lt, rt, false)) return;
                    if (pl == null || pl.Kind == TypeKind.Float || Promote(rt) == null || Promote(rt)!.Kind != TypeKind.Int)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        e.Type = TypeSym.ErrorType;
                        return;
                    }
                    e.A = Coerce(e.A, pl);
                    e.B = Coerce(e.B, TypeSym.IntType);
                    e.Type = pl;
                    FoldInt(e);
                    return;
                }
            case "&":
            case "|":
            case "^":
                if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool)
                {
                    // Non-short-circuit bool & | ^ are not mapped to the VM / C (and / or short-circuit)
                    Error("TCS1001", "unsupported syntax: expression: " + (op == "&" ? "BitwiseAndExpression" : op == "|" ? "BitwiseOrExpression" : "ExclusiveOrExpression"), e);
                    e.Type = TypeSym.BoolType;
                    return;
                }
                if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt))
                {
                    e.Type = lt;
                    return;
                }
                if (lt.Kind == TypeKind.Enum && e.B.HasConst && rt.IsIntegral)
                {
                    e.Type = lt;
                    return;
                }
                {
                    var pt = BinaryPromoteOperands(e.A!, e.B!, lt, rt);
                    if (pt == null && TryLifted(e, lt, rt, false)) return;
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        e.Type = TypeSym.ErrorType;
                        return;
                    }
                    e.A = Coerce(e.A, pt);
                    e.B = Coerce(e.B, pt);
                    e.Type = pt;
                    FoldInt(e);
                    return;
                }
            case "==":
            case "!=":
                BindEquality(e, lt, rt);
                return;
            case "<":
            case ">":
            case "<=":
            case ">=":
                {
                    e.Type = TypeSym.BoolType;
                    if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt)) return;
                    var pt = BinaryPromoteOperands(e.A!, e.B!, lt, rt);
                    if (pt == null)
                    {
                        if (TryLifted(e, lt, rt, true)) return;
                        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable)
                        {
                            Unsupported("lifted comparison", e);
                            return;
                        }
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return;
                    }
                    e.A = Coerce(e.A, pt);
                    e.B = Coerce(e.B, pt);
                    e.Type2 = pt;
                    FoldCompare(e, pt);
                    return;
                }
        }
        Error("CS0019", "Operator '" + op + "' cannot be applied", e);
        e.Type = TypeSym.ErrorType;
    }

    // Enum + and - take the underlying type U (E + U, U + E, E - U), so the integer operand must convert implicitly to U (a constant must fit in U).
    // The tcs relaxation that converts between enums and integers is for assignment, so an enum operand never matches U here (E + E and E + F are CS0019 as in C#).
    private bool ConvertsToEnumBase(Node? operand, TypeSym operandType, TypeSym enumType)
    {
        return operandType.IsIntegral && ImplicitKind(operand, operandType, enumType.Decl!.EnumBase!) >= 0;
    }

    // A constant int converts to uint if the value fits (C# implicit constant conversion; `h * 16777619` is a uint operation)
    private static TypeSym? BinaryPromoteOperands(Node a, Node b, TypeSym ta, TypeSym tb)
    {
        if (ta.Kind == TypeKind.UInt && IsNonNegativeIntConst(b, tb)) return TypeSym.UIntType;
        if (tb.Kind == TypeKind.UInt && IsNonNegativeIntConst(a, ta)) return TypeSym.UIntType;
        return BinaryPromote(ta, tb);
    }

    private static bool IsNonNegativeIntConst(Node e, TypeSym t)
    {
        return t.Kind == TypeKind.Int && e.HasConst && e.Const != null && e.Const.Kind == ConstKind.Int && e.Const.I >= 0;
    }

    private static TypeSym? BinaryPromote(TypeSym a, TypeSym b)
    {
        var pa = Promote(a);
        var pb = Promote(b);
        if (pa == null || pb == null) return null;
        if (pa.Kind == TypeKind.Double || pb.Kind == TypeKind.Double) return TypeSym.DoubleType;
        if (pa.Kind == TypeKind.Float || pb.Kind == TypeKind.Float) return TypeSym.FloatType;
        if (pa.Kind == TypeKind.Long || pb.Kind == TypeKind.Long) return TypeSym.LongType;
        if (pa.Kind == TypeKind.UInt && pb.Kind == TypeKind.UInt) return TypeSym.UIntType;
        if (pa.Kind == TypeKind.UInt || pb.Kind == TypeKind.UInt) return TypeSym.LongType;
        return TypeSym.IntType;
    }

    // Operators with T? operands (lifted operators; null if either side is null)
    private bool TryLifted(Node e, TypeSym lt, TypeSym rt, bool comparison)
    {
        if (lt.Kind != TypeKind.Nullable && rt.Kind != TypeKind.Nullable) return false;
        var li = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        var ri = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null) return false;
        TypeSym? pt;
        if (li.Kind == TypeKind.Bool && ri.Kind == TypeKind.Bool && (e.Text == "&" || e.Text == "|" || e.Text == "^")) pt = TypeSym.BoolType;
        else if ((e.Text == "<<" || e.Text == ">>") && Promote(li) != null) pt = Promote(li);
        else pt = BinaryPromote(li, ri);
        if (pt == null) return false;
        var npt = TypeSym.NullableOf(pt);
        e.A = Coerce(e.A!, e.Text == ">>" || e.Text == "<<" ? npt : npt);
        e.B = Coerce(e.B!, e.Text == ">>" || e.Text == "<<" ? TypeSym.NullableOf(TypeSym.IntType) : npt);
        e.Info = 4;
        e.Type2 = pt;
        e.Type = comparison ? TypeSym.BoolType : npt;
        return true;
    }

    private void BindArithmetic(Node e, TypeSym lt, TypeSym rt)
    {
        var pt = BinaryPromoteOperands(e.A!, e.B!, lt, rt);
        if (pt == null)
        {
            if (TryLifted(e, lt, rt, false)) return;
            if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) Unsupported("lifted arithmetic", e);
            else Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
            e.Type = TypeSym.ErrorType;
            return;
        }
        e.A = Coerce(e.A!, pt);
        e.B = Coerce(e.B!, pt);
        e.Type = pt;
        if (pt.Kind == TypeKind.Float) FoldFloat(e);
        else FoldInt(e);
    }

    private void FoldInt(Node e)
    {
        if (!e.A!.HasConst || !e.B!.HasConst) return;
        if (e.A.Const!.Kind != ConstKind.Int || e.B.Const!.Kind != ConstKind.Int) return;
        int a = e.A.Const.I;
        int b = e.B.Const.I;
        int r = 0;
        bool overflow = false;
        switch (e.Text)
        {
            case "+":
                r = unchecked(a + b);
                overflow = ((a ^ r) & (b ^ r)) < 0;
                break;
            case "-":
                r = unchecked(a - b);
                overflow = ((a ^ b) & (a ^ r)) < 0;
                break;
            case "*":
                r = unchecked(a * b);
                overflow = a != 0 && (r / a != b || a == -1 && b == -2147483647 - 1);
                break;
            case "/":
                if (b == 0)
                {
                    Error("CS0020", "Division by constant zero", e);
                    return;
                }
                if (a == -2147483647 - 1 && b == -1)
                {
                    if (!_unchecked && e.Type != null && e.Type.Kind == TypeKind.Int) Error("CS0220", "The operation overflows at compile time in checked mode", e);
                    return;
                }
                r = a / b;
                break;
            case "%":
                if (b == 0)
                {
                    Error("CS0020", "Division by constant zero", e);
                    return;
                }
                if (b == -1) r = 0;
                else r = a % b;
                break;
            case "&": r = a & b; break;
            case "|": r = a | b; break;
            case "^": r = a ^ b; break;
            case "<<": r = a << (b & 31); break;
            case ">>": r = a >> (b & 31); break;
            default: return;
        }
        // Overflow in an int constant expression is a compile error (uint etc. just fold to the value mapped to 32 bits)
        if (overflow && !_unchecked && e.Type != null && e.Type.Kind == TypeKind.Int)
            Error("CS0220", "The operation overflows at compile time in checked mode", e);
        e.HasConst = true;
        e.Const = ConstValue.OfInt(r);
    }

    private void FoldFloat(Node e)
    {
        if (!e.A!.HasConst || !e.B!.HasConst) return;
        if (e.A.Const!.Kind != ConstKind.Float || e.B.Const!.Kind != ConstKind.Float) return;
        float a = e.A.Const.F;
        float b = e.B.Const.F;
        float r;
        switch (e.Text)
        {
            case "+": r = a + b; break;
            case "-": r = a - b; break;
            case "*": r = a * b; break;
            case "/": r = a / b; break;
            default: return;
        }
        e.HasConst = true;
        e.Const = ConstValue.OfFloat(r);
    }

    private void FoldCompare(Node e, TypeSym pt)
    {
        if (!e.A!.HasConst || !e.B!.HasConst) return;
        var a = e.A.Const!;
        var b = e.B.Const!;
        bool r;
        if (a.Kind == ConstKind.Int && b.Kind == ConstKind.Int)
        {
            switch (e.Text)
            {
                case "<": r = a.I < b.I; break;
                case ">": r = a.I > b.I; break;
                case "<=": r = a.I <= b.I; break;
                case ">=": r = a.I >= b.I; break;
                case "==": r = a.I == b.I; break;
                case "!=": r = a.I != b.I; break;
                default: return;
            }
        }
        else if (a.Kind == ConstKind.Float && b.Kind == ConstKind.Float)
        {
            switch (e.Text)
            {
                case "<": r = a.F < b.F; break;
                case ">": r = a.F > b.F; break;
                case "<=": r = a.F <= b.F; break;
                case ">=": r = a.F >= b.F; break;
                case "==": r = a.F == b.F; break;
                case "!=": r = a.F != b.F; break;
                default: return;
            }
        }
        else return;
        e.HasConst = true;
        e.Const = ConstValue.OfBool(r);
    }

    private void BindEquality(Node e, TypeSym lt, TypeSym rt)
    {
        e.Type = TypeSym.BoolType;
        // Comparison with null
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null)
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            if (!other.IsNullable && other.Kind != TypeKind.Null && other.Kind != TypeKind.TypeParam)
            {
                // int == null is always false (C# warns)
                if (other.Kind == TypeKind.Struct) Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + other.Display() + "' and '<null>'", e);
            }
            return;
        }
        var pt = BinaryPromoteOperands(e.A!, e.B!, lt, rt);
        if (pt != null)
        {
            e.A = Coerce(e.A!, pt);
            e.B = Coerce(e.B!, pt);
            e.Type2 = pt;
            FoldCompare(e, pt);
            return;
        }
        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable)
        {
            var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
            var innerR = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
            if (TypeSym.Same(inner, innerR) || BinaryPromote(inner, innerR) != null)
            {
                var pp = BinaryPromote(inner, innerR);
                if (pp != null && !(TypeSym.Same(inner, pp) && TypeSym.Same(innerR, pp)))
                {
                    // int? == float? etc. use a common type with both sides lifted
                    e.A = Coerce(e.A!, TypeSym.NullableOf(pp));
                    e.B = Coerce(e.B!, TypeSym.NullableOf(pp));
                }
                return;
            }
        }
        if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool || lt.Kind == TypeKind.String && rt.Kind == TypeKind.String)
        {
            if (e.A!.HasConst && e.B!.HasConst)
            {
                var a = e.A.Const!;
                var b = e.B.Const!;
                bool eq = a.Kind == ConstKind.Bool ? a.B == b.B : a.S == b.S;
                e.HasConst = true;
                e.Const = ConstValue.OfBool(e.Text == "==" ? eq : !eq);
            }
            return;
        }
        if (lt.Kind == TypeKind.Tuple || rt.Kind == TypeKind.Tuple)
        {
            Error("TCS1001", "unsupported syntax: TupleEquality", e);
            return;
        }
        if (lt.Kind == TypeKind.Struct && TypeSym.Same(lt, rt) && lt.Decl != null && lt.Decl.IsRecord)
        {
            // Value equality of record structs
            e.Info = 3;
            return;
        }
        if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt))
        {
            if (e.A!.HasConst && e.B!.HasConst)
            {
                bool eq = e.A.Const!.I == e.B.Const!.I;
                e.HasConst = true;
                e.Const = ConstValue.OfBool(e.Text == "==" ? eq : !eq);
            }
            return;
        }
        if (lt.Kind == TypeKind.Enum && e.B!.HasConst && e.B.Const!.Kind == ConstKind.Int && e.B.Const.I == 0) return;
        // tcs relaxation: == / != between enums and integers
        if (lt.Kind == TypeKind.Enum && rt.IsIntegral && rt.Kind != TypeKind.Char || rt.Kind == TypeKind.Enum && lt.IsIntegral && lt.Kind != TypeKind.Char) return;
        // Reference comparison
        if (lt.IsReferenceLike && rt.IsReferenceLike)
        {
            if (lt.Kind == TypeKind.Struct || rt.Kind == TypeKind.Struct)
            {
                Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                return;
            }
            if (TypeSym.Same(lt, rt) || IsImplicitlyConvertible(lt, rt) || IsImplicitlyConvertible(rt, lt)) return;
            if (lt.Kind == TypeKind.Interface || rt.Kind == TypeKind.Interface) return;
        }
        // Between type arguments known to be reference types (where T : class), it is a reference comparison
        if (lt.Kind == TypeKind.TypeParam && TypeSym.Same(lt, rt) && IsReferenceTypeParam(lt)) return;
        if (lt.Kind == TypeKind.TypeParam || rt.Kind == TypeKind.TypeParam)
        {
            Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
            return;
        }
        Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
    }

    private void BindCoalesce(Node e, TypeSym? expected)
    {
        BindExpr(e.A!, null);
        var lt = e.A!.Type!;
        if (lt.IsError)
        {
            BindExpr(e.B!, expected);
            e.Type = TypeSym.ErrorType;
            return;
        }
        if (!lt.IsNullable)
        {
            Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "'", e);
            BindExpr(e.B!, null);
            e.Type = lt;
            return;
        }
        var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        BindExpr(e.B!, inner);
        var rt = e.B!.Type!;
        if (lt.Kind == TypeKind.Nullable)
        {
            if (rt.Kind == TypeKind.Nullable && TypeSym.Same(rt, lt))
            {
                e.Type = lt;
                return;
            }
            if (ImplicitKind(e.B, rt, inner) < 0 && IsImplicitlyConvertible(inner, rt))
            {
                // byte? ?? int: the result has the right-hand type
                e.A = Coerce(e.A, rt.Kind == TypeKind.Nullable ? rt : TypeSym.NullableOf(rt));
                e.Type = rt;
                e.Info = 1;
                return;
            }
            e.B = Coerce(e.B, inner);
            e.Type = inner;
            e.Info = 1;
            return;
        }
        if (IsImplicitlyConvertible(rt, lt) || rt.Kind == TypeKind.Lambda || rt.Kind == TypeKind.MethodGroup)
        {
            e.B = Coerce(e.B, lt);
            e.Type = lt;
            return;
        }
        if (IsImplicitlyConvertible(lt, rt))
        {
            e.A = Coerce(e.A, rt);
            e.Type = rt;
            return;
        }
        Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
        e.Type = lt;
    }

    private void BindAssign(Node e)
    {
        string op = e.Text;
        var target = e.A!;
        // `_! = expr` is not a discard but an assignment to the name `_`, as in C#
        if (op == "=" && target.Kind == NodeKind.Name && target.Text == "_" && !target.NullForgiving && LookupLocal("_", null) == null)
        {
            // _ = expr (discard)
            BindExpr(e.B!, null);
            e.Info = 2;
            e.Type = e.B!.Type;
            target.Type = e.B.Type;
            return;
        }
        BindExpr(target, null);
        CheckAssignable(target);
        // C# does not allow the null-forgiving `!` on the target of an assignment (it does on ++ / -- and out arguments)
        var forgiven = target.NullForgivingNode();
        if (forgiven != null) Error("CS8598", "The suppression operator is not allowed in this context", forgiven);
        var tt = target.Type!;
        if (op == "=")
        {
            if (target.Kind == NodeKind.Member && target.Value == 1) Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", target);
            e.B = BindInitializer(e.B!, tt);
            e.Type = tt;
            return;
        }
        if (op == "??=")
        {
            if (!tt.IsNullable && !tt.IsError) Error("CS0019", "Operator '??=' cannot be applied to operand of type '" + tt.Display() + "'", e);
            var inner = tt.Kind == TypeKind.Nullable ? tt.Elem : tt;
            BindExpr(e.B!, inner);
            if (tt.Kind == TypeKind.Nullable && e.B!.Type != null && e.B.Type.Kind == TypeKind.Nullable)
            {
                // The value of a ??= b (b also T?) is T?
                e.B = Coerce(e.B, tt);
                e.Type = tt;
                return;
            }
            e.B = Coerce(e.B!, inner);
            e.Type = inner;
            return;
        }
        // Compound assignment: a op= b is a = (T)(a op b)
        string bop = op.Replace("=", "");
        BindExpr(e.B!, null);
        var rt = e.B!.Type!;
        e.Type = tt;
        if (tt.IsError || rt.IsError) return;
        if (bop == "+" && tt.Kind == TypeKind.String)
        {
            CheckStringifiable(e.B);
            e.Info = 1;
            return;
        }
        if ((bop == "+" || bop == "-") && tt.Kind == TypeKind.Delegate)
        {
            Unsupported("DelegateCombine", e);
            return;
        }
        if (tt.Decl != null && tt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Enum && rt.Kind != TypeKind.Interface)
        {
            var cand = ResolveUserOperator("op_" + Declarer.OperatorName(bop, 2), target, e.B, tt, rt);
            if (cand != null)
            {
                e.B = Coerce(e.B, cand.Params![1].Type);
                e.Sym = cand;
                return;
            }
        }
        if (tt.Kind == TypeKind.Enum)
        {
            if (bop == "&" || bop == "|" || bop == "^")
            {
                e.B = Coerce(e.B, tt);
                return;
            }
            if (bop == "+" || bop == "-")
            {
                // a op= b is a = (E)(a op b): E + U and E - U, and E - E whose result in U converts back to E
                bool nullable = rt.Kind == TypeKind.Nullable;
                var operand = nullable ? rt.Elem : rt;
                bool applies = ConvertsToEnumBase(nullable ? null : e.B, operand, tt) || bop == "-" && TypeSym.Same(operand, tt);
                if (!applies) Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
                // A T? operand picks the lifted operator, and then b must convert implicitly to E, which T? does not
                else if (nullable) Error("CS0266", "Cannot implicitly convert type '" + rt.Display() + "' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
                else e.B = Coerce(e.B, tt.Decl!.EnumBase!);
                return;
            }
        }
        if (tt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool && (bop == "&" || bop == "|" || bop == "^"))
        {
            Error("TCS1001", "unsupported syntax: expression: " + (bop == "&" ? "AndAssignmentExpression" : bop == "|" ? "OrAssignmentExpression" : "ExclusiveOrAssignmentExpression"), e);
            return;
        }
        var pt = bop == "<<" || bop == ">>" ? Promote(tt) : BinaryPromote(tt, rt);
        if ((pt == null || !tt.IsNumeric) && tt.Kind == TypeKind.Nullable)
        {
            var li = tt.Elem;
            var ri = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
            var lp = bop == "<<" || bop == ">>" ? Promote(li) : BinaryPromote(li, ri);
            if (lp != null || li.Kind == TypeKind.Bool && ri.Kind == TypeKind.Bool)
            {
                var ip = lp ?? TypeSym.BoolType;
                e.B = Coerce(e.B, bop == "<<" || bop == ">>" ? TypeSym.NullableOf(TypeSym.IntType) : TypeSym.NullableOf(ip));
                e.Type2 = ip;
                e.Info = 4;
                return;
            }
        }
        if (pt == null || !tt.IsNumeric)
        {
            if (tt.Kind == TypeKind.Nullable) Unsupported("lifted compound assignment", e);
            else Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
            return;
        }
        if (bop == "<<" || bop == ">>") e.B = Coerce(e.B, TypeSym.IntType);
        else e.B = Coerce(e.B, pt);
        e.Type2 = pt;
        if (pt.Kind == TypeKind.Float && tt.Kind != TypeKind.Float && tt.Kind != TypeKind.Double)
            Error("CS0266", "Cannot implicitly convert type 'float' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
    }

    // The type to bind a conditional arm that has no type of its own to, where other is the type of the other arm.
    // The default literal converts to any type, so the type of the other arm is the natural type of the conditional and the literal takes it, as in C#; the target type applies only to the result.
    // The other target-typed arms, and the default literal beside an arm that has no type either, take the target type.
    private static TypeSym? UntypedArmType(Node arm, TypeSym other, TypeSym? expected)
    {
        bool otherHasType = other.Kind != TypeKind.Null && other.Kind != TypeKind.Lambda && other.Kind != TypeKind.MethodGroup && !other.IsError;
        if (IsDefaultLiteral(arm) && otherHasType) return other;
        return expected ?? other;
    }

    private void BindConditional(Node e, TypeSym? expected)
    {
        e.A = BindCondition(e.A!);
        bool bTarget = IsTargetTyped(e.B!);
        bool cTarget = IsTargetTyped(e.C!);
        if (bTarget && !cTarget)
        {
            BindExpr(e.C!, expected);
            BindExpr(e.B!, UntypedArmType(e.B!, e.C!.Type!, expected));
        }
        else if (cTarget && !bTarget)
        {
            BindExpr(e.B!, expected);
            BindExpr(e.C!, UntypedArmType(e.C!, e.B!.Type!, expected));
        }
        else
        {
            BindExpr(e.B!, expected);
            BindExpr(e.C!, expected);
        }
        var bt = e.B!.Type!;
        var ct = e.C!.Type!;
        TypeSym? result = null;
        if (TypeSym.Same(bt, ct)) result = bt;
        else if (bt.Kind == TypeKind.Null && ct.IsNullable) result = ct;
        else if (ct.Kind == TypeKind.Null && bt.IsNullable) result = bt;
        // A pair of null and a value type has no natural type, so use the target type if there is one (target-typed; each arm is converted to the target)
        else if (bt.Kind == TypeKind.Null && ct.IsValueType)
        {
            result = expected != null && expected.IsNullable && IsImplicitlyConvertible(ct, expected) ? expected : TypeSym.NullableOf(ct);
            e.TargetTyped = true;
        }
        else if (ct.Kind == TypeKind.Null && bt.IsValueType)
        {
            result = expected != null && expected.IsNullable && IsImplicitlyConvertible(bt, expected) ? expected : TypeSym.NullableOf(bt);
            e.TargetTyped = true;
        }
        else if (IsTargetTyped(e.B) || IsTargetTyped(e.C) || bt.Kind == TypeKind.Lambda || ct.Kind == TypeKind.Lambda) result = expected;
        else if (IsImplicitlyConvertible(bt, ct) && !IsImplicitlyConvertible(ct, bt)) result = ct;
        else if (IsImplicitlyConvertible(ct, bt) && !IsImplicitlyConvertible(bt, ct)) result = bt;
        else if (expected != null && IsImplicitlyConvertible(bt, expected) && IsImplicitlyConvertible(ct, expected)) result = expected;
        if (result == null)
        {
            if (!bt.IsError && !ct.IsError) Error("CS0173", "Type of conditional expression cannot be determined because there is no implicit conversion between '" + bt.Display() + "' and '" + ct.Display() + "'", e);
            e.Type = TypeSym.ErrorType;
            return;
        }
        e.B = Coerce(e.B, result);
        e.C = Coerce(e.C, result);
        e.Type = result;
        if (e.A.HasConst && e.B.HasConst && e.C.HasConst && e.A.Const!.Kind == ConstKind.Bool)
        {
            e.HasConst = true;
            e.Const = e.A.Const.B ? e.B.Const : e.C.Const;
        }
    }

    private void BindCast(Node e)
    {
        var to = _d.ResolveType(e.A!, _scope!);
        int mark = _found.Count;
        BindExpr(e.B!, to);
        // A uint operand of a cast to int or to an enum is read as its bits
        if ((to.Kind == TypeKind.Int || to.Kind == TypeKind.Enum) && Subset.IsUInt(e.B!.Type)) WithdrawUIntRange(mark);
        ConvertExplicitly(e, to);
    }

    // Converts e.B, the bound expression of the cast e, to to
    private void ConvertExplicitly(Node e, TypeSym to)
    {
        var from = e.B!.Type!;
        e.Type = to;
        if (from.IsError || to.IsError) return;
        if (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup)
        {
            e.B = Coerce(e.B, to);
            return;
        }
        int implicitKind = ImplicitKind(e.B, from, to);
        if (implicitKind >= 0)
        {
            e.B = Coerce(e.B, to);
            e.Info = ConvKind.Identity;
            // C# has no constant of a nullable value type other than null, so a cast of a value to one is not a constant expression
            if (e.B.HasConst && (to.Kind != TypeKind.Nullable || e.B.Const!.Kind == ConstKind.Null))
            {
                e.HasConst = true;
                e.Const = e.B.Const;
            }
            return;
        }
        // Explicit conversion
        if (from.IsNumeric && to.IsNumeric || from.Kind == TypeKind.Enum && to.IsIntegral || from.IsIntegral && to.Kind == TypeKind.Enum || from.Kind == TypeKind.Enum && to.Kind == TypeKind.Enum)
        {
            // Conversion to byte is allowed only for integer constants 0..255 (including conversions from float)
            if (to.Kind == TypeKind.Byte && from.Kind == TypeKind.Float && !(e.B.HasConst && e.B.Const!.Kind == ConstKind.Int && e.B.Const.I >= 0 && e.B.Const.I <= 255))
                Error("TCS1001", "unsupported syntax: ByteNarrowing", e);
            if (from.Kind == TypeKind.Float && to.IsIntegral) e.Info = ConvKind.FloatToInt;
            else if (from.IsIntegral && to.Kind == TypeKind.Float) e.Info = ConvKind.IntToFloat;
            else if (to.Kind == TypeKind.Char && from.Kind != TypeKind.Byte) e.Info = ConvKind.IntToChar;
            else if (to.Kind == TypeKind.Byte)
            {
                if (!(e.B.HasConst && e.B.Const!.Kind == ConstKind.Int && e.B.Const.I >= 0 && e.B.Const.I <= 255))
                    Error("TCS1001", "unsupported syntax: ByteNarrowing", e);
                e.Info = ConvKind.Identity;
            }
            else e.Info = ConvKind.Identity;
            if (e.B.HasConst)
            {
                var c = e.B.Const!;
                if (e.Info == ConvKind.Identity && c.Kind == ConstKind.Int)
                {
                    e.HasConst = true;
                    e.Const = to.Kind == TypeKind.Enum ? EnumConst(c, to) : c;
                }
                else if (from.Kind == TypeKind.Double && to.Kind == TypeKind.Float && c.Kind == ConstKind.Float)
                {
                    // A double constant is carried as a float, so the value is already the float one
                    e.HasConst = true;
                    e.Const = c;
                }
                else if (e.Info == ConvKind.IntToFloat && c.Kind == ConstKind.Int)
                {
                    e.HasConst = true;
                    e.Const = ConstValue.OfFloat(IntToFloat(c.I));
                }
                else if (e.Info == ConvKind.IntToChar && c.Kind == ConstKind.Int && c.I >= 0 && c.I <= 255)
                {
                    e.HasConst = true;
                    e.Const = c;
                    e.Info = ConvKind.Identity;
                }
            }
            return;
        }
        if (from.Kind == TypeKind.Nullable && TypeSym.Same(from.Elem, to))
        {
            e.Info = ConvKind.NullableValue;
            return;
        }
        if (from.Kind == TypeKind.Object || from.Kind == TypeKind.Interface || from.Kind == TypeKind.TypeParam)
        {
            if (to.Kind == TypeKind.Class)
            {
                e.Info = ConvKind.CastClass;
                return;
            }
            if (to.Kind == TypeKind.Interface)
            {
                e.Info = ConvKind.CastInterface;
                return;
            }
            if (from.Kind == TypeKind.Object)
            {
                if (to.Kind == TypeKind.Int)
                {
                    e.Info = ConvKind.Unbox;
                    return;
                }
                if (to.Kind == TypeKind.Float)
                {
                    e.Info = ConvKind.UnboxFloat;
                    return;
                }
                if (to.Kind == TypeKind.Bool)
                {
                    e.Info = ConvKind.UnboxBool;
                    return;
                }
                if (to.Kind == TypeKind.String)
                {
                    e.Info = ConvKind.UnboxString;
                    return;
                }
            }
            Error("TCS1001", "unsupported syntax: UnverifiableCast(" + to.FullDisplay() + ")", e);
            return;
        }
        if (from.Kind == TypeKind.Class && to.Kind == TypeKind.Interface)
        {
            e.Info = ConvKind.CastInterface;
            return;
        }
        // Conversion from a number to byte? is not narrowed to 0..255
        if (to.Kind == TypeKind.Nullable && to.Elem.Kind == TypeKind.Byte && from.IsNumeric)
        {
            Error("TCS1001", "unsupported syntax: ByteNarrowing", e);
            return;
        }
        Error("CS0030", "Cannot convert type '" + from.Display() + "' to '" + to.Display() + "'", e);
    }

    private void BindAs(Node e)
    {
        BindExpr(e.A!, null);
        var to = _d.ResolveType(e.B!, _scope!);
        e.Type = to;
        if (to.IsError || e.A!.Type!.IsError) return;
        if (!to.IsNullable || to.Kind == TypeKind.Nullable)
        {
            Error("CS0077", "The as operator must be used with a reference type or nullable type", e);
            return;
        }
        if (to.Kind != TypeKind.Class && to.Kind != TypeKind.Interface)
        {
            Error("TCS1001", "unsupported syntax: UnverifiableTypeTest(" + to.FullDisplay() + ")", e);
        }
    }

    // ---- is and patterns ----

    private void BindIs(Node e)
    {
        BindExpr(e.A!, null);
        var it = e.A!.Type!;
        e.B = BindPattern(e.B!, it, e.Value == 1);
        e.Type = TypeSym.BoolType;
    }

    private bool TryResolveTypeQuiet(Node typeNode, out TypeSym t)
    {
        int save = _c.Diags.Items.Count;
        t = _d.ResolveType(typeNode, _scope!);
        if (_c.Diags.Items.Count > save || t.IsError)
        {
            _c.Diags.Truncate(save);
            return false;
        }
        return true;
    }

    // Turn syntax read as a type back into an expression (case Color.Red: etc.)
    private static Node TypeNodeToExpr(Node t)
    {
        if (t.Kind == NodeKind.TypeName)
        {
            if (t.A == null)
            {
                var n = new Node(NodeKind.Name, t.File, t.Pos);
                n.Text = t.Text;
                n.End = t.End;
                n.List = t.List;
                return n;
            }
            var m = new Node(NodeKind.Member, t.File, t.Pos);
            m.A = TypeNodeToExpr(t.A);
            m.Text = t.Text;
            m.End = t.End;
            m.List = t.List;
            return m;
        }
        if (t.Kind == NodeKind.PredefType)
        {
            var n = new Node(NodeKind.Name, t.File, t.Pos);
            n.Text = t.Text;
            n.Value = 1;
            return n;
        }
        return t;
    }

    // The value of a constant or relational pattern whose input is a nullable value type, when it is written as a cast to that same type.
    // C# converts the value to the input type and then, for such an input, drops that conversion and converts its operand to the underlying type instead.
    // So (int?)5 on an int? input is read as (int)5, a constant, although (int?)5 itself is not one; only the outermost cast is dropped, so (int?)(int?)5 stays a non-constant.
    // A null constant is kept as it is, because it is compared with the nullable value itself.
    private Node CastToInputAsUnderlying(Node value, TypeSym input)
    {
        if (input.Kind != TypeKind.Nullable) return value;
        var cast = value;
        while (cast.Kind == NodeKind.Paren) cast = cast.A!;
        if (cast.Kind != NodeKind.Cast || cast.HasConst || !TypeSym.Same(cast.Type!, input)) return value;
        // BindCast converts an operand that converts implicitly with a Conv node, which is part of the dropped conversion
        var operand = cast.B!;
        if (operand.Kind == NodeKind.Conv && TypeSym.Same(operand.Type!, input)) operand = operand.A!;
        var underlying = new Node(NodeKind.Cast, cast.File, cast.Pos);
        underlying.End = cast.End;
        underlying.B = operand;
        // The cast as written has already reported what is wrong with the conversion
        int save = _c.Diags.Items.Count;
        ConvertExplicitly(underlying, input.Elem!);
        _c.Diags.Truncate(save);
        return underlying;
    }

    // null written as the null literal under any number of casts ((int?)null). default of a nullable value type also has the null constant here, but C# does not take it as a constant
    private static bool IsCastOfNullLiteral(Node e)
    {
        while (e.Kind == NodeKind.Paren || e.Kind == NodeKind.Conv) e = e.A!;
        return e.Kind == NodeKind.NullLit || e.Kind == NodeKind.Cast && IsCastOfNullLiteral(e.B!);
    }

    // Whether C# narrows a nullable value type input to its underlying type for the pattern that follows p in an `and`: a match of p proves the input has a value.
    // `not` narrows nothing, and `or` narrows only when both sides do
    private static bool NarrowsToUnderlying(Node p)
    {
        switch (p.Kind)
        {
            case NodeKind.PatRel:
            case NodeKind.PatProp:
            case NodeKind.PatType:
            case NodeKind.PatDecl:
                return true;
            case NodeKind.PatConst:
                return !(p.A!.Const != null && p.A.Const.Kind == ConstKind.Null);
            case NodeKind.PatAnd:
                return NarrowsToUnderlying(p.A!) || NarrowsToUnderlying(p.B!);
            case NodeKind.PatOr:
                return NarrowsToUnderlying(p.A!) && NarrowsToUnderlying(p.B!);
        }
        return false;
    }

    // typeTest: p is the type of a type test (`x is T`) rather than a pattern
    // narrowed: an earlier pattern of an `and` has narrowed a nullable value type input to its underlying type.
    // input keeps the nullable type, which is what the match reads, so only the reading of the pattern's value follows the narrowing
    private Node BindPattern(Node p, TypeSym input, bool typeTest = false, bool narrowed = false)
    {
        switch (p.Kind)
        {
            case NodeKind.PatDiscard:
                p.Type = input;
                return p;
            case NodeKind.PatVar:
                {
                    var l = LocalOf(p, p.Text, input);
                    Track(l);
                    p.Local = l;
                    DeclareLocal(l, p);
                    p.Type = input;
                    return p;
                }
            case NodeKind.PatType:
                {
                    if (TryResolveTypeQuiet(p.A!, out var t))
                    {
                        p.Type = t;
                        CheckNullableTestType(p.A!, t, typeTest);
                        CheckTypeTest(input, t, p);
                        return p;
                    }
                    // Constant
                    var c = new Node(NodeKind.PatConst, p.File, p.Pos);
                    c.A = TypeNodeToExpr(p.A!);
                    return BindPattern(c, input, false, narrowed);
                }
            case NodeKind.PatDecl:
                {
                    var t = _d.ResolveType(p.A!, _scope!);
                    p.Type = t;
                    CheckNullableTestType(p.A!, t, false);
                    CheckTypeTest(input, t, p);
                    var l = LocalOf(p, p.Text, t);
                    Track(l);
                    p.Local = l;
                    DeclareLocal(l, p);
                    return p;
                }
            case NodeKind.PatConst:
                {
                    var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
                    BindExpr(p.A!, target.Kind == TypeKind.Object || target.Kind == TypeKind.Interface ? null : target);
                    var valueInput = narrowed ? target : input;
                    p.A = CastToInputAsUnderlying(p.A!, valueInput);
                    var vt = p.A.Type!;
                    if (!p.A.HasConst && !IsHostEnumMember(p.A))
                    {
                        if (!vt.IsError) Error("CS0150", "A constant value is expected", p.A);
                        p.Type = input;
                        return p;
                    }
                    if (vt.Kind == TypeKind.Null)
                    {
                        if (!input.IsNullable && !input.IsError) Error("CS8520", "The given expression always matches the provided constant", p);
                    }
                    else if (target.Kind != TypeKind.Object && !input.IsError)
                    {
                        // A null constant is compared with the nullable value itself, so it converts to the input type, not to the underlying type
                        p.A = Coerce(p.A, IsCastOfNullLiteral(p.A) ? valueInput : target);
                    }
                    p.Type = input;
                    return p;
                }
            case NodeKind.PatRel:
                {
                    var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
                    BindExpr(p.A!, target);
                    p.A = Coerce(CastToInputAsUnderlying(p.A!, narrowed ? target : input), target);
                    if (!p.A.HasConst && !IsHostEnumMember(p.A)) Error("CS0150", "A constant value is expected", p.A);
                    // NaN compares false with every value, so a relational pattern cannot use it as its bound
                    else if (p.A.HasConst && p.A.Const!.IsNaN()) Error("CS8782", "Relational patterns may not be used for a floating-point NaN.", p.A);
                    if (!target.IsNumeric && target.Kind != TypeKind.Enum && !target.IsError) Error("CS8781", "Relational patterns may not be used for a value of type '" + target.Display() + "'", p);
                    p.Type = input;
                    return p;
                }
            case NodeKind.PatNot:
                p.A = BindPattern(p.A!, input, false, narrowed);
                p.Type = input;
                return p;
            case NodeKind.PatAnd:
                p.A = BindPattern(p.A!, input, false, narrowed);
                p.B = BindPattern(p.B!, NarrowedType(p.A, input), false, narrowed || NarrowsToUnderlying(p.A));
                p.Type = input;
                return p;
            case NodeKind.PatOr:
                p.A = BindPattern(p.A!, input, false, narrowed);
                p.B = BindPattern(p.B!, input, false, narrowed);
                p.Type = input;
                return p;
            case NodeKind.PatProp:
                {
                    var t = input;
                    if (p.A != null)
                    {
                        t = _d.ResolveType(p.A, _scope!);
                        CheckNullableTestType(p.A, t, false);
                        CheckTypeTest(input, t, p);
                    }
                    p.Type = t;
                    if (p.List != null)
                    {
                        foreach (var sub in p.List)
                        {
                            var holder = new Node(NodeKind.Member, sub.File, sub.Pos);
                            var selfNode = new Node(NodeKind.Name, sub.File, sub.Pos);
                            selfNode.Type = t;
                            holder.A = selfNode;
                            holder.Text = sub.Text;
                            LookupMemberOn(holder, selfNode, t.Kind == TypeKind.Nullable ? t.Elem : t, sub.Text, false);
                            sub.Sym = holder.Sym;
                            sub.Info = holder.Info;
                            var mt = holder.Type ?? TypeSym.ErrorType;
                            sub.Type = mt;
                            sub.A = BindPattern(sub.A!, mt);
                        }
                    }
                    if (p.Text != "")
                    {
                        // The type of the variable is the type of the input when it matches (T for a value-type T? input when no type is written)
                        var l = LocalOf(p, p.Text, p.A == null && t.Kind == TypeKind.Nullable ? t.Elem : t);
                        Track(l);
                        p.Local = l;
                        DeclareLocal(l, p);
                    }
                    return p;
                }
        }
        Error("CS8504", "Pattern is not supported", p);
        p.Type = input;
        return p;
    }

    private static TypeSym NarrowedType(Node p, TypeSym input)
    {
        if (p.Kind == NodeKind.PatType || p.Kind == NodeKind.PatDecl) return p.Type!;
        return input;
    }

    // C# takes a nullable type only as the type of a type test, and there only a nullable value type (`x is int?`)
    private void CheckNullableTestType(Node typeNode, TypeSym t, bool typeTest)
    {
        if (t.IsError) return;
        bool value = t.Kind == TypeKind.Nullable;
        if (!value && typeNode.Kind != NodeKind.NullableType) return;
        if (typeTest && value) return;
        string underlying = value ? t.Elem.Display() : t.Display();
        if (typeTest) Error("CS8650", "It is not legal to use nullable reference type '" + underlying + "?' in an is-type expression; use the underlying type '" + underlying + "' instead.", typeNode);
        else Error("CS8116", "It is not legal to use nullable type '" + underlying + "?' in a pattern; use the underlying type '" + underlying + "' instead.", typeNode);
    }

    private void CheckTypeTest(TypeSym input, TypeSym t, Node at)
    {
        if (input.IsError || t.IsError) return;
        // Delegate types have no runtime type representation (VM and C closures do not carry the delegate type)
        if (t.Kind == TypeKind.Delegate || t.Decl != null && t.Decl.Decl.Has(Mods.Delegate))
        {
            Error("TCS1001", "unsupported syntax: TypeTestWithoutRuntimeType", at);
            return;
        }
        switch (t.Kind)
        {
            case TypeKind.Class:
            case TypeKind.Interface:
            case TypeKind.String:
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
                break;
            default:
                if (!TypeSym.Same(input, t) && !(input.Kind == TypeKind.Nullable && TypeSym.Same(input.Elem, t))) Error("TCS1001", "unsupported syntax: UnverifiableTypeTest(" + t.FullDisplay() + ")", at);
                break;
        }
        if (input.Kind == TypeKind.Nullable && TypeSym.Same(input.Elem, t)) return;
        if (input.Kind == TypeKind.Struct || input.IsValueType && !TypeSym.Same(input, t) && input.Kind != TypeKind.Nullable)
        {
            // Interface type tests are reported as InterfaceTypeTest
            if (!TypeSym.Same(input, t) && t.Kind != TypeKind.Interface) Error("CS8121", "An expression of type '" + input.Display() + "' cannot be handled by a pattern of type '" + t.Display() + "'", at);
        }
    }

    private void BindSwitchExpr(Node e, TypeSym? expected)
    {
        BindExpr(e.A!, null);
        var it = e.A!.Type!;
        TypeSym? result = null;
        bool targetTyped = false;
        foreach (var arm in e.List!)
        {
            PushScope();
            arm.A = BindPattern(arm.A!, it);
            if (arm.B != null) arm.B = BindCondition(arm.B);
            BindExpr(arm.C!, expected);
            PopScope();
            var at = arm.C!.Type!;
            if (IsTargetTyped(arm.C) || at.Kind == TypeKind.Null) targetTyped = true;
            if (result == null && at.Kind != TypeKind.Null && !at.IsError) result = at;
            else if (result != null && !TypeSym.Same(result, at) && !at.IsError && at.Kind != TypeKind.Null)
            {
                if (IsImplicitlyConvertible(result, at) && !IsImplicitlyConvertible(at, result)) result = at;
            }
        }
        if (expected != null && (targetTyped || result == null || !TypeSym.Same(result, expected) && IsImplicitlyConvertible(result, expected))) result = expected;
        if (result == null)
        {
            Error("CS8506", "No best type was found for the switch expression", e);
            result = TypeSym.ErrorType;
        }
        foreach (var arm in e.List)
        {
            arm.C = Coerce(arm.C!, result);
        }
        e.Type = result;
    }

    // ---- What the subset leaves out ----
    // The binder looks at a construct for what the subset leaves out where it binds it, from what it just decided about it (its type, its symbol, its operands).
    // The facts about types are in Subset.cs. What it finds is added to the diagnostics when binding ends (CheckProgram), after the diagnostics of binding itself,
    // in the order the constructs are written: a construct before its parts. What depends on the rest of the program is decided then:
    // an `out` argument (a lambda further on may capture the local), a string.CompareOrdinal call (the comparison it is an operand of is bound after it),
    // a local that holds a double (reported once on a line), and a reference to a Main that collects.

    // Binding whose diagnostics are dropped (a trial), or that binds an expression a second time: the checks are for the binding that stays
    private int _quiet;
    // Inside checked(...)
    private bool _checkedOps;
    // The next conversion converts a value that is written as text (an argument of Console.WriteLine)
    private bool _textValue;
    private readonly List<Finding> _found = new List<Finding>();
    // CheckProgram is adding the findings to the diagnostics: what is decided then is reported there
    private bool _deciding;
    // References to methods named Main, and the methods whose body calls GC.Collect()
    private readonly List<Node> _mainRefs = new List<Node>();
    private readonly List<Node> _collecting = new List<Node>();
    // string.CompareOrdinal calls that are operands of a comparison with 0
    private readonly List<Node> _comparedWithZero = new List<Node>();
    // Locals that hold a double: each is looked at once, where it is declared
    private readonly HashSet<LocalSym> _doubleLocals = new HashSet<LocalSym>();
    // Where the finding about the local being declared goes: before what was found in the initializer bound before it (-1: at the end)
    private int _declMark = -1;

    // The checks are for user sources: --ref declarations and the libraries shipped with tcs are not checked
    private bool Checking(Node at) => Checks && _quiet == 0 && !at.File.IsRef && !at.File.IsLibrary;

    private void Found(Diagnostic d)
    {
        if (_deciding)
        {
            _c.Diags.Items.Add(d);
            if (d.IsError) _c.Diags.ErrorCount++;
        }
        else _found.Add(new Finding(d, null, null, d.File!, d.Pos));
    }

    private void Report(string name, Node at) => Found(new Diagnostic("TCS1001", "unsupported syntax: " + name, at.File, at.Pos, true));

    // Moves the findings from index from to the end before the finding at index to
    private void MoveFound(int from, int to)
    {
        var moved = new List<Finding>();
        for (int i = from; i < _found.Count; i++) moved.Add(_found[i]);
        while (_found.Count > from) _found.RemoveAt(_found.Count - 1);
        for (int i = 0; i < moved.Count; i++) _found.Insert(to + i, moved[i]);
    }

    private static Node Unwrap(Node e)
    {
        while ((e.Kind == NodeKind.Paren || e.Kind == NodeKind.Conv) && e.A != null) e = e.A;
        return e;
    }

    private static bool IsZero(Node e)
    {
        return e.HasConst && e.Const != null && e.Const.Kind == ConstKind.Int && e.Const.I == 0;
    }

    // An expression the binder has given a type: its type holds no double, and a reference to a method named Main is noted
    private void CheckBound(Node e)
    {
        CheckDouble(e);
        if ((e.Kind == NodeKind.Name || e.Kind == NodeKind.Member || e.Kind == NodeKind.Call) && e.Sym != null && e.Sym.Kind == SymKind.Method
            && e.Sym.Builtin == "" && e.Sym.Name == "Main")
            _mainRefs.Add(e);
    }

    // A type that is written is reported where it is written (the Declarer); here, a type the binder gave: a type that holds a double but is not double itself
    private void CheckDouble(Node n)
    {
        // A local that holds a double is reported where it is declared (DeclareLocal)
        if (n.Local != null && !n.Local.IsParam && Subset.HoldsDouble(n.Local.Type)) return;
        bool held = n.Type != null && n.Type.Kind != TypeKind.Double && Subset.HoldsDouble(n.Type);
        if (n.TypeArgs != null)
        {
            foreach (var a in n.TypeArgs)
            {
                if (Subset.HoldsDouble(a)) held = true;
            }
        }
        if (held) Report("DoubleType (numbers are int and float)", n);
    }

    // A local that holds a double, where it is declared. Whether its line already has the report of a double type (the declaration with its type written)
    // is known when binding ends
    private void CheckDoubleLocal(LocalSym l, Node at)
    {
        if (l.IsParam || !Subset.HoldsDouble(l.Type) || !_doubleLocals.Add(l)) return;
        var f = new Finding(null, null, at, at.File, at.Pos);
        if (_declMark >= 0 && _declMark < _found.Count) _found.Insert(_declMark, f);
        else _found.Add(f);
    }

    private bool DoubleReportedOnLineOf(Node n)
    {
        int line = n.File.LineOf(n.Pos);
        foreach (var d in _c.Diags.Items)
        {
            if (d.File == n.File && d.Line == line && d.Message.StartsWith("unsupported syntax: DoubleType")) return true;
        }
        return false;
    }

    // ---- Checks: operators ----

    private void CheckBinary(Node n)
    {
        string op = n.Text;
        if (op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=")
        {
            var l = Unwrap(n.A!);
            var r = Unwrap(n.B!);
            if (l.Kind == NodeKind.Call && IsZero(n.B!)) _comparedWithZero.Add(l);
            if (r.Kind == NodeKind.Call && IsZero(n.A!)) _comparedWithZero.Add(r);
        }
        if (_checkedOps && IsCheckedArithmetic(n)) Report("CheckedOperation", n);
        if (op == "+" && n.Type != null && n.Type.Kind == TypeKind.String)
        {
            CheckTextOperand(n.A!);
            CheckTextOperand(n.B!);
        }
        CheckEquality(n);
        // uint has the same representation as i32, so an operation whose result can leave 0 to 2^31-1 gives a different value from .NET
        if ((op == "+" || op == "-" || op == "*" || op == "<<") && Subset.IsUInt(n.Type)) Report("UIntArithmetic", n);
    }

    // checked detects overflow only for i32 + - * / % and unary - (other checked operations are left out)
    private static bool IsCheckedArithmetic(Node bin)
    {
        var op = bin.Text;
        if (op != "+" && op != "-" && op != "*" && op != "/" && op != "%") return false;
        if (bin.Sym != null && bin.Sym.Builtin == "" && bin.Sym.Kind == SymKind.Method) return false;
        var t = bin.Type;
        if (t == null || !IlTypes.IsIntegral(t)) return false;
        return t.Kind != TypeKind.Int;
    }

    // == / != on delegates (except comparison with null), and comparison of Utf8Bytes with null (Utf8Bytes is a struct)
    private void CheckEquality(Node bin)
    {
        if (bin.Text != "==" && bin.Text != "!=") return;
        var l = Unwrap(bin.A!);
        var r = Unwrap(bin.B!);
        bool lNull = l.Kind == NodeKind.NullLit || l.Kind == NodeKind.DefaultLit && l.A == null;
        bool rNull = r.Kind == NodeKind.NullLit || r.Kind == NodeKind.DefaultLit && r.A == null;
        if ((IsDelegateValue(bin.A!) || IsDelegateValue(bin.B!)) && !lNull && !rNull) Report("DelegateEquality", bin);
        if ((lNull && r.Type != null && r.Type.Kind == TypeKind.Utf8Bytes) || (rNull && l.Type != null && l.Type.Kind == TypeKind.Utf8Bytes))
            Found(new Diagnostic("CS0019", "Operator '" + bin.Text + "' cannot be applied to operands of type 'Utf8Bytes' and '<null>'", bin.File, bin.Pos, true));
    }

    private static bool IsDelegateValue(Node e)
    {
        return e.Type != null && e.Type.Kind == TypeKind.Delegate || (e.Kind == NodeKind.Conv && e.A != null && e.A.Type != null && e.A.Type.Kind == TypeKind.Delegate);
    }

    private void CheckUnary(Node n)
    {
        if (n.Text == "~" && Subset.IsUInt(n.Type)) Report("UIntArithmetic", n);
        if (_checkedOps && n.Text == "-" && n.Type != null && (n.Type.Kind != TypeKind.Int) && IlTypes.IsIntegral(n.Type) && n.Sym == null) Report("CheckedOperation", n);
    }

    private void CheckIncDec(Node n)
    {
        if (_checkedOps && IlTypes.IsIntegral(n.A!.Type)) Report("CheckedOperation", n);
        // ++ / -- and compound assignment on byte do not wrap to 0..255
        if (Subset.IsByte(n.A!.Type)) Report("ByteNarrowing", n);
        if (Subset.IsUInt(n.A!.Type)) Report("UIntArithmetic", n);
    }

    private void CheckAssign(Node n)
    {
        CheckCollectionNull(n);
        if (_checkedOps && n.Text != "=" && n.Text != "??=" && IlTypes.IsIntegral(n.A!.Type) && n.Text != "&=" && n.Text != "|=" && n.Text != "^=") Report("CheckedOperation", n);
        if (n.Text != "=" && n.Text != "??=" && Subset.IsByte(n.A!.Type)) Report("ByteNarrowing", n);
        if ((n.Text == "+=" || n.Text == "-=" || n.Text == "*=" || n.Text == "<<=") && Subset.IsUInt(n.A!.Type)) Report("UIntArithmetic", n);
    }

    // A uint constant of 2^31 or more does not fit in i32. The operand of a cast to int or to an enum is taken as two's-complement bits (BindCast withdraws the report),
    // and so are the values of the members of an enum
    private void CheckIntLit(Node n)
    {
        if (Subset.IsUInt(n.Type) && n.HasConst && n.Const != null && n.Const.I < 0 && n.Info != 1 && !(_type != null && _type.Decl.Value == DeclKinds.Enum))
            Report("UIntRange", n);
    }

    private void WithdrawUIntRange(int mark)
    {
        for (int i = _found.Count - 1; i >= mark; i--)
        {
            var d = _found[i].Diag;
            if (d != null && d.Message == "unsupported syntax: UIntRange") _found.RemoveAt(i);
        }
    }

    // ---- Checks: conversions ----

    // A cast, after the conversion is decided
    private void CheckCast(Node n)
    {
        var src = n.B != null ? Unwrap(n.B).Type : null;
        if (_checkedOps && Subset.IsCheckedConversion(src, n.Type)) Report("CheckedOperation", n);
        if (src != null && n.Type != null && n.B!.Kind != NodeKind.Conv && Subset.IsBoxedStruct(src) && Subset.IsReferenceTarget(n.Type)) Report("StructBoxing", n);
        CheckGenericTypeTest(src, n.Type, n, "UnverifiableCast");
        CheckRefTypeTest(src, n.Type, n, true);
    }

    // A conversion is written where what it converts is: what is found about it goes before what was found about that expression
    private void CheckConverted(Node conv, bool text)
    {
        int before = _found.Count;
        CheckConversion(conv, text);
        if (_found.Count == before) return;
        var e = conv.A!;
        int last = before - 1;
        while (last >= 0 && !Within(_found[last], e)) last--;
        if (last < 0) return;
        int first = last;
        while (first > 0 && Within(_found[first - 1], e)) first--;
        MoveFound(before, first);
    }

    private static bool Within(Finding f, Node e) => f.File == e.File && f.Pos >= e.Pos && f.Pos <= e.End;

    // An implicit conversion the binder made. One that puts a struct into object / interface is left out (except, for a struct that overrides ToString, where the value is written as text),
    // and so is one that puts a value type other than int / float / bool (char, byte, enum, etc.) into object (except where the value is written as text)
    private void CheckConversion(Node conv, bool text)
    {
        CheckDouble(conv);
        var src = conv.A!.Type;
        if (src == null || conv.Type == null) return;
        if (!Subset.IsReferenceTarget(conv.Type)) return;
        if (Subset.IsBoxedStruct(src))
        {
            if (!(!IlTypes.IsNullableValueType(src) && IlTypes.HasToStringOverride(src) && text)) Report("StructBoxing", conv.A);
            return;
        }
        var u = IlTypes.UnwrapNullable(src);
        if (!u.IsValueType || u.Kind == TypeKind.Int || u.Kind == TypeKind.Float || u.Kind == TypeKind.Bool) return;
        if (text) return;
        Report("ValueBoxing(" + u.FullDisplay() + ")", conv.A);
    }

    // A value written as text (an operand of string + and an argument of Console.WriteLine): a struct without ToString is boxing, and a type that has no text is left out
    private void CheckTextOperand(Node e)
    {
        var x = Unwrap(e);
        var t = x.Type;
        if (t == null) return;
        var u = IlTypes.UnwrapNullable(t);
        // The text of a KeyValuePair (C# writes [key, value]) is not implemented
        if (u.Kind == TypeKind.KeyValuePair)
        {
            Report("UnsupportedToString(" + t.FullDisplay() + ")", x);
            return;
        }
        if (Subset.IsBoxedStruct(t) && (IlTypes.IsNullableValueType(t) || !IlTypes.HasToStringOverride(u)))
        {
            if (!(e.Kind == NodeKind.Conv && Subset.IsReferenceTarget(e.Type!))) Report("StructBoxing", x);
            return;
        }
        // Rune is only written as the value itself (Rune? is excluded)
        if (u.Kind == TypeKind.Rune && IlTypes.IsNullableValueType(t)) Report("UnsupportedToString(" + t.FullDisplay() + ")", x);
        // Types that have no text (class / interface without ToString, collections, delegates)
        if ((u.Kind == TypeKind.Class || u.Kind == TypeKind.Interface) && u.Decl != null && !IlTypes.HasToStringOverride(u)) Report("UnsupportedToString(" + t.FullDisplay() + ")", x);
        if (u.Kind == TypeKind.List || u.Kind == TypeKind.Dict || u.Kind == TypeKind.Array || u.Kind == TypeKind.HashSet || u.Kind == TypeKind.Queue || u.Kind == TypeKind.Delegate)
            Report("UnsupportedToString(" + t.FullDisplay() + ")", x);
    }

    // ---- Checks: type tests ----

    private void CheckAs(Node n)
    {
        CheckInterfaceTypeTest(n.A!.Type, n.Type, n);
        CheckGenericTypeTest(n.A.Type, n.Type, n, "UnverifiableTypeTest");
        CheckRefTypeTest(n.A.Type, n.Type, n, false);
    }

    // The pattern of an `is`, of a case label or of a switch expression arm, bound for an input of the type input
    private void CheckPattern(Node p, TypeSym? input)
    {
        if (!Checking(p)) return;
        CheckPatternTypes(p);
        CheckTypeTestPattern(p, input);
        CheckBoxedValuePattern(p, input, null);
    }

    // Every pattern has the type of its input
    private void CheckPatternTypes(Node? p)
    {
        if (p == null) return;
        CheckDouble(p);
        switch (p.Kind)
        {
            case NodeKind.PatNot:
                CheckPatternTypes(p.A);
                return;
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                CheckPatternTypes(p.A);
                CheckPatternTypes(p.B);
                return;
            case NodeKind.PatProp:
                if (p.List != null)
                {
                    foreach (var sub in p.List)
                    {
                        CheckDouble(sub);
                        CheckPatternTypes(sub.A);
                    }
                }
                return;
        }
    }

    private void CheckTypeTestPattern(Node? p, TypeSym? input)
    {
        if (p == null) return;
        switch (p.Kind)
        {
            case NodeKind.PatType:
            case NodeKind.PatDecl:
                CheckInterfaceTypeTest(input, p.Type, p);
                CheckGenericTypeTest(input, p.Type, p, "UnverifiableTypeTest");
                CheckRefTypeTest(input, p.Type, p, false);
                return;
            case NodeKind.PatProp:
                if (p.A != null)
                {
                    CheckInterfaceTypeTest(input, p.Type, p);
                    CheckGenericTypeTest(input, p.Type, p, "UnverifiableTypeTest");
                    CheckRefTypeTest(input, p.Type, p, false);
                }
                if (p.List != null)
                {
                    foreach (var sub in p.List) CheckTypeTestPattern(sub.A, sub.Type);
                }
                return;
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                CheckTypeTestPattern(p.A, input);
                CheckTypeTestPattern(p.B, input);
                return;
            case NodeKind.PatNot:
                CheckTypeTestPattern(p.A, input);
                return;
        }
    }

    // Type tests on numbers (int / float) stored in object, and forms that read number and bool values stored in object with a pattern (`o is int`, `o is int x`, `o is 5`,
    // `b is bool z`, `b is true`, `o is bool and true`). IL does not distinguish int and float in object (both are number), the C backend does not support them,
    // and the VM cannot extract the value. Extract the value with a cast (`(int)o`). `o is bool` and string patterns are not covered.
    // boxed is that type, on the right side of an `and` after the left side has confirmed that the object value is a bool
    private void CheckBoxedValuePattern(Node? p, TypeSym? input, TypeSym? boxed)
    {
        if (p == null || input == null) return;
        bool fromObject = input.Kind == TypeKind.Object;
        switch (p.Kind)
        {
            case NodeKind.PatType:
                if (fromObject && IsNumberType(p.Type)) Report("BoxedValuePattern(" + p.Type!.FullDisplay() + ")", p);
                return;
            case NodeKind.PatDecl:
                if (fromObject && (IsNumberType(p.Type) || IsBoolType(p.Type))) Report("BoxedValuePattern(" + p.Type!.FullDisplay() + ")", p);
                else if (boxed != null) Report("BoxedValuePattern(" + boxed.FullDisplay() + ")", p);
                return;
            case NodeKind.PatProp:
                if (fromObject && (IsNumberType(p.Type) || (IsBoolType(p.Type) && (p.Text != "" || (p.List != null && p.List.Count > 0)))))
                    Report("BoxedValuePattern(" + p.Type!.FullDisplay() + ")", p);
                return;
            case NodeKind.PatConst:
                if (fromObject && p.A != null && (IsNumberType(p.A.Type) || IsBoolType(p.A.Type))) Report("BoxedValuePattern(" + p.A.Type!.FullDisplay() + ")", p);
                else if (boxed != null) Report("BoxedValuePattern(" + boxed.FullDisplay() + ")", p);
                return;
            case NodeKind.PatVar:
            case NodeKind.PatRel:
                if (boxed != null) Report("BoxedValuePattern(" + boxed.FullDisplay() + ")", p);
                return;
            case NodeKind.PatAnd:
                {
                    CheckBoxedValuePattern(p.A, input, boxed);
                    bool typeTest = p.A != null && (p.A.Kind == NodeKind.PatType || p.A.Kind == NodeKind.PatDecl);
                    // Type tests on numbers were already reported on the left. For bool, it is reported when the right pattern reads the value
                    var narrowed = boxed;
                    if (narrowed == null && fromObject && typeTest && IsBoolType(p.A!.Type)) narrowed = p.A.Type;
                    CheckBoxedValuePattern(p.B, typeTest ? p.A!.Type : input, narrowed);
                    return;
                }
            case NodeKind.PatOr:
                CheckBoxedValuePattern(p.A, input, boxed);
                CheckBoxedValuePattern(p.B, input, boxed);
                return;
            case NodeKind.PatNot:
                CheckBoxedValuePattern(p.A, input, boxed);
                return;
        }
    }

    private static bool IsNumberType(TypeSym? t) => t != null && t.IsNumeric;

    private static bool IsBoolType(TypeSym? t) => t != null && t.Kind == TypeKind.Bool;

    // An interface check on a class is decided by its implementation list. Interfaces not in the list (host, generic) and inputs without a list (not reference types) are left out
    private void CheckInterfaceTypeTest(TypeSym? input, TypeSym? type, Node at)
    {
        if (type == null || type.Kind != TypeKind.Interface) return;
        bool refInput = input != null && (input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Object || input.Kind == TypeKind.String
            || input.Kind == TypeKind.TypeParam && IsClassConstrained(input));
        bool generic = type.Decl != null && type.Decl.TypeParams.Count > 0;
        // Non-generic --ref interfaces have a separate name (tcs check and tcs c reject them, and the tcs VM decides by the type table; object-model §10.6)
        if (refInput && !generic && type.Decl != null && type.Decl.IsRef) Report("RefInterfaceTypeTest(" + type.FullDisplay() + ")", at);
        else if (!refInput || generic || type.Decl == null) Report("InterfaceTypeTest", at);
    }

    // Type tests and casts to non-generic --ref classes (and interfaces for casts). tcs check and tcs c reject them, and the tcs VM decides by the type table.
    // Only when the value is inspected at run time (a reference-type or type-argument input with no implicit conversion)
    private void CheckRefTypeTest(TypeSym? input, TypeSym? type, Node at, bool cast)
    {
        if (input == null || type == null || type.Decl == null || !type.Decl.IsRef || type.Decl.TypeParams.Count > 0) return;
        if (type.Kind != TypeKind.Class && !(cast && type.Kind == TypeKind.Interface)) return;
        bool runtime = input.Kind == TypeKind.Object || input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface
            || input.Kind == TypeKind.String || input.Kind == TypeKind.TypeParam;
        if (!runtime || Subset.ImplicitReference(input, type)) return;
        Report((cast ? "RefCast(" : "RefTypeTest(") + type.FullDisplay() + ")", at);
    }

    // Whether the type argument is constrained to reference types (`where T : class`), read off the declaration of the member or type being bound
    private bool IsClassConstrained(TypeSym tp)
    {
        Node? holder = _type != null ? _type.Decl : null;
        if (tp.IsMethodParam) holder = _member != null && _member.Decl != null && _member.Decl.Kind == NodeKind.Method ? _member.Decl : null;
        if (holder == null || holder.List2 == null || tp.Index >= holder.List2.Count) return false;
        return (holder.List2[tp.Index].Value & 1) != 0;
    }

    // Type checks / casts to generic classes are left out.
    // Only when the value is inspected at run time (a reference-type or type-argument input with no implicit conversion)
    private void CheckGenericTypeTest(TypeSym? input, TypeSym? type, Node at, string name)
    {
        if (type == null || type.Kind != TypeKind.Class || type.Decl == null) return;
        if (type.Args == null || type.Args.Count == 0) return;
        if (input == null) return;
        bool runtime = input.Kind == TypeKind.TypeParam || input.Kind == TypeKind.Object || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Class;
        if (!runtime || TypeSym.Same(input, type)) return;
        if (input.Decl != null && type.Decl != null && input.Decl != type.Decl)
        {
            TypeDeclSym? cur = input.Decl;
            while (cur != null)
            {
                if (cur == type.Decl) return;
                cur = cur.BaseClass;
            }
        }
        // Generic --ref types have no runtime type representation
        if (name == "UnverifiableTypeTest" && type.Decl != null && type.Decl.IsRef) Report("TypeTestWithoutRuntimeType", at);
        else Report(name + "(" + type.FullDisplay() + ")", at);
    }

    // ---- Checks: creation ----

    private void CheckNew(Node n)
    {
        CheckDictionaryKey(n);
        var created = n.Type;
        if (created != null && created.Decl != null && created.Args != null)
        {
            var constraints = created.Decl.TypeParamConstraints;
            for (int i = 0; i < created.Args.Count && i < constraints.Count; i++)
            {
                if (Subset.IsStructForInterface(created.Args[i], constraints[i])) Report("StructInterfaceConstraint(" + created.Args[i].FullDisplay() + ")", n);
            }
        }
        CheckCollectionNull(n);
    }

    // Dictionary and HashSet with keys compared by value (struct, tuple, record, etc.) or with float keys are left out
    private void CheckDictionaryKey(Node creation)
    {
        var t = creation.Type;
        if (t == null) return;
        if (t.Kind == TypeKind.HashSet)
        {
            var e = t.Elem;
            if (Subset.HasValueEquality(e) || e.Kind == TypeKind.Float || e.Kind == TypeKind.Double) Report("UnsupportedHashSetElement(" + e.FullDisplay() + ")", creation);
            return;
        }
        if (t.Kind != TypeKind.Dict) return;
        var k = t.Arg(0);
        if (Subset.HasValueEquality(k)) Report("ValueEqualityDictionaryKey(" + k.FullDisplay() + ")", creation);
        // float keys are unsupported, like HashSet<float> elements (the C backend does not support them, and the VM does not support NaN keys and enumeration)
        else if (k.Kind == TypeKind.Float || k.Kind == TypeKind.Double) Report("UnsupportedDictionaryKey(" + k.FullDisplay() + ")", creation);
    }

    // Warns about null Dictionary values, null array elements, and arrays created with a length whose element default is null (TCS1003)
    private void CheckCollectionNull(Node n)
    {
        const string dictMessage = "Dictionary<K,V> cannot store null values";
        switch (n.Kind)
        {
            case NodeKind.New:
                if (n.Type != null && n.Type.Kind == TypeKind.Dict && n.B != null && n.B.List != null)
                {
                    foreach (var item in n.B.List)
                    {
                        Node? value = null;
                        if (item.Kind == NodeKind.ArrayInit && item.List != null && item.List.Count == 2) value = item.List[1];
                        else if (item.Kind == NodeKind.IndexInit) value = item.B;
                        if (value != null && IsNilLiteralOrDefault(value))
                        {
                            CollectionNull(dictMessage, n);
                            return;
                        }
                    }
                }
                return;
            case NodeKind.Call:
                if (n.Sym != null && n.Sym.Name == "Add" && n.Sym.BuiltinOwner == "Dictionary" && n.Count >= 2 && n.Item(1).A != null && IsNilLiteralOrDefault(n.Item(1).A!))
                    CollectionNull(dictMessage, n);
                return;
            case NodeKind.Assign:
                if (n.Text != "=" || n.A == null || n.A.Kind != NodeKind.Index || n.B == null || !IsNilLiteralOrDefault(n.B)) return;
                var recv = n.A.A != null ? n.A.A.Type : null;
                if (recv == null) return;
                if (recv.Kind == TypeKind.Dict) CollectionNull(dictMessage, n);
                else if (recv.Kind == TypeKind.Array) CollectionNull(recv.Display() + " cannot store null elements", n);
                return;
            case NodeKind.NewArray:
                if (n.Type == null || n.Type.Kind != TypeKind.Array) return;
                if (n.C != null)
                {
                    if (HasNilElement(n.C)) CollectionNull(n.Type.Display() + " cannot store null elements", n);
                    return;
                }
                if (n.B == null || n.B.HasConst && n.B.Const != null && n.B.Const.Kind == ConstKind.Int && n.B.Const.I == 0) return;
                if (!Subset.CanDefaultToNil(n.Type.Elem)) return;
                CollectionNull(n.Type.Display() + " created by size would start with null elements, which an array cannot store", n);
                return;
        }
    }

    private void CollectionNull(string message, Node at)
    {
        Found(new Diagnostic("TCS1003", "unsupported collection null: " + message, at.File, at.Pos, false));
    }

    private static bool HasNilElement(Node init)
    {
        if (init.List == null) return false;
        foreach (var e in init.List)
        {
            if (IsNilLiteralOrDefault(e)) return true;
        }
        return false;
    }

    // null, or the default of a type that becomes nil (judged by the type before conversion; default(int) is not null even when converted to int? / object)
    private static bool IsNilLiteralOrDefault(Node e)
    {
        while ((e.Kind == NodeKind.Paren || e.Kind == NodeKind.Conv) && e.A != null) e = e.A;
        while (e.Kind == NodeKind.Cast && e.B != null)
        {
            e = e.B;
            while ((e.Kind == NodeKind.Paren || e.Kind == NodeKind.Conv) && e.A != null) e = e.A;
        }
        if (e.Kind == NodeKind.NullLit) return true;
        if (e.Kind != NodeKind.DefaultLit) return false;
        return e.Type != null && Subset.CanDefaultToNil(e.Type);
    }

    // ---- Checks: calls ----

    // A call, after overload resolution chose its method and converted its arguments
    private void CheckCall(Node call)
    {
        CheckCollectionNull(call);
        var m = call.Sym;
        if (m == null) return;
        // GC.Collect() is written in the body of a static Main or in top-level statements, outside lambdas:
        // the only place where every reference the running code holds is a local of one known function (il-spec §13)
        if (m.Builtin == "GC.Collect")
        {
            Node? method = _member != null && _member.Decl != null && _member.Decl.Kind == NodeKind.Method ? _member.Decl : null;
            bool topLevel = method == null && _type == null;
            bool main = method != null && method.Text == "Main" && method.Has(Mods.Static);
            if (_lambda != null || !(topLevel || main)) Report("GcCollectOutsideMain", call);
            else if (method != null && !_collecting.Contains(method)) _collecting.Add(method);
        }
        bool later = m.Builtin == "String.CompareOrdinal";
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef && call.List != null)
        {
            foreach (var a in call.List)
            {
                if (a.Has(Mods.Out) && a.A != null) later = true;
            }
        }
        if (later) _found.Add(new Finding(null, call, null, call.File, call.Pos));
        // `?.ToString()` on Rune? is outside the subset
        if (m.Builtin == "Rune.ToString" && call.A != null && call.A.Kind == NodeKind.Member && call.A.Value == 1) Report("UnsupportedToString(System.Text.Rune)", call);
        // Console.WriteLine writes its arguments as text
        if ((m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write") && call.List != null)
        {
            foreach (var a in call.List)
            {
                if (a.A != null) CheckTextOperand(a.A);
            }
        }
        // string.Join elements must be of a type that has a text
        if ((m.Builtin == "String.Join" || m.Builtin == "String.JoinAny") && call.List != null && call.List.Count == 2)
        {
            var values = Unwrap(call.List[1].A!).Type;
            var elem = values != null ? IlBuiltins.JoinElement(values) : null;
            // A type parameter is decided when the method is closed (the builder gives String.JoinOther to the backends)
            if (elem != null && elem.Kind != TypeKind.TypeParam && IlNames.EnumTypeRef(elem) == null && IlBuiltins.JoinKind(elem) == null)
                Report("UnsupportedToString(" + elem.FullDisplay() + ")", call.List[1].A!);
        }
        // Contains / IndexOf / Remove on a List whose elements contain Utf8Bytes are left out (.NET equality compares the byte[] inside Utf8Bytes by reference)
        if ((m.Builtin == "List.Contains" || m.Builtin == "List.IndexOf" || m.Builtin == "List.Remove") && call.A != null && call.A.Kind == NodeKind.Member && call.A.A != null)
        {
            var lt = call.A.A.Type;
            if (lt != null && lt.Kind == TypeKind.List && Subset.ContainsUtf8Bytes(lt.Elem))
                Found(new Diagnostic("TCS1002", "unsupported API: System.Collections.Generic.List<T>." + m.Name, call.A.File, call.A.Pos, true));
        }
        // Calls that pass a struct to a type argument with an interface constraint are left out
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.TypeParams != null && call.TypeArgs != null && m.TypeParamConstraints != null)
        {
            for (int i = 0; i < call.TypeArgs.Count && i < m.TypeParamConstraints.Count; i++)
            {
                if (Subset.IsStructForInterface(call.TypeArgs[i], m.TypeParamConstraints[i])) Report("StructInterfaceConstraint(" + call.TypeArgs[i].FullDisplay() + ")", call.A != null ? call.A : call);
            }
        }
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && m.Owner.IsRef && Subset.HostOverloadCount(m) > 1) Report("MethodOverload", call.A != null ? call.A : call);
    }

    // What a call is checked for when binding ends
    private void CheckCallLater(Node call)
    {
        var m = call.Sym!;
        // out of a user-defined method accepts only new variables from `out var` / `out _` and already-declared locals that are not captured by a lambda.
        // Multi-return writes to the targets after the call finishes, so targets visible from inside the call (fields, array elements, parameters, captured variables) would look different from C#
        // Passing the same local to two outs is left out, because inside the call the two parameters become aliases
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef && call.List != null)
        {
            var outLocals = new List<LocalSym>();
            foreach (var a in call.List)
            {
                if (!a.Has(Mods.Out) || a.A == null) continue;
                var x = a.A;
                bool ok = x.Kind == NodeKind.PatDecl || x.Kind == NodeKind.PatDiscard || (x.Kind == NodeKind.Name && x.Text == "_" && x.Local == null && x.Sym == null)
                    || (x.Kind == NodeKind.Name && x.Local != null && !x.Local.IsParam && !x.Local.Captured);
                if (!ok) Report("OutArgumentNotDeclaration", a);
                else if (x.Kind == NodeKind.Name && x.Local != null)
                {
                    if (outLocals.Contains(x.Local)) Report("OutArgumentDuplicate", a);
                    else outLocals.Add(x.Local);
                }
            }
        }
        // Only the sign of string.CompareOrdinal's value is guaranteed, so it can only be used as an operand of a comparison with 0
        if (m.Builtin == "String.CompareOrdinal" && !_comparedWithZero.Contains(call)) Report("CompareOrdinalValue", call);
    }

    // ---- Checks: declarations and the whole program ----

    // What is decided about the whole program once it is bound
    private void CheckProgram()
    {
        if (!Checks) return;
        _deciding = true;
        foreach (var f in _found)
        {
            if (f.Diag != null) Found(f.Diag);
            else if (f.Call != null) CheckCallLater(f.Call);
            else if (!DoubleReportedOnLineOf(f.Local!)) Report("DoubleType (numbers are int and float)", f.Local!);
        }
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.Decl.File.IsLibrary) continue;
            CheckTypeDeclaration(t);
        }
        // A Main that collects runs with no caller below it: a caller would hold references the collection does not know
        foreach (var r in _mainRefs)
        {
            if (r.Sym != null && r.Sym.Decl != null && _collecting.Contains(r.Sym.Decl)) Report("CallToCollectingMain", r);
        }
    }

    // The type syntax in the base list that refers to decl (the type declaration if there is none)
    private static Node BaseTypeNode(TypeDeclSym t, TypeDeclSym decl)
    {
        if (t.Decl.List3 != null)
        {
            foreach (var b in t.Decl.List3)
            {
                if (b.Text == decl.Name || b.Text.EndsWith("." + decl.Name)) return b;
            }
        }
        return t.Decl;
    }

    private void CheckTypeDeclaration(TypeDeclSym t)
    {
        foreach (var i in t.Interfaces)
        {
            // If a user type implements a host (--ref) interface, calls by the host name (snake_case) do not reach the implementation
            if (i.Decl != null && i.Decl.IsRef) Report("RefInterfaceImplementation(" + i.FullDisplay() + ")", BaseTypeNode(t, i.Decl));
        }
        if (!t.IsInterface && !t.IsEnum) CheckInterfaceMembers(t);
        // Records with a Utf8Bytes field are left out (.NET record value equality compares the byte[] inside Utf8Bytes by reference)
        if (t.IsRecord && Subset.HasUtf8BytesField(t.SelfType())) Report("Utf8BytesInRecord", t.Decl);
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Method && m.Decl != null && m.Decl.Kind == NodeKind.Method && Subset.IsCollidingOverload(t, m)) Report("MethodOverload", m.Decl);
        }
    }

    // Whether the interface members are implemented (CS0535)
    private void CheckInterfaceMembers(TypeDeclSym t)
    {
        foreach (var iface in IlTypes.AllInterfaces(t))
        {
            var d = iface.Decl!;
            if (d.IsRef) continue;
            foreach (var member in d.Members)
            {
                if (member.IsStatic) continue;
                bool found = false;
                foreach (var cand in t.Members)
                {
                    if (cand.Name != member.Name || cand.IsStatic) continue;
                    if (member.Kind == SymKind.Property && cand.Kind == SymKind.Property) found = true;
                    if (member.Kind == SymKind.Method && cand.Kind == SymKind.Method && Subset.SameParams(cand, member, iface)) found = true;
                }
                if (found) continue;
                var shown = member.Kind == SymKind.Method ? d.Name + "." + member.Name + "(" + Subset.ParamList(member, iface) + ")" : d.Name + "." + member.Name;
                _c.Error("CS0535", "'" + t.Name + "' does not implement interface member '" + shown + "'", t.Decl);
            }
        }
    }
}

// What a check found: a diagnostic, or what is decided when binding ends (a call, the declaration of a local that holds a double). File and Pos are where it is written
sealed class Finding
{
    public Diagnostic? Diag;
    public Node? Call;
    public Node? Local;
    public SourceFile File;
    public int Pos;

    public Finding(Diagnostic? diag, Node? call, Node? local, SourceFile file, int pos)
    {
        Diag = diag;
        Call = call;
        Local = local;
        File = file;
        Pos = pos;
    }
}
