using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// A pattern as the binder read it for the input it is tested on: its kind (a type syntax that names a constant is a constant pattern), the type it tests or the type of its input,
// its variable, its constant, and its parts. The pattern of the bound tree is made from it (PatternBinder.Case), and what the subset leaves out of it is read off it (SubsetChecks.Pattern)
public sealed class Pat
{
    public Node Syntax;
    public NodeKind Kind;
    // PatType, PatDecl and a PatProp with a type: the type tested. Any other pattern: the type of its input
    public TypeSym Type;
    public LocalSym? Local;
    // PatConst and PatRel: the constant, converted to the type it is compared as; ValueSyntax is its expression. HostValue is the number of a member of an enum of the host
    public Operand Value;
    public Node? ValueSyntax;
    public ConstValue? HostValue;
    public Pat? A;
    public Pat? B;
    // PatProp: whether a type is written, and the members
    public bool Typed;
    public List<PatMember>? Members;

    public Pat(Node syntax, NodeKind kind, TypeSym type)
    {
        Syntax = syntax;
        Kind = kind;
        Type = type;
    }
}

// `Name: pattern` of a property pattern: what the name found on the type the pattern tests, and the pattern of its value
public sealed class PatMember
{
    public Node Syntax;
    public Found Found;
    public TypeSym Type;
    public Pat Pattern;

    public PatMember(Node syntax, Found found, TypeSym type, Pat pattern)
    {
        Syntax = syntax;
        Found = found;
        Type = type;
        Pattern = pattern;
    }
}

