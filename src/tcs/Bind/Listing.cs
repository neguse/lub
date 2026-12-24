using Common;
using Il;
using Shapes;

namespace Bind;

// [a, .. b] as each of the containers that can be made with it.
static class Listing
{
    // How the items come out of what is no List.
    public static string HintFor(BodyReader body, TypeId type) => body.Contents.ContainerOf(type) switch
    {
        ContainerKind.Dictionary => "; write .Pairs() behind it",
        ContainerKind.HashSet or ContainerKind.Queue => "; write .Items() behind it",
        _ => type == Types.String ? "; s.Chars() gives its characters" : "",
    };

    // What stands between the brackets for this container; null when it can not be made so, or only empty.
    public static TypeId? ItemOf(Contents contents, TypeId container)
    {
        var arguments = contents.ArgumentsOf(container);
        return contents.ContainerOf(container) switch
        {
            ContainerKind.List or ContainerKind.HashSet => arguments[0],
            ContainerKind.Dictionary => contents.Table.MakeTuple(arguments, ["Key", "Value"]),
            ContainerKind.Queue or ContainerKind.Grid or ContainerKind.None => null,
        };
    }

    public static Expression Make(BodyReader body, Place at, ListOperand list, TypeId to)
    {
        if (ItemOf(body.Contents, to) is not { } item) return MakeEmpty(body, at, list, to);
        if (!AskParts(body, list, item)) return Writer.Broken;
        if (body.Contents.ContainerOf(to) == ContainerKind.List) return MakeList(body, at, list.Parts, item, to);
        List<Statement> first = [];
        var made = Load(body, first, at, new NewObject([], to), to);
        foreach (var part in list.Parts)
            if (part.IsSpread && part.Value.Form is Typed all) AddEach(body, part.Value.At, first, all, item, made, to);
            else first.Add(AddOne(body, part.Value.At, first, made, to, Conversions.To(body, part.Value, item)));
        return Writer.After(first, made);
    }

    static Expression MakeEmpty(BodyReader body, Place at, ListOperand list, TypeId to)
    {
        if (body.Contents.ContainerOf(to) == ContainerKind.Queue && list.Parts.Count == 0) return new NewObject([], to);
        body.Wrong(at, body.Contents.ContainerOf(to) switch
        {
            ContainerKind.Queue => "a queue begins empty; write [] and then Enqueue",
            ContainerKind.Grid => $"[ ] makes no {body.Show(to)}; write {body.Show(to)}.Make(width, height, fill)",
            _ => $"[ ] makes no {body.Show(to)}",
        });
        return Writer.Broken;
    }

    // Whether what is spread is a list of the right items. What stands alone says its own error when it is converted.
    static bool AskParts(BodyReader body, ListOperand list, TypeId item)
    {
        var isRight = true;
        foreach (var part in list.Parts)
        {
            if (!part.IsSpread) continue;
            if (Conversions.Settle(body, Operands.NumberOf(part.Value)) is not { } spread) isRight = false;
            else if (body.Table().InList(spread.Type) is not { } from)
            {
                body.Wrong(part.Value.At, $".. takes a List, not {body.A(spread.Type)}{HintFor(body, spread.Type)}");
                isRight = false;
            }
            else if (!Conversions.CanChange(body.Contents, from, item))
            {
                body.Wrong(part.Value.At, $"the items are {body.Show(from)}, not {body.Show(item)}");
                isRight = false;
            }
        }
        return isRight;
    }

    static Expression Load(BodyReader body, List<Statement> first, Place at, Expression made, TypeId type)
    {
        var local = body.AddTemporary(type);
        first.Add(Writer.Make(at, new StoreLocal(local, made)));
        return body.Load(local);
    }

