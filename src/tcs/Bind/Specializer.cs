using Common;
using Il;
using Shapes;

namespace Bind;

// One piece with one set of types, copied into the program: every T, every number and every call gets what it means there.
class Specializer
{
    public required Gatherer To;
    public required Written? Written;
    public required List<TypeId> Arguments;
    public required int First; // the number of the piece itself; its lambdas follow
    public required Place? From;
    public required List<int> Order; // see Template
    Dictionary<TypeId, TypeId> types = [];
    Place at = new Place(0, 0, 0);

    public static void Write(Gatherer to, PieceJob job)
    {
        var writer = new Specializer { To = to, Written = job.Written, Arguments = job.Arguments, First = job.First, From = job.From, Order = [] };
        for (var i = 0; i < job.Written.Functions.Count; i++)
        {
            var template = job.Written.Functions[i];
            writer.Order = template.Order;
            to.Functions[job.First + i] = writer.Function(i == 0 ? job.Name : $"{job.Name}#{i - 1}", template);
        }
    }

    // Code that is in the types of the declarations and calls nothing.
    public static Expression Renumber(Gatherer to, Expression code, Place at)
    {
        var writer = new Specializer { To = to, Written = null, Arguments = [], First = 0, From = null, Order = [] };
        writer.at = at;
        return writer.Value(code);
    }

    Function Function(string name, Template template)
    {
        if (template.Body.Count > 0) at = PlaceOf(template.Body[0]);
        var locals = Lists.Repeat(new Local("", Types.None), template.Locals.Count);
        for (var i = 0; i < locals.Count; i++) locals[Place(i)] = new Local(template.Locals[i].Name, Type(template.Locals[i].Type));
        var result = Type(template.Result);
        return new Function { Name = name, Locals = locals, ParameterCount = template.ParameterCount, Result = result, Body = All(template.Body) };
    }

    Home Home() => Written is { } written ? written.Home : throw new Exception("only a piece has statements");

    Place PlaceOf(Statement statement) => new Place(Home().File, statement.At.Start, statement.At.End);

    int Place(int local) => Order.Count == 0 ? local : Order[local];

    // The same type without a T, in the table of the gatherer.
    TypeId Closed(TypeId type) => Written is { } written ? To.Table.Rebuild(written.Table, type, Arguments) : type;

    TypeId Type(TypeId type)
    {
        if (types.GetOrNull(type) is { } known) return known;
        var number = To.Number(Closed(type), From ?? at);
        types[type] = number;
        return number;
    }

    List<Statement> All(List<Statement> statements) => statements.Select(statement => Copy(statement));

    List<Expression> Every(List<Expression> all) => all.Select(one => Value(one));

    Statement Copy(Statement statement)
    {
        at = PlaceOf(statement);
        var start = Home().Start;
        return new Statement(new Span(at.Start - start, at.End - start), statement.Form switch
        {
            StoreLocal x => new StoreLocal(Place(x.Local), Value(x.Value)),
            StoreStatic x => new StoreStatic(To.StaticOf(new StaticNumber(x.Static)), Value(x.Value)),
            StoreField x => x with { Object = Value(x.Object), Value = Value(x.Value) },
            StoreItem x => new StoreItem(Value(x.List), Value(x.At), Value(x.Value)),
            AddItem x => new AddItem(Value(x.List), Value(x.Value)),
            AddItems x => new AddItems(Value(x.List), Value(x.From)),
            InsertItem x => new InsertItem(Value(x.List), Value(x.At), Value(x.Value)),
            RemoveItem x => new RemoveItem(Value(x.List), Value(x.At)),
            ClearList x => new ClearList(Value(x.List)),
            Evaluate x => new Evaluate(Value(x.Value)),
            If x => new If(Value(x.Condition), All(x.Then), All(x.Else)),
            Switch x => new Switch(Value(x.On), x.Arms.Select(arm => arm with { Body = All(arm.Body) }), x.Else is { } rest ? All(rest) : null),
            Loop x => x with { Body = All(x.Body), Step = All(x.Step) },
            Break x => x,
            Continue x => x,
            Return x => new Return(Value(x.Value)),
            Stop x => new Stop(Value(x.Text)),
        });
    }

