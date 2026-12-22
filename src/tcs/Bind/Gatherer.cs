using Common;
using Il;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// The last step: from the pieces to a program without a T. It walks from what a game can reach along everything that each entry uses, and writes
// the entries that are new or do not hold any more. What it does not come to is not in the program. It always goes the way that it would go in
// a new Binder, so where an error stands does not depend on the edits before.
class Gatherer
{
    public required DeclarationReader Declared;
    public required TypeChecks Checks;
    public required TypeTable Table;
    public required Numbered<TypeInfo> Types;
    public required Numbered<Function> Functions;
    public required Numbered<Static> Statics;
    public required Numbered<External> Externals;
    public required StaticOrder Order;
    List<Entry?> types = []; // by TypeId
    Dictionary<AnswerKey, Entry> answers = [];
    List<Entry> written = []; // those in which something stands
    int turn = 0; // of the last writer
    int walk = 0; // the number of the walk, see Entry.Walk
    List<Entry> visited = []; // where this walk has been
    public List<Entry> Kept = []; // the types and the statics of the last program, see Keep
    HashSet<Entry> barred = []; // statics that are not kept
    Queue<Visit> queue = [];
    List<Error> errors = [];
    // Types that can not be. What would go wrong in their methods follows from that, and is not said again.
    HashSet<TypeId> bad = [];
    bool hasOtherTypes = true; // whether a type has been written since MarkBoxes looked at them

    public static Gatherer Make(DeclarationReader declared, TypeChecks checks)
    {
        var gatherer = new Gatherer
        {
            Declared = declared,
            Checks = checks,
            Table = declared.Table,
            Types = new Numbered<TypeInfo> { Hole = new TypeInfo { Name = "", Shape = Plain.None } },
            Functions = new Numbered<Function> { Hole = new Function { Name = "", Locals = [], ParameterCount = 0, Result = new TypeId(0), Body = [] } },
            Statics = new Numbered<Static> { Hole = new Static { Name = "", Type = new TypeId(0), IsReadonly = false, Initial = 0, Written = "", Reads = [] } },
            Externals = new Numbered<External> { Hole = new External { Name = "", IsRuntime = false, Parameters = [], Result = new TypeId(0) } },
            Order = new StaticOrder { Declared = declared },
        };
        foreach (var plain in Enum.GetValues<Plain>()) _ = gatherer.EntryOfType(new TypeId(gatherer.types.Count));
        return gatherer;
    }

    // ---- What there is, by what it is made of

    // `type` has no T in it.
    public Entry EntryOfType(TypeId type)
    {
        while (types.Count <= type.Number) types.Add(null);
        if (types[type.Number] is { } known) return known;
        var entry = new Entry { Source = new TypeSource(type), Arguments = [], Name = Table.Whole(type) };
        entry.Number = Types.NumberOf(entry.Name);
        types[type.Number] = entry;
        return entry;
    }

    public Entry EntryOfMethod(Method method, List<TypeId> arguments)
    {
        var declared = Declared.Methods[method.Number.Number];
        var row = Table.Row(arguments);
        if (declared.Entries.GetOrNull(row) is { } known)
        {
            Rename(known, method);
            return known;
        }
        var entry = new Entry { Source = new MethodSource(declared), Arguments = arguments };
        declared.Entries[row] = entry;
        Rename(entry, method);
        return entry;
    }

    // Its name says also what the method takes, when that tells it from others.
    void Rename(Entry entry, Method method)
    {
        if (entry.Method == method) return;
        entry.Method = method;
        entry.Name = NameOf(method, entry.Arguments);
        entry.Number = method.HasBody ? Functions.NumberOf(entry.Name) : Externals.NumberOf(entry.Name);
        Clear(entry);
    }

