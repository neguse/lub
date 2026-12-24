using Common;
using Il;
using Shapes;

namespace Bind;

// Where the program goes: from what a game can reach along everything that each entry uses. What it does not come to is not in the program.
//
// The places of one walk are those of the next, but for what the entries use that have been written again (GoOn). Only where that is not
// enough to know them, it walks through everything (WalkAll): when an entry is gone or does not use any more what the walk has found through
// it, when something has another name, and when something is wrong. Then it goes the way that it would go in a new Binder, so where an error
// stands does not depend on the edits before.
class Walk
{
    public required DeclarationReader Declared;
    public required Bodies Bodies;
    public required TypeChecks Checks;
    public required TypeTable Table;
    public required Entries Entries;
    public required StaticOrder Order;
    public required Standing Standing;
    public required Changes Changes;
    // Where it begins.
    DeclaredMethod? main = null;
    List<DeclaredType> games = [];
    // Where it has been. It is known for as long as nothing makes it begin again.
    int number = 0; // see Entry.Walk
    public List<Entry> Visited = [];
    int size = 0; // how many these were when it had come to everything
    bool isSettled = false; // whether it has come to everything
    bool hasLost = false; // whether an entry does not use any more what it has found through it
    HashSet<Entry> barred = []; // statics that are not kept
    // While it is on its way.
    Queue<Visit> queue = [];
    List<Ahead> ahead = []; // what the types hold that it has just come to, the next one last
    List<Error> errors = [];
    // Types that can not be. What would go wrong in their methods follows from that, and is not said again.
    HashSet<TypeId> bad = [];
    static readonly Place Nowhere = new Place(0, 0, 0);

    public bool HasBeenTo(Entry entry) => entry.Walk == number;

    // From the statics and the methods of the game, and from where it begins. `kept` is what the last program had and what stays. What is wrong is
    // added to `wrong`, which has what is wrong in the pieces. `said` has the types that can not be and that are said already.
    public void Go(DeclaredMethod? begin, List<DeclaredType> all, List<Entry> kept, HashSet<TypeId> said, List<Error> wrong)
    {
        var isOther = Declared.HasOtherNames || begin != main || !Alike.All(all, games, (one, other) => one == other);
        main = begin;
        games = all;
        // What leaves and comes back is in Visited more than once.
        var isLong = Visited.Count > size * 2;
        if (!isSettled || isOther || isLong || said.Count > 0 || !GoOn()) WalkAll(kept, said, wrong);
    }

    // ---- From one entry to those that it uses

    // `at` is where it is used, and `from` what uses it. What is wrong in there with the types for its T's is wrong at the place where the
    // program asks for them.
    void Ask(Entry entry, Place at, Entry? from)
    {
        Come(entry, at, from);
        GoAhead(at);
    }

    // The types that a type holds come at once, before anything else. They stand in a list in place of the calls, so that a long chain is no problem.
    void GoAhead(Place at)
    {
        while (ahead.Count > 0)
        {
            var next = ahead[ahead.Count - 1];
            ahead.RemoveAt(ahead.Count - 1);
            Come(next.Entry, at, next.From);
        }
    }

    void Come(Entry entry, Place at, Entry? from)
    {
        if (HasBeenTo(entry)) return;
        // Only Keep comes to such a one, and nobody sees its errors.
        if (barred.Contains(entry)) errors.Add(new Error(at, entry.Name));
        entry.Walk = number;
        entry.From = from;
        Visited.Add(entry);
        if (entry.Arguments.FirstOrNull(argument => Table.IsTooLong(argument)) is { } endless && IsBad(endless, at)) return;
        switch (entry.Source)
        {
            case TypeSource x: FollowType(entry, x.Type, at); break;
            case InitialSource or GameSource:
                Changes.HasOtherStatics = true;
                queue.Enqueue(new Visit(entry, Entries.PieceOf(entry) != null ? null : at));
                break;
            case MethodSource or MakerSource or AnswerSource: queue.Enqueue(new Visit(entry, entry.Arguments.Count == 0 && Entries.PieceOf(entry) != null ? null : at)); break;
        }
    }

    void FollowType(Entry entry, TypeId type, Place at)
    {
        if (IsBad(type, at)) return;
        if (!Changes.Holds(entry, null)) Write(entry, null);
        for (var i = entry.Needs.Count - 1; i >= 0; i--) ahead.Add(new Ahead(entry.Needs[i].Entry, entry));
    }