// Decisions over one input: `is`, the cases of a switch statement, the arms of a switch expression. The input is evaluated once and each pattern tests it;
// a pattern in the root position can have a variable, which is declared before the statement.
public sealed class PatternBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly Declarer _d;

    public PatternBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _d = b.D;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    // ---- is ----

    // `input is pattern`. The variable of the pattern is declared before the statement
    public Operand Is(Node e)
    {
        var origin = BinderState.Origin(e);
        var input = _b.Exprs.Synthesize(e.A!);
        var it = input.Type;
        var p = Pattern(e.B!, it, e.Value == 1, false);
        if (_b.Checks.Checking(e)) _b.Checks.Is(e, p, it);
        var c = Case(p, null, null, DecisionInput(input, e.A!));
        if (c.Local != null)
        {
            if (_b.Declared == null) _b.Declared = new List<BoundStat>();
            _b.Declared.Add(new BoundLocalDecl(c.Local, null, c.Local.Type, origin));
        }
        return new Operand(new BoundIs(_b.Val(input, e.A!), c.Pattern, c.Local, TypeSym.BoolType, origin), TypeSym.BoolType, null);
    }

    // The type the patterns of a decision are built for: the type of the input as it is evaluated
    public TypeSym DecisionInput(Operand input, Node at)
    {
        var built = _b.Val(input, at);
        if (input.Type.Canon != built.Type.Canon) _b.Refuse("pattern on a converted input");
        return built.Type;
    }

    // ---- switch expression ----

    // A switch expression: each arm is a case and the value it gives, of the type of the expression
    public Operand SwitchValue(Node e, TypeSym? expected)
    {
        var origin = BinderState.Origin(e);
        var input = _b.Exprs.Synthesize(e.A!);
        var it = input.Type;
        var inputType = DecisionInput(input, e.A!);
        TypeSym? result = null;
        bool targetTyped = false;
        var pats = new List<Pat>();
        var cases = new List<BoundCase>();
        var values = new List<Operand>();
        foreach (var arm in e.List!)
        {
            _b.PushScope();
            var p = Pattern(arm.A!, it, false, false);
            pats.Add(p);
            Operand when = new Operand();
            if (arm.B != null) when = _b.Exprs.BindCondition(arm.B);
            cases.Add(Case(p, arm.B, arm.B != null ? _b.Val(when, arm.B) : null, inputType));
            var value = _b.Exprs.Bind(arm.C!, expected);
            _b.PopScope();
            values.Add(value);
            var at = value.Type;
            if (Overloads.IsTargetTyped(arm.C!) || at.Kind == TypeKind.Null) targetTyped = true;
            if (result == null && at.Kind != TypeKind.Null && !at.IsError) result = at;
            else if (result != null && result.Canon != at.Canon && !at.IsError && at.Kind != TypeKind.Null)
            {
                if (_b.Conv.IsImplicitlyConvertible(result, at) && !_b.Conv.IsImplicitlyConvertible(at, result)) result = at;
            }
        }
        if (expected != null && (targetTyped || result == null || result.Canon != expected.Canon && _b.Conv.IsImplicitlyConvertible(result, expected))) result = expected;
        if (result == null)
        {
            Error("CS8506", "No best type was found for the switch expression", e);
            result = TypeSym.ErrorType;
        }
        for (int i = 0; i < values.Count; i++) values[i] = _b.Conv.Coerce(values[i], result, e.List[i].C!);
        if (_b.Checks.Checking(e)) _b.Checks.Switch(e, pats, it, result);
        if (!IsPlain(result) || e.List.Count == 0)
        {
            _b.Refuse("switch expression of type " + result.Name);
            return new Operand(new BoundBad(result, origin), result, null);
        }
        var arms = new List<BoundSwitchArm>();
        for (int i = 0; i < values.Count; i++)
        {
            var value = _b.Val(values[i], e.List[i].C!);
            if (value.Type.Canon != result.Canon)
            {
                _b.Refuse("switch arm of " + value.Type.Name + " for " + result.Name);
                return new Operand(new BoundBad(result, origin), result, null);
            }
            arms.Add(new BoundSwitchArm(cases[i], value));
        }
        return new Operand(new BoundSwitchValue(_b.Val(input, e.A!), arms, result, origin), result, null);
    }

    // ---- Patterns ----

    private bool TryResolveTypeQuiet(Node typeNode, out TypeSym t)
    {
        int save = _c.Diags.Items.Count;
        t = _d.ResolveType(typeNode, _b.Scope!);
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
    private Operand CastToInputAsUnderlying(Operand value, Node at, TypeSym input)
    {
        if (input.Kind != TypeKind.Nullable) return value;
        var cast = at;
        while (cast.Kind == NodeKind.Paren) cast = cast.A!;
        if (cast.Kind != NodeKind.Cast || value.Const != null || value.Type.Canon != input.Canon) return value;
        // The cast as written has already reported what is wrong with the conversion, and bound its operand: here the operand is converted another way
        int save = _c.Diags.Items.Count;
        int temps = _b.Temps.Count;
        _b.Quiet++;
        var operand = _b.Exprs.Bind(cast.B!, input);
        var underlying = _b.Conv.Cast(cast, operand, cast.B!, input.Elem, BinderState.Origin(cast));
        _b.Quiet--;
        _b.DropTemps(temps);
        _c.Diags.Truncate(save);
        return underlying;
    }

    // null written as the null literal under any number of casts ((int?)null). default of a nullable value type also has the null constant here, but C# does not take it as a constant
    private static bool IsCastOfNullLiteral(Node e)
    {
        while (e.Kind == NodeKind.Paren) e = e.A!;
        return e.Kind == NodeKind.NullLit || e.Kind == NodeKind.Cast && IsCastOfNullLiteral(e.B!);
    }

    // Member of a host (--ref) enum. It is a constant in C#, but the host holds the value, so it is not folded to a constant
    private static bool IsHostEnumMember(Operand e)
    {
        return e.Const == null && e.E is BoundLiteral && e.Type.Kind == TypeKind.Enum && e.Type.Decl != null && e.Type.Decl.IsRef;
    }

    // Whether C# narrows a nullable value type input to its underlying type for the pattern that follows p in an `and`: a match of p proves the input has a value.
    // `not` narrows nothing, and `or` narrows only when both sides do
    private static bool NarrowsToUnderlying(Pat p)
    {
        switch (p.Kind)
        {
            case NodeKind.PatRel:
            case NodeKind.PatProp:
            case NodeKind.PatType:
            case NodeKind.PatDecl:
                return true;
            case NodeKind.PatConst:
                return !(p.Value.IsBound && p.Value.Const != null && p.Value.Const.Kind == ConstKind.Null);
            case NodeKind.PatAnd:
                return NarrowsToUnderlying(p.A!) || NarrowsToUnderlying(p.B!);
            case NodeKind.PatOr:
                return NarrowsToUnderlying(p.A!) && NarrowsToUnderlying(p.B!);
        }
        return false;
    }

    /// <summary>pattern p を、型 input の入力に対して bind する。typeTest: p は pattern でなく型の test (`x is T`) の型。narrowed: `and` の前の pattern が、nullable な値型の入力を中の型に絞った。</summary>
    public Pat Pattern(Node p, TypeSym input, bool typeTest, bool narrowed)
    {
        switch (p.Kind)
        {
            case NodeKind.PatDiscard:
                return new Pat(p, NodeKind.PatDiscard, input);
            case NodeKind.PatVar:
                {
                    var l = new LocalSym(p.Text, input);
                    BinderState.Track(l);
                    _b.Declare(p, l);
                    var r = new Pat(p, NodeKind.PatVar, input);
                    r.Local = l;
                    return r;
                }
            case NodeKind.PatType:
                {
                    if (TryResolveTypeQuiet(p.A!, out var t))
                    {
                        CheckNullableTestType(p.A!, t, typeTest);
                        CheckTypeTest(input, t, p);
                        return new Pat(p, NodeKind.PatType, t);
                    }
                    // A type syntax that names no type is the expression of a constant
                    return Constant(p, TypeNodeToExpr(p.A!), input, narrowed);
                }
            case NodeKind.PatDecl:
                {
                    var t = _d.ResolveType(p.A!, _b.Scope!);
                    CheckNullableTestType(p.A!, t, false);
                    CheckTypeTest(input, t, p);
                    var l = new LocalSym(p.Text, t);
                    BinderState.Track(l);
                    _b.Declare(p, l);
                    var r = new Pat(p, NodeKind.PatDecl, t);
                    r.Local = l;
                    return r;
                }
            case NodeKind.PatConst:
                return Constant(p, p.A!, input, narrowed);
            case NodeKind.PatRel:
                {
                    var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
                    // The constant is read off the pattern: its expression is not a node of the tree
                    int refused = _b.RefusedCount;
                    bool refusedHere = _b.RefusedHere;
                    int refusals = _b.Refusals;
                    int temps = _b.Temps.Count;
                    var written = _b.Exprs.Bind(p.A!, target);
                    var given = CastToInputAsUnderlying(written, p.A!, narrowed ? target : input);
                    var value = _b.Conv.Classify(given, target, p.A!);
                    _b.DropRefusals(refused, refusedHere, refusals);
                    _b.DropTemps(temps);
                    bool host = IsHostEnumMember(given);
                    if (value.Const == null && !host) Error("CS0150", "A constant value is expected", p.A!);
                    // NaN compares false with every value, so a relational pattern cannot use it as its bound
                    else if (value.Const != null && value.Const.IsNaN()) Error("CS8782", "Relational patterns may not be used for a floating-point NaN.", p.A!);
                    if (!target.IsNumeric && target.Kind != TypeKind.Enum && !target.IsError) Error("CS8781", "Relational patterns may not be used for a value of type '" + target.Display() + "'", p);
                    var r = new Pat(p, NodeKind.PatRel, input);
                    r.Value = value;
                    r.ValueSyntax = p.A;
                    if (host) r.HostValue = ((BoundLiteral)given.E).Value;
                    return r;
                }
            case NodeKind.PatNot:
                {
                    var r = new Pat(p, NodeKind.PatNot, input);
                    r.A = Pattern(p.A!, input, false, narrowed);
                    return r;
                }
            case NodeKind.PatAnd:
                {
                    var r = new Pat(p, NodeKind.PatAnd, input);
                    r.A = Pattern(p.A!, input, false, narrowed);
                    r.B = Pattern(p.B!, r.A.Kind == NodeKind.PatType || r.A.Kind == NodeKind.PatDecl ? r.A.Type : input, false, narrowed || NarrowsToUnderlying(r.A));
                    return r;
                }
            case NodeKind.PatOr:
                {
                    var r = new Pat(p, NodeKind.PatOr, input);
                    r.A = Pattern(p.A!, input, false, narrowed);
                    r.B = Pattern(p.B!, input, false, narrowed);
                    return r;
                }
            case NodeKind.PatProp:
                {
                    var t = input;
                    if (p.A != null)
                    {
                        t = _d.ResolveType(p.A, _b.Scope!);
                        CheckNullableTestType(p.A, t, false);
                        CheckTypeTest(input, t, p);
                    }
                    var r = new Pat(p, NodeKind.PatProp, t);
                    r.Typed = p.A != null;
                    if (p.List != null)
                    {
                        r.Members = new List<PatMember>();
                        foreach (var sub in p.List)
                        {
                            var found = _b.Lookup.Member(sub, t, t.Kind == TypeKind.Nullable ? t.Elem : t, sub.Text, false);
                            var mt = found.Type;
                            r.Members.Add(new PatMember(sub, found, mt, Pattern(sub.A!, mt, false, false)));
                        }
                    }
                    if (p.Text != "")
                    {
                        // The type of the variable is the type of the input when it matches (T for a value-type T? input when no type is written)
                        var l = new LocalSym(p.Text, p.A == null && t.Kind == TypeKind.Nullable ? t.Elem : t);
                        BinderState.Track(l);
                        _b.Declare(p, l);
                        r.Local = l;
                    }
                    return r;
                }
        }
        Error("CS8504", "Pattern is not supported", p);
        return new Pat(p, p.Kind, input);
    }

    // A constant pattern: value is the expression of the constant
    private Pat Constant(Node p, Node valueSyntax, TypeSym input, bool narrowed)
    {
        var r = new Pat(p, NodeKind.PatConst, input);
        var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
        // The constant is read off the pattern: its expression is not a node of the tree
        int refused = _b.RefusedCount;
        bool refusedHere = _b.RefusedHere;
        int refusals = _b.Refusals;
        int temps = _b.Temps.Count;
        var written = _b.Exprs.Bind(valueSyntax, target.Kind == TypeKind.Object || target.Kind == TypeKind.Interface ? null : target);
        var valueInput = narrowed ? target : input;
        var value = CastToInputAsUnderlying(written, valueSyntax, valueInput);
        _b.DropRefusals(refused, refusedHere, refusals);
        _b.DropTemps(temps);
        var vt = value.Type;
        r.Value = value;
        r.ValueSyntax = valueSyntax;
        bool host = IsHostEnumMember(written);
        if (value.Const == null && !host)
        {
            if (!vt.IsError) Error("CS0150", "A constant value is expected", valueSyntax);
            return r;
        }
        if (host) r.HostValue = ((BoundLiteral)written.E).Value;
        if (vt.Kind == TypeKind.Null)
        {
            if (!input.IsNullable && !input.IsError) Error("CS8520", "The given expression always matches the provided constant", p);
        }
        else if (target.Kind != TypeKind.Object && !input.IsError)
        {
            // A null constant is compared with the nullable value itself, so it converts to the input type, not to the underlying type
            r.Value = _b.Conv.Classify(value, IsCastOfNullLiteral(valueSyntax) ? valueInput : target, valueSyntax);
        }
        return r;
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
            _c.Refuse(Refusal.Syntax("TypeTestWithoutRuntimeType", Reason.Runtime), at);
            return;
        }
        switch (t.Kind)
        {
            case TypeKind.Class:
            case TypeKind.Interface:
            case TypeKind.List:
            case TypeKind.Dict:
            case TypeKind.HashSet:
            case TypeKind.Queue:
                // Runtime, VM only: a collection that the VM keeps as one of another type cannot be told from it
                if (input.Canon != t.Canon && BoundTypes.SharesVmRuntimeType(t)) _c.Refuse(Refusal.Syntax("UnverifiableTypeTest(" + t.FullDisplay() + ")", Reason.Runtime, Outputs.Vm), at);
                break;
            case TypeKind.String:
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
                break;
            default:
                if (input.Canon != t.Canon && !(input.Kind == TypeKind.Nullable && input.Elem.Canon == t.Canon)) _c.Refuse(Refusal.Syntax("UnverifiableTypeTest(" + t.FullDisplay() + ")", Reason.Semantic), at);
                break;
        }
        if (input.Kind == TypeKind.Nullable && input.Elem.Canon == t.Canon) return;
        if (input.Kind == TypeKind.Struct || input.IsValueType && input.Canon != t.Canon && input.Kind != TypeKind.Nullable)
        {
            // Interface type tests are reported as InterfaceTypeTest
            if (input.Canon != t.Canon && t.Kind != TypeKind.Interface) Error("CS8121", "An expression of type '" + input.Display() + "' cannot be handled by a pattern of type '" + t.Display() + "'", at);
        }
    }

    // ---- The patterns of the bound tree ----

    private BoundCase NoCase(string what, Node at)
    {
        _b.Refuse(what, at);
        return new BoundCase(new BoundAnyPattern(null), null, null);
    }

    private BoundPattern NoPattern(string what, Node at)
    {
        _b.Refuse(what, at);
        return new BoundAnyPattern(null);
    }

    /// <summary>根の位置の pattern (is の右、case、arm) と、その `when`。根の pattern は変数を持てる。input は入力の型。</summary>
    public BoundCase Case(Pat p, Node? whenSyntax, BoundExpr? when, TypeSym input)
    {
        LocalSym? local = null;
        BoundPattern pattern;
        var syntax = p.Syntax;
        // `T _` is the type pattern T
        bool named = p.Local != null && syntax.Text != "_";
        if (p.Kind == NodeKind.PatDecl)
        {
            if (!IsTested(input, p.Type)) return NoCase("pattern " + p.Type.Name + " on " + input.Name, syntax);
            pattern = new BoundTypePattern(p.Type, BinderState.Origin(syntax));
            if (named)
            {
                if (p.Local!.Type.Canon != p.Type.Canon) return NoCase("pattern variable", syntax);
                // A variable of a value type takes the value of an input of that type, or of a `T?` of it: the IL has no way to take one out of an object
                // On an input of a type parameter that is decided where the body is closed (Instantiator)
                if (input.Kind != TypeKind.TypeParam && !TakesValue(input, p.Type)) return NoCase("pattern variable of " + p.Type.Name + " on " + input.Name, syntax);
                local = p.Local;
            }
        }
        // `var x` takes the input as it is
        else if (p.Kind == NodeKind.PatVar)
        {
            pattern = new BoundAnyPattern(BinderState.Origin(syntax));
            if (named)
            {
                if (p.Local!.Type.Canon != input.Canon) return NoCase("pattern variable", syntax);
                local = p.Local;
            }
        }
        else if (p.Kind == NodeKind.PatProp && p.Local != null)
        {
            pattern = Property(p, input);
            if (named)
            {
                var held = p.Typed ? p.Type : IsNullable(input) ? input.Elem : input;
                if (!IsPlain(p.Local.Type) || p.Local.Type.Canon != held.Canon) return NoCase("pattern variable", syntax);
                local = p.Local;
            }
        }
        else pattern = Bound(p, input);
        if (when != null && when.Type.Kind != TypeKind.Bool) return NoCase("when", whenSyntax!);
        return new BoundCase(pattern, local, when);
    }

    // The type a pattern that tests a type gives the input when it matches (null for a pattern that tests none): what the right side of `and` is tested on
    private static TypeSym? NarrowedBy(Pat p, TypeSym input)
    {
        if (p.Kind == NodeKind.PatType || p.Kind == NodeKind.PatDecl) return p.Type;
        if (p.Kind == NodeKind.PatProp) return p.Typed ? p.Type : IsNullable(input) ? input.Elem : null;
        return null;
    }

    // A pattern on an input of the type given. A pattern has a variable only in the root position (Case)
    private BoundPattern Bound(Pat p, TypeSym input)
    {
        var syntax = p.Syntax;
        var origin = BinderState.Origin(syntax);
        switch (p.Kind)
        {
            case NodeKind.PatDiscard:
                return new BoundAnyPattern(origin);
            case NodeKind.PatConst:
                {
                    var value = PatternConstant(p, input);
                    if (value == null) return new BoundAnyPattern(origin);
                    return new BoundConstantPattern(value, origin);
                }
            case NodeKind.PatRel:
                {
                    var held = IlTypes.UnwrapNullable(input);
                    BoundBinaryOp op;
                    string text = syntax.Text;
                    bool known = text == "<" || text == "<=" || text == ">" || text == ">=";
                    if (!known || !IsPlain(input) || !OperatorBinder.OperatorOf(text, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op)) return NoPattern("pattern " + text + " on " + input.Name, syntax);
                    if (IlTypes.IsUIntEnum(held)) op = Unsigned(op);
                    var value = PatternConstant(p, input);
                    if (value == null) return new BoundAnyPattern(origin);
                    if (value.Value.Kind == ConstKind.Null) return NoPattern("pattern " + text + " null", syntax);
                    return new BoundRelationalPattern(op, value, origin);
                }
            case NodeKind.PatType:
                if (!IsTested(input, p.Type)) return NoPattern("pattern " + p.Type.Name + " on " + input.Name, syntax);
                return new BoundTypePattern(p.Type, origin);
            case NodeKind.PatNot:
                return new BoundNotPattern(Bound(p.A!, input), origin);
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                {
                    var left = Bound(p.A!, input);
                    // The right side of `and` after a pattern that tests a type is bound for an input of that type
                    var narrowed = p.Kind == NodeKind.PatAnd ? NarrowedBy(p.A!, input) : null;
                    if (narrowed != null && (narrowed.Canon == input.Canon || !IsPlain(narrowed))) narrowed = null;
                    var right = Bound(p.B!, narrowed != null ? narrowed : input);
                    if (p.Kind == NodeKind.PatAnd) return new BoundAndPattern(left, right, narrowed, origin);
                    return new BoundOrPattern(left, right, origin);
                }
            case NodeKind.PatProp:
                if (p.Local != null) return NoPattern("pattern variable inside a pattern", syntax);
                return Property(p, input);
            case NodeKind.PatDecl:
            case NodeKind.PatVar:
                return NoPattern("pattern variable inside a pattern", syntax);
        }
        return NoPattern("pattern " + p.Kind, syntax);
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

    // The constant of a constant or relational pattern, of the type of the input (of T for a `T?` input; a string for an object input). null has the type of the input
    private BoundLiteral? PatternConstant(Pat p, TypeSym input)
    {
        var value = p.ValueSyntax!;
        var origin = BinderState.Origin(value);
        var c = p.Value.IsBound ? p.Value.Const : null;
        var x = value;
        while ((x.Kind == NodeKind.Paren || x.Kind == NodeKind.Cast) && (x.Kind == NodeKind.Cast ? x.B : x.A) != null) x = x.Kind == NodeKind.Cast ? x.B! : x.A!;
        if (x.Kind == NodeKind.NullLit) c = new ConstValue(ConstKind.Null);
        // A member of an enum is its number
        if (c == null && p.HostValue != null) c = ConstValue.OfInt(p.HostValue.I);
        if (c == null || !IsPlain(input))
        {
            _b.Refuse("pattern constant on " + input.Name, value);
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
        _b.Refuse("pattern constant " + c.Kind + " on " + input.Name, value);
        return null;
    }

    // The number of elements of a collection, as a member a pattern can read
    private static bool IsCount(string builtin)
    {
        return builtin == "List.Count" || builtin == "Array.Length" || builtin == "Dict.Count" || builtin == "HashSet.Count" || builtin == "Queue.Count";
    }

    // A property pattern `T { A: p, B: q }` or `{ A: p }` on an object, a struct or a `T?` of a struct:
    // each member is a field or a property with a get accessor of the type the pattern tests
    private BoundPattern Property(Pat p, TypeSym input)
    {
        var syntax = p.Syntax;
        var origin = BinderState.Origin(syntax);
        TypeSym? target = p.Typed ? p.Type : null;
        var holder = target != null ? target : IsNullable(input) ? input.Elem : input;
        // A member of a built-in type is one the runtime reads (the Count of a List, the Length of an array)
        bool builtin = target == null && (IsCollection(input) || input.Kind == TypeKind.String);
        // `{ }` with no member is the test that the input is not null: any input has it
        bool own = target != null && target.IsValueType && (input.Canon == target.Canon || IsNullable(input) && input.Elem.Canon == target.Canon);
        bool bare = (target == null || own) && (p.Members == null || p.Members.Count == 0) && IsPlain(input);
        bool known = bare || builtin || IsObject(input) || IsStruct(input) || IsNullable(input) && IsStruct(input.Elem) || input.Kind == TypeKind.Object && target != null;
        if (!known || !builtin && !bare && (!IsObject(holder) && !IsStruct(holder) || holder.Decl == null && holder.Kind != TypeKind.Tuple)) return NoPattern("property pattern on " + input.Name, syntax);
        if (target != null && (!IsTested(input, target) || target.IsValueType && !own)) return NoPattern("property pattern " + target.Name + " on " + input.Name, syntax);
        var members = new List<BoundMemberPattern>();
        if (p.Members != null)
        {
            foreach (var sub in p.Members)
            {
                var s = sub.Found.Sym;
                if (sub.Syntax.Text == "" || s == null || s.IsStatic || (s.Builtin != "") != builtin || sub.Syntax.A == null || !IsPlain(sub.Type)) return NoPattern("property pattern member", syntax);
                if (builtin && !(IsCount(s.Builtin) && s.BuiltinOwner == BoundTypes.BuiltinOwner(input) && sub.Type.Kind == TypeKind.Int)) return NoPattern("property pattern member " + sub.Syntax.Text + " of " + input.Name, syntax);
                bool element = builtin || holder.Kind == TypeKind.Tuple && s.Kind == SymKind.Field && s.Owner == null;
                if (!element && (s.Owner == null || s.Owner != holder.Decl)) return NoPattern("property pattern member of another type", syntax);
                bool accessed = sub.Found.Kind == RefKind.Property && IsAccessed(s);
                if (!accessed && !element && (sub.Found.Kind != RefKind.Field && sub.Found.Kind != RefKind.Property || !IsStorage(s) || holder.Kind == TypeKind.Interface)) return NoPattern("property pattern member: " + NotStorage(s), syntax);
                if (accessed && !s.HasGetter) return NoPattern("property pattern member", syntax);
                members.Add(new BoundMemberPattern(s, accessed, sub.Type, Bound(sub.Pattern, sub.Type)));
            }
        }
        return new BoundPropertyPattern(target, members, origin);
    }
}
