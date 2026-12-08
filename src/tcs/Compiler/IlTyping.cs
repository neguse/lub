using System.Collections.Generic;
namespace Tcs;

// Expressions the builder puts together itself, with the type that follows from their operands.
// The type is null when an operand has none
public static class IlTyping
{
    public static IlExpr Paren(IlExpr e, IlPos? origin)
    {
        return new IlParen(e, e.Ty, origin);
    }

    public static IlExpr Bin(IlBinOp op, IlExpr l, IlExpr r, IlPos? origin)
    {
        return new IlBin(op, l, r, BinType(op, l.Ty, r.Ty), origin);
    }

    public static IlExpr Un(IlUnOp op, IlExpr e, IlPos? origin)
    {
        return new IlUn(op, e, UnType(op, e.Ty), origin);
    }

    // `type` is the type that is wrapped: the value is a `type?`
    public static IlExpr NullableWrap(IlExpr e, IlType type, IlPos? origin)
    {
        return new IlNullableWrap(e, type, IlType.Of1(IlTypeKind.Nullable, type.Text + "?", type), origin);
    }

    public static IlExpr NullableHasValue(IlExpr e, IlPos? origin)
    {
        return new IlNullableHasValue(e, IlType.Bool, origin);
    }

    public static IlExpr NullableValue(IlExpr e, IlPos? origin)
    {
        return new IlNullableValue(e, Underlying(e.Ty), origin);
    }

    public static IlExpr NullableGetOrDefault(IlExpr e, IlExpr fallback, IlPos? origin)
    {
        return new IlNullableGetOrDefault(e, fallback, fallback.Ty ?? Underlying(e.Ty), origin);
    }

    public static IlExpr IsType(IlExpr e, string typeRef, bool isInterface, IlPos? origin)
    {
        return new IlIsType(e, typeRef, isInterface, IlType.Bool, origin);
    }

    public static IlExpr RefCast(IlExpr value, IlType target, IlPos? origin)
    {
        return new IlRefCast(value, target, target, origin);
    }

    public static IlExpr NumericConvert(IlExpr value, IlType target, bool unbox, IlPos? origin)
    {
        return new IlNumericConvert(value, target, unbox, target, origin);
    }

    // The value of an IIFE is the value its statements return. When the statements are straight-line and end with the only return,
    // the type is that of the returned value, and straight-line statements with no return have no value (void).
    // With a branch or a loop there can be another return of another type, so the type is not decided here
    public static IlIife Iife(List<IlStat> stats, IlPos? origin)
    {
        return new IlIife(stats, StraightLineReturnType(stats), origin);
    }

    private static IlType? StraightLineReturnType(List<IlStat> stats)
    {
        if (stats.Count == 0) return null;
        for (int i = 0; i < stats.Count - 1; i++)
        {
            var s = stats[i];
            if (!(s is IlLocal || s is IlAssign || s is IlCallStat || s is IlMultiAssign)) return null;
        }
        var last = stats[stats.Count - 1];
        if (last is IlReturn ret) return ret.Value != null ? ret.Value.Ty : IlType.Void;
        if (last is IlLocal || last is IlAssign || last is IlCallStat || last is IlMultiAssign) return IlType.Void;
        return null;
    }

    public static IlExpr Ternary(IlExpr cond, IlExpr whenTrue, IlExpr whenFalse, IlPos? origin)
    {
        IlType? type = null;
        if (whenTrue.Ty != null && whenFalse.Ty != null && whenTrue.Ty.Text == whenFalse.Ty.Text) type = whenTrue.Ty;
        // null takes the type of the other arm
        else if (IlLiterals.IsNull(whenFalse)) type = whenTrue.Ty;
        else if (IlLiterals.IsNull(whenTrue)) type = whenFalse.Ty;
        return new IlTernary(cond, whenTrue, whenFalse, type, origin);
    }

    public static IlExpr Index(IlExpr recv, IlExpr index, bool plusOne, bool isUnchecked, IlPos? origin)
    {
        return new IlIndex(recv, index, plusOne, isUnchecked, ElementType(recv.Ty), origin);
    }

    // The type of `recv[i]` for the collections whose element type is in their type
    private static IlType? ElementType(IlType? recv)
    {
        if (recv == null) return null;
        if (recv.Kind == IlTypeKind.Nullable) return ElementType(recv.Elem);
        if (recv.Kind == IlTypeKind.Array || recv.Kind == IlTypeKind.List) return recv.Elem;
        if (recv.Kind == IlTypeKind.Dict) return recv.Args[1];
        return null;
    }

