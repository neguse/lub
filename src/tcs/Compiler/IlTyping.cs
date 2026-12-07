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
