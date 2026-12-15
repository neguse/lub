using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Constant folding: the value of a literal, and the value C# gives an operator or a conversion on constants. The value is what the binder decides with
// (a constant that fits a narrower type converts to it, the size of an array, the value of a const); the bound tree keeps the expression as it is written.
// Fold is the one entrance: which operations have a constant value, and what it is, is decided here from the operation and the types of its operands.
public static class Constants
{
    // The operations Fold takes besides the operators of C# (written as their text): the implicit and the explicit conversion of the operand to the type of the result
    public const string Implicit = "implicit";
    public const string Explicit = "explicit";

    /// <summary>単項の演算 op (演算子の text か Implicit、Explicit) を、型 xType の定数 x に施した値。型 type は演算の結果の型。定数でない、または C# が定数の値を与えない演算なら null。state は C# が報告すること (checked での overflow) を at に報告する。</summary>
    public static ConstValue? Fold(string op, ConstValue? x, TypeSym xType, TypeSym type, BinderState? state, Syntax? at)
    {
        if (x == null) return null;
        if (op == Implicit) return FoldConversion(x, xType, type);
        if (op == Explicit) return FoldCast(x, xType, type);
        if (op == "!") return type.Kind == TypeKind.Bool ? FoldNot(x) : null;
        // The operators of the numbers are those of the promoted type: one of another type (an enum, a `T?`) has no constant value
        if (!IsArithmetic(type)) return null;
        if (op == "~") return FoldComplement(x);
        if (op == "-" || op == "+") return FoldSign(state!, at!, op, x, type);
        return null;
    }

    /// <summary>二項の演算子 op を、型 xType の定数 x と型 yType の定数 y に施した値。型 type は演算の結果の型。定数でない、または C# が定数の値を与えない演算なら null。state は C# が報告すること (定数の 0 での除算、checked での overflow) を at に報告する。</summary>
    public static ConstValue? Fold(string op, ConstValue? x, TypeSym xType, ConstValue? y, TypeSym yType, TypeSym type, BinderState state, Syntax at)
    {
        if (x == null || y == null) return null;
        switch (op)
        {
            case "&&":
            case "||":
                return FoldLogical(op, x, y);
            // Equality of two values of one type: a bool, a string and an enum are equal by their values, and the numbers by the comparison of the promoted type
            case "==":
            case "!=":
                if (xType.Kind == TypeKind.Bool && yType.Kind == TypeKind.Bool || xType.Kind == TypeKind.String && yType.Kind == TypeKind.String
                    || xType.Kind == TypeKind.Enum && xType.Canon == yType.Canon) return FoldEqual(op, x, y);
                return IsArithmetic(xType) && xType.Canon == yType.Canon ? FoldCompare(op, x, y) : null;
            case "<":
            case ">":
            case "<=":
            case ">=":
                return IsArithmetic(xType) && xType.Canon == yType.Canon ? FoldCompare(op, x, y) : null;
            case "+":
                if (type.Kind == TypeKind.String) return FoldConcat(x, y);
                break;
        }
        // An arithmetic, bitwise or shift operator of the promoted type, whose operands are of that type (the count of a shift is an int)
        if (!IsArithmetic(type) || xType.Canon != type.Canon) return null;
        if (op == "<<" || op == ">>" ? yType.Kind != TypeKind.Int : yType.Canon != type.Canon) return null;
        return type.Kind == TypeKind.Float ? FoldFloat(op, x, y) : FoldInt(state, at, op, x, y, type);
    }

    // The types the operators of numbers work in (the promoted types)
    private static bool IsArithmetic(TypeSym t)
    {
        return t.Kind == TypeKind.Int || t.Kind == TypeKind.UInt || t.Kind == TypeKind.Float || t.Kind == TypeKind.Long || t.Kind == TypeKind.Double;
    }

    private static ConstValue? FoldConversion(ConstValue v, TypeSym from, TypeSym to)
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

