using Common;
using Il;
using Layers;
using Shapes;

namespace Bind;

// The last step: from the pieces to a program without a T. Three things are kept for the next time, each by itself: Entries has all that has ever
// been written, Walk where the program goes, and Changes what is different from the last program. The last program itself is here.
class Gatherer
{
    public required DeclarationReader Declared;
    public required Entries Entries;
    public required Walk Walk;
    public required Changes Changes;
    public required StaticOrder Order;
    public List<Entry> Kept = []; // the types and the statics of the last program, see Walk.Keep
    int counted = 0; // how many of Walk.Visited it had
    List<Home?> homes = [];

    public static Gatherer Make(DeclarationReader declared, Bodies bodies, TypeChecks checks)
    {
        var entries = Entries.Make(declared);
        var order = new StaticOrder { Declared = declared };
        var standing = new Standing { Declared = declared };
        var changes = new Changes { Declared = declared, Table = declared.Table, Entries = entries, Order = order, Standing = standing };
        return new Gatherer
        {
            Declared = declared,
            Entries = entries,
            Walk = new Walk { Declared = declared, Bodies = bodies, Checks = checks, Table = declared.Table, Entries = entries, Order = order, Standing = standing, Changes = changes },
            Changes = changes,
            Order = order,
        };
    }

    // The three are what Binder has found; `wrong` has what is wrong in the pieces.
    public Bound Gather(List<Parsed> files, DeclaredMethod? main, List<DeclaredType> games, HashSet<TypeId> said, List<Error> wrong)
    {
        Walk.Go(main, games, Kept, said, wrong);
        if (wrong.Count > 0) return new Refused(wrong);
        MarkBoxes();
        return Finish(files, main, games);
    }

    // The bits of a union stand side by side, so a case that can hold the union itself has to stand elsewhere.
    void MarkBoxes()
    {
        if (!Changes.HasOtherTypes) return;
        Changes.HasOtherTypes = false;
        List<List<int>> edges = [];
        List<Entry> unions = [];
        foreach (var entry in Walk.Visited)
        {
            if (entry.Type is not { } type) continue;
            while (edges.Count <= entry.Number) edges.Add([]);
            edges[entry.Number] = HeldBy(type.Shape);
            if (type.Shape is UnionShape) unions.Add(entry);
        }
        var components = Components.Find(edges);
        foreach (var entry in unions)
            if (entry.Type is { } type && type.Shape is UnionShape held)
            {
                var own = components[entry.Number];
                Changes.Rewritten.Add(entry);
                entry.Type = Changes.AsBefore(entry.Number, new TypeInfo { Name = type.Name, Shape = new UnionShape(held.Cases.Select(one => one with { IsBoxed = components[one.Type.Number] == own })) });
            }
    }

    static List<int> HeldBy(Shape shape) => shape switch
    {
        ValueShape x => x.Parts.Select(part => part.Type.Number),
        MaybeShape x => [x.Of.Number],
        UnionShape x => x.Cases.Select(one => one.Type.Number),
        Plain or EnumShape or ClassShape or InterfaceShape or ListShape or FuncShape => [],
    };

    // The lists of the last program with what is different in them, or all of them anew.
    Program Finish(List<Parsed> files, DeclaredMethod? main, List<DeclaredType> games)
    {
        Entries.Begin(Changes.IsAnew);
        Home? none = null;
        List<Home?> now = Changes.IsAnew ? [] : [.. homes];
        while (now.Count < Entries.Functions.Size()) now.Add(none);
        homes = now;
        if (!Changes.IsAnew)
            foreach (var number in Changes.Left)
            {
                Entries.Functions.Put(number, Entries.Functions.Hole);
                homes[number] = null;
            }
        foreach (var entry in Changes.IsAnew ? Walk.Visited : Changes.Rewritten)
            if (Walk.HasBeenTo(entry)) Put(entry);
        if (!Changes.IsAnew) PutMoved();
        KeepNow();
        if (Changes.IsAnew) Changes.ClearOthers(Walk);
        List<Game> starts = [];
        foreach (var game in games)
            if (game.Game is { } one) starts.Add(new Game(one.Name, one.Functions[1].Number, one.Functions[2].Number, one.Functions[3].Number));
        var program = new Program
        {
            Files = files.Select(file => file.File),
            Types = Entries.Types.Now(),
            Statics = Entries.Statics.Now(),
            StaticOrder = Order.InOrder,
            Functions = Entries.Functions.Now(),
            Homes = homes,
            Externals = Entries.Externals.Now(),
            Games = starts,
            Main = main is { } first && first.Entry is { } own ? own.Number : null,
        };
        PutStatics();
        Entries.Finish();
        Changes.Settle();
        Declared.Backlog.MovedPieces = [];
        Declared.Backlog.MovedValues = [];
        return program;
    }