    // A lifted comparison is a bool. The other lifted operators give a `T?`, which is decided here when both operands are the same `T?`
    public static IlExpr LiftedBin(IlLiftedOp op, IlExpr l, IlExpr r, IlPos? origin)
    {
        IlType? type = null;
        switch (op)
        {
            case IlLiftedOp.Eq:
            case IlLiftedOp.Ne:
            case IlLiftedOp.Lt:
            case IlLiftedOp.Le:
            case IlLiftedOp.Gt:
            case IlLiftedOp.Ge:
                type = IlType.Bool;
                break;
            case IlLiftedOp.DivFloat:
            case IlLiftedOp.RemFloat:
                type = NullableFloat;
                break;
            default:
                if (l.Ty != null && r.Ty != null && l.Ty.Kind == IlTypeKind.Nullable && l.Ty.Text == r.Ty.Text) type = l.Ty;
                break;
        }
        return new IlLiftedBin(op, l, r, type, origin);
    }

    public static IlExpr LiftedUn(IlUnOp op, IlExpr e, IlPos? origin)
    {
        IlType? type = null;
        if (op == IlUnOp.ToFloat) type = NullableFloat;
        else if (e.Ty != null && e.Ty.Kind == IlTypeKind.Nullable) type = e.Ty;
        return new IlLiftedUn(op, e, type, origin);
    }

    private static readonly IlType NullableFloat = IlType.Of1(IlTypeKind.Nullable, "float?", IlType.Float);

    // The T of a `T?`
    private static IlType? Underlying(IlType? nullable)
    {
        if (nullable == null || nullable.Kind != IlTypeKind.Nullable) return null;
        return nullable.Elem;
    }

    private static IlType? BinType(IlBinOp op, IlType? l, IlType? r)
    {
        switch (op)
        {
            case IlBinOp.Eq:
            case IlBinOp.Ne:
            case IlBinOp.Lt:
            case IlBinOp.Le:
            case IlBinOp.Gt:
            case IlBinOp.Ge:
            case IlBinOp.And:
                return IlType.Bool;
            case IlBinOp.Concat:
                return IlType.String;
            // Or on bool is the short-circuit or. On reference operands it is the null coalescing, whose value is one of the operands:
            // `s Or ""` (a null operand of a concatenation made "") is a string
            case IlBinOp.Or:
                if (l != null && l.Kind == IlTypeKind.Bool) return IlType.Bool;
                if (r != null && r.Kind == IlTypeKind.String && (l == null || IsString(l))) return IlType.String;
                return null;
            case IlBinOp.DivNum:
            case IlBinOp.RemNum:
                return IlType.Float;
            case IlBinOp.AddNum:
            case IlBinOp.Sub:
            case IlBinOp.Mul:
                if (l == null || r == null) return null;
                if (l.Kind == IlTypeKind.Float || r.Kind == IlTypeKind.Float) return IlType.Float;
                if (IsInteger(l) && IsInteger(r)) return IlType.Int;
                return null;
            case IlBinOp.BitAnd:
            case IlBinOp.BitOr:
            case IlBinOp.BitXor:
                if (l == null || r == null) return null;
                if (l.Kind == IlTypeKind.Bool && r.Kind == IlTypeKind.Bool) return IlType.Bool;
                if (IsInteger(l) && IsInteger(r)) return IlType.Int;
                return null;
            case IlBinOp.Shl:
            case IlBinOp.Shr:
                return IlType.Int;
        }
        return null;
    }

    private static IlType? UnType(IlUnOp op, IlType? e)
    {
        switch (op)
        {
            case IlUnOp.Not: return IlType.Bool;
            case IlUnOp.ToFloat: return IlType.Float;
            case IlUnOp.Neg:
                if (e == null) return null;
                if (e.Kind == IlTypeKind.Float) return IlType.Float;
                return IsInteger(e) ? IlType.Int : null;
            case IlUnOp.BitNot:
                return e != null && IsInteger(e) ? IlType.Int : null;
        }
        return null;
    }

    private static bool IsString(IlType t)
    {
        if (t.Kind == IlTypeKind.Nullable) return t.Elem.Kind == IlTypeKind.String;
        return t.Kind == IlTypeKind.String;
    }

    // A type whose value is an i32
    private static bool IsInteger(IlType t)
    {
        switch (t.Kind)
        {
            case IlTypeKind.Int:
            case IlTypeKind.Char:
            case IlTypeKind.Byte:
            case IlTypeKind.UInt:
            case IlTypeKind.Short:
            case IlTypeKind.Enum:
                return true;
        }
        return false;
    }
}