    // The value of an explicit conversion of a constant between numbers and enums: the same integer (an enum wraps it into the range of its type),
    // an int as a float, and an int in 0..255 as a char. A double constant is carried as a float, so as a float it is the same value. Any other has no constant value
    private static ConstValue? FoldCast(ConstValue v, TypeSym from, TypeSym to)
    {
        if (!(from.IsNumeric && to.IsNumeric || from.Kind == TypeKind.Enum && to.IsIntegral || from.IsIntegral && to.Kind == TypeKind.Enum || from.Kind == TypeKind.Enum && to.Kind == TypeKind.Enum)) return null;
        // A float as an integer goes toward zero at run time: it has no constant value here
        if (from.Kind == TypeKind.Float && to.IsIntegral) return null;
        if (from.IsIntegral && to.Kind == TypeKind.Float) return v.Kind == ConstKind.Int ? ConstValue.OfFloat(IntToFloat(v.I)) : null;
        if (to.Kind == TypeKind.Char && from.Kind != TypeKind.Byte) return v.Kind == ConstKind.Int && v.I >= 0 && v.I <= 255 ? v : null;
        if (v.Kind == ConstKind.Int) return to.Kind == TypeKind.Enum ? EnumConst(v, to) : v;
        if (from.Kind == TypeKind.Double && to.Kind == TypeKind.Float && v.Kind == ConstKind.Float) return v;
        return null;
    }

    private static float IntToFloat(int i) => i;

    // An integer constant converted to an enum: wraps the value into the range of the underlying type (C#'s unchecked conversion; a value in range is unchanged)
    private static ConstValue EnumConst(ConstValue v, TypeSym to)
    {
        var b = TypeFacts.EnumUnderlying(to);
        if (b == null) return v;
        int wrapped = TypeFacts.WrapInteger(b, v.I);
        return wrapped == v.I ? v : ConstValue.OfInt(wrapped);
    }

    public static ConstValue? DefaultConst(TypeSym t)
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

