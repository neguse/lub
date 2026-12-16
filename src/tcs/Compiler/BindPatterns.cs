using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// What a pattern is for the binder. It is the kind of its syntax, except that a type pattern whose type names no type is a constant pattern
public enum PatKind
{
    Discard,
    Var,
    Type,
    Decl,
    Const,
    Rel,
    Not,
    And,
    Or,
    Prop,
}

// A pattern as the binder read it for the input it is tested on: its kind (a type syntax that names a constant is a constant pattern), the type it tests or the type of its input,
// its variable, its constant, and its parts. The pattern of the bound tree is made from it (PatternBinder.Case), and what the subset leaves out of it is read off it (RefusePattern)
public sealed class Pat
{
    public PatternSyntax Syntax;
    public PatKind Kind;
    // Type, Decl and a Prop with a type: the type tested. Any other pattern: the type of its input
    public TypeSym Type;
    public LocalSym? Local;
    // Const and Rel: the constant, converted to the type it is compared as; ValueSyntax is its expression (or the type a type pattern names when that is no name).
    // HostValue is the number of a member of an enum of the host
    public Operand Value;
    public Syntax? ValueSyntax;
    public ConstValue? HostValue;
    public Pat? A;
    public Pat? B;
    // Prop: whether a type is written, and the members
    public bool Typed;
    public List<PatMember>? Members;

    public Pat(PatternSyntax syntax, PatKind kind, TypeSym type)
    {
        Syntax = syntax;
        Kind = kind;
        Type = type;
    }
}

// `Name: pattern` of a property pattern: what the name found on the type the pattern tests, and the pattern of its value
public sealed class PatMember
{
    public SubpatternSyntax Syntax;
    public Found Found;
    public TypeSym Type;
    public Pat Pattern;

    public PatMember(SubpatternSyntax syntax, Found found, TypeSym type, Pat pattern)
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
    private readonly TypeNames _names;

    public PatternBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // ---- is ----

    // `input is pattern`. The variable of the pattern is declared before the statement
    public Operand Is(IsSyntax e)
    {
        var origin = _b.Pos(e);
        var input = _b.Exprs.Synthesize(e.Value);
        var it = input.Type;
        var p = Pattern(e.Pattern, it, e.TypeTest, false);
        if (_b.Refusable) RefusePattern(p, it);
        var c = Case(p, null, null, DecisionInput(input, e.Value));
        if (c.Local != null)
        {
            if (_b.Declared == null) _b.Declared = new List<BoundStat>();
            _b.Declared.Add(new BoundLocalDecl(c.Local, null, c.Local.Type, origin));
        }
        return new Operand(new BoundIsPattern(_b.Val(input, e.Value), c.Pattern, c.Local, TypeSym.BoolType, origin), TypeSym.BoolType, null);
    }

    // The type the patterns of a decision are built for: the type of the input as it is evaluated
    public TypeSym DecisionInput(Operand input, Syntax at)
    {
        var built = _b.Val(input, at);
        if (input.Type.Canon != built.Type.Canon) _b.Refuse("pattern on a converted input");
        return built.Type;
    }

    // ---- switch expression ----

