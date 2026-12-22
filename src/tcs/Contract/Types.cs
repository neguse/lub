using Shapes;

namespace Il;

static class Types
{
    // The first types of every program, in the order of Plain.
    public static readonly TypeId None = new TypeId(0);
    public static readonly TypeId Bool = new TypeId(1);
    public static readonly TypeId Byte = new TypeId(2);
    public static readonly TypeId Int = new TypeId(3);
    public static readonly TypeId Long = new TypeId(4);
    public static readonly TypeId Float = new TypeId(5);
    public static readonly TypeId Double = new TypeId(6);
    public static readonly TypeId String = new TypeId(7);

    // The type of an expression, from the expression alone.
    public static TypeId Of(Expression e) => e switch
    {
        IntLiteral or LoadCount or EnumNumber => Int,
        LongLiteral => Long,
        FloatLiteral => Float,
        DoubleLiteral => Double,
        BoolLiteral or Compare or Equal or Not or And or Or or IsCase => Bool,
        StringLiteral or NewString => String,
        EnumLiteral x => x.Type,
        LoadLocal x => x.Type,
        LoadStatic x => x.Type,
        LoadField x => x.Type,
        LoadPart x => x.Type,
        LoadItem x => x.Type,
        LoadCase x => x.Type,
        Arithmetic x => OfNumber(x.Number),
        Negate x => OfNumber(x.Number),
        Convert x => OfNumber(x.To),
        Conditional x => Of(x.Then),
        NewValue x => x.Type,
        NewCase x => x.Type,
        NewObject x => x.Type,
        NewList x => x.Type,
        NewFilled x => x.Type,
        NewFunc x => x.Type,
        AsInterface x => x.Type,
        Call x => x.Type,
        CallExternal x => x.Type,
        CallInterface x => x.Type,
        CallFunc x => x.Type,
        Sequence x => Of(x.Then),
    };

    public static TypeId OfNumber(NumberKind number) => number switch
    {
        NumberKind.Byte => Byte,
        NumberKind.Int => Int,
        NumberKind.Long => Long,
        NumberKind.Float => Float,
        NumberKind.Double => Double,
    };
}
