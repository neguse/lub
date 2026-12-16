using System.Collections.Generic;

namespace Tcs;

// The constants pass: the values of the const fields, the enum members and the parameter defaults of the program (of --ref declarations and libraries too),
// from the tokens of the signatures alone, after Declare and before any body is bound. It is one pass over the program, which binds the value of a constant
// that another one reads when it is read first (EnumValue, ConstOfField), and so it is the one bind that binds one value in the middle of another
public sealed class ConstantsPass : ConstSource
{
    private readonly Compilation _c;
    private readonly BinderState _b;
    private readonly BodyBinder _bodies;
    private readonly Bodies _out;
    // The values worked out so far, which the table reads, and the constants being worked out, of which reading one again is a cycle (CS0110)
    private readonly Dictionary<Symbol, ConstValue?> _values = new Dictionary<Symbol, ConstValue?>();
    private readonly Dictionary<ParamSym, ConstValue?> _defaults = new Dictionary<ParamSym, ConstValue?>();
    private readonly HashSet<Symbol> _working = new HashSet<Symbol>();
    private readonly ConstTable _consts;

    // The pass reports into output, whose diagnostics are those of the table. bodies receives the bodies of the defaults and of the const fields (Bodies.Defaults, Bodies.Initials)
    private ConstantsPass(Compilation c, TypeNames names, Bodies bodies, Reports output)
    {
        _c = c;
        _consts = new ConstTable(_values, _defaults, output.Diags.Items);
        _b = new BinderState(c, names, this, output);
        _bodies = new BodyBinder(_b);
        _out = bodies;
    }