    void Put(Entry entry)
    {
        foreach (var one in entry.Functions) Entries.Functions.Put(one.Number, one.Function);
        if (entry.Type is { } type) Entries.Types.Put(entry.Number, type);
        if (entry.External is { } external) Entries.Externals.Put(entry.Number, external);
        PutHomes(entry);
    }

    void PutHomes(Entry entry)
    {
        var home = HomeOf(Entries.PieceOf(entry));
        foreach (var one in entry.Functions) homes[one.Number] = one.Of is { } value ? new Home(value.Name.At.File, value.Name.At.Start) : home;
    }

    // What says the same as before, but stands elsewhere.
    void PutMoved()
    {
        foreach (var piece in Declared.Backlog.MovedPieces)
            foreach (var entry in piece.Entries)
                if (Walk.HasBeenTo(entry)) PutHomes(entry);
        foreach (var value in Declared.Backlog.MovedValues)
            foreach (var entry in value.Entries)
                if (Walk.HasBeenTo(entry)) PutHomes(entry);
    }

    void KeepNow()
    {
        if (Changes.IsAnew)
        {
            foreach (var entry in Kept) entry.IsKept = false;
            Kept = [];
            counted = 0;
        }
        for (var i = counted; i < Walk.Visited.Count; i++)
        {
            if (Walk.Visited[i].Source is not TypeSource && Walk.Visited[i].Source is not InitialSource) continue;
            Walk.Visited[i].IsKept = true;
            Kept.Add(Walk.Visited[i]);
        }
        counted = Walk.Visited.Count;
    }

    // What a static says of its initial value follows from the rest of the program, so they are made last.
    void PutStatics()
    {
        if (Order.IsOld)
        {
            foreach (var entry in Order.Statics)
            {
                var made = StaticOf(entry);
                var last = Entries.Statics.Last(entry.Number);
                entry.Static = SameIl.IsStatic(last, made) ? last : made;
            }
        }
        if (Order.IsOld || Changes.IsAnew)
            foreach (var entry in Order.Statics)
                if (entry.Static is { } one) Entries.Statics.Put(entry.Number, one);
        Order.Settle();
    }

    static Static StaticOf(Entry entry)
    {
        if (entry.Draft is not { } draft) throw new Exception($"nobody has written {entry.Name}");
        return new Static { Name = draft.Name, Type = draft.Type, IsReadonly = draft.IsReadonly, Initial = entry.Functions[0].Number, Written = draft.Written, Reads = MadeFrom(entry) };
    }

    // Only what stands behind its own `=`. What the objects in it read when they are made is not among them: a reload leaves objects as they are.
    // Of a game that is nothing, as it is null until it starts.
    static List<int> MadeFrom(Entry entry) =>
        entry.Source is InitialSource
            ? entry.Needs.Where(need => need.Entry.Source is InitialSource).Select(need => need.Entry.Number).OrderBy(number => number)
            : [];

    static Home? HomeOf(Piece? piece) =>
        piece is { } source && source.Written is { } written && source.Reading is { } reading ? new Home(written.Name.File, written.Name.Start + reading.Shift) : null;
}