    // Whether there can be no such type. That is said where the walk first comes to it.
    bool IsBad(TypeId type, Place at)
    {
        if (Checks.WhyNot(type) is not { } why) return false;
        if (!bad.Contains(type)) errors.Add(new Error(at, why));
        bad.Add(type);
        return true;
    }

    void Follow(Entry entry, Place? at)
    {
        var piece = Entries.PieceOf(entry);
        if (bad.Count > 0 && IsInBadType(entry)) return;
        Reading? reading = null;
        if (piece is { } source)
        {
            if (entry.Piece != source) source.Entries.Add(entry);
            entry.Piece = source;
            // What a wrong body uses with types for its T's is left out.
            if (source.Reading is not { } own || own.Errors != null && entry.Arguments.Count > 0) return;
            if (source.Written is { } written && written.IsTaken && !Changes.Holds(entry, written)) Bodies.Read(source);
            reading = source.Reading;
        }
        var now = piece is { } one ? one.Written : null;
        if (!Changes.Holds(entry, now)) Write(entry, now);
        foreach (var fault in entry.Faults ?? []) errors.Add(new Error(PlaceOf(at, reading, fault.At), fault.Text));
        foreach (var need in entry.Needs) Ask(need.Entry, PlaceOf(at, reading, need.At), entry);
    }

    static Place PlaceOf(Place? given, Reading? reading, Place at) => given ?? (reading is { } own ? own.Placed(at) : at);

    void Write(Entry entry, Written? now)
    {
        var before = entry.Needs;
        Changes.Write(entry, now);
        AskLost(entry, before);
    }

    // `before` is what the entry has used. Without it, nobody knows whether the walk still comes to those that it has found through it.
    void AskLost(Entry entry, List<Need> before)
    {
        foreach (var need in before)
        {
            var other = need.Entry;
            if (other.Noted != Changes.Turn && other.From == entry && HasBeenTo(other) && !other.IsKept) hasLost = true;
        }
    }

    bool IsInBadType(Entry entry) => entry.Source switch
    {
        MethodSource x => entry.Method is { } method && bad.Contains(Table.MakeDeclared(x.Method.In, entry.Arguments.Take(entry.Arguments.Count - method.OwnVariables))),
        MakerSource x => bad.Contains(Table.MakeDeclared(x.Type.Number, entry.Arguments)),
        AnswerSource x => bad.Contains(x.Type),
        InitialSource or TypeSource or GameSource => false,
    };

    // Whether the walk does not go into it: into a wrong body with types for its T's, or into what belongs to a type that can not be.
    public bool IsLeftOut(Entry entry) => IsOfBadType(entry) || IsWrong(entry) && entry.Arguments.Count > 0;

    bool IsOfBadType(Entry entry) => bad.Count > 0 && (IsInBadType(entry) || entry.Source is TypeSource type && bad.Contains(type.Type));

    static bool IsWrong(Entry entry) => Entries.PieceOf(entry) is { } piece && (piece.Reading is not { } reading || reading.Errors != null);

    // Those of which nobody knows all that runs there.
    HashSet<Entry> Unclear()
    {
        HashSet<Entry> unclear = [];
        if (bad.Count == 0 && Declared.Backlog.WrongPieces == 0) return unclear;
        foreach (var entry in Visited)
            if (IsOfBadType(entry) || IsWrong(entry)) unclear.Add(entry);
        return unclear;
    }

    void Run()
    {
        while (queue.Count > 0)
        {
            var visit = queue.Dequeue();
            Follow(visit.Entry, visit.At);
        }
    }

    // ---- What is different since the last time

    // What has been written again since the last time, and what is new behind it. Whether that was enough to know where the walk goes.
    bool GoOn()
    {
        errors = [];
        bad = [];
        hasLost = false;
        foreach (var piece in Declared.Backlog.Gone)
            if (!piece.IsThere)
                foreach (var entry in piece.Entries)
                    if (HasBeenTo(entry)) Leave(entry);
        foreach (var piece in Declared.Backlog.Came)
            if (piece.IsThere) AskRoot(piece);
        var stale = Declared.Backlog.Entries;
        ForgetBacklog();
        foreach (var entry in stale)
        {
            if (!HasBeenTo(entry)) continue;
            if (entry.Source is MethodSource declared && declared.Method.Method is { } method) Entries.Rename(entry, method);
            if (entry.Source is not TypeSource type)
            {
                Follow(entry, null);
                continue;
            }
            FollowType(entry, type.Type, Nowhere);
            GoAhead(Nowhere);
        }
        Run();
        if (errors.Count > 0 || hasLost || Standing.IsOld && Standing.Find(Visited, Unclear()).Count > 0) return false;
        return !HasOtherStatics() || Order.Find(Visited, 0) == null && Order.Wrong.Count == 0;
    }

