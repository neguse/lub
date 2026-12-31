using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What stands between the ( ) of a call or of a new value.
static class Arguments
{
    // The values are read here, in the order in which they are written. A lambda waits until the types of its parameters are known, but it
    // sees only what is certain where it stands.
    public static List<Given> Read(BodyReader body, List<ArgumentSyntax> arguments)
    {
        List<Given> all = [];
        foreach (var argument in arguments)
            switch (argument.Value)
            {
                case ExpressionSyntax value: all.Add(new Given(argument.Name, value.At, Expressions.ReadHanded(body, value))); break;
                case LambdaSyntax lambda: all.Add(new Given(argument.Name, lambda.At, new Waiting(lambda, body.Here))); break;
            }
        return all;
    }

    // For what is not known, so that all that is wrong in the arguments is said at once.
    public static void ReadLost(BodyReader body, List<ArgumentSyntax> arguments)
    {
        foreach (var argument in Read(body, arguments))
            if (argument.Value is Waiting lambda) Lambdas.ReadLost(body, lambda);
    }

    // For each argument the number of the parameter it is for. null when they do not fit; that is said here.
    public static List<int>? Place(BodyReader body, Place at, string of, string what, List<Slot> slots, List<Given> arguments)
    {
        List<int> places = [];
        var isNamed = false;
        foreach (var argument in arguments)
        {
            if (argument.Name is { } name)
            {
                isNamed = true;
                if (slots.IndexOrNull(slot => slot.Name == name.Text) is not { } found)
                {
                    body.Wrong(name.At, $"{of} has no {what} {name.Text}");
                    return null;
                }
                if (places.Contains(found))
                {
                    body.Wrong(name.At, $"{name.Text} has a value already");
                    return null;
                }
                places.Add(found);
            }
            else if (isNamed)
            {
                body.Wrong(argument.At, "an argument without a name stands in front of those with a name");
                return null;
            }
            else places.Add(places.Count);
        }
        // What a Func takes has no names.
        var isNameless = slots.Any(slot => slot.Name == "");
        if (arguments.Count > slots.Count || places.Any(place => place >= slots.Count) || isNameless && arguments.Count < slots.Count && body.Contents.Caret == null)
        {
            body.Wrong(at, $"{of} takes {Words.Counted(slots.Count, what)}, not {arguments.Count}");
            return null;
        }
        // Behind a caret more can follow.
        for (var i = 0; i < slots.Count; i++)
            if (!places.Contains(i) && slots[i].Default == null && body.Contents.Caret == null)
            {
                body.Wrong(at, $"{of} needs a value for {slots[i].Name}{Habits.Instead($"{of}()")}");
                return null;
            }
        return places;
    }

    // All values in the order of the slots, for something that takes no lambdas.
    public static Arranged? Arrange(BodyReader body, Place at, string of, string what, List<Slot> slots, List<Given> arguments)
    {
        List<Operand> values = [];
        foreach (var argument in arguments)
            switch (argument.Value)
            {
                case Operand value: values.Add(value); break;
                case Waiting lambda:
                    body.Wrong(argument.At, "a lambda is handed only to a method with a Func");
                    Lambdas.ReadLost(body, lambda);
                    break;
            }
        if (values.Count < arguments.Count || Place(body, at, of, what, slots, arguments) is not { } places) return null;
        List<Placed> placed = [];
        for (var i = 0; i < values.Count; i++) placed.Add(new Placed(places[i], values[i].At, Conversions.To(body, values[i], slots[places[i]].Type)));
        return Fill(body, slots, placed);
    }

    public static Arranged Fill(BodyReader body, List<Slot> slots, List<Placed> placed)
    {
        List<Expression> values = [];
        foreach (var slot in slots) values.Add(slot.Default is { } value ? Constants.Default(body.Contents.ValueOf(value), body.Table(), slot.Type) : Writer.Broken);
        List<Statement> first = [];
        PutInOrder(body, first, placed, values);
        return new Arranged(first, values);
    }

    // Each value into its slot. The slots are evaluated from left to right, so what is written in another order is kept in locals first.
    public static void PutInOrder(BodyReader body, List<Statement> first, List<Placed> placed, List<Expression> values)
    {
        var isInOrder = true;
        for (var i = 1; i < placed.Count; i++)
            if (placed[i].Slot < placed[i - 1].Slot) isInOrder = false;
        foreach (var one in placed)
            values[one.Slot] = isInOrder || IsFunc(one.Code) ? one.Code : body.Hold(first, one.At, one.Code);
    }

    // A function is made nowhere but in an argument, also where it may be left out. Nothing runs when it is made, so its order does not matter.
    static bool IsFunc(Expression code) => code is NewFunc || code is NewCase some && some.Of is NewFunc;
}

// An argument as it is written.
record struct Given(Name? Name, Place At, GivenValue Value);
union GivenValue(Operand, Waiting);
// Set: what was certain where the lambda stands.
record struct Waiting(LambdaSyntax Syntax, Certain Here);

// A parameter or a part that wants a value.
record struct Slot(string Name, TypeId Type, ValueNumber? Default);
record struct Placed(int Slot, Place At, Expression Code);
// First is run before the values are evaluated.
record struct Arranged(List<Statement> First, List<Expression> Values);
