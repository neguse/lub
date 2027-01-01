using Common;
using Il;
using Shapes;

namespace Bind;

// One piece with one set of types, copied into the program: every T, every number and every call gets what it means there.
class Specializer
{
    public required EntryWriter To;
    public required Written Written;
    public required List<TypeId> Arguments;
    public required List<int> Numbers; // of the piece itself, then of its lambdas
    List<int> order = []; // see Template
    // What the types with a T in them have become.
    Dictionary<TypeId, TypeId> filled = [];
    Place at = new Place(0, 0, 0);

    // `number` is that of the piece itself.
    public static void Write(EntryWriter to, Written written, int number, string name)
    {
        List<int> numbers = [number];
        for (var i = 1; i < written.Functions.Count; i++) numbers.Add(to.Entries.Functions.NumberOf($"{name}#{i - 1}"));
        var writer = new Specializer { To = to, Written = written, Arguments = to.Entry.Arguments, Numbers = numbers };
        for (var i = 0; i < numbers.Count; i++) to.Add(numbers[i], writer.Function(i == 0 ? name : $"{name}#{i - 1}", written.Functions[i]), null);
        to.Entry.Sets = written.Sets;
        to.Entry.Asks = written.Asks;
        if (written.Calls is { } calls) to.Entry.Calls = calls.Select(call => writer.CopyFieldCall(call));
    }

    // Of a wrong piece nothing is written. But the program goes on to all that it uses with types that are known, so what is wrong there is said at once.
    public static void Note(EntryWriter to, Written wrong)
    {
        foreach (var use in wrong.Uses.Where(use => use.IsKnown()))
            switch (use.Target)
            {
                case Method method: _ = to.Method(method, use.Arguments, use.At); break;
                case Ability ability: _ = new Answers { To = to }.Ask(ability, use.Arguments[0], [Writer.Broken, Writer.Broken], use.At); break;
                case LambdaTarget: break;
            }
    }

    FieldCall CopyFieldCall(WrittenCall call)
    {
        List<Entry> runs = [];
        for (var i = call.Before.Uses; i < call.After.Uses; i++)
            if (Written.Uses[i].Target is Method method) runs.Add(To.Entries.EntryOfMethod(method, Written.Uses[i].Arguments.Select(argument => Closed(argument))));
        var asks = (Written.Asks ?? []).Take(call.After.Asks).Skip(call.Before.Asks);
        var funcs = (Written.Funcs ?? []).Take(call.After.Funcs).Skip(call.Before.Funcs);
        return new FieldCall(call.On, call.Name, runs, asks, funcs.FirstOrNull(func => true), call.At);
    }

    Function Function(string name, Template template)
    {
        order = template.Order;
        var locals = Lists.Repeat(new Local("", Types.None), template.Locals.Count);
        // What stands in the heading has its place at the name. The type of a local has it where the local gets its value, so the body comes first.
        at = Written.Name;
        for (var i = 0; i < locals.Count; i++)
            if (Place(i) < template.ParameterCount) locals[Place(i)] = LocalOf(template.Locals[i]);
        var result = Type(template.Result);
        var code = All(template.Body);
        for (var i = 0; i < locals.Count; i++)
            if (Place(i) >= template.ParameterCount) locals[Place(i)] = LocalOf(template.Locals[i]);
        return new Function { Name = name, Locals = locals, ParameterCount = template.ParameterCount, Result = result, Body = code };
    }

    Local LocalOf(Local local) => new Local(local.Name, Type(local.Type));

    Place PlaceOf(Statement statement) => new Place(Written.Name.File, statement.At.Start, statement.At.End);

    int Place(int local) => order.Count == 0 ? local : order[local];

    // The same type without a T.
    TypeId Closed(TypeId type)
    {
        var table = To.Contents.Table;
        if (!table.IsOpen(type)) return type;
        if (filled.GetOrNull(type) is { } known) return known;
        var closed = table.Fill(type, Arguments);
        filled[type] = closed;
        return closed;
    }

    TypeId Type(TypeId type) => To.Type(Closed(type), at);

    List<Statement> All(List<Statement> statements) => statements.Select(statement => Copy(statement));

    List<Expression> Every(List<Expression> all) => all.Select(one => Value(one));

    Statement Copy(Statement statement)
    {
        at = PlaceOf(statement);
        var start = Written.Name.Start;
        return new Statement(new Span(at.Start - start, at.End - start), statement.Form switch
        {
            StoreLocal x => new StoreLocal(Place(x.Local), Value(x.Value)),
            StoreStatic x => new StoreStatic(To.Static(new StaticNumber(x.Static), at), Value(x.Value)),
            StoreField x => x with { Object = Value(x.Object), Value = Value(x.Value) },
            StoreItem x => new StoreItem(Value(x.List), Value(x.At), Value(x.Value)),
            AddItem x => new AddItem(Value(x.List), Value(x.Value)),
            AddItems x => new AddItems(Value(x.List), Value(x.From)),
            AddMemory x => new AddMemory(Value(x.List), Value(x.From)),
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
        LoadStatic x => new LoadStatic(To.Static(new StaticNumber(x.Static), at), Type(x.Type)),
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
        NewObject x => CopyObject(x),
        NewList x => new NewList(Every(x.Items), Type(x.Type)),
        NewFilled x => new NewFilled(Value(x.Item), Value(x.Count), Type(x.Type)),
        NewString x => new NewString(Every(x.Pieces)),
        NewFunc x => new NewFunc(LambdaOf(x.Function), Every(x.Keeps), Type(x.Type)),
        IsCase x => x with { Union = Value(x.Union) },
        EnumNumber x => new EnumNumber(Value(x.Of)),
        AsInterface x => new AsInterface(Value(x.Object), Type(x.Type)),
        Call x => CopyCall(x),
        CallExternal x => x,
        CallInterface x => x with { Object = Value(x.Object), Arguments = Every(x.Arguments), Type = Type(x.Type) },
        CallFunc x => new CallFunc(Value(x.Func), Every(x.Arguments), Type(x.Type)),
        Sequence x => new Sequence(All(x.First), Value(x.Then)),
    };

    int LambdaOf(int use) => Written.Uses[use].Target is LambdaTarget lambda ? Numbers[lambda.Function] : throw new Exception("only a lambda is handed over");

    // Its Maker runs here, and StaticOrder has to know that.
    Expression CopyObject(NewObject made)
    {
        var fields = made.Fields.Select(field => field with { Value = Value(field.Value) });
        var type = Type(made.Type);
        _ = To.Maker(Closed(made.Type), at);
        return new NewObject(fields, type);
    }

    Expression CopyCall(Call call)
    {
        var use = Written.Uses[call.Function];
        var values = Every(call.Arguments);
        var closed = use.Arguments.Select(argument => Closed(argument));
        switch (use.Target)
        {
            case Method method: return To.Call(method, closed, values, Type(call.Type), use.At);
            case Ability ability: return new Answers { To = To }.Ask(ability, closed[0], values, use.At);
            case LambdaTarget: break;
        }
        throw new Exception("a lambda is not called by its name");
    }
}
