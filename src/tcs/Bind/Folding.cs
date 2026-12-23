using Shapes;
using Syntax;

namespace Bind;

// Calculating with constants, by the rules of C#: what overflows or is divided by zero is an error, and only that.
static class Folding
{
    // Both sides are of the kind already. A shift has an int on its right.
    public static Folded Calculate(ArithmeticOperator by, Constant left, Constant right)
    {
        if (left is int a && right is int b) return Ints(by, a, b);
        if (left is long c && right is long d) return Longs(by, c, d);
        if (left is long e && right is int f) return ShiftLong(by, e, f);
        if (left is float g && right is float h) return Floats(by, g, h);
        if (left is double i && right is double j) return Doubles(by, i, j);
        throw new Exception("two constants that are not of one kind of number");
    }

    static readonly NoFold TooLarge = new NoFold("the result does not fit into its kind of number");
    static readonly NoFold ByZero = new NoFold("a division by zero");

    static Folded Fit(long value) => value >= int.MinValue && value <= int.MaxValue ? Of((int)value) : TooLarge;

    static Folded Of(Constant value) => value;

    static Folded Ints(ArithmeticOperator by, int a, int b) => by switch
    {
        ArithmeticOperator.Add => Fit((long)a + b),
        ArithmeticOperator.Subtract => Fit((long)a - b),
        ArithmeticOperator.Multiply => Fit((long)a * b),
        ArithmeticOperator.Divide => b == 0 ? ByZero : Fit((long)a / b),
        ArithmeticOperator.Remainder => b == 0 ? ByZero : b == -1 && a == int.MinValue ? TooLarge : Of(a % b),
        ArithmeticOperator.And => Of(a & b),
        ArithmeticOperator.Or => Of(a | b),
        ArithmeticOperator.Xor => Of(a ^ b),
        ArithmeticOperator.ShiftLeft => Of(a << b),
        ArithmeticOperator.ShiftRight => Of(a >> b),
        ArithmeticOperator.ShiftRightUnsigned => Of(a >>> b),
    };

    static Folded Longs(ArithmeticOperator by, long a, long b) => by switch
    {
        ArithmeticOperator.Add => ((a ^ (a + b)) & (b ^ (a + b))) < 0 ? TooLarge : Of(a + b),
        ArithmeticOperator.Subtract => ((a ^ b) & (a ^ (a - b))) < 0 ? TooLarge : Of(a - b),
        ArithmeticOperator.Multiply => IsProductTooLarge(a, b) ? TooLarge : Of(a * b),
        ArithmeticOperator.Divide => b == 0 ? ByZero : b == -1 && a == long.MinValue ? TooLarge : Of(a / b),
        ArithmeticOperator.Remainder => b == 0 ? ByZero : b == -1 && a == long.MinValue ? TooLarge : Of(a % b),
        ArithmeticOperator.And => Of(a & b),
        ArithmeticOperator.Or => Of(a | b),
        ArithmeticOperator.Xor => Of(a ^ b),
        ArithmeticOperator.ShiftLeft or ArithmeticOperator.ShiftRight or ArithmeticOperator.ShiftRightUnsigned => throw new Exception("a shift by a long"),
    };

    static bool IsProductTooLarge(long a, long b)
    {
        if (a == 0 || b == 0) return false;
        if (a == -1) return b == long.MinValue;
        if (b == -1) return a == long.MinValue;
        return a * b / b != a;
    }

    static Folded ShiftLong(ArithmeticOperator by, long a, int b) => by switch
    {
        ArithmeticOperator.ShiftLeft => Of(a << b),
        ArithmeticOperator.ShiftRight => Of(a >> b),
        ArithmeticOperator.ShiftRightUnsigned => Of(a >>> b),
        _ => throw new Exception("a long and an int that are not one kind yet"),
    };

    static Folded Floats(ArithmeticOperator by, float a, float b) => by switch
    {
        ArithmeticOperator.Add => Of(a + b),
        ArithmeticOperator.Subtract => Of(a - b),
        ArithmeticOperator.Multiply => Of(a * b),
        ArithmeticOperator.Divide => Of(a / b),
        ArithmeticOperator.Remainder => Of(a % b),
        _ => throw new Exception("the bits of a number that is not whole"),
    };

    static Folded Doubles(ArithmeticOperator by, double a, double b) => by switch
    {
        ArithmeticOperator.Add => Of(a + b),
        ArithmeticOperator.Subtract => Of(a - b),
        ArithmeticOperator.Multiply => Of(a * b),
        ArithmeticOperator.Divide => Of(a / b),
        ArithmeticOperator.Remainder => Of(a % b),
        _ => throw new Exception("the bits of a number that is not whole"),
    };

    public static Folded Negate(Constant value) => value switch
    {
        int x => x == int.MinValue ? TooLarge : Of(-x),
        long x => x == long.MinValue ? TooLarge : Of(-x),
        float x => Of(-x),
        double x => Of(-x),
        _ => throw new Exception("a minus in front of what is no number"),
    };

    // Two constants of one kind of number, or the numbers of two names of an enum.
    public static bool Compare(Relation by, Constant left, Constant right)
    {
        if (left is int a && right is int b) return IsSo(by, a < b, a == b, a > b);
        if (left is long c && right is long d) return IsSo(by, c < d, c == d, c > d);
        if (left is float e && right is float f) return IsSo(by, e < f, e == f, e > f);
        if (left is double g && right is double h) return IsSo(by, g < h, g == h, g > h);
        throw new Exception("constants of two kinds are compared");
    }

    // None of the three holds when one side is not a number.
    static bool IsSo(Relation by, bool isLess, bool isEqual, bool isGreater) => by switch
    {
        Relation.Equal => isEqual,
        Relation.Unequal => !isEqual,
        Relation.Less => isLess,
        Relation.LessOrEqual => isLess || isEqual,
        Relation.Greater => isGreater,
        Relation.GreaterOrEqual => isGreater || isEqual,
    };

    public static ArithmeticOperator? ArithmeticOf(BinaryOperator by) => by switch
    {
        BinaryOperator.Add => ArithmeticOperator.Add,
        BinaryOperator.Subtract => ArithmeticOperator.Subtract,
        BinaryOperator.Multiply => ArithmeticOperator.Multiply,
        BinaryOperator.Divide => ArithmeticOperator.Divide,
        BinaryOperator.Remainder => ArithmeticOperator.Remainder,
        BinaryOperator.And => ArithmeticOperator.And,
        BinaryOperator.Or => ArithmeticOperator.Or,
        BinaryOperator.Xor => ArithmeticOperator.Xor,
        BinaryOperator.ShiftLeft => ArithmeticOperator.ShiftLeft,
        BinaryOperator.ShiftRight => ArithmeticOperator.ShiftRight,
        BinaryOperator.ShiftRightUnsigned => ArithmeticOperator.ShiftRightUnsigned,
        _ => null,
    };

    public static Relation? RelationOf(BinaryOperator by) => by switch
    {
        BinaryOperator.Equal => Relation.Equal,
        BinaryOperator.Unequal => Relation.Unequal,
        BinaryOperator.Less => Relation.Less,
        BinaryOperator.LessOrEqual => Relation.LessOrEqual,
        BinaryOperator.Greater => Relation.Greater,
        BinaryOperator.GreaterOrEqual => Relation.GreaterOrEqual,
        _ => null,
    };
}

union Folded(Constant, NoFold);
record struct NoFold(string Why);
