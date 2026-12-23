using Common;
using Shapes;
using Syntax;

namespace Bind;

// Whether there can be a type. What stands for its T's has to be good for it, which its declaration alone can not say, and its values must not hold too
// much. How much they hold follows from all types that stand in them, so each is found once and stays until one of those holds something else.
class TypeChecks
{
    // So many types may stand in the values of one. What stands for the T's can make more of them than anybody would wait for.
    const int MostTypes = 65536;

    public required DeclarationReader Declared;
    List<TypeCheck?> checks = []; // by TypeId; null where nobody has asked
    int count = 0; // how many are not null
    int turn = 0; // see TypeCheck.Turn
    // Whether one that is written somewhere may be wrong. What is wrong stays in `checks` when nobody writes it any more.
    bool hasWrong = false;

    // Asks for the types that are written in what has been read since the last time, and again where a fact is another one.
    public void Update()
    {
        var stale = Declared.Backlog.Checks;
        Declared.Backlog.Checks = [];
        List<TypeCheck> others = [];
        foreach (var check in stale)
            if (IsStale(check) && Read(check)) others.Add(check);
        if (others.Count > 0) FindAgain(others);
        var readings = Declared.Backlog.Read;
        Declared.Backlog.Read = [];
        foreach (var reading in readings)
            if (!reading.IsGone)
                foreach (var mention in reading.Mentions ?? [])
                    if (WhyNot(mention.Type) != null) hasWrong = true;
    }

    static bool IsStale(TypeCheck check) => check.Reading is not { } reading || reading.IsStale;

    public bool HasWrong() => hasWrong;

    // The types that can not be, wherever they are written in all that has been read. `said` gets them.
    public void AddErrors(List<Reading> readings, List<Error> errors, HashSet<TypeId> said)
    {
        hasWrong = false;
        foreach (var reading in readings)
            foreach (var mention in reading.Mentions ?? [])
                if (WhyNot(mention.Type) is { } why)
                {
                    hasWrong = true;
                    said.Add(mention.Type);
                    errors.Add(new Error(reading.Placed(mention.At), why));
                }
    }

    // Why there can be no such type, or null, also when that is said where a type in it is declared.
    public string? WhyNot(TypeId type)
    {
        var check = CheckOf(type);
        if (check.Bulk == null) Find([check]);
        return check.Unfit ?? check.TooMuch;
    }

    TypeCheck CheckOf(TypeId type)
    {
        while (checks.Count <= type.Number) checks.Add(null);
        if (checks[type.Number] is { } known) return known;
        var check = new TypeCheck { Type = type };
        checks[type.Number] = check;
        count++;
        // One that holds nothing is found with that.
        if (!Read(check)) check.Bulk = Bulk.Alone;
        return check;
    }

