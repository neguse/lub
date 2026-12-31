using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// New values and new objects: new Cell(1, 2), new Enemy { Hp = 3 }, cell with { X = 1 }.
static class Making
{
    public static Operand ReadValue(BodyReader body, Place at, NewValueSyntax syntax)
    {
        var type = body.Reader.Read(syntax.Type, TypeUse.New);
        if (type == TypeTable.Unknown)
        {
            Arguments.ReadLost(body, syntax.Arguments);
            return Operands.Fail(at);
        }
        var arguments = Arguments.Read(body, syntax.Arguments);
        if (body.Contents.ValueIn(type) is not { } content) return body.Fail(at, WhyNoValue(body, type));
        if (syntax.Arguments.Count == 0 && content.Parts.Count > 0) return body.Fail(at, $"C# makes every part 0 when nothing stands between the ( ); write at least one part of {body.Show(type)}");
        if (body.Contents.Caret is { } caret)
        {
            Offers.OfArguments(caret, Offers.PartsOf(body, caret, type), arguments);
            OpenCalls.OfNew(body, caret, type, arguments);
        }
        var types = body.Contents.PartsOf(type) ?? [];
        List<Slot> slots = [];
        for (var i = 0; i < content.Parts.Count; i++) slots.Add(new Slot(content.Parts[i].Name, types[i], content.Parts[i].Default));
        if (Arguments.Arrange(body, at, body.Show(type), "part", slots, arguments) is not { } given) return Operands.Fail(at);
        return Operands.Of(at, type, Writer.After(given.First, new NewValue(given.Values, type)));
    }

    // Whether a game writes `new` for the type. What the library numbers itself comes from its methods.
    public static bool CanMake(BodyReader body, TypeId type) =>
        body.Purpose != Purpose.Constant
        && (body.Contents.ValueIn(type) is { } content ? !(content.Parts.Count > 0 && content.Parts[0].Name == "Id") : body.Contents.IsClass(type) && WhyNoObject(body, type) == null);

    static string WhyNoValue(BodyReader body, TypeId type) =>
        body.Contents.IsClass(type) && body.Contents.ContainerOf(type) == ContainerKind.None ? $"{body.Show(type)} is a class; write new {body.Show(type)} {{ }}" : WhyNoNew(body, type);

    static string WhyNoNew(BodyReader body, TypeId type)
    {
        if (body.Contents.ContainerOf(type) == ContainerKind.Grid) return $"write {body.Show(type)}.Make(width, height, fill)";
        if (body.Contents.ContainerOf(type) != ContainerKind.None) return $"write [ ] for {body.A(type)}, with the type in front of the name";
        if (body.Contents.CasesOf(type) != null) return $"{body.A(type)} is made from one of its cases, without new";
        if (body.Contents.IsInterface(type)) return $"{body.Show(type)} is an interface; make an object of a class that implements it";
        return $"there is no new for {body.A(type)}";
    }

    public static Operand ReadObject(BodyReader body, Place at, NewObjectSyntax syntax)
    {
        var type = body.Reader.Read(syntax.Type, TypeUse.New);
        List<FieldValue> values = [];
        List<string> given = [];
        var isRight = type != TypeTable.Unknown;
        if (isRight && WhyNoObject(body, type) is { } why)
        {
            body.Wrong(at, why);
            isRight = false;
        }
        foreach (var setting in syntax.Settings)
        {
            var name = setting.Name.Text;
            if (body.Contents.Caret is { } caret && caret.Reach(setting.Name, setting.Name.At))
            {
                Offers.OfFields(body, caret, type, given);
                break;
            }
            var value = Expressions.Read(body, setting.Value);
            if (!isRight || name == "" || body.Table().Of(type) is not Declared declared) continue;
            if (given.Contains(name)) body.Wrong(setting.Name.At, $"{name} is set twice");
            else if (Lookup.MemberIn(body, type, name) is not { } member) body.Wrong(setting.Name.At, $"{body.Show(type)} has no field {name}");
            else if (member is not FieldMember field) body.Wrong(setting.Name.At, $"{name} is no field of an object");
            else if (!Lookup.CanSee(body, field.Access, declared.Type)) body.Wrong(setting.Name.At, Lookup.WhyHidden(name, declared.Type));
            else values.Add(new FieldValue(field.Field, Conversions.To(body, value, body.Table().Fill(field.Type, declared.Arguments))));
            given.Add(name);
        }
        if (!isRight || body.Table().Of(type) is not Declared made) return Operands.Fail(at);
        var missing = body.Contents.RequiredOf(made.Type).Where(field => !given.Contains(field));
        if (missing.Count > 0) return body.Fail(at, $"{missing.Join(" and ")} {(missing.Count == 1 ? "has" : "have")} no value; a required field gets one here");
        return Operands.Of(at, type, new NewObject(values, type));
    }

    static string? WhyNoObject(BodyReader body, TypeId type)
    {
        if (body.Contents.KindOf(type) == TypeKind.Value) return $"{body.Show(type)} is a record struct; write new {body.Show(type)}(...)";
        if (!body.Contents.IsClass(type)) return WhyNoNew(body, type);
        return body.Contents.ContainerOf(type) != ContainerKind.None && !body.Where().Scope.IsLibrary ? WhyNoNew(body, type) : null;
    }

    public static Operand ReadWith(BodyReader body, Place at, WithSyntax syntax)
    {
        var of = Conversions.Settle(body, Operands.NumberOf(Expressions.Read(body, syntax.Of)));
        List<Operand> values = [];
        foreach (var setting in syntax.Settings)
        {
            if (of is { } copied && body.Contents.Caret is { } caret && caret.Reach(setting.Name, setting.Name.At))
            {
                Offers.OfParts(body, caret, copied.Type, syntax.Settings.Take(values.Count).Select(before => before.Name.Text));
                return Operands.Fail(at);
            }
            values.Add(Expressions.Read(body, setting.Value));
        }
        if (of is not { } value) return Operands.Fail(at);
        if (body.Table().InMaybe(value.Type) is { } inside) return body.Fail(at, Lookup.WhyMaybe(body, inside));
        if (body.Contents.ValueIn(value.Type) is not { } content || body.Contents.PartsOf(value.Type) is not { } types)
            return body.Fail(at, $"with makes a copy of a record struct, not of {body.A(value.Type)}");

        List<Statement> first = [];
        var held = body.Hold(first, at, value.Code);
        List<Expression> parts = [];
        for (var i = 0; i < types.Count; i++) parts.Add(Conversions.Part(held, i, types[i]));
        List<Placed> placed = [];
        for (var i = 0; i < values.Count; i++)
        {
            var name = syntax.Settings[i].Name;
            if (content.Parts.IndexOrNull(part => part.Name == name.Text) is not { } number)
            {
                if (name.Text != "") body.Wrong(name.At, $"{body.Show(value.Type)} has no part {name.Text}");
                continue;
            }
            if (placed.Any(one => one.Slot == number)) body.Wrong(name.At, $"{name.Text} is set twice");
            placed.Add(new Placed(number, values[i].At, Conversions.To(body, values[i], types[number])));
        }
        Arguments.PutInOrder(body, first, placed, parts);
        return Operands.Of(at, value.Type, Writer.After(first, new NewValue(parts, value.Type)));
    }
}
