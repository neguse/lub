using Common;
using Il;
using Shapes;

namespace Bind;

// Writes the entry of a class that implements IGame: the two functions that the host calls, and the static in which the object stands, so that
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

        var made = new LoadLocal(0, game);
        _ = To.Maker(type, Nowhere);
        var init = new Call(To.Function(To.Contents.MethodIn(number, "Init"), [], Nowhere), [made], Types.None);
        To.Add(functions.NumberOf($"start({name})"), FunctionOf($"start({name})", [new Local("", game)], 0, Types.None, [
            Make(new StoreLocal(0, new NewObject([], game))),
            Make(new StoreStatic(entry.Number, new NewCase(1, made, maybe))),
            Make(new Evaluate(init)),
            Writer.End(Nowhere)]), null);

        var there = new LoadStatic(entry.Number, maybe);
        var frame = new Call(To.Function(To.Contents.MethodIn(number, "Frame"), [], Nowhere), [new LoadCase(there, 1, game), new LoadLocal(0, Types.Float)], Types.None);
        To.Add(functions.NumberOf($"frame({name})"), FunctionOf($"frame({name})", [new Local("dt", Types.Float)], 1, Types.None, [
            Make(new If(new IsCase(there, 1), [], [Make(new Stop(new StringLiteral("the game has not been started")))])),
            Make(new Evaluate(frame)),
            Writer.End(Nowhere)]), null);
    }

    static Function FunctionOf(string name, List<Local> locals, int parameters, TypeId result, List<Statement> body) =>
        new Function { Name = name, Locals = locals, ParameterCount = parameters, Result = result, Body = body };
}