    string NameOf(Method method, List<TypeId> arguments)
    {
        var ofType = arguments.Count - method.OwnVariables;
        var type = $"{Table.WholeNameOf(method.In)}{Table.InBrackets(arguments.Take(ofType), Naming.Whole)}";
        var name = $"{type}.{method.Name}{Table.InBrackets(arguments.Skip(ofType), Naming.Whole)}";
        // Only what the parameters are tells operators, and methods for several kinds of numbers, apart.
        return method.IsAlone ? name : $"{name}({method.Parameters.Select(parameter => Table.Whole(Table.Fill(parameter.Type, arguments))).Join(", ")})";
    }

    public Entry EntryOfMaker(TypeId type)
    {
        var of = EntryOfType(type);
        if (of.Maker is { } known) return known;
        if (Table.Of(type) is not Declared declared || Declared.Names.Types[declared.Type.Number] is not { } source) throw new Exception($"{Table.Whole(type)} makes no objects");
        var entry = new Entry { Source = new MakerSource(source), Arguments = declared.Arguments, Name = $"new({Table.Whole(type)})" };
        entry.Number = Functions.NumberOf(entry.Name);
        of.Maker = entry;
        return entry;
    }

    public Entry EntryOfAnswer(Ability ability, TypeId type)
    {
        var key = new AnswerKey(ability, type);
        if (answers.GetOrNull(key) is { } known) return known;
        var entry = new Entry { Source = new AnswerSource(ability, type), Arguments = [type], Name = $"{Answers.NameOf(ability)}({Table.Whole(type)})" };
        entry.Number = Functions.NumberOf(entry.Name);
        answers[key] = entry;
        return entry;
    }

    public Entry EntryOfStatic(DeclaredField field)
    {
        if (field.Entry is { } known) return known;
        var entry = new Entry { Source = new InitialSource(field), Arguments = [], Name = $"{Table.WholeNameOf(field.In)}.{field.Syntax.Name.Text}" };
        entry.Number = Statics.NumberOf(entry.Name);
        field.Entry = entry;
        return entry;
    }

    Entry EntryOfGame(DeclaredType type)
    {
        if (type.Game is { } known) return known;
        var entry = new Entry { Source = new GameSource(type), Arguments = [], Name = Table.WholeNameOf(type.Number) };
        entry.Number = Statics.NumberOf($"game({entry.Name})");
        type.Game = entry;
        return entry;
    }

    // ---- Writing

    static Piece? PieceOf(Entry entry) => entry.Source switch
    {
        MethodSource x => x.Method.Body,
        MakerSource x => x.Type.Maker,
        InitialSource x => x.Field.Initial,
        AnswerSource or TypeSource or GameSource => null,
    };

    void Clear(Entry entry)
    {
        Declared.Backlog.Drop(entry.Reading);
        entry.Reading = null;
        entry.Written = null;
        entry.Needs = [];
        entry.Faults = [];
        entry.Functions = [];
        entry.Type = null;
        entry.External = null;
    }

    // Whether what is written still holds.
    static bool Holds(Entry entry, Written? now) => entry.Reading is { } reading && !reading.IsStale && entry.Written == now;

    void Write(Entry entry, Written? now)
    {
        Clear(entry);
        turn++;
        var reading = Declared.Backlog.Begin(entry, 0);
        entry.Reading = reading;
        entry.Written = now;
        if (!entry.IsKept) written.Add(entry);
        entry.IsKept = true;
        if (entry.RunsFirst || entry.Source is InitialSource) Order.IsOld = true;
        var to = new EntryWriter { To = this, Entry = entry, Contents = new Contents { Table = Table, Facts = Declared.Facts, For = reading }, Turn = turn };
        switch (entry.Source)
        {
            case MethodSource:
                if (now is { } body) Specializer.Write(to, body, entry.Number, entry.Name);
                else if (entry.Method is { } method) WriteExternal(to, method);
                break;
            case MakerSource:
                if (now is { } maker) Specializer.Write(to, maker, entry.Number, entry.Name);
                break;
            case InitialSource x:
                if (now is not { } initial) break;
                entry.Draft = new DraftStatic(entry.Name, to.Type(x.Field.Type, x.Field.Syntax.Name.At), x.Field.Syntax.Kind == FieldKind.StaticReadonly, InitialText.Of(Declared, x.Field, initial));
                var name = $"initial({entry.Name})";
                Specializer.Write(to, initial, Functions.NumberOf(name), name);
                break;
            case AnswerSource x: to.Add(entry.Number, new Answers { To = to }.Write(entry.Name, x.Ability, x.Type), null); break;
            case GameSource x: new GameWriter { To = to }.Write(x.Type.Number, entry.Name); break;
            case TypeSource x:
                hasOtherTypes = true;
                entry.Type = AsBefore(entry.Number, new TypeInfo { Name = entry.Name, Shape = new ShapeWriter { To = to }.Write(x.Type) });
                break;
        }
    }

