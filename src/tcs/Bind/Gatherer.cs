using Common;
using Il;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// The last step: from the pieces to a program without a T. It walks from what a game can reach along everything that each entry uses, and writes
// the entries that are new or do not hold any more. What it does not come to is not in the program.
//
// The places of one walk are those of the next, but for what the entries use that have been written again (GoOn). Only where that is not
// enough to know them, it walks through everything (WalkAll): when an entry is gone or does not use any more what the walk has found through
// it, when something has another name, and when something is wrong. Then it goes the way that it would go in a new Binder, so where an error
// stands does not depend on the edits before.
class Gatherer
{
    public required DeclarationReader Declared;
    public required Bodies Bodies;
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
    List<Entry> rewritten = []; // those that are not in the last program as they are now
    List<int> left = []; // the functions that these had there
    int turn = 0; // of the last writer
    static readonly Place Nowhere = new Place(0, 0, 0);
    int walk = 0; // the number of the walk, see Entry.Walk
    List<Entry> visited = []; // where this walk has been
    int counted = 0; // how many of them the last program had
    int walked = 0; // and how many there were when it had come to everything
    bool isSettled = false; // whether the walk has come to everything
    bool isAnew = true; // whether it has begun again since the last program
    bool hasLost = false; // whether an entry does not use any more what the walk has found through it
    bool hasOtherStatics = false; // whether the walk has come to a static that was not there before
    DeclaredMethod? main = null;
    List<DeclaredType> games = [];
    public List<Entry> Kept = []; // the types and the statics of the last program, see Keep
    HashSet<Entry> barred = []; // statics that are not kept
    List<Home?> homes = []; // of the last program
    Queue<Visit> queue = [];
    List<Error> errors = [];
    // Types that can not be. What would go wrong in their methods follows from that, and is not said again.
    HashSet<TypeId> bad = [];
    bool hasOtherTypes = true; // whether a type has been written since MarkBoxes looked at them