    // C# computes everything up to the last .. before it copies any item, and what stands behind that one by one as it is added.
    static Expression MakeList(BodyReader body, Place at, List<ListPart> parts, TypeId item, TypeId to)
    {
        var early = 0;
        for (var i = 0; i < parts.Count; i++)
            if (parts[i].IsSpread) early = i + 1;
        if (early == 0) return new NewList(parts.Select(part => Conversions.To(body, part.Value, item)), to);

        List<Statement> first = [];
        List<Expression> held = [];
        foreach (var part in parts.Take(early))
            held.Add(body.Hold(first, part.Value.At, part.IsSpread && part.Value.Form is Typed all ? all.Code : Conversions.To(body, part.Value, item)));
        var made = Load(body, first, at, new NewList([], to), to);
        for (var i = 0; i < parts.Count; i++)
        {
            var place = parts[i].Value.At;
            if (parts[i].IsSpread && parts[i].Value.Form is Typed all) AddEach(body, place, first, new Typed(all.Type, held[i], null), item, made, to);
            else first.Add(Writer.Make(place, new AddItem(made, i < early ? held[i] : Conversions.To(body, parts[i].Value, item))));
        }
        return Writer.After(first, made);
    }

    static void AddEach(BodyReader body, Place at, List<Statement> first, Typed from, TypeId item, Expression made, TypeId to)
    {
        if (body.Table().InList(from.Type) is not { } type) return;
        if (type == item && body.Contents.ContainerOf(to) == ContainerKind.List)
        {
            first.Add(Writer.Make(at, new AddItems(made, from.Code)));
            return;
        }
        var list = body.Hold(first, at, from.Code);
        var local = body.AddTemporary(type);
        List<Statement> inside = [];
        inside.Add(AddOne(body, at, inside, made, to, Conversions.Change(body, at, body.Load(local), type, item)));
        foreach (var statement in Walk(body, at, list, local, type, inside)) first.Add(statement);
    }

    static Statement AddOne(BodyReader body, Place at, List<Statement> first, Expression made, TypeId to, Expression item)
    {
        if (body.Contents.ContainerOf(to) == ContainerKind.List) return Writer.Make(at, new AddItem(made, item));
        if (body.Contents.ContainerOf(to) == ContainerKind.HashSet) return Writer.Make(at, new Evaluate(Calls.OnObject(body, at, made, to, "Add", [item])));
        var pair = item is NewValue ? item : body.Hold(first, at, item);
        var types = body.Contents.ArgumentsOf(to);
        return Writer.Make(at, new Evaluate(Calls.OnObject(body, at, made, to, "Set", [Conversions.Part(pair, 0, types[0]), Conversions.Part(pair, 1, types[1])])));
    }

    // From the first item to the last, each in `local` while `inside` runs. The list can be read again and again.
    public static List<Statement> Walk(BodyReader body, Place at, Expression list, int local, TypeId item, List<Statement> inside)
    {
        var loop = body.NextLoop;
        body.NextLoop++;
        return WalkIn(body, at, loop, list, local, item, inside);
    }

    public static List<Statement> WalkIn(BodyReader body, Place at, int loop, Expression list, int local, TypeId item, List<Statement> inside)
    {
        var count = body.AddTemporary(Types.Int);
        var next = body.AddTemporary(Types.Int);
        var isBehind = new Compare(Relation.GreaterOrEqual, NumberKind.Int, body.Load(next), body.Load(count));
        List<Statement> each = [
            Writer.Make(at, new If(isBehind, [Writer.Make(at, new Break(loop))], [])),
            Writer.Make(at, new StoreLocal(local, new LoadItem(list, body.Load(next), item))),
            .. inside];
        var hasChanged = new Compare(Relation.Unequal, NumberKind.Int, new LoadCount(list), body.Load(count));
        var changed = new StringLiteral("the list grew or shrank while foreach walks it");
        var further = new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, body.Load(next), new IntLiteral(1));
        List<Statement> step = [
            Writer.Make(at, new If(hasChanged, [Writer.Make(at, new Stop(changed))], [])),
            Writer.Make(at, new StoreLocal(next, further))];
        return [
            Writer.Make(at, new StoreLocal(count, new LoadCount(list))),
            Writer.Make(at, new StoreLocal(next, new IntLiteral(0))),
            Writer.Make(at, new Loop(loop, each, step))];
    }
}
