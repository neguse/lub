using Common;
using Il;
using Shapes;

namespace Bind;

// c ? a : b and the switch that gives a value. Everything in them has been read; here they get their type.
static class Choices
{
    // With the type of its sides when these agree on one, otherwise with that of the place where it stands.
    public static Operand Settle(BodyReader body, Place at, ChoiceOperand choice)
    {
        var operand = new Operand(at, choice);
        if (choice.Then is StopBranch && choice.Else is StopBranch) return body.Fail(at, "both sides stop; write throw as a statement");
        if (HasFailed([choice.Then, choice.Else])) return Operands.Fail(at);
        if (FindCharacter(ValuesOf([choice.Then, choice.Else])) is { } character) return FailCharacter(body, character);
        var sides = ValuesOf([choice.Then, choice.Else]);
        return Conversions.Common(body, sides) is { } type ? Operands.Of(at, type, Finish(body, at, choice, type), sides) : operand;
    }

    // With a condition that is known, two constants of one type are the constant of its side.
    public static Operand? Known(BodyReader body, Place at, bool condition, Branch then, Branch other)
    {
        if (then is not Operand a || other is not Operand b || !IsKnown(a) || !IsKnown(b) || Conversions.Common(body, [a, b]) is not { } type) return null;
        return Constants.Of(body, condition ? a : b, type) is { } value ? Operands.Known(at, type, value) : null;
    }

    static bool IsKnown(Operand operand) => operand.Form is CharacterOperand || operand.Form is Typed typed && typed.Constant != null;

    public static Operand SettleSwitch(BodyReader body, Place at, SwitchOperand choice)
    {
        if (HasFailed(choice.Branches)) return Operands.Fail(at);
        if (FindCharacter(ValuesOf(choice.Branches)) is { } character) return FailCharacter(body, character);
        if (Conversions.Common(body, ValuesOf(choice.Branches)) is not { } type) return new Operand(at, choice);
        if (type == Types.Int && choice.Branches.All(branch => Conversions.CanBranch(body, branch, Types.Byte))) return new Operand(at, choice with { IsSmall = true });
        return Operands.Of(at, type, FinishSwitch(body, at, choice, type), ValuesOf(choice.Branches));
    }

    static bool HasFailed(List<Branch> branches) => ValuesOf(branches).Any(value => value.Form is Failed);

    // Where there is nothing but characters, C# has a char, also as a part of a tuple. The place of the first of them.
    static Place? FindCharacter(List<Operand> values)
    {
        if (values.All(value => value.Form is CharacterOperand)) return values[0].At;
        if (values[0].Form is not TupleOperand first) return null;
        for (var i = 0; i < first.Elements.Count; i++)
        {
            List<Operand> parts = [];
            foreach (var value in values)
                if (value.Form is TupleOperand tuple && tuple.Elements.Count == first.Elements.Count) parts.Add(tuple.Elements[i]);
            if (parts.Count == values.Count && FindCharacter(parts) is { } at) return at;
        }
        return null;
    }

    static Operand FailCharacter(BodyReader body, Place at) => body.Fail(at, "a character has no type by itself; write (int) in front");

    static List<Operand> ValuesOf(List<Branch> branches)
    {
        List<Operand> values = [];
        foreach (var branch in branches)
            if (branch is Operand value) values.Add(value);
        return values;
    }

    public static Expression Finish(BodyReader body, Place at, ChoiceOperand choice, TypeId type)
    {
        AskNulls(body, ValuesOf([choice.Then, choice.Else]), type);
        if (choice.Then is Operand then)
        {
            var thenCode = Conversions.To(body, then, type);
            if (choice.Else is Operand other) return new Conditional(choice.Condition, thenCode, Conversions.To(body, other, type));
            return new Sequence([Writer.Make(at, new If(choice.Condition, [], StopOf(choice.Else)))], thenCode);
        }
        return choice.Else is Operand only
            ? new Sequence([Writer.Make(at, new If(choice.Condition, StopOf(choice.Then), []))], Conversions.To(body, only, type))
            : Writer.Broken;
    }

