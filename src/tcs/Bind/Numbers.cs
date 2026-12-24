using Il;
using Shapes;

namespace Bind;

// The kinds of numbers, and constants of them.
static class Numbers
{
    public static NumberKind? KindOf(TypeId type) => type.Number switch
    {
        2 => NumberKind.Byte,
        3 => NumberKind.Int,
        4 => NumberKind.Long,
        5 => NumberKind.Float,
        6 => NumberKind.Double,
        _ => null,
    };

    public static bool IsWhole(NumberKind kind) => kind < NumberKind.Float;

    // What both sides become before they are calculated: the wider kind, and at least int.
    public static NumberKind Common(NumberKind left, NumberKind right)
    {
        var wider = left > right ? left : right;
        return wider > NumberKind.Int ? wider : NumberKind.Int;
    }

    // The constant as another kind. The value is one of the kinds of numbers; it is cut off as a cast does, so ask Fits first.
    public static Constant Change(Constant value, NumberKind to) => value switch
    {
        int x => to switch
        {
            NumberKind.Byte => Of((int)(byte)x),
            NumberKind.Int => Of(x),
            NumberKind.Long => Of((long)x),
            NumberKind.Float => Of((float)x),
            NumberKind.Double => Of((double)x),
        },
        long x => to switch
        {
            NumberKind.Byte => Of((int)(byte)x),
            NumberKind.Int => Of((int)x),
            NumberKind.Long => Of(x),
            NumberKind.Float => Of((float)x),
            NumberKind.Double => Of((double)x),
        },
        float x => to switch
        {
            NumberKind.Byte => Of((int)(byte)x),
            NumberKind.Int => Of((int)x),
            NumberKind.Long => Of((long)x),
            NumberKind.Float => Of(x),
            NumberKind.Double => Of((double)x),
        },
        double x => to switch
        {
            NumberKind.Byte => Of((int)(byte)x),
            NumberKind.Int => Of((int)x),
            NumberKind.Long => Of((long)x),
            NumberKind.Float => Of((float)x),
            NumberKind.Double => Of(x),
        },
        _ => value,
    };

    // Arms of several kinds of numbers would all become the widest one.
    static Constant Of(Constant value) => value;

    // Whether the constant is in the range of the kind, as C# asks before it casts a constant.
    public static bool Fits(Constant value, NumberKind to)
    {
        if (!IsWhole(to)) return true;
        return value switch
        {
            int x => FitsWhole(x, to),
            long x => FitsWhole(x, to),
            float x => FitsReal(x, to),
            double x => FitsReal(x, to),
            _ => false,
        };
    }

    static bool FitsWhole(long value, NumberKind to) => to switch
    {
        NumberKind.Byte => value >= 0 && value <= 255,
        NumberKind.Int => value >= int.MinValue && value <= int.MaxValue,
        _ => true,
    };

    // What stands behind the point is cut off, so the ends are one further out.
    static bool FitsReal(double value, NumberKind to) => to switch
    {
        NumberKind.Byte => value > -1.0 && value < 256.0,
        NumberKind.Int => value > -2147483649.0 && value < 2147483648.0,
        _ => value >= -9223372036854775808.0 && value < 9223372036854775808.0,
    };

    public static Expression Literal(Constant value, TypeId type) => value switch
    {
        bool x => new BoolLiteral(x),
        int x => type == Types.Byte ? new Convert(NumberKind.Int, NumberKind.Byte, new IntLiteral(x)) : new IntLiteral(x),
        long x => new LongLiteral(x),
        float x => new FloatLiteral(x),
        double x => new DoubleLiteral(x),
        string x => new StringLiteral(x),
        EnumConstant x => new EnumLiteral(x.Number, x.Type),
    };
}
