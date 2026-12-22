using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Where a program begins: `static void Main()`, or a class that implements IGame, for which Bind writes the two functions that the host calls.
static class Entries
{
    // The number of the method; an error when there are two, or when one looks like it and is not.
    public static MethodNumber? FindMain(Declarations declarations, List<Error> errors)
    {
        MethodNumber? found = null;
        for (var i = 0; i < declarations.Methods.Count; i++)
        {
            var method = declarations.Methods[i];
            if (method.Name.Text != "Main" || declarations.Names.Types[method.In.Number].IsLibrary) continue;
            if (method.Kind != MethodKind.Static || declarations.Members[method.In.Number].Content is not ClassContent)
                errors.Add(new Error(method.Name.At, "Main is where a program begins: `static void Main()` in a class; give this method another name"));
            else if (method.Variables.Count > 0 || method.Parameters.Count > 0 || method.Result != Types.None)
                errors.Add(new Error(method.Name.At, "a program begins with `static void Main()`: it takes nothing, gives nothing and has no type parameters"));
            else if (found != null) errors.Add(new Error(method.Name.At, "there is already a Main, and a program begins in one place"));
            else found = new MethodNumber(i);
        }
        return found;
    }

    // Every class that is a game.
    public static List<TypeNumber> FindGames(Declarations declarations, List<Error> errors)
    {
        List<TypeNumber> games = [];
        if (declarations.GameInterface is not { } asked) return games;
        for (var i = 0; i < declarations.Members.Count; i++)
        {
            var declared = declarations.Names.Types[i];
            if (declarations.Members[i].Content is not ClassContent content) continue;
            if (!content.Interfaces.Any(one => declarations.Table.Of(one) is Declared x && x.Type == asked)) continue;
            if (declared.Heading.Parameters.Count > 0) errors.Add(new Error(declared.Heading.Name.At, "the class of a game has no type parameters"));
            foreach (var field in content.Fields)
                if (field.Initial == null) errors.Add(new Error(field.Name.At, "the engine makes the game with new and nothing in it, so no field is required"));
            games.Add(new TypeNumber(i));
        }
        return games;
    }

    // The object stands in a static, so that it lives from one frame to the next and through a reload.
    public static Game Write(Gatherer to, TypeNumber number)
    {
        var declared = to.Declarations.Names.Types[number.Number];
        var name = declared.WholeName;
        var at = declared.Heading.Name.At;
        var closed = new Declared(number, []);
        var type = to.Table.MakeDeclared(number, []);
        var game = to.Number(type, at);
        var maybe = to.Number(to.Table.MakeMaybe(type), at);
        var initial = to.AddFunction(FunctionOf($"initial(game({name}))", [], 0, maybe, [Writer.Make(at, new Return(new NewCase(0, Writer.Nothing, maybe)))]), null);
        var held = to.AddStatic(new DraftStatic($"game({name})", maybe, false, initial, []), at, null);

        var made = new LoadLocal(0, game);
        var init = new Call(to.MethodOf(closed, "Init", at), [made], Types.None);
        var start = to.AddFunction(FunctionOf($"start({name})", [new Local("", game)], 0, Types.None, [
            Writer.Make(at, new StoreLocal(0, new NewObject([], game))),
            Writer.Make(at, new StoreStatic(held, new NewCase(1, made, maybe))),
            Writer.Make(at, new Evaluate(init)),
            Writer.End(at)]), null);

        var there = new LoadStatic(held, maybe);
        var frame = new Call(to.MethodOf(closed, "Frame", at), [new LoadCase(there, 1, game), new LoadLocal(0, Types.Float)], Types.None);
        var step = to.AddFunction(FunctionOf($"frame({name})", [new Local("dt", Types.Float)], 1, Types.None, [
            Writer.Make(at, new If(new IsCase(there, 1), [], [Writer.Make(at, new Stop(new StringLiteral("the game has not been started")))])),
            Writer.Make(at, new Evaluate(frame)),
            Writer.End(at)]), null);
        return new Game(name, start, step);
    }

    static Function FunctionOf(string name, List<Local> locals, int parameters, TypeId result, List<Statement> body) =>
        new Function { Name = name, Locals = locals, ParameterCount = parameters, Result = result, Body = body };
}