    public static Expression FinishSwitch(BodyReader body, Place at, SwitchOperand choice, TypeId type)
    {
        AskNulls(body, ValuesOf(choice.Branches), type);
        var result = body.AddTemporary(type);
        List<ArmCode> arms = [];
        foreach (var branch in choice.Branches)
            arms.Add(branch is Operand value
                ? new ArmCode([Writer.Make(value.At, new StoreLocal(result, Conversions.To(body, value, type)))], true)
                : new ArmCode(StopOf(branch), false));
        List<Statement> code = [.. choice.First, .. Switches.Write(body, at, choice.Subject, choice.Fits, arms)];
        return new Sequence(code, body.Load(result));
    }

    // ---- Where C# reads a null in another way

    // C# first looks for a type among the sides, and there a null counts as a string, as an object, and as a union that can hold one of these.
    // What then comes to the place is a union that is there and holds nothing. The place would take the null itself, so here is no right answer.
    static void AskNulls(BodyReader body, List<Operand> values, TypeId to)
    {
        HashSet<TypeId> asked = [];
        foreach (var value in values)
        {
            if (Conversions.TypeOf(body, value) is not { } type || asked.Contains(type)) continue;
            asked.Add(type);
            if (!values.All(other => FallsInto(body, other, type))) continue;
            foreach (var other in values)
                if (IsLost(body, other, type, to))
                {
                    body.Wrong(other.At, $"in C# this null becomes {body.A(type)} without anything in it; write the two ways with if");
                    return;
                }
        }
    }

    // Whether C# may convert it to this type. More than TinyC# does, but never less.
    static bool FallsInto(BodyReader body, Operand operand, TypeId type) => operand.Form switch
    {
        NullOperand => TakesNull(body, type) || body.Table().InMaybe(type) != null,
        TupleOperand tuple => body.Table().Of(type) is Tuple wanted && wanted.Types.Count == tuple.Elements.Count
            && AllOf(tuple.Elements, (element, i) => FallsInto(body, element, wanted.Types[i])),
        Typed typed => Conversions.Can(body, operand, type) || body.Contents.CasesOf(type) != null && body.Table().InMaybe(typed.Type) == null,
        CharacterOperand or ListOperand or ChoiceOperand or SwitchOperand or NoResult or Failed => true,
    };

    static bool IsLost(BodyReader body, Operand operand, TypeId type, TypeId to)
    {
        var table = body.Table();
        switch (operand.Form)
        {
            case NullOperand: return TakesNull(body, type) && !(IsObject(body, type) && IsObject(body, table.InMaybe(to) ?? to));
            case TupleOperand tuple:
                return table.Of(type) is Tuple parts && table.Of(table.InMaybe(to) ?? to) is Tuple wanted && parts.Types.Count == wanted.Types.Count
                    && !AllOf(tuple.Elements, (element, i) => !IsLost(body, element, parts.Types[i], wanted.Types[i]));
            case ChoiceOperand choice: return ValuesOf([choice.Then, choice.Else]).Any(value => IsLost(body, value, type, to));
            case SwitchOperand choice: return ValuesOf(choice.Branches).Any(value => IsLost(body, value, type, to));
            default: return false;
        }
    }

    static bool AllOf(List<Operand> elements, Func<Operand, int, bool> test)
    {
        for (var i = 0; i < elements.Count; i++)
            if (!test(elements[i], i)) return false;
        return true;
    }

    static bool TakesNull(BodyReader body, TypeId type) => IsObject(body, type) || body.Contents.CasesOf(type) is { } cases && cases.Any(one => IsObject(body, one));

    static bool IsObject(BodyReader body, TypeId type) => type == Types.String || body.Contents.IsClass(type) || body.Contents.IsInterface(type);

    public static List<Statement> StopOf(Branch branch) => branch is StopBranch stop ? [Writer.Make(stop.At, new Stop(stop.Text))] : [];
}
