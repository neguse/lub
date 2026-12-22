using Common;
using Il;
using Shapes;

namespace Bind;

// Which statics the initial value of each static reads, and by that the order in which they get their values.
class StaticOrder
{
    public required Gatherer From;
    public required List<Error> Errors;
    List<List<int>> reads = [];

    public static List<int> Find(Gatherer from, List<Error> errors)
    {
        var order = new StaticOrder { From = from, Errors = errors };
        for (var i = 0; i < from.Statics.Count; i++) order.reads.Add(new Reach { From = from }.Find(from.Statics[i].Initial));
        for (var i = 0; i < from.Statics.Count; i++) from.Statics[i] = from.Statics[i] with { Reads = order.reads[i] };
        order.AskTypes();
        return errors.Count > 0 ? [] : order.InOrder();
    }

    TypeNumber? HomeOf(int number) => From.StaticSources[number] is { } source ? From.Declarations.Statics[source.Number].In : null;

    // C# fills the statics of one type from top to bottom, and those of another type when the first of them is read. Where that would find a
    // static without its value, the program is refused.
    void AskTypes()
    {
        List<List<int>> edges = [];
        foreach (var type in From.Declarations.Members) edges.Add([]);
        for (var i = 0; i < reads.Count; i++)
            if (HomeOf(i) is { } home)
                foreach (var read in reads[i])
                    if (HomeOf(read) is { } other)
                    {
                        edges[home.Number].Add(other.Number);
                        if (home == other && IsAbove(i, read)) Wrong(i, read, "stands further down and has no value yet; put it above");
                    }
        var components = Components.Find(edges);
        for (var i = 0; i < reads.Count; i++)
            if (HomeOf(i) is { } home)
                foreach (var read in reads[i])
                    if (HomeOf(read) is { } other && home != other && components[home.Number] == components[other.Number])
                        Wrong(i, read, "is read here, and its type reads statics of this type; put them all into one type");
    }

    bool IsAbove(int one, int other) => From.StaticSources[one] is { } a && From.StaticSources[other] is { } b && a.Number <= b.Number;

    void Wrong(int number, int read, string why) => Errors.Add(new Error(From.StaticPlaces[number], $"{From.Statics[read].Name} {why}"));

    // No static reads itself any more, so each can wait for the ones that it reads.
    List<int> InOrder()
    {
        List<int> order = [];
        var isDone = Lists.Repeat(false, reads.Count);
        for (var i = 0; i < reads.Count; i++) AddTo(order, isDone, i);
        return order;
    }

    void AddTo(List<int> order, List<bool> isDone, int number)
    {
        if (isDone[number]) return;
        isDone[number] = true;
        foreach (var read in reads[number]) AddTo(order, isDone, read);
        order.Add(number);
    }
}

// Every static that a function reads, also through what it calls and the objects it makes.
class Reach
{
    public required Gatherer From;
    HashSet<int> functions = [];
    HashSet<int> statics = [];
    List<int> open = [];

    public List<int> Find(int function)
    {
        Add(function);
        while (open.Count > 0)
        {
            var next = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            All(From.Functions[next].Body);
        }
        return statics.Items().OrderBy(number => number);
    }

    void Add(int function)
    {
        if (functions.Contains(function)) return;
        functions.Add(function);
        open.Add(function);
    }

    void All(List<Statement> statements)
    {
        foreach (var statement in statements)
            switch (statement.Form)
            {
                case StoreLocal x: Value(x.Value); break;
                case StoreStatic x: Value(x.Value); break;
                case StoreField x: Every([x.Object, x.Value]); break;
                case StoreItem x: Every([x.List, x.At, x.Value]); break;
                case AddItem x: Every([x.List, x.Value]); break;
                case AddItems x: Every([x.List, x.From]); break;
                case InsertItem x: Every([x.List, x.At, x.Value]); break;
                case RemoveItem x: Every([x.List, x.At]); break;
                case ClearList x: Value(x.List); break;
                case Evaluate x: Value(x.Value); break;
                case If x:
                    Value(x.Condition);
                    All(x.Then);
                    All(x.Else);
                    break;
                case Switch x:
                    Value(x.On);
                    foreach (var arm in x.Arms) All(arm.Body);
                    All(x.Else ?? []);
                    break;
                case Loop x:
                    All(x.Body);
                    All(x.Step);
                    break;
                case Return x: Value(x.Value); break;
                case Stop x: Value(x.Text); break;
                case Break or Continue: break;
            }
    }

    void Every(List<Expression> all)
    {
        foreach (var one in all) Value(one);
    }

    void Value(Expression code)
    {
        switch (code)
        {
            case IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral or LoadLocal: break;
            case LoadStatic x: statics.Add(x.Static); break;
            case LoadField x: Value(x.Object); break;
            case LoadPart x: Value(x.Value); break;
            case LoadItem x: Every([x.List, x.At]); break;
            case LoadCount x: Value(x.List); break;
            case LoadCase x: Value(x.Union); break;
            case Arithmetic x: Every([x.Left, x.Right]); break;
            case Negate x: Value(x.Of); break;
            case Convert x: Value(x.Of); break;
            case Compare x: Every([x.Left, x.Right]); break;
            case Equal x: Every([x.Left, x.Right]); break;
            case Not x: Value(x.Of); break;
            case And x: Every([x.Left, x.Right]); break;
            case Or x: Every([x.Left, x.Right]); break;
            case Conditional x: Every([x.Condition, x.Then, x.Else]); break;
            case NewValue x: Every(x.Parts); break;
            case NewCase x: Value(x.Of); break;
            case NewObject x:
                if (From.Types[x.Type.Number].Shape is ClassShape made) Add(made.Maker);
                foreach (var field in x.Fields) Value(field.Value);
                break;
            case NewList x: Every(x.Items); break;
            case NewFilled x: Every([x.Item, x.Count]); break;
            case NewString x: Every(x.Pieces); break;
            case NewFunc x:
                Add(x.Function);
                Every(x.Keeps);
                break;
            case IsCase x: Value(x.Union); break;
            case EnumNumber x: Value(x.Of); break;
            case AsInterface x: Value(x.Object); break;
            case Call x:
                Add(x.Function);
                Every(x.Arguments);
                break;
            case CallExternal x: Every(x.Arguments); break;
            case CallInterface x:
                Value(x.Object);
                Every(x.Arguments);
                break;
            case CallFunc x:
                Value(x.Func);
                Every(x.Arguments);
                break;
            case Sequence x:
                All(x.First);
                Value(x.Then);
                break;
        }
    }
}