    public static Gatherer Make(DeclarationReader declared, Bodies bodies, TypeChecks checks)
    {
        var gatherer = new Gatherer
        {
            Declared = declared,
            Bodies = bodies,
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
        Use(type);
        return entry;
    }

    void Use(TypeId type)
    {
        if (Table.Of(type) is not Declared declared) return;
        if (Declared.Names.Types[declared.Type.Number] is { } source) source.IsUsed = true;
        foreach (var argument in declared.Arguments) Use(argument);
    }

    public Entry EntryOfMethod(Method method, List<TypeId> arguments)
    {
        var declared = Declared.Methods[method.Number.Number];
        var row = Table.Row(arguments);
        if ((row == 0 ? declared.Entry : (declared.Entries ?? []).GetOrNull(row)) is { } known)
        {
            Rename(known, method);
            return known;
        }
        var entry = new Entry { Source = new MethodSource(declared), Arguments = arguments };
        if (row == 0) declared.Entry = entry;
        else
        {
            var all = declared.Entries ?? [];
            all[row] = entry;
            declared.Entries = all;
        }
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
        Declared.Backlog.Drop(entry.Reading);
        entry.Reading = null;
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
        entry.Faults = null;
        entry.Functions = [];
        entry.Type = null;
        entry.External = null;
    }

    // Whether what is written still holds.
    static bool Holds(Entry entry, Written? now) => entry.Reading is { } reading && !reading.IsStale && entry.Written == now;

    void Write(Entry entry, Written? now)
    {
        var before = entry.Needs;
        foreach (var one in entry.Functions) left.Add(one.Number);
        rewritten.Add(entry);
        Clear(entry);
        turn++;
        var reading = Declared.Backlog.Begin(entry, 0);
        entry.Reading = reading;
        entry.Written = now;
        if (!entry.IsWritten) written.Add(entry);
        entry.IsWritten = true;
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
        if (now is { } taken && entry.Arguments.Count == 0) taken.Take();
        AskLost(entry, before, turn);
    }

    // `before` is what the entry has used. Without it, nobody knows whether the walk still comes to those that it has found through it.
    void AskLost(Entry entry, List<Need> before, int now)
    {
        foreach (var need in before)
        {
            var other = need.Entry;
            if (other.Noted != now && other.From == entry && other.Walk == walk && !other.IsKept) hasLost = true;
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
        var made = new External
        {
            Name = name,
            IsRuntime = type.Space == Known.Library,
            Parameters = parameters.Select(one => to.Type(one, Nowhere)),
            Result = to.Type(Table.Fill(method.Result, entry.Arguments), Nowhere),
        };
        var last = Externals.Last(entry.Number);
        entry.External = SameIl.IsExternal(last, made) ? last : made;
    }

    // ---- The walk

    // `at` is where it is used, and `from` what uses it. What is wrong in there with the types for its T's is wrong at the place where the
    // program asks for them.
    void Ask(Entry entry, Place at, Entry? from)
    {
        if (entry.Walk == walk) return;
        if (barred.Contains(entry)) errors.Add(new Error(at, $"{entry.Name} is not kept"));
        entry.Walk = walk;
        entry.From = from;
        visited.Add(entry);
        switch (entry.Source)
        {
            case TypeSource x: FollowType(entry, x.Type, at); break;
            case InitialSource or GameSource:
                hasOtherStatics = true;
                queue.Enqueue(new Visit(entry, PieceOf(entry) != null ? null : at));
                break;
            case MethodSource or MakerSource or AnswerSource: queue.Enqueue(new Visit(entry, entry.Arguments.Count == 0 && PieceOf(entry) != null ? null : at)); break;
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
        foreach (var need in entry.Needs) Ask(need.Entry, at, entry);
    }

    void Follow(Entry entry, Place? at)
    {
        var piece = PieceOf(entry);
        if (bad.Count > 0 && IsInBadType(entry)) return;
        Reading? reading = null;
        if (piece is { } source)
        {
            if (entry.Piece != source) source.Entries.Add(entry);
            entry.Piece = source;
            // A wrong body is only left out.
            if (source.Reading is not { } own || own.Errors != null) return;
            if (source.Written is { } written && written.IsTaken && !Holds(entry, written)) Bodies.Read(source);
            reading = source.Reading;
        }
        var now = piece is { } one ? one.Written : null;
        if (!Holds(entry, now)) Write(entry, now);
        foreach (var fault in entry.Faults ?? []) errors.Add(new Error(PlaceOf(at, reading, fault.At), fault.Text));
        foreach (var need in entry.Needs) Ask(need.Entry, PlaceOf(at, reading, need.At), entry);
    }

    static Place PlaceOf(Place? given, Reading? reading, Place at) => given ?? (reading is { } own ? own.Placed(at) : at);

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
            Follow(visit.Entry, visit.At);
        }
    }

    // What has been written again since the last time, and what is new behind it. Whether that was enough to know where the walk goes.
    bool GoOn()
    {
        errors = [];
        bad = [];
        hasLost = false;
        foreach (var piece in Declared.Backlog.Gone)
            if (!piece.IsThere)
                foreach (var entry in piece.Entries)
                    if (entry.Walk == walk) Leave(entry);
        foreach (var piece in Declared.Backlog.Came)
            if (piece.IsThere) AskRoot(piece);
        var stale = Declared.Backlog.Entries;
        ForgetBacklog();
        foreach (var entry in stale)
        {
            if (entry.Walk != walk) continue;
            if (entry.Source is MethodSource declared && declared.Method.Method is { } method) Rename(entry, method);
            if (entry.Source is TypeSource type) FollowType(entry, type.Type, Nowhere);
            else Follow(entry, null);
        }
        Run();
        if (errors.Count > 0 || hasLost) return false;
        return !HasOtherStatics() || Order.Find(visited, 0) == null && Order.Wrong.Count == 0;
    }

    // The walk comes only once to what is wrong with some types inside of something with T's, and says it at the first place that has led there.
    // This says it at all the others.
    void SayElsewhere()
    {
        var leading = FindLeading();
        if (leading.Count == 0) return;
        HashSet<Error> said = [];
        foreach (var error in errors) said.Add(error);
        foreach (var entry in visited)
        {
            if (entry.Arguments.Count > 0 || PieceOf(entry) is not { } piece || IsLeftOut(entry)) continue;
            if (!entry.Needs.Any(need => leading.Contains(need.Entry))) continue;
            // Its Needs have each only once.
            if (piece.Written is { } written && written.IsTaken) Bodies.Read(piece);
            if (piece.Reading is not { } reading) continue;
            List<Need> all = [.. entry.Needs];
            foreach (var use in piece.Written is { } now ? now.Uses : [])
                if (use.Target is Method method) all.Add(new Need(EntryOfMethod(method, use.Arguments), use.At));
                else if (use.Target is Ability ability) all.Add(new Need(EntryOfAnswer(ability, use.Arguments[0]), use.At));
            foreach (var need in all)
            {
                List<string> texts = [];
                FindWrong(need.Entry, leading, [], texts);
                foreach (var text in texts)
                {
                    var error = new Error(reading.Placed(need.At), text);
                    if (!said.Contains(error)) errors.Add(error);
                    said.Add(error);
                }
            }
        }
    }

    // What is wrong by itself, and all that has its place from where it is asked for and leads there.
    HashSet<Entry> FindLeading()
    {
        HashSet<Entry> leading = [];
        var inside = visited.Where(entry => (entry.Arguments.Count > 0 || PieceOf(entry) == null) && !IsLeftOut(entry));
        foreach (var entry in inside)
            if (entry.Faults != null) leading.Add(entry);
        var before = 0;
        while (before < leading.Count)
        {
            before = leading.Count;
            foreach (var entry in inside)
                if (entry.Needs.Any(need => leading.Contains(need.Entry))) leading.Add(entry);
        }
        return leading;
    }

    static void FindWrong(Entry entry, HashSet<Entry> leading, HashSet<Entry> been, List<string> texts)
    {
        if (!leading.Contains(entry) || been.Contains(entry)) return;
        been.Add(entry);
        foreach (var fault in entry.Faults ?? []) texts.Add(fault.Text);
        foreach (var need in entry.Needs) FindWrong(need.Entry, leading, been, texts);
    }

    // Whether the walk does not go into it: into a wrong body, or into what belongs to a type that can not be.
    bool IsLeftOut(Entry entry) =>
        bad.Count > 0 && IsInBadType(entry) || entry.Source is TypeSource type && bad.Contains(type.Type) || PieceOf(entry) is { } piece && (piece.Reading is not { } reading || reading.Errors != null);

    void ForgetBacklog()
    {
        Declared.Backlog.Entries = [];
        Declared.Backlog.Came = [];
        Declared.Backlog.Gone = [];
    }

    // It is not in the source any more.
    void Leave(Entry entry)
    {
        // In which order the others get their values, and what stays, is asked of all of them.
        if (entry.Source is InitialSource) hasLost = true;
        var before = entry.Needs;
        foreach (var one in entry.Functions) left.Add(one.Number);
        Clear(entry);
        turn++;
        AskLost(entry, before, turn);
        entry.Walk = 0;
    }

    bool HasOtherStatics() => hasOtherStatics || Order.IsOld || Declared.HasOtherOrder;

    // Everything from the roots, and then what was in the last program and stays. What is wrong is added to `wrong`. `said` has the types that
    // can not be and that are said already.
    void WalkAll(HashSet<TypeId> said, List<Error> wrong)
    {
        walk++;
        visited = [];
        barred = [];
        bad = said;
        errors = wrong;
        isSettled = false;
        isAnew = true;
        ForgetBacklog();
        var before = wrong.Count;
        for (var i = 0; i < Enum.GetValues<Plain>().Count; i++) Ask(EntryOfType(new TypeId(i)), Nowhere, null);
        AskRoots();
        foreach (var game in games) Ask(EntryOfGame(game), Names.HeadingOf(Declared.Names.DeclarationOf(game.Sources[0])).Name.At, null);
        Run();
        if (wrong.Count > before) SayElsewhere();
        if (wrong.Count > before || said.Count > 0) return;
        errors = [];
        var rooted = visited.Count;
        foreach (var entry in Kept) Keep(entry);
        if (wrong.Count == 0)
        {
            if (Order.Find(visited, rooted) is { } others)
            {
                foreach (var other in others) wrong.Add(other);
                return;
            }
            // A static that would not get its value in time is not kept either.
            while (Order.Wrong.Count > 0)
            {
                foreach (var one in Order.Wrong) barred.Add(one);
                Undo(rooted);
                foreach (var entry in Kept) Keep(entry);
                _ = Order.Find(visited, rooted);
            }
        }
        // What was in the last program and can not stay now may come back before there is another one.
        isSettled = wrong.Count == 0 || Kept.All(entry => entry.Walk == walk);
        walked = visited.Count;
        Declared.HasOtherNames = false;
    }

    // ---- The program

    // From the statics and the methods of the game, and from where it begins. `wrong` has what is wrong in the pieces.
    public Bound Gather(List<Parsed> files, DeclaredMethod? begin, List<DeclaredType> all, HashSet<TypeId> said, List<Error> wrong)
    {
        var isOther = Declared.HasOtherNames || begin != main || !Alike.All(all, games, (one, other) => one == other);
        main = begin;
        games = all;
        // What leaves and comes back is in `visited` more than once.
        var isLong = visited.Count > walked * 2;
        if (!isSettled || isOther || isLong || said.Count > 0 || !GoOn()) WalkAll(said, wrong);
        if (wrong.Count > 0) return new Refused(wrong);
        MarkBoxes();
        return Finish(files);
    }

    void AskRoots()
    {
        foreach (var type in Declared.Names.InOrder)
            if (type.Head is { } head && !head.IsLibrary)
                foreach (var field in type.Fields)
                    if (field.Initial is { } initial && initial.IsThere) AskRoot(initial);
        foreach (var type in Declared.Names.InOrder)
            if (type.Head is { } head && !head.IsLibrary)
                foreach (var method in type.Methods)
                    if (method.Body is { } body && body.IsThere) AskRoot(body);
    }

    // A static of a game, and a method without T's.
    void AskRoot(Piece piece)
    {
        switch (piece.Of)
        {
            case DeclaredField x:
                if (IsOfGame(x.In)) Ask(EntryOfStatic(x), x.Syntax.Name.At, null);
                break;
            case DeclaredMethod x:
                if (x.Method is { } method && method.Variables.Count == 0 && IsOfGame(x.In)) Ask(EntryOfMethod(method, []), x.Syntax.Signature.Name.At, null);
                break;
            case DeclaredType: break;
        }
    }

    bool IsOfGame(TypeNumber type) => Declared.Names.Types[type.Number] is { } declared && declared.Head is { } head && !head.IsLibrary;

    // A type and a static stay for as long as they are declared, also when nothing uses them any more: the game that runs still has such values.
    // With everything that they need they can only be right or be left out: a new Binder does not know them, and so has nothing to say.
    void Keep(Entry entry)
    {
        if (entry.Walk == walk || !IsDeclared(entry)) return;
        var first = visited.Count;
        Ask(entry, Nowhere, null);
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
                rewritten.Add(entry);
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

    // The lists of the last program with what is different in them, or all of them anew.
    Program Finish(List<Parsed> files)
    {
        Types.Begin(isAnew);
        Functions.Begin(isAnew);
        Statics.Begin(isAnew);
        Externals.Begin(isAnew);
        Home? none = null;
        List<Home?> now = isAnew ? [] : [.. homes];
        while (now.Count < Functions.Size()) now.Add(none);
        homes = now;
        if (!isAnew)
            foreach (var number in left)
            {
                Functions.Put(number, Functions.Hole);
                homes[number] = null;
            }
        foreach (var entry in isAnew ? visited : rewritten)
            if (entry.Walk == walk) Put(entry);
        if (!isAnew) PutMoved();
        KeepNow();
        if (isAnew) ClearOthers();
        List<Game> starts = [];
        foreach (var game in games)
            if (game.Game is { } one) starts.Add(new Game(one.Name, one.Functions[1].Number, one.Functions[2].Number));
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
            Main = main is { } first && first.Entry is { } own ? own.Number : null,
        };
        PutStatics();
        Types.Finish();
        Functions.Finish();
        Statics.Finish();
        Externals.Finish();
        rewritten = [];
        left = [];
        isAnew = false;
        Declared.Backlog.MovedPieces = [];
        Declared.Backlog.MovedValues = [];
        return program;
    }

    void Put(Entry entry)
    {
        foreach (var one in entry.Functions) Functions.Put(one.Number, one.Function);
        if (entry.Type is { } type) Types.Put(entry.Number, type);
        if (entry.External is { } external) Externals.Put(entry.Number, external);
        PutHomes(entry);
    }

    void PutHomes(Entry entry)
    {
        var home = HomeOf(PieceOf(entry));
        foreach (var one in entry.Functions) homes[one.Number] = one.Of is { } value ? new Home(value.Name.At.File, value.Name.At.Start) : home;
    }

    // What says the same as before, but stands elsewhere.
    void PutMoved()
    {
        foreach (var piece in Declared.Backlog.MovedPieces)
            foreach (var entry in piece.Entries)
                if (entry.Walk == walk) PutHomes(entry);
        foreach (var value in Declared.Backlog.MovedValues)
            foreach (var entry in value.Entries)
                if (entry.Walk == walk) PutHomes(entry);
    }

    void KeepNow()
    {
        if (isAnew)
        {
            foreach (var entry in Kept) entry.IsKept = false;
            Kept = [];
            counted = 0;
        }
        for (var i = counted; i < visited.Count; i++)
        {
            if (visited[i].Source is not TypeSource && visited[i].Source is not InitialSource) continue;
            visited[i].IsKept = true;
            Kept.Add(visited[i]);
        }
        counted = visited.Count;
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
        if (Order.IsOld || isAnew)
            foreach (var entry in Order.Statics)
                if (entry.Static is { } one) Statics.Put(entry.Number, one);
        Order.Settle();
        hasOtherStatics = false;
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
                entry.IsWritten = false;
                entry.Static = null;
            }
        written = left;
    }
}

record struct AnswerKey(Ability Ability, TypeId Type);
// At: where the program asks for it with its types; null where it has none.
record struct Visit(Entry Entry, Place? At);