    // The very same object as in the last program, when it says the same.
    TypeInfo AsBefore(int number, TypeInfo made)
    {
        var last = Types.Last(number);
        return SameIl.IsType(last, made) ? last : made;
    }

    void WriteExternal(EntryWriter to, Method method)
    {
        var entry = to.Entry;
        if (Declared.Names.Types[method.In.Number] is not { } type) return;
        var name = $"{(type.Space == "" ? "" : $"{type.Space}_")}{Table.NameOf(method.In)}_{method.Name}";
        var parameters = method.Parameters.Select(parameter => Table.Fill(parameter.Type, entry.Arguments));
        if (!method.IsAlone && parameters.Count > 0) name = $"{name}_{Table.Short(parameters[0])}";
        if (method.Kind == MethodKind.Instance) parameters = [Table.MakeDeclared(method.In, entry.Arguments), .. parameters];
        var nowhere = new Place(0, 0, 0);
        var made = new External
        {
            Name = name,
            IsRuntime = type.Space == Known.Library,
            Parameters = parameters.Select(one => to.Type(one, nowhere)),
            Result = to.Type(Table.Fill(method.Result, entry.Arguments), nowhere),
        };
        var last = Externals.Last(entry.Number);
        entry.External = SameIl.IsExternal(last, made) ? last : made;
    }

    // ---- The walk

    public void Begin()
    {
        walk++;
        visited = [];
        errors = [];
        bad = [];
        barred = [];
    }

    // `at` is where it is used. What is wrong in there with the types for its T's is wrong at the place where the program asks for them.
    void Ask(Entry entry, Place at)
    {
        if (entry.Walk == walk) return;
        if (barred.Contains(entry)) errors.Add(new Error(at, $"{entry.Name} is not kept"));
        entry.Walk = walk;
        visited.Add(entry);
        switch (entry.Source)
        {
            case TypeSource x: FollowType(entry, x.Type, at); break;
            case GameSource: queue.Enqueue(new Visit(entry, at)); break;
            default: queue.Enqueue(new Visit(entry, entry.Arguments.Count == 0 && PieceOf(entry) != null ? null : at)); break;
        }
    }

    // The types that it holds come at once, before anything else.
    void FollowType(Entry entry, TypeId type, Place at)
    {
        if (Checks.WhyNot(type) is { } why)
        {
            if (!bad.Contains(type)) errors.Add(new Error(at, why));
            bad.Add(type);
            return;
        }
        if (!Holds(entry, null)) Write(entry, null);
        foreach (var need in entry.Needs) Ask(need.Entry, at);
    }

    void Follow(Entry entry, Place? from)
    {
        var piece = PieceOf(entry);
        if (bad.Count > 0 && IsInBadType(entry)) return;
        Reading? reading = null;
        if (piece is { } source)
        {
            // A wrong body is only left out.
            if (source.Reading is not { } own || own.Errors.Count > 0) return;
            reading = own;
        }
        var now = piece is { } one ? one.Written : null;
        if (!Holds(entry, now)) Write(entry, now);
        foreach (var fault in entry.Faults) errors.Add(new Error(PlaceOf(from, reading, fault.At), fault.Text));
        foreach (var need in entry.Needs) Ask(need.Entry, PlaceOf(from, reading, need.At));
    }

