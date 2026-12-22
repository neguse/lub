using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// $"..."
static class Texts
{
    public static Operand Read(BodyReader body, Place at, InterpolationSyntax syntax)
    {
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value puts no string together; write a method that gives it");
        List<Expression> pieces = [];
        foreach (var piece in syntax.Pieces)
            switch (piece)
            {
                case string text: pieces.Add(new StringLiteral(text)); break;
                case Hole hole: pieces.Add(ReadHole(body, hole)); break;
            }
        return Operands.Of(at, Types.String, new NewString(pieces));
    }

    static Expression ReadHole(BodyReader body, Hole hole)
    {
        var at = hole.Value.At;
        if (Conversions.Settle(body, Expressions.Read(body, hole.Value)) is not { } value) return Writer.Broken;
        if (hole.Format != Format.None) return ReadFormatted(body, at, hole, value);
        if (value.Type == Types.String) return value.Code;
        if (body.Table().InMaybe(value.Type) is { } inside) return Wrong(body, at, Lookup.WhyMaybe(body, inside));
        return body.Contents.NoAnswer(Ability.Text, value.Type) is { } why ? Wrong(body, at, why) : new Call(body.Use(Ability.Text, [value.Type], at), [value.Code], Types.String);
    }

    static Expression Wrong(BodyReader body, Place at, string text)
    {
        body.Wrong(at, text);
        return Writer.Broken;
    }

    static Expression ReadFormatted(BodyReader body, Place at, Hole hole, Typed value)
    {
        var digits = new IntLiteral(hole.Digits);
        if (Numbers.KindOf(value.Type) is not { } kind) return Wrong(body, at, $"only numbers have a format, not a {body.Show(value.Type)}");
        if (hole.Format == Format.Fixed)
            return Numbers.IsWhole(kind)
                ? Wrong(body, at, $"F is for float and double; a {body.Show(value.Type)} has no digits behind a point")
                : Show(body, at, kind == NumberKind.Float ? "FloatFixed" : "DoubleFixed", value.Code, digits);
        if (!Numbers.IsWhole(kind)) return Wrong(body, at, $"D and X are for whole numbers, not for a {body.Show(value.Type)}; write F");
        if (hole.Format == Format.Decimal) return Show(body, at, "LongDecimal", kind == NumberKind.Long ? value.Code : new Convert(kind, NumberKind.Long, value.Code), digits);
        return kind == NumberKind.Long
            ? Show(body, at, "LongHex", value.Code, digits)
            : Show(body, at, "IntHex", kind == NumberKind.Int ? value.Code : new Convert(kind, NumberKind.Int, value.Code), digits);
    }

    static Expression Show(BodyReader body, Place at, string name, Expression value, Expression digits) =>
        new Call(body.Use(Helpers.Find(body.Declarations, "Show", name), [], at), [value, digits], Types.String);
}

// Functions of the library that Bind writes calls to where the source has none.
static class Helpers
{
    public static MethodNumber Find(Declarations declarations, string type, string name)
    {
        var names = declarations.Names;
        if (names.Namespaces.GetOrNull(NameTable.Library) is { } library && library.GetOrNull(type) is { } number
            && declarations.Members[number.Number].ByName.GetOrNull(name) is { } member && member is MethodMember methods) return methods.Methods[0];
        throw new Exception($"the library has no {type}.{name}");
    }
}
