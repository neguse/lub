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
        var target = ReadTarget(body, syntax.Target, syntax.Operator != null);
        if (target is { } place && Inference.FuncIn(body.Table(), TypeOf(place)) != null)
        {
            _ = Expressions.ReadHanded(body, syntax.Value);
            body.Wrong(syntax.Target.At, Expressions.OnlyCalled);
            return [];
        }
        if (body.Contents.Caret is { } caret && caret.At == syntax.Value.At.Start && syntax.Operator == null && syntax.Target.Form is NameSyntax own) caret.Own = own.Name;
        // Also when nothing can be set there: the value may have something to say.
        var right = Expressions.Read(body, syntax.Value);
        if (target is not { } known) return [];
        return syntax.Operator is { } by ? Change(body, at, known, syntax.Target.At, by, right) : [Store(body, at, known, Conversions.To(body, right, TypeOf(known)))];
    }

    public static List<Statement> ReadStep(BodyReader body, Place at, StepSyntax syntax)
    {
        if (ReadTarget(body, syntax.Target, true) is not { } target) return [];
        var type = TypeOf(target);
        if (type != TypeTable.Unknown && Numbers.KindOf(type) == null)
        {
            body.Wrong(at, body.Table().InMaybe(type) is { } inside ? Lookup.WhyMaybe(body, inside) : $"only a number counts up and down, not {body.A(type)}");
            return [];
        }
        return Change(body, at, target, syntax.Target.At, syntax.Operator, Operands.Known(at, Types.Int, 1));
    }

    // The object and the numbers are evaluated once, and the old value is read before the right side.
    static List<Statement> Change(BodyReader body, Place at, Assignable target, Place targetAt, BinaryOperator by, Operand right)
    {
        List<Statement> first = [];
        var held = Hold(body, first, at, target);
        var old = Operands.Of(targetAt, TypeOf(held), Load(body, at, held));
        var result = Operators.Binary(body, at, by, old, right);
        return [.. first, Store(body, at, held, Back(body, at, by, result, right, TypeOf(held)))];
    }

    // The result as the type of the target. As in C#, a byte takes the int that comes out when it would take the right side by itself. So where the
    // result is a wider kind of number, the right side is what is wrong.
    static Expression Back(BodyReader body, Place at, BinaryOperator by, Operand result, Operand right, TypeId type)
    {
        if (result.Form is not Typed value || Numbers.KindOf(value.Type) is not { } kind || Numbers.KindOf(type) is not { } own || kind <= own) return Conversions.To(body, result, type);
        return IsShift(by) || Conversions.Can(body, right, type) ? new Convert(kind, own, value.Code) : Conversions.To(body, right, type);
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

    static Statement Store(BodyReader body, Place at, Assignable target, Expression value)
    {
        if (target is LocalTarget local)
        {
            // From here on it has a value for certain.
            body.Here = body.Here.With(local.Local);
            body.Assigned.Add(local.Local);
        }
        if (FieldOf(body, target) is { } field && body.Contents.CanHaveMethods(TypeOf(target))) body.To.Sets = Few.With(body.To.Sets, field);
        return target switch
        {
            LocalTarget x => Writer.Make(at, new StoreLocal(x.Local, value)),
            StaticTarget x => Writer.Make(at, new StoreStatic(x.Static.Number, value)),
            FieldTarget x => Writer.Make(at, new StoreField(x.Object, x.Field, value)),
            Item x => Indexing.Store(body, at, x, value),
        };
    }

    static FieldKey? FieldOf(BodyReader body, Assignable target) => target switch
    {
        LocalTarget or Item => null,
        StaticTarget x => new FieldKey(null, x.Static.Number),
        FieldTarget x => body.FieldOf(x.Object, x.Field),
    };

    // ---- What the left side means

    static Assignable? Wrong(BodyReader body, Place at, string text)
    {
        body.Wrong(at, text);
        return null;
    }

    // IsRead: its old value is needed as well.
    static Assignable? ReadTarget(BodyReader body, ExpressionSyntax syntax, bool isRead)
    {
        if (FindTarget(body, syntax) is not { } target) return null;
        _ = body.Note(Operands.Of(syntax.At, TypeOf(target), Writer.Broken));
        if (isRead && target is LocalTarget local) body.AskValue(local.Local, syntax.At);
        return target;
    }

    static Assignable? FindTarget(BodyReader body, ExpressionSyntax syntax)
    {
        switch (syntax.Form)
        {
            case NameSyntax x: return ReadName(body, syntax.At, x);
            case MemberSyntax x: return ReadMember(body, syntax.At, x);
            case IndexSyntax x: return Indexing.ReadItem(body, syntax.At, x) is { } item ? item : null;
            // Parse has said that nothing can be set there.
            default: return null;
        }
    }

    static Assignable? ReadName(BodyReader body, Place at, NameSyntax syntax)
    {
        var name = syntax.Name;
        if (body.FindOwn(name, at) is { } local)
            return body.Rules[local].IsFixed ? Wrong(body, at, $"{name} is not set here; take another variable") : new LocalTarget(local, body.Locals[local].Type);
        if (Lookup.OwnMember(body, name) is not { } member)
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
        var owner = Lookup.ReadOwner(body, at.Start, syntax.Of);
        if (name.Text == "" || owner is Operand failed && failed.Form is Failed) return null;
        if (owner is EnumOwner) return Wrong(body, name.At, Lookup.OnlyValues);
        Typed? value = owner is Operand read ? Conversions.Settle(body, read) : null;
        var type = owner switch
        {
            Operand => value is { } typed ? typed.Type : TypeTable.Unknown,
            TypeOwner x => x.Type,
            EitherOwner x => x.Type,
            EnumOwner => TypeTable.Unknown,
        };
        if (type == TypeTable.Unknown) return null;
        if (body.Table().InMaybe(type) is { } inside) return Wrong(body, syntax.Of.At, Lookup.WhyMaybe(body, inside));
        if (body.Table().Of(type) is Tuple) return Wrong(body, at, "a part of a tuple never changes");
        if (name.Text == "Count" && body.Contents.ContainerOf(type) != ContainerKind.None) return Wrong(body, at, "Count is only read; Add and Remove change it");
        if (body.Table().Of(type) is not Declared declared || Lookup.MemberIn(body, type, name.Text) is not { } member)
            return Wrong(body, name.At, $"{body.Show(type)} has no {name.Text}{Habits.Instead(name.Text)}");
        if (AccessOf(member) is { } access && !Lookup.CanSee(body, access, declared.Type)) return Wrong(body, name.At, Lookup.WhyHidden(name.Text, declared.Type));
        if (member is StaticMember && owner is Operand) return Wrong(body, name.At, $"{name.Text} belongs to the type; write {Words.Name(declared.Type)}.{name.Text}");
        if (member is not FieldMember field) return ToMember(body, at, member, name.Text, null);
        if (owner is TypeOwner) return Wrong(body, name.At, Lookup.NotOfType(body, type, name.Text));
        if (owner is EitherOwner either) value = Conversions.Settle(body, Expressions.Read(body, either.Value));
        return value is { } held ? new FieldTarget(held.Code, field.Field, body.Table().Fill(field.Type, declared.Arguments)) : null;
    }

    static Access? AccessOf(Member member) => member switch
    {
        FieldMember x => x.Access,
        StaticMember x => x.Access,
        PartMember or ConstMember or EnumNameMember or MethodMember => null,
    };

    static Assignable? ToMember(BodyReader body, Place at, Member member, string name, Expression? self)
    {
        switch (member)
        {
            case StaticMember x: return x.IsReadonly ? Wrong(body, at, $"{name} is readonly") : new StaticTarget(x.Static, x.Type);
            case FieldMember x:
                if (self is not { } code) return Wrong(body, at, $"{name} belongs to an object, and there is no `this` here");
                return new FieldTarget(code, x.Field, x.Type);
            case PartMember: return Wrong(body, at, $"a part of a record struct never changes; write v = v with {{ {name} = ... }}");
            case ConstMember: return Wrong(body, at, $"{name} is a const");
            case EnumNameMember: return Wrong(body, at, $"{name} is a name of an enum");
            case MethodMember: return Wrong(body, at, $"{name} is a method");
        }
        throw new Exception("a member that nobody sets");
    }
}