    Expression Value(Expression code) => code switch
    {
        IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral => code,
        EnumLiteral x => x with { Type = Type(x.Type) },
        LoadLocal x => new LoadLocal(Place(x.Local), Type(x.Type)),
        LoadStatic x => new LoadStatic(To.StaticOf(new StaticNumber(x.Static)), Type(x.Type)),
        LoadField x => x with { Object = Value(x.Object), Type = Type(x.Type) },
        LoadPart x => x with { Value = Value(x.Value), Type = Type(x.Type) },
        LoadItem x => new LoadItem(Value(x.List), Value(x.At), Type(x.Type)),
        LoadCount x => new LoadCount(Value(x.List)),
        LoadCase x => x with { Union = Value(x.Union), Type = Type(x.Type) },
        Arithmetic x => x with { Left = Value(x.Left), Right = Value(x.Right) },
        Negate x => x with { Of = Value(x.Of) },
        Convert x => x with { Of = Value(x.Of) },
        Compare x => x with { Left = Value(x.Left), Right = Value(x.Right) },
        Equal x => new Equal(Value(x.Left), Value(x.Right)),
        Not x => new Not(Value(x.Of)),
        And x => new And(Value(x.Left), Value(x.Right)),
        Or x => new Or(Value(x.Left), Value(x.Right)),
        Conditional x => new Conditional(Value(x.Condition), Value(x.Then), Value(x.Else)),
        NewValue x => new NewValue(Every(x.Parts), Type(x.Type)),
        NewCase x => x with { Of = Value(x.Of), Type = Type(x.Type) },
        NewObject x => new NewObject(x.Fields.Select(field => field with { Value = Value(field.Value) }), Type(x.Type)),
        NewList x => new NewList(Every(x.Items), Type(x.Type)),
        NewFilled x => new NewFilled(Value(x.Item), Value(x.Count), Type(x.Type)),
        NewString x => new NewString(Every(x.Pieces)),
        NewFunc x => new NewFunc(FunctionOf(x.Function), Every(x.Keeps), Type(x.Type)),
        IsCase x => x with { Union = Value(x.Union) },
        EnumNumber x => new EnumNumber(Value(x.Of)),
        AsInterface x => new AsInterface(Value(x.Object), Type(x.Type)),
        Call x => CopyCall(x),
        CallExternal x => x,
        CallInterface x => x with { Object = Value(x.Object), Arguments = Every(x.Arguments), Type = Type(x.Type) },
        CallFunc x => new CallFunc(Value(x.Func), Every(x.Arguments), Type(x.Type)),
        Sequence x => new Sequence(All(x.First), Value(x.Then)),
    };

    Use UseOf(int number) => Written is { } written ? written.Uses[number] : throw new Exception("only a piece calls something");

    int FunctionOf(int use) => UseOf(use).Target is LambdaTarget lambda ? First + lambda.Function : throw new Exception("only a lambda is handed over");

    Expression CopyCall(Call call)
    {
        var use = UseOf(call.Function);
        var values = Every(call.Arguments);
        var closed = use.Arguments.Select(argument => Closed(argument));
        switch (use.Target)
        {
            case MethodNumber method:
                return To.Pieces.Methods[method.Number] == null
                    ? new CallExternal(To.ExternalOf(method, closed, From ?? use.At), values, Type(call.Type))
                    : new Call(To.FunctionOf(method, closed, use.At, From), values, Type(call.Type));
            case Ability ability: return new Answers { To = To }.Ask(ability, closed[0], values, From ?? use.At);
            case LambdaTarget: break;
        }
        throw new Exception("a lambda is not called by its name");
    }
}