    // A switch expression: each arm is a case and the value it gives, of the type of the expression
    public Operand SwitchValue(SwitchExprSyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        var input = _b.Exprs.Synthesize(e.Value);
        var it = input.Type;
        var inputType = DecisionInput(input, e.Value);
        TypeSym? result = null;
        bool targetTyped = false;
        // An arm whose value failed to bind (its error was reported) leaves the expression no type to choose
        bool failed = false;
        var pats = new List<Pat>();
        var cases = new List<BoundCase>();
        var values = new List<Operand>();
        var written = e.Arms!;
        foreach (var arm in written)
        {
            _b.PushScope();
            var p = Pattern(arm.Pattern, it, false, false);
            pats.Add(p);
            Operand when = new Operand();
            if (arm.When != null) when = _b.Exprs.Check(arm.When, TypeSym.BoolType);
            cases.Add(Case(p, arm.When, arm.When != null ? _b.Val(when, arm.When) : null, inputType));
            var value = expected != null ? _b.Exprs.Synthesize(arm.Value, expected) : _b.Exprs.Synthesize(arm.Value);
            _b.PopScope();
            values.Add(value);
            var at = value.Type;
            if (at.IsError) failed = true;
            if (Overloads.IsTargetTyped(arm.Value) || at.Kind == TypeKind.Null) targetTyped = true;
            if (result == null && at.Kind != TypeKind.Null && !at.IsError) result = at;
            else if (result != null && result.Canon != at.Canon && !at.IsError && at.Kind != TypeKind.Null)
            {
                if (_b.Conv.IsImplicitlyConvertible(result, at) && !_b.Conv.IsImplicitlyConvertible(at, result)) result = at;
            }
        }
        // As C# does, such an expression has the error type: no arm is converted to a type the others chose, and nothing it is converted to is reported
        if (failed)
        {
            if (_b.Refusable)
            {
                foreach (var arm in pats) RefusePattern(arm, it);
            }
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        if (expected != null && (targetTyped || result == null || result.Canon != expected.Canon && _b.Conv.IsImplicitlyConvertible(result, expected))) result = expected;
        if (result == null)
        {
            Error("CS8506", "No best type was found for the switch expression", e);
            result = TypeSym.ErrorType;
        }
        for (int i = 0; i < values.Count; i++) values[i] = _b.Conv.Coerce(values[i], result, written[i].Value);
        if (_b.Refusable)
        {
            foreach (var arm in pats) RefusePattern(arm, it);
            _b.RefuseDouble(e, result, null, null);
        }
        if (!IsPlain(result) || written.Count == 0)
        {
            _b.Refuse("switch expression of type " + result.Name);
            return new Operand(new BoundBad(result, origin), result, null);
        }
        var arms = new List<BoundSwitchArm>();
        for (int i = 0; i < values.Count; i++)
        {
            var value = _b.Val(values[i], written[i].Value);
            if (value.Type.Canon != result.Canon)
            {
                _b.Refuse("switch arm of " + value.Type.Name + " for " + result.Name);
                return new Operand(new BoundBad(result, origin), result, null);
            }
            arms.Add(new BoundSwitchArm(cases[i], value));
        }
        return new Operand(new BoundSwitchExpr(_b.Val(input, e.Value), arms, result, origin), result, null);
    }

    // ---- Patterns ----

    // Whether the type syntax of a pattern names a type (t). A name that names none is read as the expression of a constant, so what resolving it found is not reported
    private bool TryResolveTypeQuiet(TypeSyntax typeNode, out TypeSym t)
    {
        var outer = _b.BeginTrial();
        var found = _names.ResolveType(typeNode, _b.Scope!);
        _b.EndTrial(outer, !found.IsError);
        t = found;
        return !found.IsError;
    }

    // The value of a constant or relational pattern whose input is a nullable value type, when it is written as a cast to that same type.
    // C# converts the value to the input type and then, for such an input, drops that conversion and converts its operand to the underlying type instead.
    // So (int?)5 on an int? input is read as (int)5, a constant, although (int?)5 itself is not one; only the outermost cast is dropped, so (int?)(int?)5 stays a non-constant.
    // A null constant is kept as it is, because it is compared with the nullable value itself.
    private Operand CastToInputAsUnderlying(Operand value, Syntax at, TypeSym input)
    {
        if (input.Kind != TypeKind.Nullable) return value;
        var cast = at;
        while (cast is ParenSyntax paren) cast = paren.Inner;
        if (!(cast is CastSyntax) || value.Const != null || value.Type.Canon != input.Canon) return value;
        var written = (CastSyntax)cast;
        // The cast as written has already reported what is wrong with the conversion, and bound its operand: here the operand is converted another way
        var outer = _b.BeginTrial();
        int temps = _b.Temps.Count;
        _b.Quiet++;
        var operand = _b.Exprs.Synthesize(written.Value, input);
        var underlying = _b.Conv.Cast(written, operand, written.Value, input.Elem, _b.Pos(written));
        _b.Quiet--;
        _b.DropTemps(temps);
        _b.EndTrial(outer, false);
        return underlying;
    }

    // null written as the null literal under any number of casts ((int?)null). default of a nullable value type also has the null constant here, but C# does not take it as a constant
    private static bool IsCastOfNullLiteral(Syntax e)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        return e is NullLiteralSyntax || e is CastSyntax cast && IsCastOfNullLiteral(cast.Value);
    }