    // It is not in the source any more.
    void Leave(Entry entry)
    {
        // In which order the others get their values, and what stays, is asked of all of them.
        if (entry.Source is InitialSource) hasLost = true;
        var before = entry.Needs;
        Changes.Empty(entry);
        AskLost(entry, before);
        entry.Walk = 0;
    }

    void ForgetBacklog()
    {
        Declared.Backlog.Entries = [];
        Declared.Backlog.Came = [];
        Declared.Backlog.Gone = [];
    }

    bool HasOtherStatics() => Changes.HasOtherStatics || Order.IsOld || Declared.HasOtherOrder;

    // ---- Everything

    // From the roots, and then what was in the last program and stays.
    void WalkAll(List<Entry> kept, HashSet<TypeId> said, List<Error> wrong)
    {
        number++;
        Visited = [];
        barred = [];
        bad = said;
        errors = wrong;
        isSettled = false;
        Changes.IsAnew = true;
        Standing.IsOld = true;
        ForgetBacklog();
        var before = wrong.Count;
        for (var i = 0; i < Enum.GetValues<Plain>().Count; i++) Ask(Entries.EntryOfType(new TypeId(i)), Nowhere, null);
        AskRoots();
        foreach (var game in games) Ask(Entries.EntryOfGame(game), Names.HeadingOf(Declared.Names.DeclarationOf(game.Sources[0])).Name.At, null);
        Run();
        if (wrong.Count > before) new Elsewhere { Walk = this, Entries = Entries, Bodies = Bodies }.Say(wrong);
        var isLed = wrong.Count == before && said.Count == 0;
        // Where something is wrong nobody knows what a static reads.
        var isWhole = isLed && wrong.Count == 0;
        foreach (var error in Standing.Find(Visited, Unclear())) wrong.Add(error);
        if (!isLed) return;
        errors = [];
        var rooted = Visited.Count;
        foreach (var entry in kept) Keep(entry);
        if (isWhole)
        {
            if (Order.Find(Visited, rooted) is { } others)
            {
                foreach (var other in others) wrong.Add(other);
                return;
            }
            // A static that would not get its value in time is not kept either.
            while (Order.Wrong.Count > 0)
            {
                foreach (var one in Order.Wrong) barred.Add(one);
                Undo(rooted);
                foreach (var entry in kept) Keep(entry);
                _ = Order.Find(Visited, rooted);
            }
            // The program may come to use again what is only kept.
            if (wrong.Count == 0 && Visited.Count > rooted) _ = Standing.Find(Visited, []);
        }
        // What was in the last program and can not stay now may come back before there is another one.
        isSettled = wrong.Count == 0 || kept.All(entry => HasBeenTo(entry));
        size = Visited.Count;
        Declared.HasOtherNames = false;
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
                if (IsOfGame(x.In)) Ask(Entries.EntryOfStatic(x), x.Syntax.Name.At, null);
                break;
            case DeclaredMethod x:
                if (x.Method is { } method && method.Variables.Count == 0 && IsOfGame(x.In)) Ask(Entries.EntryOfMethod(method, []), x.Syntax.Signature.Name.At, null);
                break;
            case DeclaredType: break;
        }
    }

    bool IsOfGame(TypeNumber type) => Declared.Names.Types[type.Number] is { } declared && declared.Head is { } head && !head.IsLibrary;

    // A type and a static stay for as long as they are declared, also when nothing uses them any more: the game that runs still has such values.
    // With everything that they need they can only be right or be left out: a new Binder does not know them, and so has nothing to say.
    void Keep(Entry entry)
    {
        if (HasBeenTo(entry) || !IsDeclared(entry)) return;
        var first = Visited.Count;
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
        while (Visited.Count > count)
        {
            Visited[Visited.Count - 1].Walk = 0;
            Visited.RemoveAt(Visited.Count - 1);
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
        Declared x => Declared.Names.Types[x.Type.Number] is { } declared && declared.Head is { } head && !head.IsStatic && x.Arguments.All(argument => IsTypeDeclared(argument)),
        Maybe x => IsTypeDeclared(x.Of),
        Tuple x => x.Types.All(part => IsTypeDeclared(part)),
        Callable x => IsTypeDeclared(x.Result) && x.Parameters.All(parameter => IsTypeDeclared(parameter)),
        Variable or Missing => false,
    };
}

// At: where the program asks for it with its types; null where it has none.
record struct Visit(Entry Entry, Place? At);
record struct Ahead(Entry Entry, Entry From);
