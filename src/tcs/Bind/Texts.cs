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
        List<Typed> pieces = [];
        foreach (var piece in syntax.Pieces)
            pieces.Add(piece switch
            {
                string text => new Typed(Types.String, new StringLiteral(text), text),
                Hole hole => ReadHole(body, hole),
            });
        if (pieces.Any(piece => piece.Type == TypeTable.Unknown)) return Operands.Fail(at);
        if (pieces.All(piece => piece.Constant is string)) return Operands.Known(at, Types.String, pieces.Select(piece => piece.Constant is string text ? text : "").Join(""));
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value puts no string together, except from consts that are strings; write a method that gives it");
        return Operands.Of(at, Types.String, new NewString(pieces.Select(piece => piece.Code)));
    }

    static Typed ReadHole(BodyReader body, Hole hole)
    {
        if (Conversions.Settle(body, Expressions.Read(body, hole.Value)) is not { } value) return new Typed(TypeTable.Unknown, Writer.Broken, null);
        if (hole.Format == Format.None && value.Type == Types.String) return value;
        return new Typed(Types.String, TextOf(body, hole, value), null);
    }

    static Expression TextOf(BodyReader body, Hole hole, Typed value)
    {
        var at = hole.Value.At;
        if (hole.Format != Format.None) return ReadFormatted(body, at, hole, value);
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
        if (Numbers.KindOf(value.Type) is not { } kind) return Wrong(body, at, body.Table().InMaybe(value.Type) is { } inside ? Lookup.WhyMaybe(body, inside) : $"only numbers have a format, not {body.A(value.Type)}");
        if (hole.Format == Format.Fixed)
            return Numbers.IsWhole(kind)
                ? Wrong(body, at, $"F is for float and double; {body.A(value.Type)} has no digits behind a point")
                : Show(body, at, kind == NumberKind.Float ? "FloatFixed" : "DoubleFixed", value.Code, digits);
        if (!Numbers.IsWhole(kind)) return Wrong(body, at, $"D and X are for whole numbers, not for {body.A(value.Type)}; write F");
        if (hole.Format == Format.Decimal) return Show(body, at, "LongDecimal", kind == NumberKind.Long ? value.Code : new Convert(kind, NumberKind.Long, value.Code), digits);
        return kind == NumberKind.Long
            ? Show(body, at, "LongHex", value.Code, digits)
            : Show(body, at, "IntHex", kind == NumberKind.Int ? value.Code : new Convert(kind, NumberKind.Int, value.Code), digits);
    }

    static Expression Show(BodyReader body, Place at, string name, Expression value, Expression digits) =>
        new Call(body.Use(body.Contents.Helper("Show", name), [], at), [value, digits], Types.String);
}
