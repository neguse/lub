using Common;
using Il;
using Shapes;

namespace Bind;

// Writes the entry of a class that implements IGame: the three functions that the host calls, and the static in which the object stands, so that
// it lives from one frame to the next and through a reload.
class GameWriter
{
    public required EntryWriter To;
    static readonly Place Nowhere = new Place(0, 0, 0);

    static Statement Make(StatementForm form) => Writer.Make(Nowhere, form);

    public void Write(TypeNumber number, string name)
    {
        var entry = To.Entry;
        var functions = To.Entries.Functions;
        var table = To.Contents.Table;
        var type = table.MakeDeclared(number, []);
        var game = To.Type(type, Nowhere);
        var maybe = To.Type(table.MakeMaybe(type), Nowhere);
        var initial = functions.NumberOf($"initial(game({name}))");
        To.Add(initial, FunctionOf($"initial(game({name}))", [], 0, maybe, [Make(new Return(new NewCase(0, Writer.Nothing, maybe)))]), null);
        entry.Draft = new DraftStatic($"game({name})", maybe, false, "null");

        _ = To.Maker(type, Nowhere);
        To.Add(functions.NumberOf($"make({name})"), FunctionOf($"make({name})", [], 0, Types.None, [
            Make(new StoreStatic(entry.Number, new NewCase(1, new NewObject([], game), maybe))),
            Writer.End(Nowhere)]), null);
        AddCall(number, "Init", $"init({name})", []);
        AddCall(number, "Frame", $"frame({name})", [new Local("dt", Types.Float)]);
    }

    // A function that calls this method of the object. It hands on what it takes.
    void AddCall(TypeNumber number, string method, string name, List<Local> parameters)
    {
        var game = To.Contents.Table.MakeDeclared(number, []);
        var there = new LoadStatic(To.Entry.Number, To.Type(To.Contents.Table.MakeMaybe(game), Nowhere));
        List<Expression> given = [new LoadCase(there, 1, To.Type(game, Nowhere))];
        for (var i = 0; i < parameters.Count; i++) given.Add(new LoadLocal(i, parameters[i].Type));
        var call = new Call(To.Function(To.Contents.MethodIn(number, method), [], Nowhere), given, Types.None);
        To.Add(To.Entries.Functions.NumberOf(name), FunctionOf(name, parameters, parameters.Count, Types.None, [
            Make(new If(new IsCase(there, 1), [], [Make(new Stop(new StringLiteral("the game has not been made")))])),
            Make(new Evaluate(call)),
            Writer.End(Nowhere)]), null);
    }

    static Function FunctionOf(string name, List<Local> locals, int parameters, TypeId result, List<Statement> body) =>
        new Function { Name = name, Locals = locals, ParameterCount = parameters, Result = result, Body = body };
}