    // Whether something else stands in its values now.
    bool Read(TypeCheck check)
    {
        Declared.Backlog.Drop(check.Reading);
        var reading = Declared.Backlog.Begin(check, 0);
        check.Reading = reading;
        var contents = new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading };
        var unfit = check.Unfit;
        check.Unfit = Ask(contents, check.Type);
        if (check.Unfit != unfit) SetOther();
        var isUnion = check.IsUnion;
        var held = check.Held;
        check.IsUnion = contents.KindOf(check.Type) == TypeKind.Union;
        check.Held = HeldBy(contents, check.Type);
        return check.IsUnion != isUnion || !Alike.All(check.Held, held, (one, other) => one == other);
    }

    // There is a type now that there could not be before, or the other way round.
    void SetOther()
    {
        hasWrong = true;
        Declared.HasOtherNames = true;
    }

    static string? Ask(Contents contents, TypeId type)
    {
        var table = contents.Table;
        var kind = contents.ContainerOf(type);
        if (kind == ContainerKind.Dictionary || kind == ContainerKind.HashSet)
            if (contents.NoAnswer(Ability.Same, contents.ArgumentsOf(type)[0]) is { } why) return $"no {table.Show(type)}: {why}";
        if (contents.CasesOf(type) is not { } cases) return null;
        HashSet<TypeId> bare = [];
        foreach (var one in cases)
        {
            if (contents.NoCase(one) is { } none) return $"no {table.Show(type)}: {none}";
            if (bare.Contains(contents.Bare(one))) return $"no {table.Show(type)}: {table.Show(one)} would be a case twice";
            bare.Add(contents.Bare(one));
        }
        return null;
    }

    static List<Inner> HeldBy(Contents contents, TypeId type) => contents.Table.Of(type) switch
    {
        Maybe x => contents.IsObject(x.Of) ? [] : [new Inner(x.Of, true)],
        Tuple x => x.Types.Select(part => new Inner(part, true)),
        Declared x => contents.HeldBy(x.Type).Select(written => new Inner(contents.Table.Fill(written, x.Arguments), !contents.Table.IsOpen(written))),
        Plain or Callable or Variable or Missing => [],
    };

    // ---- How much they hold

    // These hold something else now, and so does everything that has them in its values.
    void FindAgain(List<TypeCheck> others)
    {
        HashSet<TypeId> seen = [];
        foreach (var check in others) seen.Add(check.Type);
        for (var i = 0; i < others.Count; i++)
            foreach (var holder in others[i].Holders.Items())
            {
                if (seen.Contains(holder)) continue;
                seen.Add(holder);
                others.Add(CheckOf(holder));
            }
        var before = others.Select<TypeCheck, string?>(check => check.TooMuch);
        foreach (var check in others)
        {
            check.Bulk = null;
            check.TooMuch = null;
        }
        Find(others);
        for (var i = 0; i < others.Count; i++)
            if (others[i].TooMuch != before[i]) SetOther();
    }

    void Find(List<TypeCheck> some)
    {
        // With no more than that altogether, none of them can have more.
        if (Collect(some) is { } all && count <= MostTypes)
        {
            Measure(all);
            return;
        }
        foreach (var check in some)
        {
            if (check.Bulk != null) continue;
            if (Collect([check]) is { } own && !HasTooMany(check)) Measure(own);
            else Set(check, new Bulk(1, 1, true), false);
        }
    }

    // These and those in them that are not found yet, or null when they are too many.
    List<TypeCheck>? Collect(List<TypeCheck> some)
    {
        turn++;
        List<TypeCheck> all = [];
        foreach (var check in some) Enter(all, check);
        for (var i = 0; i < all.Count; i++)
        {
            if (all.Count > MostTypes) return null;
            foreach (var held in all[i].Held)
            {
                var inner = CheckOf(held.Type);
                inner.Holders.Add(all[i].Type);
                Enter(all, inner);
            }
        }
        return all;
    }

    void Enter(List<TypeCheck> all, TypeCheck check)
    {
        if (check.Bulk != null || check.Turn == turn) return;
        check.Turn = turn;
        check.Number = all.Count;
        all.Add(check);
    }

    // Counts those that are found as well.
    bool HasTooMany(TypeCheck check)
    {
        HashSet<TypeId> seen = [];
        seen.Add(check.Type);
        List<TypeCheck> all = [check];
        for (var i = 0; i < all.Count; i++)
        {
            if (all.Count > MostTypes) return true;
            foreach (var held in all[i].Held)
            {
                if (seen.Contains(held.Type)) continue;
                seen.Add(held.Type);
                all.Add(CheckOf(held.Type));
            }
        }
        return false;
    }

    // Each after all that stand in it.
    void Measure(List<TypeCheck> all)
    {
        var edges = all.Select(check => EdgesOf(check));
        // Those that can hold each other have the same number here. A union has such a case elsewhere and only points to it.
        var circles = Components.Find(edges);
        for (var i = 0; i < all.Count; i++)
            if (all[i].IsUnion) edges[i] = Others(edges[i], circles, i);
        // A record struct can not hold itself, so there is no circle left, and each has a number of its own.
        var places = Components.Find(edges);
        var order = Lists.Repeat(0, all.Count);
        for (var i = 0; i < all.Count; i++) order[places[i]] = i;
        foreach (var number in order) Weigh(all[number], circles);
    }

    List<int> EdgesOf(TypeCheck check)
    {
        List<int> to = [];
        foreach (var held in check.Held)
        {
            var inner = CheckOf(held.Type);
            if (inner.Turn == turn) to.Add(inner.Number);
        }
        return to;
    }

    static List<int> Others(List<int> numbers, List<int> circles, int own) => numbers.Where(number => circles[number] != circles[own]);

    void Weigh(TypeCheck check, List<int> circles)
    {
        // A union has room for one of its cases at a time, or for what points to it.
        var bulk = check.IsUnion ? Bulk.Alone.With(Bulk.Alone) : Bulk.Alone;
        var isSaid = false;
        foreach (var held in check.Held)
        {
            var inner = CheckOf(held.Type);
            if (check.IsUnion && inner.Turn == turn && circles[inner.Number] == circles[check.Number]) continue;
            var inside = inner.Bulk ?? Bulk.Alone;
            bulk = check.IsUnion ? bulk.Or(Bulk.Alone.With(inside)) : bulk.With(inside);
            if (held.IsAsked && CheckOf(Declared.Table.InMaybe(held.Type) ?? held.Type).Bulk is { } asked && asked.IsTooMuch()) isSaid = true;
        }
        Set(check, bulk, isSaid);
    }

    // `isSaid`: whether that is said where one of those in it is declared.
    void Set(TypeCheck check, Bulk bulk, bool isSaid)
    {
        check.Bulk = bulk;
        if (!bulk.IsTooMuch() || isSaid && !bulk.HasTooMany) return;
        var a = Declared.Table.A(check.Type);
        var why = bulk.HasTooMany ? $"{a} would hold too much: more than {MostTypes} types stand in its values"
            : bulk.Depth > Bulk.Deepest ? $"{a} would have values more than {Bulk.Deepest} deep in each other"
            : $"{a} would hold too much: with those inside of its values it is more than {Bulk.Most}";
        check.TooMuch = $"{why}; put a List or a class between";
    }
}

class TypeCheck
{
    public required TypeId Type;
    public Reading? Reading = null;
    public string? Unfit = null; // why there can be no such type, whatever its values hold
    public bool IsUnion = false;
    public List<Inner> Held = []; // what stands in its values
    // How much that is. Not known until somebody needs it, and again when one of them holds something else.
    public Bulk? Bulk = null;
    public string? TooMuch = null; // why there can be no such type because of that, when it is said here
    public HashSet<TypeId> Holders = []; // those that have it in their values, or had it once
    // Its place in the list of the last Collect that has come to it.
    public int Turn = 0;
    public int Number = 0;
}

// IsAsked: whether somebody asks for it as well, so that what is wrong with it is said there: a declaration names it with no T in it, or it stands in a
// tuple or before a ?, which Walk goes into.
record struct Inner(TypeId Type, bool IsAsked);
