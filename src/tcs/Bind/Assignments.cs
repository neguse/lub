using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What can stand to the left of an =: a local, a field, a static, an item of a container.
union Assignable(LocalTarget, StaticTarget, FieldTarget, Item);
record struct LocalTarget(int Local, TypeId Type);
record struct StaticTarget(StaticNumber Static, TypeId Type);
record struct FieldTarget(Expression Object, int Field, TypeId Type);

static class Assignments
{
    public static List<Statement> Read(BodyReader body, Place at, AssignSyntax syntax)
    {
        var target = ReadTarget(body, syntax.Target);
        var right = Expressions.Read(body, syntax.Value);
        if (target is not { } known)
        {
            // An item of something wrong has said so. The value may still have something to say.
            return [];
        }
        _ = body.Note(Operands.Of(syntax.Target.At, TypeOf(known), Writer.Broken));
        if (known is LocalTarget local) body.Set = Flow.With(body.Set, local.Local);
        if (syntax.Operator is not { } by) return [Store(body, at, known, Conversions.To(body, right, TypeOf(known)))];
        if (IsStep(syntax.Value) && Numbers.KindOf(TypeOf(known)) == null && TypeOf(known) != TypeTable.Unknown)
        {
            body.Wrong(at, body.Table().InMaybe(TypeOf(known)) is { } inside ? Lookup.WhyMaybe(body, inside) : $"only a number counts up and down, not {body.A(TypeOf(known))}");
            return [];
        }
        // The object and the numbers are evaluated once, and the old value is read before the right side.
        List<Statement> first = [];
        var held = Hold(body, first, at, known);
        var old = Operands.Of(syntax.Target.At, TypeOf(held), Load(body, at, held));
        var result = Operators.Binary(body, at, by, old, right);
        return [.. first, Store(body, at, held, Back(body, at, by, result, right, TypeOf(held)))];
    }

    // ++ has no 1 in the source: the place of its number is that of the sign, which is longer.
    static bool IsStep(ExpressionSyntax value) => value.Form is NumberSyntax number && number.Text == "1" && value.At.End - value.At.Start == 2;

    // The result as the type of the target. As in C#, a byte takes the int that comes out when it would take the right side by itself.
    static Expression Back(BodyReader body, Place at, BinaryOperator by, Operand result, Operand right, TypeId type)
    {
        if (result.Form is Typed value && type == Types.Byte && Numbers.KindOf(value.Type) is { } kind && kind != NumberKind.Byte
            && (IsShift(by) || Conversions.Can(body, right, type)))
            return new Convert(kind, NumberKind.Byte, value.Code);
        return Conversions.To(body, result, type);
    }

    static bool IsShift(BinaryOperator by) => by == BinaryOperator.ShiftLeft || by == BinaryOperator.ShiftRight || by == BinaryOperator.ShiftRightUnsigned;

    static TypeId TypeOf(Assignable target) => target switch
    {
        LocalTarget x => x.Type,
        StaticTarget x => x.Type,
        FieldTarget x => x.Type,
        Item x => x.Type,
    };

    static Assignable Hold(BodyReader body, List<Statement> first, Place at, Assignable target) => target switch
    {
        LocalTarget or StaticTarget => target,
        FieldTarget x => x with { Object = body.Hold(first, at, x.Object) },
        Item x => HoldItem(body, first, at, x),
    };

    static Item HoldItem(BodyReader body, List<Statement> first, Place at, Item item)
    {
        var container = body.Hold(first, at, item.Container);
        List<Expression> places = [];
        foreach (var place in item.At) places.Add(body.Hold(first, at, place));
        return item with { Container = container, At = places };
    }

    static Expression Load(BodyReader body, Place at, Assignable target) => target switch
    {
        LocalTarget x => body.Load(x.Local),
        StaticTarget x => new LoadStatic(x.Static.Number, x.Type),
        FieldTarget x => new LoadField(x.Object, x.Field, x.Type),
        Item x => Indexing.Load(body, at, x),
    };

    static Statement Store(BodyReader body, Place at, Assignable target, Expression value) => target switch
    {
        LocalTarget x => Writer.Make(at, new StoreLocal(x.Local, value)),
        StaticTarget x => Writer.Make(at, new StoreStatic(x.Static.Number, value)),
        FieldTarget x => Writer.Make(at, new StoreField(x.Object, x.Field, value)),
        Item x => Indexing.Store(body, at, x, value),
    };

    // ---- What the left side means

    static Assignable? Wrong(BodyReader body, Place at, string text)
    {
        body.Wrong(at, text);
        return null;
    }