    static Place PlaceOf(Place? from, Reading? reading, Place at) => from ?? (reading is { } own ? own.Placed(at) : at);

    bool IsInBadType(Entry entry) => entry.Source switch
    {
        MethodSource x => entry.Method is { } method && bad.Contains(Table.MakeDeclared(x.Method.In, entry.Arguments.Take(entry.Arguments.Count - method.OwnVariables))),
        MakerSource x => bad.Contains(Table.MakeDeclared(x.Type.Number, entry.Arguments)),
        AnswerSource x => bad.Contains(x.Type),
        InitialSource or TypeSource or GameSource => false,
    };

    void Run()
    {
        while (queue.Count > 0)
        {
            var visit = queue.Dequeue();
            Follow(visit.Entry, visit.From);
        }
    }

    // ---- The program

    // From the statics and the methods of the game, and from where it begins. `said` has the types that can not be and that are said already.
    public Bound Gather(List<Parsed> files, DeclaredMethod? main, List<DeclaredType> games, HashSet<TypeId> said, List<Error> before)
    {
        Begin();
        bad = said;
        errors = before;
        for (var i = 0; i < Enum.GetValues<Plain>().Count; i++) Ask(EntryOfType(new TypeId(i)), new Place(0, 0, 0));
        AskRoots();
        foreach (var game in games) Ask(EntryOfGame(game), Names.HeadingOf(Declared.Names.DeclarationOf(game.Sources[0])).Name.At);
        Run();
        if (errors.Count > 0) return new Refused(errors);
        var rooted = visited.Count;
        foreach (var entry in Kept) Keep(entry);
        if (Order.Find(visited, rooted) is { } wrong) return new Refused(wrong);
        // A static that would not get its value in time is not kept either.
        while (Order.Wrong.Count > 0)
        {
            foreach (var one in Order.Wrong) barred.Add(one);
            Undo(rooted);
            foreach (var entry in Kept) Keep(entry);
            _ = Order.Find(visited, rooted);
        }
        MarkBoxes();
        return Finish(files, main, games);
    }

    void AskRoots()
    {
        foreach (var type in Declared.Names.InOrder)
        {
            if (type.Head is not { } head || head.IsLibrary) continue;
            foreach (var field in type.Fields)
                if (field.Initial is { } initial && initial.IsThere) Ask(EntryOfStatic(field), field.Syntax.Name.At);
        }
        foreach (var type in Declared.Names.InOrder)
        {
            if (type.Head is not { } head || head.IsLibrary) continue;
            foreach (var declared in type.Methods)
                if (declared.Method is { } method && method.HasBody && method.Variables.Count == 0) Ask(EntryOfMethod(method, []), declared.Syntax.Signature.Name.At);
        }
    }

    // A type and a static stay for as long as they are declared, also when nothing uses them any more: the game that runs still has such values.
    // With everything that they need they can only be right or be left out: a new Binder does not know them, and so has nothing to say.
    void Keep(Entry entry)
    {
        if (entry.Walk == walk || !IsDeclared(entry)) return;
        var first = visited.Count;
        Ask(entry, new Place(0, 0, 0));
        Run();
        if (errors.Count == 0) return;
        errors = [];
        bad = [];
        Undo(first);
    }

    // The walk has not been to those behind the first `count`.
    void Undo(int count)
    {
        while (visited.Count > count)
        {
            visited[visited.Count - 1].Walk = 0;
            visited.RemoveAt(visited.Count - 1);
        }
    }

    bool IsDeclared(Entry entry) => entry.Source switch
    {
        TypeSource x => IsTypeDeclared(x.Type),
        InitialSource x => x.Field.IsThere && x.Field.Initial is { } initial && initial.IsThere,
        MethodSource or MakerSource or AnswerSource or GameSource => false,
    };