    // Member of a host (--ref) enum. It is a constant in C#, but the host holds the value, so it is not folded to a constant
    private static bool IsHostEnumMember(Operand e)
    {
        return e.Const == null && e.E is BoundConst && e.Type.Kind == TypeKind.Enum && e.Type.Decl != null && e.Type.Decl.IsRef;
    }

    // Whether C# narrows a nullable value type input to its underlying type for the pattern that follows p in an `and`: a match of p proves the input has a value.
    // `not` narrows nothing, and `or` narrows only when both sides do
    private static bool NarrowsToUnderlying(Pat p)
    {
        switch (p.Kind)
        {
            case PatKind.Rel:
            case PatKind.Prop:
            case PatKind.Type:
            case PatKind.Decl:
                return true;
            case PatKind.Const:
                return !(p.Value.IsBound && p.Value.Const != null && p.Value.Const.Kind == ConstKind.Null);
            case PatKind.And:
                return NarrowsToUnderlying(p.A!) || NarrowsToUnderlying(p.B!);
            case PatKind.Or:
                return NarrowsToUnderlying(p.A!) && NarrowsToUnderlying(p.B!);
        }
        return false;
    }

    /// <summary>pattern p を、型 input の入力に対して bind する。typeTest: p は pattern でなく型の test (`x is T`) の型。narrowed: `and` の前の pattern が、nullable な値型の入力を中の型に絞った。</summary>
    public Pat Pattern(PatternSyntax p, TypeSym input, bool typeTest, bool narrowed)
    {
        switch (p)
        {
            case DiscardPatternSyntax:
                return new Pat(p, PatKind.Discard, input);
            case VarPatternSyntax variable:
                {
                    var l = new LocalSym(variable.Name, input);
                    BinderState.Track(l);
                    _b.Declare(p, l, false);
                    var r = new Pat(p, PatKind.Var, input);
                    r.Local = l;
                    return r;
                }
            case TypePatternSyntax typePattern:
                {
                    if (TryResolveTypeQuiet(typePattern.Type, out var t))
                    {
                        CheckNullableTestType(typePattern.Type, t, typeTest);
                        CheckTypeTest(input, t, p);
                        return new Pat(p, PatKind.Type, t);
                    }
                    // A type syntax that names no type is the expression of a constant
                    return Constant(p, typePattern.Value != null ? (Syntax)typePattern.Value : typePattern.Type, input, narrowed);
                }
            case DeclPatternSyntax decl:
                {
                    var t = _names.ResolveType(decl.Type, _b.Scope!);
                    CheckNullableTestType(decl.Type, t, false);
                    CheckTypeTest(input, t, p);
                    var l = new LocalSym(decl.Name, t);
                    BinderState.Track(l);
                    _b.Declare(p, l, BinderState.Typed(decl.Type));
                    var r = new Pat(p, PatKind.Decl, t);
                    r.Local = l;
                    return r;
                }
            case ConstPatternSyntax constant:
                return Constant(p, constant.Value, input, narrowed);
            case RelPatternSyntax relational:
                {
                    var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
                    // The constant is read off the pattern: its expression is not a node of the tree
                    int refusals = _b.Refusals;
                    int excluded = _b.Excluded;
                    int temps = _b.Temps.Count;
                    var noNode = _b.NoNode;
                    _b.NoNode = true;
                    var written = _b.Exprs.Synthesize(relational.Value, target);
                    var given = CastToInputAsUnderlying(written, relational.Value, narrowed ? target : input);
                    var value = _b.Conv.Classify(given, target, relational.Value);
                    _b.NoNode = noNode;
                    _b.Refusals = refusals;
                    _b.Excluded = excluded;
                    _b.DropTemps(temps);
                    bool host = IsHostEnumMember(given);
                    // A constant as a double, which the subset refuses where its type is written, has no value here: the pattern has no node, and is not reported
                    if (value.Const == null && given.Const != null && target.Kind == TypeKind.Double) _b.Fail("constant of " + target.Name);
                    else if (value.Const == null && !host && !value.Type.IsError) Error("CS0150", "A constant value is expected", relational.Value);
                    // NaN compares false with every value, so a relational pattern cannot use it as its bound
                    else if (value.Const != null && value.Const.IsNaN()) Error("CS8782", "Relational patterns may not be used for a floating-point NaN.", relational.Value);
                    if (!target.IsNumeric && target.Kind != TypeKind.Enum && !target.IsError) Error("CS8781", "Relational patterns may not be used for a value of type '" + target.Display() + "'", p);
                    var r = new Pat(p, PatKind.Rel, input);
                    r.Value = value;
                    r.ValueSyntax = relational.Value;
                    if (host) r.HostValue = ((BoundConst)given.E).Value;
                    return r;
                }
            case NotPatternSyntax negated:
                {
                    var r = new Pat(p, PatKind.Not, input);
                    r.A = Pattern(negated.Inner, input, false, narrowed);
                    return r;
                }
            case AndPatternSyntax both:
                {
                    var r = new Pat(p, PatKind.And, input);
                    r.A = Pattern(both.Left, input, false, narrowed);
                    r.B = Pattern(both.Right, r.A.Kind == PatKind.Type || r.A.Kind == PatKind.Decl ? r.A.Type : input, false, narrowed || NarrowsToUnderlying(r.A));
                    return r;
                }
            case OrPatternSyntax either:
                {
                    var r = new Pat(p, PatKind.Or, input);
                    r.A = Pattern(either.Left, input, false, narrowed);
                    r.B = Pattern(either.Right, input, false, narrowed);
                    return r;
                }
            case PropertyPatternSyntax property:
                {
                    var t = input;
                    if (property.Type != null)
                    {
                        t = _names.ResolveType(property.Type, _b.Scope!);
                        CheckNullableTestType(property.Type, t, false);
                        CheckTypeTest(input, t, p);
                    }
                    var r = new Pat(p, PatKind.Prop, t);
                    r.Typed = property.Type != null;
                    if (property.Subs != null)
                    {
                        r.Members = new List<PatMember>();
                        foreach (var sub in property.Subs)
                        {
                            var found = _b.Lookup.Member(sub, t, t.Kind == TypeKind.Nullable ? t.Elem : t, sub.Name, false);
                            var mt = found.Type;
                            r.Members.Add(new PatMember(sub, found, mt, Pattern(sub.Pattern, mt, false, false)));
                        }
                    }
                    if (property.Name != "")
                    {
                        // The type of the variable is the type of the input when it matches (T for a value-type T? input when no type is written)
                        var l = new LocalSym(property.Name, property.Type == null && t.Kind == TypeKind.Nullable ? t.Elem : t);
                        BinderState.Track(l);
                        _b.Declare(p, l, property.Type != null);
                        r.Local = l;
                    }
                    return r;
                }
            case ElementsPatternSyntax elements:
                {
                    // Semantic: tuple and list patterns are not implemented. The pattern is refused, and has no node:
                    // its subpatterns declare their variables, against an input whose type is an error
                    _b.RefuseForm(p, elements.List ? "ListPattern" : "TuplePattern", Reason.Semantic);
                    if (elements.Elems != null)
                    {
                        foreach (var element in elements.Elems) Pattern(element, TypeSym.ErrorType, false, false);
                    }
                    return new Pat(p, PatKind.Discard, input);
                }
        }
        Error("CS8504", "Pattern is not supported", p);
        return new Pat(p, PatKind.Discard, input);
    }

