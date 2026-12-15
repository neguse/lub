using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// Conversions. Which ones exist between two types is here (the rules of C#, and what the subset adds to them), and so is the one entrance for each way a bound expression
// becomes a value of another type: Coerce (an implicit conversion, reported when there is none), Cast (an explicit one), and Text (the text of a value).
// A conversion is a BoundConversion node, a constant of the other type, or for a conversion that keeps the value as it is the same node.
// The binder makes no BoundConversion anywhere else: where it already knows the conversion exists (the value of a `T?` it has checked, a T as a `T?`), it asks for it here by what it is.
public sealed class Conversions
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    public Conversions(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // ---- Which conversions exist ----

    // Kind of implicit conversion (ConvKind). -1 if there is none. c is the value of the expression when it is a constant (a constant int converts to the narrower types that have it)
    public int ImplicitKind(ConstValue? c, TypeSym from, TypeSym to)
    {
        if (from.Canon == to.Canon) return ConvKind.Identity;
        if (from.IsError || to.IsError) return ConvKind.Identity;
        if (from.Kind == TypeKind.Null)
        {
            if (to.IsNullable || to.Kind == TypeKind.TypeParam) return ConvKind.Identity;
            return -1;
        }
        // Constant int → byte / narrow integer types other than char
        if (c != null && c.Kind == ConstKind.Int && from.Kind == TypeKind.Int)
        {
            int v = c.I;
            if (to.Kind == TypeKind.Byte && v >= 0 && v <= 255) return ConvKind.Identity;
            if (to.Kind == TypeKind.Short && TypeFacts.WrapInteger(to, v) == v) return ConvKind.Identity;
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
            int inner = ImplicitKind(c, from, to.Elem);
            if (inner >= 0) return inner;
            return -1;
        }
        if (to.Kind == TypeKind.Object) return ConvKind.Identity;
        if (from.Kind == TypeKind.TypeParam)
        {
            var cs = ConstraintsOf(from);
            if (cs != null)
            {
                foreach (var limit in cs)
                {
                    if (ImplicitKind(null, limit, to) >= 0) return ConvKind.Identity;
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

    // sbyte, short and ushort share Kind Short and are told apart by name: char converts to ushort but not to sbyte or short, byte to short and ushort but not to sbyte,
    // sbyte to short, and only ushort converts to uint
    private static int NumericImplicit(TypeSym from, TypeSym to)
    {
        switch (from.Kind)
        {
            case TypeKind.Int:
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                if (to.Kind == TypeKind.Long) return ConvKind.Identity;
                break;
            case TypeKind.Char:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.UInt || to.Kind == TypeKind.Long || to.Kind == TypeKind.Short && TypeFacts.IsUnsignedInteger(to)) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Byte:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.UInt || to.Kind == TypeKind.Short && TypeFacts.IntegerBits(to) == 16 || to.Kind == TypeKind.Long) return ConvKind.Identity;
                if (to.Kind == TypeKind.Float || to.Kind == TypeKind.Double) return ConvKind.IntToFloat;
                break;
            case TypeKind.Short:
                if (to.Kind == TypeKind.Int || to.Kind == TypeKind.Long || to.Kind == TypeKind.UInt && TypeFacts.IsUnsignedInteger(from)) return ConvKind.Identity;
                if (to.Kind == TypeKind.Short && TypeFacts.IntegerBits(from) == 8 && TypeFacts.IntegerBits(to) == 16 && !TypeFacts.IsUnsignedInteger(to)) return ConvKind.Identity;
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

    public bool IsImplicitlyConvertible(TypeSym from, TypeSym to) => ImplicitKind(null, from, to) >= 0;

    // Whether a conversion from `from` to `to` that the table does not have can be one a refused declaration gives (TypeFacts.ConvertsThroughRefused),
    // or one by the constraints that a type parameter of an explicit interface implementation, which is refused, takes from the member it implements
    private bool ThroughRefused(TypeSym from, TypeSym to) => TypeFacts.ConvertsThroughRefused(from, to) || OfExplicitImplementation(from) || OfExplicitImplementation(to);

    private bool OfExplicitImplementation(TypeSym t) =>
        t.Kind == TypeKind.TypeParam && t.IsMethodParam && _b.Member != null && _c.DeclOf(_b.Member) is MethodSyntax m && m.Name.Contains(".");

    // Tuples with the same number of elements, each implicitly convertible
    public bool IsTupleElementConvertible(TypeSym from, TypeSym to)
    {
        if (from.Kind != TypeKind.Tuple || to.Kind != TypeKind.Tuple || from.Args == null || to.Args == null || from.Args.Count != to.Args.Count) return false;
        for (int i = 0; i < from.Args.Count; i++)
        {
            if (from.Args[i].Canon != to.Args[i].Canon && ImplicitKind(null, from.Args[i], to.Args[i]) < 0 && !IsTupleElementConvertible(from.Args[i], to.Args[i])) return false;
        }
        return true;
    }

    public bool IsExplicitlyConvertible(TypeSym from, TypeSym to)
    {
        if (IsImplicitlyConvertible(from, to)) return true;
        if (from.IsNumeric && to.IsNumeric) return true;
        if (from.Kind == TypeKind.Enum && to.IsIntegral || from.IsIntegral && to.Kind == TypeKind.Enum) return true;
        if (from.Kind == TypeKind.Object || from.Kind == TypeKind.Interface || from.Kind == TypeKind.TypeParam) return true;
        if (to.Kind == TypeKind.Interface && from.Kind == TypeKind.Class) return true;
        if (from.Kind == TypeKind.Nullable && from.Elem.Canon == to.Canon) return true;
        if (from.Kind == TypeKind.Nullable && IsExplicitlyConvertible(from.Elem, to)) return true;
        return false;
    }

    // A type argument known to be a reference type (where T : class, or a class type constraint). == becomes a reference comparison
    public bool IsReferenceTypeParam(TypeSym tp)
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
            return _b.Member != null && _b.Member.TypeParamClass != null && tp.Index < _b.Member.TypeParamClass.Count && _b.Member.TypeParamClass[tp.Index];
        var t = _b.Type;
        while (t != null)
        {
            if (tp.Index < t.TypeParams.Count && t.TypeParams[tp.Index] == tp.Name)
                return tp.Index < t.TypeParamClass.Count && t.TypeParamClass[tp.Index];
            t = t.Outer;
        }
        return false;
    }

    // Constraints of a type argument (a type argument of the current method or type)
    public List<TypeSym>? ConstraintsOf(TypeSym tp)
    {
        if (tp.Kind != TypeKind.TypeParam) return null;
        if (tp.IsMethodParam)
        {
            if (_b.Member != null && _b.Member.TypeParamConstraints != null && tp.Index < _b.Member.TypeParamConstraints.Count) return _b.Member.TypeParamConstraints[tp.Index];
            return null;
        }
        var t = _b.Type;
        while (t != null)
        {
            if (tp.Index < t.TypeParams.Count && t.TypeParams[tp.Index] == tp.Name && tp.Index < t.TypeParamConstraints.Count) return t.TypeParamConstraints[tp.Index];
            t = t.Outer;
        }
        return null;
    }

    // ---- The conversions the binder asks for by what they are ----

    // A value of T where a `T?` (to) is expected: the `T?` that has it
    public static BoundExpr ToNullable(BoundExpr value, TypeSym to, int origin) => new BoundConversion(BoundConversionKind.ToNullable, value, to, origin);

    // The value of a `T?` as its T (to): the value it has, which faults when it has none
    public static BoundExpr FromNullable(BoundExpr value, TypeSym to, int origin) => new BoundConversion(BoundConversionKind.FromNullable, value, to, origin);

    // The same integer as a value of another type that is an integer (an enum and its number, a Rune and the number of its character): a constant is the constant of that type
    public static BoundExpr Integer(BoundExpr value, TypeSym to, int origin) => Renumbered(value, BoundConversionKind.Integer, to, origin);

    // null as a value of the type t, which can be null: a null literal has no type of its own in the IL
    public static BoundExpr Null(TypeSym t, int origin) => new BoundConversion(BoundConversionKind.Cast, new BoundConst(new ConstValue(ConstKind.Null), t, origin), t, origin);

    // `x as I`: x as a value of the interface I, and null when it is not one
    public static BoundExpr As(BoundExpr value, TypeSym to, int origin) => new BoundConversion(BoundConversionKind.As, value, to, origin);

    // `x.ToString()` of a value whose type does not say what it holds (an object, a value of a type parameter): the text of what it holds.
    // It faults on null, which the text of such a value in a concatenation does not: the value is marked as one that is not null
    public static BoundExpr CalledText(BoundExpr value, int origin) => new BoundConversion(BoundConversionKind.HeldToText, new BoundNonNull(value, value.Type, origin), TypeSym.StringType, origin);

    // ---- Implicit conversions ----

    // The null literal before a conversion gives it a type
    public static bool IsUntypedNull(Operand a)
    {
        return a.Type.Kind == TypeKind.Null && a.E is BoundConst lit && lit.Value.Kind == ConstKind.Null;
    }

    // Whether Coerce puts a value of the type from, whose constant is c, into an object without changing it (the conversion the text of a value is taken under)
    public bool IsBoxing(TypeSym from, TypeSym to)
    {
        if (from.IsError || to.IsError || from.Canon == to.Canon) return false;
        if (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup || from.Kind == TypeKind.Null) return false;
        return to.WithoutAnnotation().Kind == TypeKind.Object && from.WithoutAnnotation().Kind != TypeKind.Object;
    }

    /// <summary>e を型 to に暗黙に変換する。変換が無ければ診断を出して e を返す。at は e の構文。</summary>
    public Operand Coerce(Operand e, TypeSym to, Syntax at) => Convert(e, to, at, true);

    /// <summary>e が型 to に暗黙に変換できることを確かめ (できなければ診断を出す)、変換した型と定数を得る。node は e のまま: 変換の node は、呼んだ側が e から作る (cast、値の文字列、pattern の定数)。</summary>
    public Operand Classify(Operand e, TypeSym to, Syntax at) => Convert(e, to, at, false);

    private Operand Convert(Operand e, TypeSym to, Syntax at, bool build)
    {
        bool text = _b.TextValue;
        _b.TextValue = false;
        var from = e.Type;
        if (from.IsError) return e;
        // A value that goes to a place whose type is an error has no node: the error was reported where the type was decided
        if (to.IsError) return build ? _b.Bad(to, e.E.Pos) : e;
        if (to.Kind == TypeKind.Delegate && (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup))
        {
            if (from.Kind == TypeKind.Lambda)
            {
                if (e.E is BoundUnboundLambda unbound) return _b.Exprs.BindLambda(unbound.Syntax, to);
                return ParenthesizedLambda(e, to, at);
            }
            return ConvertMethodGroup(e, to, at);
        }
        if (from.Canon == to.Canon) return e;
        // A target-typed conditional expression converts each arm to the target (not the whole expression)
        if (at is ConditionalSyntax conditional && to.IsNullable && !to.IsError)
        {
            var arms = _b.Exprs.TargetTypedArms(conditional);
            if (arms != null && IsImplicitlyConvertible(arms.B.Type, to) && IsImplicitlyConvertible(arms.C.Type, to))
            {
                var whenTrue = Coerce(arms.B, to, conditional.WhenTrue);
                var whenFalse = Coerce(arms.C, to, conditional.WhenFalse);
                return _b.Exprs.Conditional(conditional, arms.Cond, whenTrue, whenFalse, to, e.E.Pos, null);
            }
        }
        if (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup)
        {
            Error("CS1660", "Cannot convert " + from.Display() + " to type '" + to.Display() + "' because it is not a delegate type", at);
            return e;
        }
        int kind = ImplicitKind(e.Const, from, to);
        if (kind < 0)
        {
            // A conversion a refused declaration can give has no node, and is not reported (the declaration was)
            if (ThroughRefused(from, to))
            {
                _b.Fail("conversion from " + from.Name + " to " + to.Name);
                return new Operand(build ? new BoundBad(to, e.E.Pos) : e.E, to, null);
            }
            // Conversion to a tuple with different element types (implicitly convertible in C#, but backends do not map it)
            if (!(at is TupleSyntax) && IsTupleElementConvertible(from, to)) _c.Refuse(Refusal.Syntax("TupleConversion", Reason.Semantic), _b.File!, at);
            else if (IsExplicitlyConvertible(from, to))
                Error("CS0266", "Cannot implicitly convert type '" + from.Display() + "' to '" + to.Display() + "'. An explicit conversion exists (are you missing a cast?)", at);
            else Error("CS0029", "Cannot implicitly convert type '" + from.Display() + "' to '" + to.Display() + "'", at);
            return e;
        }
        // The conversion of a constant is the constant
        var folded = e.Const != null ? Constants.FoldConversion(e.Const, from, to) : null;
        var built = build ? Implicit(e, to, folded != null ? ConvKind.Identity : kind, folded, at) : e.E;
        if (_b.Refusable) RefuseConversion(at, from, to, text);
        return new Operand(built, to, folded);
    }

    // A parenthesized lambda is not taken as a lambda: the parentheses are read as a lambda with no parameter whose body is what they hold
    private Operand ParenthesizedLambda(Operand e, TypeSym del, Syntax at)
    {
        if (del.Args!.Count != 0) Error("CS1593", "Delegate '" + del.Display() + "' does not take 0 arguments", at);
        else Error("CS1660", "Cannot convert lambda expression to type '" + del.Ret!.Display() + "' because it is not a delegate type", at);
        return e;
    }

    // The node of an implicit conversion of the kind given. folded is the value of the conversion of a constant
    private BoundExpr Implicit(Operand e, TypeSym to, int kind, ConstValue? folded, Syntax at)
    {
        var from = e.Type;
        string what = "conversion from " + from.Name + " to " + to.Name;
        if (kind == ConvKind.Identity)
        {
            // null to a reference type: the literal has the type of the place it goes to
            if (IsUntypedNull(e) && (IsReference(to) || IsNullable(to))) return new BoundConst(new ConstValue(ConstKind.Null), to, _b.Pos(at));
            if (!IsPlain(to)) return No(what, to, e, at);
            if (from.Canon == to.Canon) return _b.Val(e, at);
            // An integer constant where a float is expected is the float the binder folded
            if (folded != null && folded.Kind == ConstKind.Float && IsFloat(TypeFacts.UnwrapNullable(to)) && IsInteger(TypeFacts.UnwrapNullable(from)))
            {
                var origin = _b.Pos(at);
                BoundExpr number = new BoundConst(folded, TypeFacts.UnwrapNullable(to), origin);
                return IsNullable(to) ? ToNullable(number, to, origin) : number;
            }
            // An integer constant where a char, a byte or another integer is expected is the constant the binder folded (C# converts only a constant in the range of the type)
            if (IsInteger(to) && folded != null && folded.Kind == ConstKind.Int && IsInteger(from)) return new BoundConst(folded, to, _b.Pos(at));
            var inner = _b.Val(e, at);
            if (inner.Type.Canon != from.Canon) return No("conversion from " + inner.Type.Name + " to " + to.Name, to, e, at);
            var at2 = _b.Pos(at);
            // A value where a `T?` is expected is a `T?` that has it
            if (IsNullable(to) && !IsNullable(from) && from.Kind != TypeKind.Object)
            {
                if (from.Canon == to.Elem.Canon) return ToNullable(inner, to, at2);
                var held = Widened(inner, to.Elem, at2);
                return held != null ? ToNullable(held, to, at2) : No(what, to, e, at);
            }
            var same = Widened(inner, to, at2);
            if (same != null) return same;
            // A `T?` of one number type where a `T?` of a type that holds it the same way is expected (a `byte?` as an `int?`): the same value
            if (IsNullable(to) && IsNullable(from) && (IsInteger(to.Elem) && IsInteger(from.Elem) || IsFloat(to.Elem) && IsFloat(from.Elem))) return new BoundConversion(BoundConversionKind.Same, inner, to, at2);
            // An enum and an integer where the other is expected (the operand of a compound assignment on an enum): the same number
            if (to.Kind == TypeKind.Enum && IsInteger(from) || IsInteger(to) && from.Kind == TypeKind.Enum) return Integer(inner, to, at2);
            // To object, to an interface, to what a type parameter is limited to: the binder checked that the conversion exists
            var kept = WidenedFor(inner, to, at2);
            if (kept != null) return kept;
            return No(what, to, e, at);
        }
        if (kind == ConvKind.IntToFloat)
        {
            var target = TypeFacts.UnwrapNullable(to);
            if (!IsPlain(to) || !IsFloat(target) || IsNullable(from)) return No(what, to, e, at);
            var inner = _b.Val(e, at);
            var origin = _b.Pos(at);
            BoundExpr number;
            // The conversion of a constant is the constant the binder folded
            if (inner is BoundConst lit && lit.Value.Kind == ConstKind.Int) number = new BoundConst(ConstValue.OfFloat((float)lit.Value.I), target, origin);
            else if (inner is BoundConst flit && flit.Value.Kind == ConstKind.Float) number = new BoundConst(flit.Value, target, origin);
            else if (IsFloat(inner.Type)) number = inner.Type.Canon == target.Canon ? inner : new BoundConversion(BoundConversionKind.Same, inner, target, origin);
            else if (IsInteger(inner.Type) || inner.Type.Kind == TypeKind.Enum) number = new BoundConversion(BoundConversionKind.IntToFloat, inner, target, origin);
            else return No(what, to, e, at);
            return IsNullable(to) ? ToNullable(number, to, origin) : number;
        }
        // An `int?` where a `float?` is expected: the value it has as a float
        if (kind == ConvKind.NullableIntToFloat)
        {
            if (!IsNullable(to) || !IsFloat(to.Elem)) return No(what, to, e, at);
            var inner = _b.Val(e, at);
            var origin = _b.Pos(at);
            if (IsNullable(inner.Type)) return IsInteger(inner.Type.Elem) ? new BoundConversion(BoundConversionKind.LiftedIntToFloat, inner, to, origin) : No(what, to, e, at);
            if (!IsInteger(inner.Type)) return No(what, to, e, at);
            BoundExpr number = inner is BoundConst c && c.Value.Kind == ConstKind.Int ? new BoundConst(ConstValue.OfFloat((float)c.Value.I), to.Elem, origin) : new BoundConversion(BoundConversionKind.IntToFloat, inner, to.Elem, origin);
            return ToNullable(number, to, origin);
        }
        return No("conversion " + kind, to, e, at);
    }

    private BoundExpr No(string what, TypeSym type, Operand e, Syntax at)
    {
        // A conversion from or to a type that has an error is so because of that error
        if (type.ContainsError() || e.Type.ContainsError()) _b.Fail(what);
        else _b.Refuse(what, at);
        return new BoundBad(type, e.E.Pos);
    }

    // The same number as a value of another type: a constant is the constant of that type
    private static BoundExpr Renumbered(BoundExpr value, BoundConversionKind kind, TypeSym to, int origin)
    {
        if (value is BoundConst number && number.Value.Kind != ConstKind.Null) return new BoundConst(number.Value, to, origin);
        return new BoundConversion(kind, value, to, origin);
    }

    // A number as the same number of a type that holds it as it is: an integer as another integer type (a char or a byte as an int), a float as a double.
    // Null when the two types are not such a pair
    public static BoundExpr? Widened(BoundExpr value, TypeSym to, int origin)
    {
        var from = value.Type;
        if (from.Canon == to.Canon) return value;
        if (IsInteger(to) && IsInteger(from)) return Integer(value, to, origin);
        if (IsFloat(to) && IsFloat(from)) return Renumbered(value, BoundConversionKind.Same, to, origin);
        return null;
    }

    // A value as a value of the type of the place it goes to: the same, an integer as a float, and a T as a `T?`. Null when it is none of these
    public static BoundExpr? ForPlace(BoundExpr value, TypeSym to, int origin)
    {
        if (value.Type.Canon == to.Canon) return value;
        if (IsNullable(to) && !IsNullable(value.Type))
        {
            var held = ForPlace(value, to.Elem, origin);
            return held != null ? ToNullable(held, to, origin) : null;
        }
        if (IsFloat(to) && IsInteger(value.Type))
        {
            if (value is BoundConst lit && lit.Value.Kind == ConstKind.Int) return new BoundConst(ConstValue.OfFloat((float)lit.Value.I), to, origin);
            return new BoundConversion(BoundConversionKind.IntToFloat, value, to, origin);
        }
        return Widened(value, to, origin);
    }

    /// <summary>value を、それを保ったまま型 to の値にする変換 (object へ、interface へ)。その変換が無ければ null。</summary>
    public static BoundExpr? WidenedFor(BoundExpr value, TypeSym to, int origin)
    {
        var from = value.Type;
        if (from.Canon == to.Canon) return value;
        // Any value where an object is expected: a reference is the same object, and a number, a bool, a char, an enum and a `T?` go to a box
        if (to.Kind == TypeKind.Object && !IsFunction(from)) return new BoundConversion(IsReference(from) ? BoundConversionKind.Reference : BoundConversionKind.Box, value, to, origin);
        // A class to an interface it implements, an interface to one it inherits, a value of a type parameter to what it is limited to
        if ((IsObject(from) || from.Kind == TypeKind.TypeParam) && IsObject(to)) return new BoundConversion(BoundConversionKind.Reference, value, to, origin);
        return null;
    }

    // ---- Explicit conversions ----

    // The kinds of explicit conversion a constant is folded under
    private const int ExplicitSame = 0;
    private const int ExplicitIntToFloat = 1;
    private const int ExplicitFloatToInt = 2;
    private const int ExplicitIntToChar = 3;

    /// <summary>`(to)operand` の変換。cast は cast の構文 (その位置に診断を出す)、at は operand の構文。</summary>
    public Operand Cast(Syntax cast, Operand operand, Syntax at, TypeSym to, int origin)
    {
        var from = operand.Type;
        if (from.IsError || to.IsError) return CastNode(cast, operand, operand, at, to, null, origin);
        if (from.Kind == TypeKind.Lambda || from.Kind == TypeKind.MethodGroup)
        {
            var function = Coerce(operand, to, at);
            return CastNode(cast, function, function, at, to, null, origin);
        }
        ConstValue? c = null;
        int implicitKind = ImplicitKind(operand.Const, from, to);
        if (implicitKind >= 0)
        {
            var converted = Classify(operand, to, at);
            // C# has no constant of a nullable value type other than null, so a cast of a value to one is not a constant expression
            if (converted.Const != null && (to.Kind != TypeKind.Nullable || converted.Const.Kind == ConstKind.Null)) c = converted.Const;
            return CastNode(cast, operand, converted, at, to, c, origin);
        }
        // Explicit conversion
        if (from.IsNumeric && to.IsNumeric || from.Kind == TypeKind.Enum && to.IsIntegral || from.IsIntegral && to.Kind == TypeKind.Enum || from.Kind == TypeKind.Enum && to.Kind == TypeKind.Enum)
        {
            var v = operand.Const;
            // Conversion to byte is allowed only for integer constants 0..255 (including conversions from float). Runtime: a byte is an i32 that does not wrap
            if (to.Kind == TypeKind.Byte && from.Kind == TypeKind.Float && !(v != null && v.Kind == ConstKind.Int && v.I >= 0 && v.I <= 255))
                _c.Refuse(Refusal.Syntax("ByteNarrowing", Reason.Runtime), _b.File!, cast);
            int kind = ExplicitSame;
            if (from.Kind == TypeKind.Float && to.IsIntegral) kind = ExplicitFloatToInt;
            else if (from.IsIntegral && to.Kind == TypeKind.Float) kind = ExplicitIntToFloat;
            else if (to.Kind == TypeKind.Char && from.Kind != TypeKind.Byte) kind = ExplicitIntToChar;
            else if (to.Kind == TypeKind.Byte)
            {
                if (!(v != null && v.Kind == ConstKind.Int && v.I >= 0 && v.I <= 255))
                    _c.Refuse(Refusal.Syntax("ByteNarrowing", Reason.Runtime), _b.File!, cast);
            }
            if (v != null)
            {
                if (kind == ExplicitSame && v.Kind == ConstKind.Int) c = to.Kind == TypeKind.Enum ? Constants.EnumConst(v, to) : v;
                // A double constant is carried as a float, so the value is already the float one
                else if (from.Kind == TypeKind.Double && to.Kind == TypeKind.Float && v.Kind == ConstKind.Float) c = v;
                else if (kind == ExplicitIntToFloat && v.Kind == ConstKind.Int) c = ConstValue.OfFloat(Constants.IntToFloat(v.I));
                else if (kind == ExplicitIntToChar && v.Kind == ConstKind.Int && v.I >= 0 && v.I <= 255) c = v;
            }
            return CastNode(cast, operand, operand, at, to, c, origin);
        }
        if (from.Kind == TypeKind.Nullable && from.Elem.Canon == to.Canon) return CastNode(cast, operand, operand, at, to, null, origin);
        if (from.Kind == TypeKind.Object || from.Kind == TypeKind.Interface || from.Kind == TypeKind.TypeParam)
        {
            bool known = to.Kind == TypeKind.Class || to.Kind == TypeKind.Interface || BoundTypes.IsTypedCollection(to)
                || from.Kind == TypeKind.Object && (to.Kind == TypeKind.Int || to.Kind == TypeKind.Float || to.Kind == TypeKind.Bool || to.Kind == TypeKind.String);
            // Runtime: a value in object carries no type to test for an enum, a char, a byte, a nullable (untagged numbers) or a delegate (a closure has no delegate type).
            // An array carries its element type, but .NET casts arrays by covariance (a string[] is an object[]) and by the CLR's equivalent elements
            // (an int[] is a uint[] and an E[]), which the array type of the runtime does not have
            if (!known) _c.Refuse(Refusal.Syntax("UnverifiableCast(" + to.FullDisplay() + ")", Reason.Runtime), _b.File!, cast);
            // Runtime, VM only: a collection that the VM keeps as one of another type cannot be told from it
            else if (BoundTypes.SharesVmRuntimeType(to)) _c.Refuse(Refusal.Syntax("UnverifiableCast(" + to.FullDisplay() + ")", Reason.Runtime, Outputs.Vm), _b.File!, cast);
            return CastNode(cast, operand, operand, at, to, null, origin);
        }
        if (from.Kind == TypeKind.Class && to.Kind == TypeKind.Interface) return CastNode(cast, operand, operand, at, to, null, origin);
        // Conversion from a number to byte? is not narrowed to 0..255
        if (to.Kind == TypeKind.Nullable && to.Elem.Kind == TypeKind.Byte && from.IsNumeric) _c.Refuse(Refusal.Syntax("ByteNarrowing", Reason.Runtime), _b.File!, cast);
        // A conversion a refused declaration can give has no node, and is not reported (the declaration was)
        else if (ThroughRefused(from, to)) _b.Fail("cast from " + from.Name + " to " + to.Name);
        else Error("CS0030", "Cannot convert type '" + from.Display() + "' to '" + to.Display() + "'", cast);
        return CastNode(cast, operand, operand, at, to, null, origin);
    }

    // The node of a cast. written is the operand as it is written, and given the operand after the implicit conversion the cast is (the same operand when it is not one):
    // the node is made from the operand as written, and a cast the binder folded is its constant
    private Operand CastNode(Syntax cast, Operand written, Operand given, Syntax at, TypeSym target, ConstValue? c, int origin)
    {
        var src = written;
        // A function value has no cast: the conversion of a lambda or of a method group to its type is the value
        if (given.E != written.E && (written.Type.Kind == TypeKind.Lambda || written.Type.Kind == TypeKind.MethodGroup)) src = given;
        var from = src.Type;
        string what = "cast from " + from.Name + " to " + target.Name;
        BoundExpr? built = null;
        // A cast of null: null is of every type whose values can be null
        if (IsUntypedNull(src) && IsReference(target) && !IsFunction(target))
        {
            built = Null(_b.File!.NullableEnabled ? target : target.WithoutAnnotation(), origin);
        }
        // `(int?)null`: no value, with the type of the cast (a null literal has no type of its own in the IL)
        else if (IsUntypedNull(src) && IsNullable(target)) built = Null(target, origin);
        else if (!IsPlain(target) || !IsPlain(from) || IsFunction(target) || IsFunction(from)) _b.Refuse(what);
        else if (c != null && (IsInteger(target) || target.Kind == TypeKind.Enum) && c.Kind == ConstKind.Int) built = new BoundConst(ConstValue.OfInt(c.I), target, origin);
        else if (c != null && IsFloat(target) && c.Kind == ConstKind.Float) built = new BoundConst(c, target, origin);
        else
        {
            var value = _b.Val(src, at);
            if (value.Type.Canon != from.Canon) _b.Refuse("cast from " + value.Type.Name + " to " + target.Name);
            else
            {
                // The `?` of the type of a cast is kept only where nullable annotations are on
                built = CastFor(value, target, IsReference(target) && !_b.File!.NullableEnabled ? target.WithoutAnnotation() : target, origin);
                if (built == null) _b.Refuse(what);
            }
        }
        if (built == null) built = new BoundBad(target, origin);
        return new Operand(built, target, c);
    }

    /// <summary>value を型 target の値にする cast (type は、cast の結果に書く型)。その cast が無ければ null。</summary>
    public static BoundExpr? CastFor(BoundExpr value, TypeSym target, TypeSym type, int origin)
    {
        var from = value.Type;
        if (from.Canon == target.Canon && !IsReference(target)) return value;
        // A `T?` as a T is the value it has (it faults when it has none), and then that value as the type of the cast
        if (IsNullable(from) && !IsNullable(target))
        {
            BoundExpr held = FromNullable(value, from.Elem, origin);
            if (from.Elem.Canon == target.Canon) return held;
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
        if (target.Kind == TypeKind.Enum && number) return new BoundConversion(TypeFacts.IntegerBits(TypeFacts.EnumUnderlying(target)!) == 32 ? BoundConversionKind.Integer : BoundConversionKind.Narrow, value, target, origin);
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
            if (from.Canon == held.Canon) inner = value;
            else if (IsFloat(held) && number) inner = new BoundConversion(BoundConversionKind.IntToFloat, value, held, origin);
            else if (held.Kind == TypeKind.Enum && number) inner = new BoundConversion(TypeFacts.IntegerBits(TypeFacts.EnumUnderlying(held)!) == 32 ? BoundConversionKind.Integer : BoundConversionKind.Narrow, value, held, origin);
            else inner = Widened(value, held, origin);
            if (inner == null) return null;
            return ToNullable(inner, target, origin);
        }
        if (target.Kind == TypeKind.Object && !IsReference(from)) return new BoundConversion(BoundConversionKind.Box, value, type, origin);
        // An object as a value of a narrower type, or of a type parameter: a reference, a string, a bool
        bool wide = IsReference(from) || from.Kind == TypeKind.TypeParam;
        if (wide && (IsReference(target) || target.Kind == TypeKind.TypeParam || target.Kind == TypeKind.Bool)) return new BoundConversion(BoundConversionKind.Cast, value, type, origin);
        return null;
    }

    // ---- Method groups ----

    // The type arguments of the generic type that declares a static member, as the use names them: those of the type the member is named on (`Box<int>.Count`),
    // or inside the type its own type parameters. Null when the type is not generic
    public static List<TypeSym>? OwnerArgs(Symbol s, TypeSym? on)
    {
        if (s.Owner == null || s.Owner.TypeParams.Count == 0) return null;
        if (on != null && on.Decl == s.Owner && on.Args != null) return on.Args;
        return s.Owner.SelfType().Args;
    }

    // Convert a method group to a delegate: a static method the program declares, as the function that calls it
    private Operand ConvertMethodGroup(Operand e, TypeSym del, Syntax at)
    {
        var group = BinderState.Methods(e.E);
        if (group == null)
        {
            Error("CS0428", "Cannot convert method group to non-delegate type", at);
            return e;
        }
        var cands = group.Cands;
        var named = group.Syntax;
        Symbol? found = _b.Overloads.FindMethodForDelegate(cands, del);
        List<TypeSym>? typeArgs = null;
        // A generic method with explicit type arguments, like Pick<int>
        var targs = found == null ? _b.Lookup.TypeArgsOf(named) : null;
        if (targs != null)
        {
            foreach (var m in cands)
            {
                if (m.TypeParams == null || m.TypeParams.Count != targs.Count || m.ParamCount != del.Args!.Count) continue;
                bool ok = true;
                for (int i = 0; i < m.ParamCount; i++)
                {
                    if (m.Params![i].Type.Subst(null, targs).Canon != del.Args[i].Canon) ok = false;
                }
                if (ok && (m.Type.Subst(null, targs).Canon == del.Ret!.Canon || del.Ret!.Kind == TypeKind.Void))
                {
                    found = m;
                    typeArgs = targs;
                    break;
                }
            }
        }
        if (found == null)
        {
            // Semantic: a method whose parameters take the delegate's by a reference conversion (the variance of a method group) is not mapped
            if (_b.Overloads.FindMethodForDelegateByVariance(cands, del) != null) _c.Refuse(Refusal.Syntax("MethodGroupVariance", Reason.Semantic), _b.File!, at);
            else Error("CS0123", "No overload for '" + cands[0].Name + "' matches delegate '" + del.Display() + "'", at);
            return e;
        }
        // TinySystem.Text methods are intrinsics and have no function value
        if (found.Builtin != "" && (found.Builtin.StartsWith("Runes.") || found.Builtin.StartsWith("Utf8Bytes.") || found.BuiltinOwner == "Utf8Bytes"))
            _c.Refuse(Refusal.Syntax("TextApiMethodGroup", Reason.Semantic), _b.File!, at);
        else if (found.Builtin != "") _c.Refuse(Refusal.Syntax("method group of a library method", Reason.Semantic), _b.File!, at);
        // Instance method values (bound closures) are not mapped
        else if (!found.IsStatic && found.Kind == SymKind.Method) _c.Refuse(Refusal.Syntax("InstanceMethodGroup", Reason.Semantic), _b.File!, at);
        _b.UseOfHost(named, found, null, 1);
        var origin = _b.Pos(at);
        BoundExpr? built = null;
        if (!IsFunction(del)) _b.Refuse("method group of type " + del.Name, at);
        else if (found.Kind != SymKind.Method || !found.IsStatic || found.Builtin != "" || found.Owner == null || found.Owner.IsRef) _b.Refuse("method group", at);
        else if (found.TypeParams != null && found.TypeParams.Count > 0 && typeArgs == null) _b.Refuse("method group of a generic method without type arguments", at);
        else built = new BoundMethodGroup(found, OwnerArgs(found, named is MemberAccessSyntax && group.Recv != null ? group.Recv.Type : null), typeArgs, del, origin);
        _b.NamesMethod(found, at);
        // The name of a method has its symbol from here on
        if (_b.Refusable) _b.RefuseDouble(at, del, null, typeArgs);
        if (built == null) built = new BoundBad(del, origin);
        return new Operand(built, del, null);
    }

    // ---- Text ----

    // The text of a value (BoundConversionKind): a string is its own text, and a value of another type is converted. what starts the reason when the type has no text here
    public BoundExpr Text(Operand operand, Syntax at, int origin, string what)
    {
        var value = Textual(operand, at, origin, what);
        if (value == null) return new BoundBad(TypeSym.StringType, origin);
        return TextFor(_c.Interner, value, origin, _b)!;
    }

    // The value of the operand when it has a text here (TextFor), and else null: refused, with what starting the reason
    public BoundExpr? Textual(Operand operand, Syntax at, int origin, string what)
    {
        var t = operand.Type;
        if (!IsPlain(t))
        {
            _b.Refuse(what + t.Name);
            return null;
        }
        var value = _b.Val(operand, at);
        if (value.Type.Canon != t.Canon)
        {
            _b.Refuse(what + value.Type.Name);
            return null;
        }
        if (HasText(value.Type)) return value;
        _b.Refuse(what + t.Name);
        return null;
    }

    // The text of a number or of an enum in a format (`{n:F2}`, `n.ToString("F2")`). The format is one the type has
    public BoundExpr Formatted(Operand operand, Syntax at, string format, int origin, string what)
    {
        var value = Formattable(operand, at, format, origin, what);
        if (value == null) return new BoundBad(TypeSym.StringType, origin);
        return new BoundFormat(value, format, TypeSym.StringType, origin);
    }

    // The value of the operand when it has a text in the format, and else null: refused, with what starting the reason
    public BoundExpr? Formattable(Operand operand, Syntax at, string format, int origin, string what)
    {
        var t = operand.Type;
        if (!IsPlain(t))
        {
            _b.Refuse(what + " of " + t.Name);
            return null;
        }
        var held = TypeFacts.UnwrapNullable(t);
        bool named = held.Kind == TypeKind.Enum && TypeFacts.EnumTypeRef(held) != null && (format == "G" || format == "g" || format == "F" || format == "f" || format == "D" || format == "d");
        if (!named && Builtins.NumberFormatSpec(t, format) == null)
        {
            _b.Refuse(what + " " + format + " of " + t.Name);
            return null;
        }
        var value = _b.Val(operand, at);
        if (value.Type.Canon == t.Canon) return value;
        _b.Refuse(what + " of " + value.Type.Name);
        return null;
    }

    /// <summary>値の文字列。文字列を持たない型の値なら null。temps は、値を 1 度だけ持つための temporary を作る。</summary>
    public static BoundExpr? TextFor(TypeTable types, BoundExpr value, int origin, TempSource temps)
    {
        var t = value.Type;
        var declared = ToStringOf(t);
        if (declared != null) return DeclaredText(value, declared, origin, temps);
        if (t.Kind == TypeKind.String) return value;
        // Its ToString(): the text of its bytes
        if (t.Kind == TypeKind.Utf8Bytes) return new BoundBuiltinCall(value, Builtins.Lookup(types, t, "ToString", false)![0], new List<BoundExpr>(), null, TypeSym.StringType, origin);
        BoundConversionKind kind;
        if (!TextConversion(t, out kind)) return null;
        return new BoundConversion(kind, value, TypeSym.StringType, origin);
    }

    /// <summary>型 t の値が文字列を持つか (TextFor が null を返さないか)。</summary>
    public static bool HasText(TypeSym t)
    {
        BoundConversionKind kind;
        return ToStringOf(t) != null || t.Kind == TypeKind.String || t.Kind == TypeKind.Utf8Bytes || TextConversion(t, out kind);
    }

    // The conversion that is the text of a value of t (a number, a bool, a char, a rune, an enum, a T?, an object), or false when t has none
    private static bool TextConversion(TypeSym t, out BoundConversionKind kind)
    {
        kind = BoundConversionKind.HeldToText;
        switch (t.Kind)
        {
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
            case TypeKind.Enum: kind = TypeFacts.EnumTypeRef(t) != null ? BoundConversionKind.EnumToText : BoundConversionKind.IntToText; break;
            case TypeKind.Nullable: kind = t.Elem.Kind == TypeKind.Enum && TypeFacts.EnumTypeRef(t.Elem) != null ? BoundConversionKind.EnumToText : BoundConversionKind.HeldToText; break;
            case TypeKind.Object:
            case TypeKind.TypeParam:
                kind = BoundConversionKind.HeldToText;
                break;
            default: return false;
        }
        return true;
    }

    // The text of a value whose type declares ToString(): what it returns, and the empty text when that is null.
    // The text of a struct is made on a copy (ToString cannot change the value it is the text of), and a null object has the empty text
    private static BoundExpr DeclaredText(BoundExpr value, Symbol method, int origin, TempSource temps)
    {
        BoundExpr empty = new BoundConst(ConstValue.OfString(""), TypeSym.StringType, origin);
        if (value.Type.IsValueType)
        {
            BoundExpr on = TypeFacts.IsMutableStruct(value.Type) && !BoundTypes.IsFresh(value) ? new BoundCopy(value, value.Type, origin) : value;
            return new BoundCoalesce(new BoundCall(on, method, new List<BoundExpr>(), null, null, TypeSym.StringType, origin), empty, TypeSym.StringType, origin);
        }
        var before = new List<BoundStat>();
        var held = temps.Temp(value, before);
        BoundExpr none = new BoundConst(new ConstValue(ConstKind.Null), value.Type, origin);
        BoundExpr text = new BoundConditional(new BoundBinary(BoundBinaryOp.RefNe, held, none, TypeSym.BoolType, origin), new BoundCall(held, method, new List<BoundExpr>(), null, null, TypeSym.StringType, origin), empty, TypeSym.StringType, origin);
        return new BoundSequence(before, new BoundCoalesce(text, empty, TypeSym.StringType, origin), TypeSym.StringType, origin);
    }

    // ---- The rows of the conversion and text tables the subset leaves out ----

    // An implicit conversion the binder made at at, from the type src to the type to (text: the value is written as text). One that puts a struct into
    // object / interface is left out (except, for a struct that overrides ToString, where the value is written as text), and so is one that puts a value type
    // other than int / float / bool (char, byte, enum, etc.) into object (except where the value is written as text)
    private void RefuseConversion(Syntax at, TypeSym src, TypeSym to, bool text)
    {
        _b.RefuseDouble(at, to, null, null);
        if (!Subset.IsReferenceTarget(to)) return;
        if (Subset.IsBoxedStruct(src))
        {
            if (!(!TypeFacts.IsNullableValueType(src) && TypeFacts.HasToStringOverride(src) && text)) _c.Refuse(Refusal.Syntax("StructBoxing", Reason.Runtime), _b.File!, at);
            return;
        }
        var u = TypeFacts.UnwrapNullable(src);
        if (!u.IsValueType || u.Kind == TypeKind.Int || u.Kind == TypeKind.Float || u.Kind == TypeKind.Bool) return;
        if (text) return;
        _c.Refuse(Refusal.Syntax("ValueBoxing(" + u.FullDisplay() + ")", Reason.Runtime), _b.File!, at);
    }

    /// <summary>cast n (n の値を型 to にする)。src は operand の変換前の型、implicitly は cast が暗黙の変換でもあるとき。</summary>
    public void RefuseCast(Syntax n, TypeSym src, TypeSym to, bool implicitly)
    {
        if (_b.CheckedOps && Subset.IsCheckedConversion(src, to)) _c.Refuse(Refusal.Syntax("CheckedOperation", Reason.Semantic), _b.File!, n);
        if (!implicitly && Subset.IsBoxedStruct(src) && Subset.IsReferenceTarget(to)) _c.Refuse(Refusal.Syntax("StructBoxing", Reason.Runtime), _b.File!, n);
        RefuseRefTypeTest(src, to, n, true);
    }

    /// <summary>`as` n: 型 src の値を型 to として試す。</summary>
    public void RefuseAs(Syntax n, TypeSym src, TypeSym to)
    {
        RefuseInterfaceTypeTest(src, to, n);
        RefuseRefTypeTest(src, to, n, false);
        _b.RefuseDouble(n, to, null, null);
    }

    /// <summary>text として書く値 e (operand of string +、Console.WriteLine の引数)。t は書いた値の型、boxed はそれを object か interface に変換したとき。
    /// ToString の無い struct は boxing で、text の無い型は断る。</summary>
    public void RefuseText(Syntax e, TypeSym t, bool boxed)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        var x = e;
        var u = TypeFacts.UnwrapNullable(t);
        // The text of a KeyValuePair (C# writes [key, value]) is not implemented
        if (u.Kind == TypeKind.KeyValuePair)
        {
            _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), _b.File!, x);
            return;
        }
        if (Subset.IsBoxedStruct(t) && (TypeFacts.IsNullableValueType(t) || !TypeFacts.HasToStringOverride(u)))
        {
            if (!boxed) _c.Refuse(Refusal.Syntax("StructBoxing", Reason.Runtime), _b.File!, x);
            return;
        }
        // Rune is only written as the value itself (Rune? is excluded)
        if (u.Kind == TypeKind.Rune && TypeFacts.IsNullableValueType(t)) _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), _b.File!, x);
        // Types that have no text (class / interface without ToString, collections, delegates)
        if ((u.Kind == TypeKind.Class || u.Kind == TypeKind.Interface) && u.Decl != null && !TypeFacts.HasToStringOverride(u)) _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), _b.File!, x);
        if (u.Kind == TypeKind.List || u.Kind == TypeKind.Dict || u.Kind == TypeKind.Array || u.Kind == TypeKind.HashSet || u.Kind == TypeKind.Queue || u.Kind == TypeKind.Delegate)
            _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), _b.File!, x);
    }

    /// <summary>型 input の値が interface の型 type か (pattern、as) を at で試す。class の値の interface は、その runtime の型が実装する interface の表で決まる。
    /// 表を持たない入力 (参照型でない) と、表が答えられない interface は断る。</summary>
    public void RefuseInterfaceTypeTest(TypeSym? input, TypeSym? type, Syntax at)
    {
        if (type == null || type.Kind != TypeKind.Interface) return;
        bool refInput = input != null && (input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Object || input.Kind == TypeKind.String
            || input.Kind == TypeKind.TypeParam && IsClassConstrained(input));
        bool generic = type.Decl != null && type.Decl.TypeParams.Count > 0;
        // Non-generic --ref interfaces have a separate name (tcs check and tcs c reject them, and the tcs VM decides by the type table; object-model §10.6)
        if (refInput && !generic && type.Decl != null && type.Decl.IsRef) _c.Refuse(Refusal.Syntax("RefInterfaceTypeTest(" + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), _b.File!, at);
        // Runtime: the list holds the closed interfaces of the program. A generic --ref interface is not in it, and .NET matches a variant interface also by
        // the interfaces its variance converts to (a C : I<string> is an I<object> for `interface I<out T>`), which the list does not hold
        else if (!refInput || type.Decl == null || generic && (type.Decl.IsRef || IsVariant(type.Decl))) _c.Refuse(Refusal.Syntax("InterfaceTypeTest", Reason.Runtime), _b.File!, at);
    }

    private bool IsVariant(TypeDeclSym t)
    {
        var typeParams = _c.DeclOf(t).TypeParams;
        if (typeParams == null) return false;
        foreach (var tp in typeParams)
        {
            if ((tp.Variance & (Mods.In | Mods.Out)) != 0) return true;
        }
        return false;
    }

    /// <summary>--ref の class への型の test と cast (cast では generic でない --ref の interface にも) を at で断る。値を実行の時に調べるもの (参照型か型引数の入力で、暗黙の変換が無い) だけ。
    /// generic な --ref の class は、どの出力でも runtime の型を持たない。generic でないものは tcs check と tcs c が断り、tcs VM は型の表で決める。</summary>
    public void RefuseRefTypeTest(TypeSym? input, TypeSym? type, Syntax at, bool cast)
    {
        if (input == null || type == null || type.Decl == null || !type.Decl.IsRef) return;
        bool generic = type.Decl.TypeParams.Count > 0;
        if (type.Kind != TypeKind.Class && !(cast && !generic && type.Kind == TypeKind.Interface)) return;
        bool runtime = input.Kind == TypeKind.Object || input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface
            || input.Kind == TypeKind.String || input.Kind == TypeKind.TypeParam;
        if (!runtime || input.Canon == type.Canon || Subset.ImplicitReference(input, type)) return;
        if (generic) _c.Refuse(Refusal.Syntax(cast ? "UnverifiableCast(" + type.FullDisplay() + ")" : "TypeTestWithoutRuntimeType", Reason.Runtime), _b.File!, at);
        else _c.Refuse(Refusal.Syntax((cast ? "RefCast(" : "RefTypeTest(") + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), _b.File!, at);
    }

    // Whether the type argument is constrained to reference types (`where T : class`), read off the declaration of the member or type being bound
    private bool IsClassConstrained(TypeSym tp)
    {
        List<TypeParamSyntax>? typeParams = null;
        List<ConstraintSyntax>? constraints = null;
        if (tp.IsMethodParam)
        {
            if (_b.Member != null && _c.DeclOf(_b.Member) is MethodSyntax method)
            {
                typeParams = method.TypeParams;
                constraints = method.Constraints;
            }
        }
        else if (_b.Type != null)
        {
            var written = _c.DeclOf(_b.Type);
            typeParams = written.TypeParams;
            constraints = written.Constraints;
        }
        if (typeParams == null || tp.Index >= typeParams.Count) return false;
        return (Constraints.Flags(typeParams, constraints, tp.Index) & 1) != 0;
    }
}