    bool IsTypeDeclared(TypeId type) => Table.Of(type) switch
    {
        Plain => true,
        Declared x => Declared.Names.Types[x.Type.Number] is { } declared && declared.Head is { } head && !head.IsStatic && head.Variables.Count == x.Arguments.Count && x.Arguments.All(argument => IsTypeDeclared(argument)),
        Maybe x => IsTypeDeclared(x.Of),
        Tuple x => x.Types.All(part => IsTypeDeclared(part)),
        Callable x => IsTypeDeclared(x.Result) && x.Parameters.All(parameter => IsTypeDeclared(parameter)),
        Variable or Missing => false,
    };

    // The bits of a union stand side by side, so a case that can hold the union itself has to stand elsewhere.
    void MarkBoxes()
    {
        if (!hasOtherTypes) return;
        hasOtherTypes = false;
        List<List<int>> edges = [];
        List<Entry> unions = [];
        foreach (var entry in visited)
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
                entry.Type = AsBefore(entry.Number, new TypeInfo { Name = type.Name, Shape = new UnionShape(held.Cases.Select(one => one with { IsBoxed = components[one.Type.Number] == own })) });
            }
    }

    static List<int> HeldBy(Shape shape) => shape switch
    {
        ValueShape x => x.Parts.Select(part => part.Type.Number),
        MaybeShape x => [x.Of.Number],
        UnionShape x => x.Cases.Select(one => one.Type.Number),
        Plain or EnumShape or ClassShape or InterfaceShape or ListShape or FuncShape => [],
    };

    Program Finish(List<Parsed> files, DeclaredMethod? main, List<DeclaredType> games)
    {
        Types.Begin();
        Functions.Begin();
        Statics.Begin();
        Externals.Begin();
        Home? none = null;
        var homes = Lists.Repeat(none, Functions.Size());
        Kept = [];
        foreach (var entry in visited)
        {
            var home = HomeOf(PieceOf(entry));
            foreach (var one in entry.Functions)
            {
                Functions.Put(one.Number, one.Function);
                homes[one.Number] = one.Of is { } value ? new Home(value.Name.At.File, value.Name.At.Start) : home;
            }
            if (entry.Type is { } type) Types.Put(entry.Number, type);
            if (entry.External is { } external) Externals.Put(entry.Number, external);
            if (entry.Source is TypeSource or InitialSource) Kept.Add(entry);
        }
        ClearOthers();
        List<Game> starts = [];
        foreach (var game in games)
            if (game.Game is { } entry) starts.Add(new Game(entry.Name, entry.Functions[1].Number, entry.Functions[2].Number));
        var program = new Program
        {
            Files = files.Select(file => file.File),
            Types = Types.Now(),
            Statics = Statics.Now(),
            StaticOrder = Order.InOrder,
            Functions = Functions.Now(),
            Homes = homes,
            Externals = Externals.Now(),
            Games = starts,
            Main = main is { } first && first.Method is { } method ? EntryOfMethod(method, []).Number : null,
        };
        PutStatics();
        Types.Finish();
        Functions.Finish();
        Statics.Finish();
        Externals.Finish();
        return program;
    }

    // What a static says of its initial value follows from the rest of the program, so they are made last.
    void PutStatics()
    {
        if (Order.IsOld)
        {
            foreach (var entry in Order.Statics)
            {
                var made = StaticOf(entry);
                var last = Statics.Last(entry.Number);
                entry.Static = SameIl.IsStatic(last, made) ? last : made;
            }
        }
        foreach (var entry in Order.Statics)
            if (entry.Static is { } one) Statics.Put(entry.Number, one);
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
        piece is { } source && source.Written is { } written && source.Reading is { } reading ? new Home(written.Home.File, written.Home.Start + reading.Shift) : null;

    // Of what is not in the program only the number is kept.
    void ClearOthers()
    {
        List<Entry> left = [];
        foreach (var entry in written)
            if (entry.Walk == walk) left.Add(entry);
            else
            {
                Clear(entry);
                entry.IsKept = false;
                entry.Static = null;
            }
        written = left;
    }
}

record struct AnswerKey(Ability Ability, TypeId Type);
// From: where the program asks for it with its types; null where it has none.
record struct Visit(Entry Entry, Place? From);
