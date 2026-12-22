using Common;
using Il;
using Layers;
using Shapes;

namespace Bind;

// From the syntax of all files to the IL, or to what is wrong. It stays while the program is being edited.
class Binder
{
    public bool IsTold = false; // whether the tests can see what each expression turned out to be
    public Steps? Kept = null; // what it knows. Only the tests look into it

    // The place of a file in the list is its number.
    public Bound Bind(List<Parsed> files)
    {
        List<Error> errors = [];
        foreach (var file in files)
            foreach (var error in file.Errors) errors.Add(error);
        // In a file that could not be read too much is missing: the rest would only say so once more.
        if (errors.Count > 0) return new Refused(InOrder(errors));
        var steps = Kept ?? Steps.Make(IsTold);
        Kept = steps;
        return steps.Bind(files) switch
        {
            Refused refused => new Refused(InOrder(refused.Errors).Select(error => Words.Finished(error, steps.Table))),
            Program program => program,
        };
    }

    // In the order of the files and the places, and one for each place: what comes second there follows from the first.
    static List<Error> InOrder(List<Error> errors)
    {
        List<Error> sorted = [];
        foreach (var error in errors.OrderBy(error => ((long)error.At.File << 32) + error.At.Start))
            if (sorted.Count == 0 || sorted[sorted.Count - 1].At != error.At) sorted.Add(error);
        return sorted;
    }
}

// What is made of one piece of source is kept, and beside it the answers that the piece got about the rest of the program (Facts.cs). After an
// edit only that is made again whose source says something else, or for which an answer is another one. Each step finds its work in a Backlog,
// and hands the next one a table that is right again:
//
//   Names                which types there are
//   DeclarationReader    what each type holds and what each method takes and gives
//   Constants            the values that are known before the program runs
//   DeclarationChecks    what several declarations say only together
//   Bodies               every body, read alone, with its T's in their places
//   Growth, TypeChecks   whether what stands for the T's is good for them
//   Gatherer             what the program needs of all that, with a number for everything
//
// A new Binder goes the same way, with nothing in its tables.
class Steps
{
    public required TypeTable Table;
    public required Names Names;
    public required DeclarationReader Declared;
    public required Constants Constants;
    public required DeclarationChecks Checks;
    public required Bodies Bodies;
    public required TypeChecks Types;
    public required Gatherer Gatherer;
    // What the last search has found, for as long as nothing has changed there.
    List<Error> growing = [];

    public static Steps Make(bool isTold)
    {
        var table = TypeTable.Make();
        var facts = new Facts { Table = table };
        var names = new Names { Table = table, Facts = facts };
        var declared = new DeclarationReader { Names = names, Table = table, Facts = facts, Backlog = new Backlog { } };
        var types = new TypeChecks { Declared = declared };
        var bodies = new Bodies { Declared = declared, IsTold = isTold };
        return new Steps
        {
            Table = table,
            Names = names,
            Declared = declared,
            Constants = new Constants { Declared = declared },
            Checks = new DeclarationChecks { Declared = declared },
            Bodies = bodies,
            Types = types,
            Gatherer = Gatherer.Make(declared, bodies, types),
        };
    }

    public Bound Bind(List<Parsed> files)
    {
        List<DeclaredType> touched = [];
        Names.Update(files, touched);
        Declared.Update(touched);
        Constants.Update();
        Checks.Update(touched);
        Bodies.Update();

        List<Error> errors = [];
        AddDeclarations(errors);
        Checks.AddErrors(errors);
        var main = Checks.FindMain(errors);
        var games = Checks.FindGames(errors);
        AddValues(errors);
        var isDeclared = errors.Count == 0;
        if (Declared.Backlog.WrongPieces > 0)
            foreach (var piece in Pieces())
                if (piece.Reading is { } reading) reading.AddErrors(errors);
        // Without right declarations nothing can be filled in. A wrong body is only left out.
        if (!isDeclared) return new Refused(errors);

        // The places of those that were there before may have moved.
        if (Declared.HasOtherGrowth || growing.Count > 0) growing = Growth.Find(Declared);
        Declared.HasOtherGrowth = false;
        foreach (var error in growing) errors.Add(error);
        Types.Update();
        HashSet<TypeId> said = [];
        if (Types.HasWrong()) Types.AddErrors(Readings(), errors, said);
        // What fills in larger and larger types would never end.
        if (growing.Count > 0) return new Refused(errors);
        return Gatherer.Gather(files, main, games, said, errors);
    }

    void AddDeclarations(List<Error> errors)
    {
        foreach (var error in Names.Errors) errors.Add(error);
        if (Declared.Backlog.WrongDeclarations == 0) return;
        foreach (var reading in DeclaredReadings()) reading.AddErrors(errors);
        foreach (var type in Names.InOrder)
            foreach (var error in type.Errors) errors.Add(error);
    }

    void AddValues(List<Error> errors)
    {
        Constants.AddErrors(Names.InOrder, errors);
        if (Declared.Backlog.WrongDeclarations == 0) return;
        foreach (var value in Declared.Values)
            if (value.Reading is { } reading) reading.AddErrors(errors);
    }

    // ---- All that holds now, in the order of the text

    List<Reading> DeclaredReadings()
    {
        List<Reading> readings = [];
        foreach (var type in Names.InOrder)
        {
            AddTo(readings, type.Reading);
            AddTo(readings, type.Checked);
            foreach (var field in type.Fields) AddTo(readings, field.Reading);
            foreach (var method in type.Methods) AddTo(readings, method.Reading);
        }
        return readings;
    }

    static void AddTo(List<Reading> readings, Reading? one)
    {
        if (one is { } reading) readings.Add(reading);
    }

    List<Piece> Pieces()
    {
        List<Piece> pieces = [];
        foreach (var type in Names.InOrder)
            foreach (var method in type.Methods)
                if (method.Body is { } body && body.IsThere) pieces.Add(body);
        foreach (var type in Names.InOrder)
            if (type.Maker is { } maker && maker.IsThere) pieces.Add(maker);
        foreach (var type in Names.InOrder)
            foreach (var field in type.Fields)
                if (field.Initial is { } initial && initial.IsThere) pieces.Add(initial);
        return pieces;
    }

    List<Reading> Readings()
    {
        var readings = DeclaredReadings();
        foreach (var piece in Pieces()) AddTo(readings, piece.Reading);
        return readings;
    }

    // For the tests: every piece as it is read now.
    public List<Written> Written()
    {
        List<Written> all = [];
        foreach (var piece in Pieces())
            if (piece.Written is { } written) all.Add(written);
        return all;
    }
}
