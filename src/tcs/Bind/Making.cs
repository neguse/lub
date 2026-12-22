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
        var type = body.Reader.Read(syntax.Type, TypeUse.Argument);
        var arguments = Arguments.Read(body, syntax.Arguments);
        if (type == TypeTable.Unknown) return Operands.Fail(at);
        if (body.Contents.ValueOf(type) is not { } content) return body.Fail(at, WhyNoValue(body, type));
        if (syntax.Arguments.Count == 0 && content.Parts.Count > 0) return body.Fail(at, $"C# makes every part 0 when nothing stands between the ( ); write at least one part of {body.Show(type)}");
        var types = body.Contents.PartsOf(type) ?? [];
        List<Slot> slots = [];
        for (var i = 0; i < content.Parts.Count; i++) slots.Add(new Slot(content.Parts[i].Name.Text, types[i], content.Parts[i].Default));
        if (Arguments.Arrange(body, at, body.Show(type), "part", slots, arguments) is not { } given) return Operands.Fail(at);
        return Operands.Of(at, type, Writer.After(given.First, new NewValue(given.Values, type)));
    }

    static string WhyNoValue(BodyReader body, TypeId type) =>
        body.Contents.IsClass(type) && body.Contents.ContainerOf(type) == ContainerKind.None ? $"{body.Show(type)} is a class; write new {body.Show(type)} {{ }}" : WhyNoNew(body, type);

    static string WhyNoNew(BodyReader body, TypeId type)
    {
        if (body.Contents.ContainerOf(type) == ContainerKind.Grid) return $"write {body.Show(type)}.Make(width, height, fill)";
        if (body.Contents.ContainerOf(type) != ContainerKind.None) return $"write [ ] for a {body.Show(type)}, with the type in front of the name";
        if (body.Contents.CasesOf(type) != null) return $"a {body.Show(type)} is made from one of its cases, without new";
        if (body.Contents.IsInterface(type)) return $"{body.Show(type)} is an interface; make an object of a class that implements it";
        return $"there is no new for a {body.Show(type)}";
    }

    public static Operand ReadObject(BodyReader body, Place at, NewObjectSyntax syntax)
    {
        var type = body.Reader.Read(syntax.Type, TypeUse.Argument);
        var members = body.Contents.MembersOf(type);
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
            var value = Expressions.Read(body, setting.Value);
            if (!isRight || name == "" || members is not { } known || known.Content is not ClassContent content) continue;
            if (given.Contains(name)) body.Wrong(setting.Name.At, $"{name} is set twice");
            else if (known.ByName.GetOrNull(name) is not { } member) body.Wrong(setting.Name.At, $"{body.Show(type)} has no field {name}");
            else if (member is not FieldMember field) body.Wrong(setting.Name.At, $"{name} is no field of an object");
            else if (body.Table().Of(type) is Declared declared && !Lookup.CanSee(body, content.Fields[field.Field].Access, declared.Type))
                body.Wrong(setting.Name.At, Lookup.WhyHidden(body, name, declared.Type));
            else values.Add(new FieldValue(field.Field, Conversions.To(body, value, body.Table().Fill(content.Fields[field.Field].Type, body.Contents.ArgumentsOf(type)))));
            given.Add(name);
        }
        if (!isRight || members is not { } made || made.Content is not ClassContent all) return Operands.Fail(at);
        var missing = all.Fields.Where(field => field.Initial == null && !given.Contains(field.Name.Text)).Select(field => field.Name.Text);
        if (missing.Count > 0) return body.Fail(at, $"{missing.Join(" and ")} {(missing.Count == 1 ? "has" : "have")} no value; a required field gets one here");
        return Operands.Of(at, type, new NewObject(values, type));
    }

    static string? WhyNoObject(BodyReader body, TypeId type)
    {
        if (body.Contents.ValueOf(type) != null) return $"{body.Show(type)} is a record struct; write new {body.Show(type)}(...)";
        if (!body.Contents.IsClass(type)) return WhyNoNew(body, type);
        return body.Contents.ContainerOf(type) != ContainerKind.None && !body.Where().IsLibrary ? WhyNoNew(body, type) : null;
    }

    public static Operand ReadWith(BodyReader body, Place at, WithSyntax syntax)
    {
        var of = Conversions.Settle(body, Expressions.Read(body, syntax.Of));
        List<Operand> values = [];
        foreach (var setting in syntax.Settings) values.Add(Expressions.Read(body, setting.Value));
        if (of is not { } value) return Operands.Fail(at);
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value has no with; write all parts");
        if (body.Table().InMaybe(value.Type) is { } inside) return body.Fail(at, Lookup.WhyMaybe(body, inside));
        if (body.Contents.ValueOf(value.Type) is not { } content || body.Contents.PartsOf(value.Type) is not { } types)
            return body.Fail(at, $"with makes a copy of a record struct, not of a {body.Show(value.Type)}");

        List<Statement> first = [];
        var held = body.Hold(first, at, value.Code);
        List<Expression> parts = [];
        for (var i = 0; i < types.Count; i++) parts.Add(Conversions.Part(held, i, types[i]));
        List<Placed> placed = [];
        for (var i = 0; i < values.Count; i++)
        {
            var name = syntax.Settings[i].Name;
            if (content.Parts.IndexOrNull(part => part.Name.Text == name.Text) is not { } number)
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