    /// <summary>
    /// constants の pass: program の const の field と enum の member と parameter の default (--ref の宣言と library のものも) の値を、signature の token だけから、
    /// どの body も bind する前に求める。報告は output に (表の診断は output の診断)。below は Declare までの診断で、断ったものを報告するかを決める。
    /// </summary>
    public static ConstTable Run(Compilation c, TypeNames names, Bodies bodies, Reports output, List<Diagnostic> below)
    {
        var pass = new ConstantsPass(c, names, bodies, output);
        pass.BindConstants();
        var diags = new List<Diagnostic>(below);
        foreach (var d in output.Diags.Items) diags.Add(c.Shown(d));
        foreach (var r in Binder.ReportRefused(pass._bodies.Refused, diags, c)) output.Diags.Add(r);
        return pass._consts;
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
            int mark = _b.Out.Diags.Items.Count;
            var written = (ParamSyntax)_c.Node(p.Decl!.Value);
            // A positional parameter is written on the type, and its default is bound without the checks of the subset
            bool positional = m.IsPositional && !host;
            if (positional) _bodies.EnterType(t, null, true);
            else _bodies.EnterType(t, m, host || m.IsStatic);
            var value = _bodies.ValueBody(positional ? _c.DeclOf(t) : _c.DeclOf(m)!, written.Default!, p.Type, false, positional, null);
            var made = _bodies.ValueBodyMade;
            _out.Defaults[p] = made;
            var given = made.Block != null ? ((BoundReturn)made.Block.Stats[0]).Value : null;
            if (value.Const != null) _defaults[p] = value.Const;
            // A member of a host enum is not a constant of C#, but the value its declaration gives is the one a call that leaves the argument out passes
            else if (given is BoundConst named) _defaults[p] = named.Value;
            else if (given != null && BodyBinder.IsDefaultOfType(written.Default!, _bodies.Written)) _defaults[p] = null;
            if (host) _b.Out.Diags.Truncate(mark);
            else _bodies.CheckParameterDefault(written, _bodies.Written);
        }
    }

    // ---- What the bind reads ----

    public ConstValue? Constant(Symbol s) => s.Builtin != "" ? Builtins.Constant(s.Builtin) : _consts.Of(s);

    public bool HasDefault(ParamSym p) => _consts.HasDefault(p);

    public ConstValue? Default(ParamSym p) => _consts.Default(p);

    public BoundBody? DefaultBody(ParamSym p) => _out.Default(p);

    // ---- Enums ----

    private void BindEnum(TypeDeclSym t)
    {
        _bodies.EnterType(t, null, true);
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
            _working.Add(m);
            var outer = _bodies.Outer();
            _bodies.BeginBody(em, em.Value);
            var value = _b.Exprs.Check(em.Value, m.Owner!.EnumBase!);
            _bodies.Restore(outer);
            if (value.Const != null && value.Const.Kind == ConstKind.Int)
            {
                SetConstant(m, ConstValue.OfInt(value.Const.I));
            }
            else
            {
                // A value that is an error (one the parser could not read included) was reported where it is, and is no value to require constant
                if (!value.Type.IsError) _b.Out.Error("CS0133", "The expression being assigned to '" + m.Name + "' must be constant", m.Decl!.Value);
                SetConstant(m, ConstValue.OfInt(0));
            }
        }
        else if (prev == null) SetConstant(m, ConstValue.OfInt(0));
        else if (IsLargestOf(m.Owner!.EnumBase!, _consts.Of(prev)!.I))
        {
            _b.Out.Error("CS0543", "'" + m.Owner.Name + "." + m.Name + "': the enumerator value is too large to fit in its type", m.Decl!.Value);
            SetConstant(m, ConstValue.OfInt(0));
        }
        else SetConstant(m, ConstValue.OfInt(_consts.Of(prev)!.I + 1));
    }

    // The pass has worked out the value of the constant s (null: it has none)
    private void SetConstant(Symbol s, ConstValue? value)
    {
        _working.Remove(s);
        _values[s] = value;
    }

    // Whether v is the largest value of the integral type t, so that v + 1 does not fit in t. A uint keeps its 32 bits in the int
    private static bool IsLargestOf(TypeSym t, int v)
    {
        if (TypeFacts.IntegerBits(t) < 32) return TypeFacts.WrapInteger(t, v + 1) != v + 1;
        return v == (TypeFacts.IsUnsignedInteger(t) ? -1 : int.MaxValue);
    }

    /// <summary>enum の member m の値 (前の member の値に依るので、enum の先頭から順に決める)。</summary>
    public ConstValue EnumValue(Symbol m)
    {
        if (_consts.Known(m)) return _consts.Of(m)!;
        var saved = Where();
        Symbol? prev = null;
        _b.Type = m.Owner;
        _b.Scope = _b.TypeNames.ScopeOf(m.Owner!);
        _b.File = _c.FileOf(m.Owner!.Decl);
        _b.Locals = new LocalScope(null);
        _b.Lambda = null;
        _b.BreakTarget = JumpTarget.None;
        _b.ContinueTarget = JumpTarget.None;
        foreach (var o in m.Owner!.Members)
        {
            if (o.Kind != SymKind.EnumMember) continue;
            if (_working.Contains(o))
            {
                _b.Out.Error("CS0110", "The evaluation of the constant value for '" + o.Name + "' involves a circular definition", o.Decl!.Value);
                SetConstant(o, ConstValue.OfInt(0));
            }
            EnsureEnumValue(o, prev);
            prev = o;
            if (o == m) break;
        }
        Back(saved);
        return _consts.Of(m)!;
    }

    /// <summary>const の field f の値 (初めて読まれたときに求める)。</summary>
    public ConstValue? ConstOfField(Symbol f)
    {
        if (_consts.Known(f)) return _consts.Of(f);
        if (_working.Contains(f))
        {
            _b.Out.Error("CS0110", "The evaluation of the constant value for '" + f.Name + "' involves a circular definition", f.Decl!.Value);
            SetConstant(f, null);
            return null;
        }
        _working.Add(f);
        ConstValue? found = null;
        var saved = Where();
        var outer = _bodies.Outer();
        _bodies.EnterType(f.Owner!, f, true);
        if (_c.DeclOf(f) is VarDeclaratorSyntax decl && decl.Init != null)
        {
            var value = _bodies.ValueBody(decl, decl.Init, f.Type, false, false, null);
            _out.Initials[f] = _bodies.ValueBodyMade;
            if (value.Const != null) found = value.Const;
            // Do not fold double constants (double is outside the subset and already reported at the type; decimal is a type error).
            // A value that is an error (one the parser could not read included) was reported where it is, and is no value to require constant
            else if (f.Type.Kind == TypeKind.Double || f.Type.IsError || !f.Type.CanBeConst || value.Type.IsError) { }
            else _b.Error("CS0133", "The expression being assigned to '" + f.Name + "' must be constant", decl.Init);
        }
        SetConstant(f, found);
        _bodies.Restore(outer);
        Back(saved);
        return found;
    }

    // Where binding is, kept while the value of another constant is bound
    private WhereBinding Where()
    {
        var saved = new WhereBinding();
        saved.Type = _b.Type;
        saved.Scope = _b.Scope;
        saved.File = _b.File;
        saved.Static = _b.Static;
        saved.Member = _b.Member;
        saved.Locals = _b.Locals;
        saved.Lambda = _b.Lambda;
        saved.Break = _b.BreakTarget;
        saved.Continue = _b.ContinueTarget;
        return saved;
    }

    private void Back(WhereBinding saved)
    {
        _b.Type = saved.Type;
        _b.Scope = saved.Scope;
        _b.File = saved.File;
        _b.Static = saved.Static;
        _b.Member = saved.Member;
        _b.Locals = saved.Locals;
        _b.Lambda = saved.Lambda;
        _b.BreakTarget = saved.Break;
        _b.ContinueTarget = saved.Continue;
    }
}

// Where binding is: what the constants pass keeps while it binds the value of another constant in the middle of one
sealed class WhereBinding
{
    public TypeDeclSym? Type;
    public TypeScope? Scope;
    public SyntaxFile? File;
    public bool Static;
    public Symbol? Member;
    public LocalScope? Locals;
    public LambdaFrame? Lambda;
    public JumpTarget Break;
    public JumpTarget Continue;
}