    // A constant pattern: valueSyntax is the expression of the constant (the type of a type pattern that names no type when it is no name)
    private Pat Constant(PatternSyntax p, Syntax valueSyntax, TypeSym input, bool narrowed)
    {
        var r = new Pat(p, PatKind.Const, input);
        var target = input.Kind == TypeKind.Nullable ? input.Elem : input;
        // The constant is read off the pattern: its expression is not a node of the tree
        int refusals = _b.Refusals;
        int excluded = _b.Excluded;
        int temps = _b.Temps.Count;
        var noNode = _b.NoNode;
        _b.NoNode = true;
        var written = valueSyntax is ExprSyntax expr ? (target.Kind == TypeKind.Object || target.Kind == TypeKind.Interface ? _b.Exprs.Synthesize(expr) : _b.Exprs.Synthesize(expr, target)) : NoExpression(valueSyntax);
        var valueInput = narrowed ? target : input;
        var value = CastToInputAsUnderlying(written, valueSyntax, valueInput);
        _b.NoNode = noNode;
        _b.Refusals = refusals;
        _b.Excluded = excluded;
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
        if (host) r.HostValue = ((BoundConst)written.E).Value;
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

    // A type that is not a name (an array, a nullable or a tuple type) read as the expression of a constant: it is not an expression term
    private Operand NoExpression(Syntax type)
    {
        Error("CS1525", "Invalid expression term", type);
        return _b.Bad(TypeSym.ErrorType, _b.Pos(type));
    }

    // C# takes a nullable type only as the type of a type test, and there only a nullable value type (`x is int?`)
    private void CheckNullableTestType(TypeSyntax typeNode, TypeSym t, bool typeTest)
    {
        if (t.IsError) return;
        bool value = t.Kind == TypeKind.Nullable;
        if (!value && !(typeNode is NullableTypeSyntax)) return;
        if (typeTest && value) return;
        string underlying = value ? t.Elem.Display() : t.Display();
        if (typeTest) Error("CS8650", "It is not legal to use nullable reference type '" + underlying + "?' in an is-type expression; use the underlying type '" + underlying + "' instead.", typeNode);
        else Error("CS8116", "It is not legal to use nullable type '" + underlying + "?' in a pattern; use the underlying type '" + underlying + "' instead.", typeNode);
    }

    private void CheckTypeTest(TypeSym input, TypeSym t, Syntax at)
    {
        if (input.IsError || t.IsError) return;
        // Delegate types have no runtime type representation (VM and C closures do not carry the delegate type)
        if (t.Kind == TypeKind.Delegate || t.Decl != null && (t.Decl.Modifiers & Mods.Delegate) != 0)
        {
            _b.RefuseRow(Refusal.Syntax("TypeTestWithoutRuntimeType", Reason.Runtime), at);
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
                if (input.Canon != t.Canon && BoundTypes.SharesVmRuntimeType(t)) _b.RefuseRow(Refusal.Syntax("UnverifiableTypeTest(" + t.FullDisplay() + ")", Reason.Runtime, Outputs.Vm), at);
                break;
            case TypeKind.String:
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
                break;
            default:
                if (input.Canon != t.Canon && !(input.Kind == TypeKind.Nullable && input.Elem.Canon == t.Canon)) _b.RefuseRow(Refusal.Syntax("UnverifiableTypeTest(" + t.FullDisplay() + ")", Reason.Semantic), at);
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

    private BoundCase NoCase(string what, Syntax at)
    {
        _b.Refuse(what, at);
        return new BoundCase(new BoundDiscardPattern(BoundPos.None), null, null);
    }

    private BoundPattern NoPattern(string what, Syntax at)
    {
        _b.Refuse(what, at);
        return new BoundDiscardPattern(BoundPos.None);
    }

    /// <summary>根の位置の pattern (is の右、case、arm) と、その `when`。根の pattern は変数を持てる。input は入力の型。</summary>
    public BoundCase Case(Pat p, Syntax? whenSyntax, BoundExpr? when, TypeSym input)
    {
        LocalSym? local = null;
        BoundPattern pattern;
        var syntax = p.Syntax;
        // `T _` is the type pattern T (a variable has the name its pattern writes)
        bool named = p.Local != null && p.Local.Name != "_";
        if (p.Kind == PatKind.Decl)
        {
            if (!IsTested(input, p.Type)) return NoCase("pattern " + p.Type.Name + " on " + input.Name, syntax);
            pattern = new BoundTypePattern(p.Type, _b.Pos(syntax));
            if (named)
            {
                if (p.Local!.Type.Canon != p.Type.Canon) return NoCase("pattern variable", syntax);
                // A variable of a value type takes the value of an input of that type, or of a `T?` of it: the IL has no way to take one out of an object
                // On an input of a type parameter that is decided where the body is closed (Instantiator)
                if (input.Kind != TypeKind.TypeParam && !TakesValue(input, p.Type))
                {
                    // A number or a bool read out of an object is refused by the row of boxed values (RefuseBoxedValues): the variable has no node, and that row says why
                    if (Boxed(input, p.Type))
                    {
                        _b.Fail("pattern variable of " + p.Type.Name);
                        return new BoundCase(new BoundDiscardPattern(BoundPos.None), null, null);
                    }
                    return NoCase("pattern variable of " + p.Type.Name + " on " + input.Name, syntax);
                }
                local = p.Local;
            }
        }
        // `var x` takes the input as it is
        else if (p.Kind == PatKind.Var)
        {
            pattern = new BoundDiscardPattern(_b.Pos(syntax));
            if (named)
            {
                if (p.Local!.Type.Canon != input.Canon) return NoCase("pattern variable", syntax);
                local = p.Local;
            }
        }
        else if (p.Kind == PatKind.Prop && p.Local != null)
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
        if (p.Kind == PatKind.Type || p.Kind == PatKind.Decl) return p.Type;
        if (p.Kind == PatKind.Prop) return p.Typed ? p.Type : IsNullable(input) ? input.Elem : null;
        return null;
    }

    // A pattern on an input of the type given. A pattern has a variable only in the root position (Case)
    private BoundPattern Bound(Pat p, TypeSym input)
    {
        var syntax = p.Syntax;
        var origin = _b.Pos(syntax);
        switch (p.Kind)
        {
            case PatKind.Discard:
                return new BoundDiscardPattern(origin);
            case PatKind.Const:
                {
                    var value = PatternConstant(p, input);
                    if (value == null) return new BoundDiscardPattern(origin);
                    return new BoundConstPattern(value, origin);
                }
            case PatKind.Rel:
                {
                    var held = TypeFacts.UnwrapNullable(input);
                    BoundBinaryOp op;
                    string text = ((RelPatternSyntax)syntax).Op;
                    bool known = text == "<" || text == "<=" || text == ">" || text == ">=";
                    if (!known || !IsPlain(input) || !OperatorBinder.OperatorOf(text, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op)) return NoPattern("pattern " + text + " on " + input.Name, syntax);
                    if (TypeFacts.IsUIntEnum(held)) op = Unsigned(op);
                    var value = PatternConstant(p, input);
                    if (value == null) return new BoundDiscardPattern(origin);
                    if (value.Value.Kind == ConstKind.Null) return NoPattern("pattern " + text + " null", syntax);
                    return new BoundRelationalPattern(op, value, origin);
                }
            case PatKind.Type:
                if (!IsTested(input, p.Type)) return NoPattern("pattern " + p.Type.Name + " on " + input.Name, syntax);
                return new BoundTypePattern(p.Type, origin);
            case PatKind.Not:
                return new BoundNotPattern(Bound(p.A!, input), origin);
            case PatKind.And:
            case PatKind.Or:
                {
                    var left = Bound(p.A!, input);
                    // The right side of `and` after a pattern that tests a type is bound for an input of that type
                    var narrowed = p.Kind == PatKind.And ? NarrowedBy(p.A!, input) : null;
                    if (narrowed != null && (narrowed.Canon == input.Canon || !IsPlain(narrowed))) narrowed = null;
                    var right = Bound(p.B!, narrowed != null ? narrowed : input);
                    if (p.Kind == PatKind.And) return new BoundAndPattern(left, right, narrowed, origin);
                    return new BoundOrPattern(left, right, origin);
                }
            case PatKind.Prop:
                if (p.Local != null) return NoPattern("pattern variable inside a pattern", syntax);
                return Property(p, input);
        }
        // Decl and Var
        return NoPattern("pattern variable inside a pattern", syntax);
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
    private BoundConst? PatternConstant(Pat p, TypeSym input)
    {
        var value = p.ValueSyntax!;
        var origin = _b.Pos(value);
        var c = p.Value.IsBound ? p.Value.Const : null;
        var x = value;
        while (true)
        {
            if (x is ParenSyntax paren) x = paren.Inner;
            else if (x is CastSyntax cast) x = cast.Value;
            else break;
        }
        if (x is NullLiteralSyntax) c = new ConstValue(ConstKind.Null);
        // A member of an enum is its number
        if (c == null && p.HostValue != null) c = ConstValue.OfInt(p.HostValue.I);
        if (c == null || !IsPlain(input))
        {
            // A constant the parser kept nothing of (`o is ;`) was reported where it is
            if (x is MissingSyntax) _b.Fail("pattern constant on " + input.Name);
            else _b.Refuse("pattern constant on " + input.Name, value);
            return null;
        }
        var held = TypeFacts.UnwrapNullable(input);
        if (c.Kind == ConstKind.Null)
        {
            if (IsReference(input) || IsNullable(input)) return new BoundConst(c, input, origin);
        }
        else
        {
            if (IsInteger(held) && c.Kind == ConstKind.Int) return new BoundConst(c, held, origin);
            if (held.Kind == TypeKind.Enum && c.Kind == ConstKind.Int) return new BoundConst(ConstValue.OfInt(c.I), held, origin);
            if (IsFloat(held) && c.Kind == ConstKind.Float) return new BoundConst(c, held, origin);
            if (IsFloat(held) && c.Kind == ConstKind.Int) return new BoundConst(Constants.Fold(Constants.Implicit, c, TypeSym.IntType, TypeSym.FloatType, _b, value)!, held, origin);
            if (held.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundConst(c, held, origin);
            if ((held.Kind == TypeKind.String || held.Kind == TypeKind.Object) && c.Kind == ConstKind.String) return new BoundConst(c, TypeSym.StringType, origin);
        }
        // A number or a bool compared with an object is refused by the row of boxed values (RefuseBoxedValues), which says why it has no node
        if (input.Kind == TypeKind.Object && (c.Kind == ConstKind.Int || c.Kind == ConstKind.Float || c.Kind == ConstKind.Bool)) _b.Fail("pattern constant " + c.Kind);
        else _b.Refuse("pattern constant " + c.Kind + " on " + input.Name, value);
        return null;
    }

    // Whether the row of boxed values refuses a pattern of the type t on the input (RefuseBoxedValues): a number or a bool read out of an object
    private static bool Boxed(TypeSym input, TypeSym t) => input.Kind == TypeKind.Object && (IsNumberType(t) || IsBoolType(t));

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
        var origin = _b.Pos(syntax);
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
                if (sub.Syntax.Name == "" || s == null || s.IsStatic || (s.Builtin != "") != builtin || !IsPlain(sub.Type)) return NoPattern("property pattern member", syntax);
                if (builtin && !(IsCount(s.Builtin) && s.BuiltinOwner == BoundTypes.BuiltinOwner(input) && sub.Type.Kind == TypeKind.Int)) return NoPattern("property pattern member " + sub.Syntax.Name + " of " + input.Name, syntax);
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

    // ---- The rows of the pattern table the subset leaves out ----

    /// <summary>is、case、switch 式の arm の pattern p。input は入力の型。</summary>
    public void RefusePattern(Pat p, TypeSym? input)
    {
        RefusePatternTypes(p);
        RefuseTypeTests(p, input);
        RefuseBoxedValues(p, input, null);
    }

    // Every pattern has the type of its input
    private void RefusePatternTypes(Pat? p)
    {
        if (p == null) return;
        _b.RefuseDouble(p.Syntax, p.Type, p.Local, null);
        switch (p.Kind)
        {
            case PatKind.Not:
                RefusePatternTypes(p.A);
                return;
            case PatKind.And:
            case PatKind.Or:
                RefusePatternTypes(p.A);
                RefusePatternTypes(p.B);
                return;
            case PatKind.Prop:
                if (p.Members != null)
                {
                    foreach (var sub in p.Members)
                    {
                        _b.RefuseDouble(sub.Syntax, sub.Type, null, null);
                        RefusePatternTypes(sub.Pattern);
                    }
                }
                return;
        }
    }

    private void RefuseTypeTests(Pat? p, TypeSym? input)
    {
        if (p == null) return;
        switch (p.Kind)
        {
            case PatKind.Type:
            case PatKind.Decl:
                _b.Conv.RefuseInterfaceTypeTest(input, p.Type, p.Syntax);
                _b.Conv.RefuseRefTypeTest(input, p.Type, p.Syntax, false);
                return;
            case PatKind.Prop:
                if (p.Typed)
                {
                    _b.Conv.RefuseInterfaceTypeTest(input, p.Type, p.Syntax);
                    _b.Conv.RefuseRefTypeTest(input, p.Type, p.Syntax, false);
                }
                if (p.Members != null)
                {
                    foreach (var sub in p.Members) RefuseTypeTests(sub.Pattern, sub.Type);
                }
                return;
            case PatKind.And:
            case PatKind.Or:
                RefuseTypeTests(p.A, input);
                RefuseTypeTests(p.B, input);
                return;
            case PatKind.Not:
                RefuseTypeTests(p.A, input);
                return;
        }
    }

    // Type tests on numbers (int / float) stored in object, and forms that read number and bool values stored in object with a pattern (`o is int`, `o is int x`, `o is 5`,
    // `b is bool z`, `b is true`, `o is bool and true`). IL does not distinguish int and float in object (both are number), the C backend does not support them,
    // and the VM cannot extract the value. Extract the value with a cast (`(int)o`). `o is bool` and string patterns are not covered.
    // boxed is that type, on the right side of an `and` after the left side has confirmed that the object value is a bool
    private void RefuseBoxedValues(Pat? p, TypeSym? input, TypeSym? boxed)
    {
        if (p == null || input == null) return;
        bool fromObject = input.Kind == TypeKind.Object;
        var at = p.Syntax;
        switch (p.Kind)
        {
            case PatKind.Type:
                if (fromObject && IsNumberType(p.Type)) RefuseBoxedValue(p.Type, at);
                return;
            case PatKind.Decl:
                if (fromObject && (IsNumberType(p.Type) || IsBoolType(p.Type))) RefuseBoxedValue(p.Type, at);
                else if (boxed != null) RefuseBoxedValue(boxed, at);
                return;
            case PatKind.Prop:
                if (fromObject && (IsNumberType(p.Type) || (IsBoolType(p.Type) && at is PropertyPatternSyntax prop && (prop.Name != "" || (prop.Subs != null && prop.Subs.Count > 0)))))
                    RefuseBoxedValue(p.Type, at);
                return;
            case PatKind.Const:
                {
                    var vt = p.Value.IsBound ? p.Value.Type : null;
                    if (fromObject && (IsNumberType(vt) || IsBoolType(vt))) RefuseBoxedValue(vt!, at);
                    else if (boxed != null) RefuseBoxedValue(boxed, at);
                    return;
                }
            case PatKind.Var:
            case PatKind.Rel:
                if (boxed != null) RefuseBoxedValue(boxed, at);
                return;
            case PatKind.And:
                {
                    RefuseBoxedValues(p.A, input, boxed);
                    bool typeTest = p.A != null && (p.A.Kind == PatKind.Type || p.A.Kind == PatKind.Decl);
                    // Type tests on numbers were already reported on the left. For bool, it is reported when the right pattern reads the value
                    var narrowed = boxed;
                    if (narrowed == null && fromObject && typeTest && IsBoolType(p.A!.Type)) narrowed = p.A.Type;
                    RefuseBoxedValues(p.B, typeTest ? p.A!.Type : input, narrowed);
                    return;
                }
            case PatKind.Or:
                RefuseBoxedValues(p.A, input, boxed);
                RefuseBoxedValues(p.B, input, boxed);
                return;
            case PatKind.Not:
                RefuseBoxedValues(p.A, input, boxed);
                return;
        }
    }

    private void RefuseBoxedValue(TypeSym t, Syntax at) => _b.RefuseRow(Refusal.Syntax("BoxedValuePattern(" + t.FullDisplay() + ")", Reason.Runtime), at);

    private static bool IsNumberType(TypeSym? t) => t != null && t.IsNumeric;

    private static bool IsBoolType(TypeSym? t) => t != null && t.Kind == TypeKind.Bool;
}
