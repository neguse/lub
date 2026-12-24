using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// xs[i], map[key], grid[x, y]
static class Indexing
{
    public static Operand Read(BodyReader body, Place at, IndexSyntax syntax)
    {
        if (ReadItem(body, at, syntax) is not { } item) return Operands.Fail(at);
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value does not look into an object");
        return Operands.Of(at, item.Type, Load(body, at, item));
    }

    // What stands in front of the [ ] and in it, for reading and for writing. null when it is wrong.
    public static Item? ReadItem(BodyReader body, Place at, IndexSyntax syntax)
    {
        var of = Conversions.Settle(body, Operands.NumberOf(Expressions.Read(body, syntax.Of)));
        var values = syntax.At.Select(value => Expressions.Read(body, value));
        if (of is not { } container) return null;
        if (body.Table().InMaybe(container.Type) is { } inside)
        {
            body.Wrong(syntax.Of.At, Lookup.WhyMaybe(body, inside));
            return null;
        }
        var arguments = body.Contents.ArgumentsOf(container.Type);
        var kind = body.Contents.ContainerOf(container.Type);
        List<TypeId> wanted = kind switch
        {
            ContainerKind.List => [Types.Int],
            ContainerKind.Dictionary => [arguments[0]],
            ContainerKind.Grid => [Types.Int, Types.Int],
            ContainerKind.HashSet or ContainerKind.Queue or ContainerKind.None => [],
        };
        if (wanted.Count == 0)
        {
            body.Wrong(at, container.Type == Types.String ? "a string has no [ ]; s.Chars() gives its characters" : $"{body.A(container.Type)} has no [ ]");
            return null;
        }
        if (wanted.Count != values.Count)
        {
            body.Wrong(at, $"between the [ ] of {body.A(container.Type)} stands {Words.Counted(wanted.Count, "value")}");
            return null;
        }
        List<Expression> places = [];
        for (var i = 0; i < wanted.Count; i++) places.Add(Conversions.To(body, values[i], wanted[i]));
        return new Item(kind, container.Type, container.Code, places, arguments[arguments.Count - 1]);
    }

    public static Expression Load(BodyReader body, Place at, Item item) =>
        item.Kind == ContainerKind.List ? new LoadItem(item.Container, item.At[0], item.Type) : Calls.OnObject(body, at, item.Container, item.ContainerType, "Get", item.At);

    public static Statement Store(BodyReader body, Place at, Item item, Expression value) =>
        Writer.Make(at, item.Kind == ContainerKind.List
            ? new StoreItem(item.Container, item.At[0], value)
            : new Evaluate(Calls.OnObject(body, at, item.Container, item.ContainerType, "Set", [.. item.At, value])));
}

// One place in a container: At are the numbers or the key.
record struct Item(ContainerKind Kind, TypeId ContainerType, Expression Container, List<Expression> At, TypeId Type);