    // The value and the type of an integer literal. exactMin: the literal is 2147483648, which is int.MinValue when it is the operand of unary -
    public static ConstValue IntLiteral(BinderState b, IntLiteralSyntax e, out TypeSym type, out bool exactMin)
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
        exactMin = false;
        if (hex || bin)
        {
            int bits = 0;
            int bitsPer = hex ? 4 : 1;
            for (int i = 2; i < n; i++)
            {
                int d = hex ? Lexer.HexValue(u[i]) : u[i] - '0';
                if (d < 0 || !hex && d > 1)
                {
                    b.Error("CS1013", "Invalid number", e);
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
                    b.Error("CS1013", "Invalid number", e);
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
            // Runtime: integers are i32
            b.Out.Refuse(Refusal.Syntax("integer literal out of the int / uint range", Reason.Runtime), b.File!, e);
        }
        type = unsigned || big ? TypeSym.UIntType : TypeSym.IntType;
        // An L literal is long (in overload resolution, as in .NET, it does not match int overloads)
        if (isLong && !overflow) type = TypeSym.LongType;
        return ConstValue.OfInt(value);
    }

    public static ConstValue FloatLiteral(BinderState b, FloatLiteralSyntax e)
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
            // Runtime: numbers are i32 and f32
            if (last == 'm' || last == 'M') b.Out.Refuse(Refusal.Syntax("DecimalLiteral", Reason.Runtime), b.File!, e);
            else b.Out.Refuse(Refusal.Syntax("DoubleLiteral (write a float literal with the f suffix)", Reason.Runtime), b.File!, e);
        }
        float v = 0f;
        if (!float.TryParse(digits, out v)) b.Error("CS1013", "Invalid number", e);
        // Parsing rounds a value too large for float to infinity; one too small rounds to 0, which C# accepts
        else if ((last == 'f' || last == 'F') && v > float.MaxValue) b.Error("CS0594", "Floating-point constant is outside the range of type 'float'", e);
        return ConstValue.OfFloat(v);
    }

    // The value of an int operator on two constants (null when either is not one, or the operation has no value). type is the type of the operation
    private static ConstValue? FoldInt(BinderState state, Syntax e, string op, ConstValue x, ConstValue y, TypeSym type)
    {
        if (x.Kind != ConstKind.Int || y.Kind != ConstKind.Int) return null;
        int a = x.I;
        int b = y.I;
        int r = 0;
        bool overflow = false;
        switch (op)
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
                    state.Error("CS0020", "Division by constant zero", e);
                    return null;
                }
                if (a == -2147483647 - 1 && b == -1)
                {
                    if (!state.Unchecked && type.Kind == TypeKind.Int) state.Error("CS0220", "The operation overflows at compile time in checked mode", e);
                    return null;
                }
                r = a / b;
                break;
            case "%":
                if (b == 0)
                {
                    state.Error("CS0020", "Division by constant zero", e);
                    return null;
                }
                if (b == -1) r = 0;
                else r = a % b;
                break;
            case "&": r = a & b; break;
            case "|": r = a | b; break;
            case "^": r = a ^ b; break;
            case "<<": r = a << (b & 31); break;
            case ">>": r = a >> (b & 31); break;
            default: return null;
        }
        // Overflow in an int constant expression is a compile error (uint etc. just fold to the value mapped to 32 bits)
        if (overflow && !state.Unchecked && type.Kind == TypeKind.Int)
            state.Error("CS0220", "The operation overflows at compile time in checked mode", e);
        return ConstValue.OfInt(r);
    }

    private static ConstValue? FoldFloat(string op, ConstValue x, ConstValue y)
    {
        if (x.Kind != ConstKind.Float || y.Kind != ConstKind.Float) return null;
        float a = x.F;
        float b = y.F;
        float r;
        switch (op)
        {
            case "+": r = a + b; break;
            case "-": r = a - b; break;
            case "*": r = a * b; break;
            case "/": r = a / b; break;
            default: return null;
        }
        return ConstValue.OfFloat(r);
    }

    // The value of `!` on a constant
    private static ConstValue? FoldNot(ConstValue a)
    {
        if (a.Kind != ConstKind.Bool) return null;
        return ConstValue.OfBool(!a.B);
    }

    // The value of unary `-` or `+` (op) on a constant of the promoted type. Negating the least int is an overflow where checked
    private static ConstValue FoldSign(BinderState state, Syntax e, string op, ConstValue a, TypeSym type)
    {
        bool negate = op == "-";
        if (type.Kind == TypeKind.Float) return ConstValue.OfFloat(negate ? -a.F : a.F);
        int v = a.I;
        if (negate && v == -2147483647 - 1 && type.Kind == TypeKind.Int && !state.Unchecked)
            state.Error("CS0220", "The operation overflows at compile time in checked mode", e);
        return ConstValue.OfInt(negate ? unchecked(-v) : v);
    }

    // The value of `~` on a constant
    private static ConstValue FoldComplement(ConstValue a)
    {
        return ConstValue.OfInt(~a.I);
    }

    // The value of `&&` or `||` on two bool constants
    private static ConstValue? FoldLogical(string op, ConstValue a, ConstValue b)
    {
        if (a.Kind != ConstKind.Bool || b.Kind != ConstKind.Bool) return null;
        return ConstValue.OfBool(op == "&&" ? a.B && b.B : a.B || b.B);
    }

    // The value of `+` on two string constants
    private static ConstValue? FoldConcat(ConstValue a, ConstValue b)
    {
        if (a.Kind != ConstKind.String || b.Kind != ConstKind.String) return null;
        return ConstValue.OfString(a.S + b.S);
    }

    // The value of `==` or `!=` on two constants of the same type that is bool, string or an enum
    private static ConstValue FoldEqual(string op, ConstValue a, ConstValue b)
    {
        bool eq = a.Kind == ConstKind.Bool ? a.B == b.B : a.Kind == ConstKind.Int ? a.I == b.I : a.S == b.S;
        return ConstValue.OfBool(op == "==" ? eq : !eq);
    }

    private static ConstValue? FoldCompare(string op, ConstValue a, ConstValue b)
    {
        bool r;
        if (a.Kind == ConstKind.Int && b.Kind == ConstKind.Int)
        {
            switch (op)
            {
                case "<": r = a.I < b.I; break;
                case ">": r = a.I > b.I; break;
                case "<=": r = a.I <= b.I; break;
                case ">=": r = a.I >= b.I; break;
                case "==": r = a.I == b.I; break;
                case "!=": r = a.I != b.I; break;
                default: return null;
            }
        }
        else if (a.Kind == ConstKind.Float && b.Kind == ConstKind.Float)
        {
            switch (op)
            {
                case "<": r = a.F < b.F; break;
                case ">": r = a.F > b.F; break;
                case "<=": r = a.F <= b.F; break;
                case ">=": r = a.F >= b.F; break;
                case "==": r = a.F == b.F; break;
                case "!=": r = a.F != b.F; break;
                default: return null;
            }
        }
        else return null;
        return ConstValue.OfBool(r);
    }

    // Whether a format of a number is one the runtime gives the same text as .NET for (String.FormatFloat / String.FormatInt). Precision is up to 9 digits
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

    public static bool IsMalformedFormatSpecifier(string format)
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
}
