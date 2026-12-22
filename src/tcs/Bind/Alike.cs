using Il;
using Shapes;

namespace Bind;

// Whether two answers say the same. A List is an object, so == would only tell whether both are the same one.
static class Alike
{
    public static bool All<T>(List<T> ones, List<T> others, Func<T, T, bool> isAlike)
    {
        if (ones.Count != others.Count) return false;
        for (var i = 0; i < ones.Count; i++)
            if (!isAlike(ones[i], others[i])) return false;
        return true;
    }

    public static bool Types(List<TypeId> ones, List<TypeId> others) => All(ones, others, (one, other) => one == other);
    public static bool Statics(List<StaticNumber> ones, List<StaticNumber> others) => All(ones, others, (one, other) => one == other);
    public static bool Homes(List<TypeNumber> ones, List<TypeNumber> others) => All(ones, others, (one, other) => one == other);

    public static bool Names(List<string> ones, List<string> others) => All(ones, others, (one, other) => one == other);

    public static bool Meanings(TypeByName one, TypeByName other) => (one, other) switch
    {
        (TypeNumber a, TypeNumber b) => a == b,
        (NoType, NoType) => true,
        (UnclearType a, UnclearType b) => a == b,
        _ => false,
    };

    public static bool Heads(TypeHead? one, TypeHead? other)
    {
        if (one is not { } a) return other == null;
        return other is { } b && a.Kind == b.Kind && a.IsStatic == b.IsStatic && a.IsLibrary == b.IsLibrary && a.IsInternal == b.IsInternal
            && a.IsForInitial == b.IsForInitial && a.Self == b.Self && Types(a.Variables, b.Variables);
    }

    public static bool Contents(Content? one, Content? other)
    {
        if (one is not { } a) return other == null;
        return other is { } b && IsContent(a, b);
    }

    static bool IsContent(Content one, Content other) => (one, other) switch
    {
        (ClassContent a, ClassContent b) => a.Numbers == b.Numbers && All(a.Fields, b.Fields, (x, y) => x == y),
        (ValueContent a, ValueContent b) => a.HasOperators == b.HasOperators && All(a.Parts, b.Parts, (x, y) => x == y),
        (UnionContent a, UnionContent b) => Types(a.Cases, b.Cases),
        (EnumContent a, EnumContent b) => All(a.Names, b.Names, (x, y) => x == y),
        (InterfaceContent a, InterfaceContent b) => All(a.Methods, b.Methods, (x, y) => x == y),
        _ => false,
    };

    public static bool Members(Member? one, Member? other)
    {
        if (one is not { } a) return other == null;
        return other is { } b && IsMember(a, b);
    }

    static bool IsMember(Member one, Member other) => (one, other) switch
    {
        (FieldMember a, FieldMember b) => a == b,
        (PartMember a, PartMember b) => a == b,
        (StaticMember a, StaticMember b) => a == b,
        (ConstMember a, ConstMember b) => a == b,
        (EnumNameMember a, EnumNameMember b) => a == b,
        (MethodMember a, MethodMember b) => All(a.Methods, b.Methods, (x, y) => x == y),
        _ => false,
    };

    // A Method that says the same stays the same object, so everywhere else == is enough.
    public static bool Methods(Method a, Method b) =>
        a.Number == b.Number && a.Name == b.Name && a.In == b.In && a.Kind == b.Kind && a.Access == b.Access && Types(a.Variables, b.Variables)
        && a.OwnVariables == b.OwnVariables && All(a.Parameters, b.Parameters, (x, y) => x == y) && a.Result == b.Result && a.HasBody == b.HasBody
        && a.Asked == b.Asked && a.IsForInitial == b.IsForInitial && a.IsAlone == b.IsAlone;

    public static bool Values(FixedValue one, FixedValue other) => (one, other) switch
    {
        (Constant a, Constant b) => Constants(a, b),
        (NullConstant, NullConstant) => true,
        (NoConstant, NoConstant) => true,
        _ => false,
    };

    // 0 and -0 are two constants, and what is not a number is one.
    static bool Constants(Constant one, Constant other) => (one, other) switch
    {
        (bool a, bool b) => a == b,
        (int a, int b) => a == b,
        (long a, long b) => a == b,
        (float a, float b) => Bits.OfFloat(a) == Bits.OfFloat(b),
        (double a, double b) => Bits.OfDouble(a) == Bits.OfDouble(b),
        (string a, string b) => a == b,
        (EnumConstant a, EnumConstant b) => a == b,
        _ => false,
    };
}
