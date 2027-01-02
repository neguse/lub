using Bind;
using Il;
using Shapes;

namespace Split;

record struct Copy(int To, int From); // between two locals

// What a function says about itself, from its body alone.
class Facts
{
    public required Function Of;
    public required Function Now; // without its numbers
    public required Function Same; // that without its places: one and the same object as long as nothing else changes
    public required List<float> Values; // the numbers
    public required List<int> Stores; // how often the body sets each local
    public bool IsChanging = false; // it sets something that others can see
    public bool CanStop = false;
    public List<int> Calls = [];
    public List<int> Externals = [];
    public HashSet<int> Changed = []; // the locals with a list that the body changes, through this local or through one that got the list from it
    HashSet<int> repeats = []; // the functions that make a list
    List<Copy> copies = [];
    List<int> others = []; // the locals that get neither a list that is made there nor what another local of the body has

    public static Facts About(Function function, bool areNumbersTaken, Found found, Facts? before)
    {
        var taker = new Unnumbered { AreTaken = areNumbersTaken, HasPlaces = true };
        var now = taker.Of(function);
        var same = new Unnumbered { AreTaken = areNumbersTaken, HasPlaces = false }.Of(function);
        if (before is { } old && SameIl.IsFunction(same, old.Same)) return new Facts { Of = function, Now = now, Same = old.Same, Values = taker.Values, Stores = old.Stores, IsChanging = old.IsChanging, CanStop = old.CanStop, Calls = old.Calls, Externals = old.Externals, Changed = old.Changed };
        var facts = new Facts { Of = function, Now = now, Same = same, Values = taker.Values, Stores = Lists.Repeat(0, function.Locals.Count) };
        facts.repeats = found.Repeats;
        facts.All(function.Body);
        facts.Follow();
        return facts;
    }

    // Two locals with one list change together. The first one got it before the second, so going back once finds them all.
    // A list that the body did not make is one that others can see.
    void Follow()
    {
        for (var i = copies.Count - 1; i >= 0; i--)
            if (Changed.Contains(copies[i].To)) Changed.Add(copies[i].From);
        if (others.Any(local => Changed.Contains(local))) IsChanging = true;
    }

    // Whether one of the statements leaves the ones around it.
    public static bool IsLeaving(List<Statement> statements) => statements.Any(statement => statement.Form switch
    {
        Return or Stop or Break or Continue => true,
        If x => IsLeaving(x.Then) || IsLeaving(x.Else),
        Switch x => x.Arms.Any(arm => IsLeaving(arm.Body)) || (x.Else is { } rest && IsLeaving(rest)),
        Loop x => IsLeaving(x.Body),
        _ => false,
    });

    void All(List<Statement> statements)
    {
        foreach (var statement in statements) One(statement.Form);
    }

    bool IsMaking(Expression value) => value is NewList or NewFilled || value is Call x && repeats.Contains(x.Function);

    void Change(Expression list)
    {
        if (list is LoadLocal x && x.Local >= Of.ParameterCount) Changed.Add(x.Local);
        else IsChanging = true;
        In(list);
    }

    void One(StatementForm form)
    {
        switch (form)
        {
            case StoreLocal x:
                Stores[x.Local] += 1;
                if (x.Value is LoadLocal from && from.Local >= Of.ParameterCount) copies.Add(new Copy(x.Local, from.Local));
                else if (!IsMaking(x.Value)) others.Add(x.Local);
                In(x.Value);
                break;
            case StoreStatic x:
                IsChanging = true;
                In(x.Value);
                break;
            case StoreField x:
                IsChanging = true;
                In(x.Object);
                In(x.Value);
                break;
            case StoreItem x:
                CanStop = true;
                Change(x.List);
                In(x.At);
                In(x.Value);
                break;
            case AddItem x:
                Change(x.List);
                In(x.Value);
                break;
            case AddItems x:
                Change(x.List);
                In(x.From);
                break;
            case AddMemory x:
                Change(x.List);
                In(x.From);
                break;
            case InsertItem x:
                CanStop = true;
                Change(x.List);
                In(x.At);
                In(x.Value);
                break;
            case RemoveItem x:
                CanStop = true;
                Change(x.List);
                In(x.At);
                break;
            case ClearList x: Change(x.List); break;
            case Evaluate x: In(x.Value); break;
            case If x:
                In(x.Condition);
                All(x.Then);
                All(x.Else);
                break;
            case Switch x:
                In(x.On);
                foreach (var arm in x.Arms) All(arm.Body);
                if (x.Else is { } rest) All(rest);
                break;
            case Loop x:
                All(x.Body);
                All(x.Step);
                break;
            case Break or Continue: break;
            case Return x:
                In(x.Value);
                break;
            case Stop x:
                CanStop = true;
                In(x.Text);
                break;
        }
    }

    void Every(List<Expression> all)
    {
        foreach (var one in all) In(one);
    }

    void In(Expression code)
    {
        switch (code)
        {
            case IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral or LoadLocal or LoadStatic: break;
            case LoadField x: In(x.Object); break;
            case LoadPart x: In(x.Value); break;
            case LoadItem x:
                CanStop = true;
                In(x.List);
                In(x.At);
                break;
            case LoadCount x: In(x.List); break;
            case LoadCase x: In(x.Union); break;
            case Arithmetic x:
                if ((x.Operator == ArithmeticOperator.Divide || x.Operator == ArithmeticOperator.Remainder) && (x.Number == NumberKind.Int || x.Number == NumberKind.Long) && !(x.Right is IntLiteral or LongLiteral)) CanStop = true;
                In(x.Left);
                In(x.Right);
                break;
            case Negate x: In(x.Of); break;
            case Convert x: In(x.Of); break;
            case Compare x:
                In(x.Left);
                In(x.Right);
                break;
            case Equal x:
                In(x.Left);
                In(x.Right);
                break;
            case Not x: In(x.Of); break;
            case And x:
                In(x.Left);
                In(x.Right);
                break;
            case Or x:
                In(x.Left);
                In(x.Right);
                break;
            case Conditional x:
                In(x.Condition);
                In(x.Then);
                In(x.Else);
                break;
            case NewValue x: Every(x.Parts); break;
            case NewCase x: In(x.Of); break;
            case NewObject x:
                foreach (var field in x.Fields) In(field.Value);
                break;
            case NewList x: Every(x.Items); break;
            case NewFilled x:
                In(x.Item);
                In(x.Count);
                break;
            case NewString x: Every(x.Pieces); break;
            case NewFunc x:
                Calls.Add(x.Function);
                Every(x.Keeps);
                break;
            case IsCase x: In(x.Union); break;
            case EnumNumber x: In(x.Of); break;
            case AsInterface x: In(x.Object); break;
            case Call x:
                Calls.Add(x.Function);
                Every(x.Arguments);
                break;
            case CallExternal x:
                Externals.Add(x.External);
                Every(x.Arguments);
                break;
            case CallInterface x:
                IsChanging = true;
                CanStop = true;
                In(x.Object);
                Every(x.Arguments);
                break;
            // What it calls was counted where the function was handed over
            case CallFunc x:
                CanStop = true;
                In(x.Func);
                Every(x.Arguments);
                break;
            case Sequence x:
                All(x.First);
                In(x.Then);
                break;
        }
    }
}
