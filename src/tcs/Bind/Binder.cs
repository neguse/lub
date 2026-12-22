using Common;
using Il;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// From the syntax of all files to the IL, or to what is wrong. Each step hands the next one a whole table that nobody changes any more:
//
//   Names          which types there are
//   Declarations   what each type holds, what each method takes and gives, and the consts
//   Pieces         every body, read once and alone, with its T's in their places
//   Gatherer       what the program needs of the pieces, with a number for everything
class Binder
{
    // The place of a file in the list is its number.
    public Bound Bind(List<Parsed> files)
    {
        List<Error> errors = [];
        foreach (var file in files)
            foreach (var error in file.Errors) errors.Add(error);
        // In a file that could not be read too much is missing: the rest would only say so once more.
        if (errors.Count > 0) return Refuse(errors);

        var names = NameTable.Make(files, errors);
        List<Mention> mentions = [];
        var declarations = DeclarationReader.Read(names, errors, mentions);
        Constants.ReadAll(declarations);
        DeclarationChecks.Ask(declarations, errors);
        var main = Entries.FindMain(declarations, errors);
        var games = Entries.FindGames(declarations, errors);
        var pieces = Pieces.Read(declarations);
        foreach (var error in declarations.ConstErrors) errors.Add(error);
        var isDeclared = errors.Count == 0;
        foreach (var piece in pieces.All())
            foreach (var error in piece.Errors) errors.Add(error);
        // Without right declarations nothing can be filled in. A wrong body is only left out.
        if (!isDeclared) return Refuse(errors);

        var isFinite = Growth.Ask(declarations, pieces, errors);
        var gatherer = Gatherer.Start(declarations, pieces, errors);
        AskMentions(gatherer, declarations.Table, mentions);
        foreach (var piece in pieces.All()) AskMentions(gatherer, piece.Table, piece.Mentions);
        // What fills in larger and larger types would never end.
        if (!isFinite) return Refuse(errors);

        return Gather(gatherer, files, main, games);
    }

    // The types that are written with arguments. One with a T in it is asked for when the T has a type.
    static void AskMentions(Gatherer gatherer, TypeTable table, List<Mention> mentions)
    {
        foreach (var mention in mentions)
            if (mention.Type != TypeTable.Unknown && !table.IsOpen(mention.Type)) gatherer.AskType(gatherer.Table.Rebuild(table, mention.Type, []), mention.At);
    }

    static Bound Gather(Gatherer gatherer, List<Parsed> files, MethodNumber? main, List<TypeNumber> games)
    {
        var declarations = gatherer.Declarations;
        for (var i = 0; i < declarations.Statics.Count; i++)
            if (!IsLibrary(declarations, declarations.Statics[i].In)) _ = gatherer.StaticOf(new StaticNumber(i));
        for (var i = 0; i < declarations.Methods.Count; i++)
        {
            var method = declarations.Methods[i];
            if (method.Variables.Count == 0 && gatherer.Pieces.Methods[i] != null && !IsLibrary(declarations, method.In))
                _ = gatherer.FunctionOf(new MethodNumber(i), [], method.Name.At, null);
        }
        var entries = games.Select(game => Entries.Write(gatherer, game));
        int? first = main is { } number ? gatherer.FunctionOf(number, [], declarations.Methods[number.Number].Name.At, null) : null;
        gatherer.Run();
        if (gatherer.Errors.Count > 0) return Refuse(gatherer.Errors);
        var order = StaticOrder.Find(gatherer, gatherer.Errors);
        if (gatherer.Errors.Count > 0) return Refuse(gatherer.Errors);

        var program = new Program
        {
            Files = files.Select(file => file.File),
            Types = gatherer.Types,
            Statics = gatherer.Statics.Select(one => Finished(one, "")),
            StaticOrder = order,
            Functions = gatherer.Functions,
            Homes = gatherer.Homes,
            Externals = gatherer.Externals,
            Games = entries,
            Main = first,
        };
        for (var i = 0; i < program.Statics.Count; i++) program.Statics[i] = Finished(gatherer.Statics[i], IlText.Initial(program, i));
        return program;
    }

    static Static Finished(DraftStatic one, string written) =>
        new Static { Name = one.Name, Type = one.Type, IsReadonly = one.IsReadonly, Initial = one.Initial, Written = written, Reads = one.Reads };

    static bool IsLibrary(Declarations declarations, TypeNumber type) => declarations.Names.Types[type.Number].IsLibrary;

    // In the order of the files and the places, and one for each place: what comes second there follows from the first.
    static Refused Refuse(List<Error> errors)
    {
        List<Error> sorted = [];
        foreach (var error in errors.OrderBy(error => ((long)error.At.File << 32) + error.At.Start))
            if (sorted.Count == 0 || sorted[sorted.Count - 1].At != error.At) sorted.Add(error);
        return new Refused(sorted);
    }
}