    static Assignable? ReadTarget(BodyReader body, ExpressionSyntax syntax)
    {
        switch (syntax.Form)
        {
            case NameSyntax x: return ReadName(body, syntax.At, x);
            case MemberSyntax x: return ReadMember(body, syntax.At, x);
            case IndexSyntax x: return Indexing.ReadItem(body, syntax.At, x) is { } item ? item : null;
            default:
                _ = Expressions.Read(body, syntax);
                return Wrong(body, syntax.At, "only a variable, a field or an item can be set");
        }
    }

    static Assignable? ReadName(BodyReader body, Place at, NameSyntax syntax)
    {
        var name = syntax.Name;
        if (body.FindOwn(name, at) is { } local)
            return body.Rules[local].IsFixed ? Wrong(body, at, $"{name} is not set here; take another variable") : new LocalTarget(local, body.Locals[local].Type);
        if (Lookup.OwnMembers(body).ByName.GetOrNull(name) is not { } member)
        {
            _ = Lookup.ReadName(body, at, syntax);
            return null;
        }
        body.UseElsewhere(name);
        return ToMember(body, at, member, name, body.LoadThis(at));
    }

    static Assignable? ReadMember(BodyReader body, Place at, MemberSyntax syntax)
    {
        var name = syntax.Name;
        var owner = Lookup.ReadOwner(body, syntax.Of);
        if (name.Text == "" || owner is Operand failed && failed.Form is Failed) return null;
        var type = owner switch
        {
            Operand x => Conversions.Settle(body, x) is { } typed ? typed.Type : TypeTable.Unknown,
            TypeOwner x => x.Type,
            EitherOwner x => x.Type,
            EnumOwner => TypeTable.Unknown,
        };
        var self = owner switch
        {
            Operand x => x.Form is Typed typed ? typed.Code : null,
            EitherOwner x => x.Value.Form is Typed typed ? typed.Code : null,
            TypeOwner or EnumOwner => NoCode(),
        };
        if (type == TypeTable.Unknown) return null;
        if (body.Table().InMaybe(type) is { } inside) return Wrong(body, syntax.Of.At, Lookup.WhyMaybe(body, inside));
        if (body.Table().Of(type) is Tuple) return Wrong(body, at, "a part of a tuple never changes");
        if (name.Text == "Count" && body.Contents.ContainerOf(type) != ContainerKind.None) return Wrong(body, at, "Count is only read; Add and Remove change it");
        if (body.Table().Of(type) is not Declared declared || body.Contents.MembersOf(type) is not { } members || members.ByName.GetOrNull(name.Text) is not { } member)
            return Wrong(body, name.At, $"{body.Show(type)} has no {name.Text}");
        if (AccessOf(body, members, member) is { } access && !Lookup.CanSee(body, access, declared.Type)) return Wrong(body, name.At, Lookup.WhyHidden(body, name.Text, declared.Type));
        if (member is StaticMember && owner is Operand) return Wrong(body, name.At, $"{name.Text} belongs to the type; write {body.Declarations.Names.Types[declared.Type.Number].Name}.{name.Text}");
        if (member is FieldMember && members.Content is ClassContent content && self is { } code)
        {
            var field = member is FieldMember x ? x.Field : 0;
            return new FieldTarget(code, field, body.Table().Fill(content.Fields[field].Type, declared.Arguments));
        }
        return ToMember(body, at, member, name.Text, null);
    }

    static Expression? NoCode() => null;

    static Access? AccessOf(BodyReader body, TypeMembers members, Member member) => member switch
    {
        FieldMember x => members.Content is ClassContent content ? content.Fields[x.Field].Access : null,
        StaticMember x => body.Declarations.Statics[x.Static.Number].Access,
        PartMember or ConstMember or EnumNameMember or MethodMember => null,
    };

    static Assignable? ToMember(BodyReader body, Place at, Member member, string name, Expression? self)
    {
        switch (member)
        {
            case StaticMember x:
                var field = body.Declarations.Statics[x.Static.Number];
                return field.IsReadonly ? Wrong(body, at, $"{name} is readonly") : new StaticTarget(x.Static, field.Type);
            case FieldMember x:
                if (self is not { } code) return Wrong(body, at, $"{name} belongs to an object, and there is no `this` here");
                return Lookup.OwnMembers(body).Content is ClassContent content ? new FieldTarget(code, x.Field, content.Fields[x.Field].Type) : null;
            case PartMember: return Wrong(body, at, $"a part of a record struct never changes; write v = v with {{ {name} = ... }}");
            case ConstMember: return Wrong(body, at, $"{name} is a const");
            case EnumNameMember: return Wrong(body, at, $"{name} is a name of an enum");
            case MethodMember: return Wrong(body, at, $"{name} is a method");
        }
        throw new Exception("a member that nobody sets");
    }
}
