using Common;
using Il;
using Shapes;

namespace Split;

// Goes through a function and takes its numbers out: a float in the source of a game becomes a LoadStatic with a number below zero, and its value
// goes into Values. So two versions of a function that differ only in numbers, or in where their text stands, are alike, and nothing that was
// made of the first one has to be made again.
class Unnumbered
{
    public required bool AreTaken; // whether there are numbers to take out
    public required bool HasPlaces; // whether it still says where its text stands
    public List<float> Values = [];

    public static int? PlaceOrNull(LoadStatic code) => code.Static < 0 ? -1 - code.Static : null;

    public Function Of(Function function) => new Function { Name = function.Name, Locals = function.Locals, ParameterCount = function.ParameterCount, Result = function.Result, Body = All(function.Body) };

    // 0 and 1 are mostly there for the form of a thing. The other ones are what is turned while a game is being made.
    Expression Taken(FloatLiteral number)
    {
        if (!AreTaken || number.Value == 0 || number.Value == 1) return number;
        Values.Add(number.Value);
        return new LoadStatic(-Values.Count, Types.Float);
    }

    List<Statement> All(List<Statement> statements) => statements.Select(statement => new Statement(HasPlaces ? statement.At : new Span(0, 0), Form(statement.Form)));
    List<Expression> Every(List<Expression> all) => all.Select(one => In(one));

    StatementForm Form(StatementForm form) => form switch
    {
        StoreLocal x => x with { Value = In(x.Value) },
        StoreStatic x => x with { Value = In(x.Value) },
        StoreField x => x with { Object = In(x.Object), Value = In(x.Value) },
        StoreItem x => new StoreItem(In(x.List), In(x.At), In(x.Value)),
        AddItem x => new AddItem(In(x.List), In(x.Value)),
        AddItems x => new AddItems(In(x.List), In(x.From)),
        AddMemory x => new AddMemory(In(x.List), In(x.From)),
        InsertItem x => new InsertItem(In(x.List), In(x.At), In(x.Value)),
        RemoveItem x => new RemoveItem(In(x.List), In(x.At)),
        ClearList x => new ClearList(In(x.List)),
        Evaluate x => new Evaluate(In(x.Value)),
        If x => new If(In(x.Condition), All(x.Then), All(x.Else)),
        Switch x => new Switch(In(x.On), x.Arms.Select(arm => arm with { Body = All(arm.Body) }), x.Else is { } rest ? All(rest) : null),
        Loop x => x with { Body = All(x.Body), Step = All(x.Step) },
        Break x => x,
        Continue x => x,
        Return x => new Return(In(x.Value)),
        Stop x => new Stop(In(x.Text)),
    };

    Expression In(Expression code) => code switch
    {
        FloatLiteral x => Taken(x),
        IntLiteral or LongLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral or LoadLocal or LoadStatic => code,
        LoadField x => x with { Object = In(x.Object) },
        LoadPart x => x with { Value = In(x.Value) },
        LoadItem x => x with { List = In(x.List), At = In(x.At) },
        LoadCount x => new LoadCount(In(x.List)),
        LoadCase x => x with { Union = In(x.Union) },
        Arithmetic x => x with { Left = In(x.Left), Right = In(x.Right) },
        Negate x => x with { Of = In(x.Of) },
        Convert x => x with { Of = In(x.Of) },
        Compare x => x with { Left = In(x.Left), Right = In(x.Right) },
        Equal x => new Equal(In(x.Left), In(x.Right)),
        Not x => new Not(In(x.Of)),
        And x => new And(In(x.Left), In(x.Right)),
        Or x => new Or(In(x.Left), In(x.Right)),
        Conditional x => new Conditional(In(x.Condition), In(x.Then), In(x.Else)),
        NewValue x => x with { Parts = Every(x.Parts) },
        NewCase x => x with { Of = In(x.Of) },
        NewObject x => x with { Fields = x.Fields.Select(field => field with { Value = In(field.Value) }) },
        NewList x => x with { Items = Every(x.Items) },
        NewFilled x => x with { Item = In(x.Item), Count = In(x.Count) },
        NewString x => new NewString(Every(x.Pieces)),
        NewFunc x => x with { Keeps = Every(x.Keeps) },
        IsCase x => x with { Union = In(x.Union) },
        EnumNumber x => new EnumNumber(In(x.Of)),
        AsInterface x => x with { Object = In(x.Object) },
        Call x => x with { Arguments = Every(x.Arguments) },
        CallExternal x => x with { Arguments = Every(x.Arguments) },
        CallInterface x => x with { Object = In(x.Object), Arguments = Every(x.Arguments) },
        CallFunc x => x with { Func = In(x.Func), Arguments = Every(x.Arguments) },
        Sequence x => new Sequence(All(x.First), In(x.Then)),
    };
}
