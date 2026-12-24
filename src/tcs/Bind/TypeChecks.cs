using Common;
using Shapes;
using Syntax;

namespace Bind;

// Whether there can be a type. What stands for its T's has to be good for it, which its declaration alone can not say, and its values must not hold too
// much. How much they hold follows from all types that stand in them. It is found when somebody asks for one of those, and stays until one in it holds
// something else.
class TypeChecks
{
    public required DeclarationReader Declared;
    List<TypeCheck?> checks = []; // by TypeId; null where nobody has asked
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

    // The first field of each class with which its objects hold too much, and the first static with which all statics do.
    public void AddFields(List<Error> errors)
    {
        var inStatics = 0;
        foreach (var type in Declared.Names.InOrder)
        {
            var inObject = 0;
            foreach (var field in type.Fields)
                switch (field.Syntax.Kind)
                {
                    case FieldKind.Instance: inObject = With(inObject, field, "the fields of an object", errors); break;
                    case FieldKind.Static or FieldKind.StaticReadonly: inStatics = With(inStatics, field, "all static fields together", errors); break;
                    case FieldKind.Const: break;
                }
        }
    }

    int With(int count, DeclaredField field, string all, List<Error> errors)
    {
        if (count > Bulk.MostSideBySide) return count;
        var sum = count + CountOf(field.Type);
        if (sum > Bulk.MostSideBySide) errors.Add(new Error(field.Syntax.Name.At, $"with this one, {all} hold more than {Bulk.MostSideBySide} values; put a List or a class between"));
        return sum;
    }

    // With a T in it, as many as there can be: then it is right for every type that stands for the T.
    int CountOf(TypeId type)
    {
        if (Declared.Table.IsOpen(type)) return Bulk.Most;
        var check = CheckOf(type);
        if (check.Bulk == null) Find(check);
        return check.Bulk is { } bulk ? bulk.Count : 1;
    }

    // Why there can be no such type, or null, also when that is said where a type in it is declared.
    public string? WhyNot(TypeId type)
    {
        var check = CheckOf(type);
        check.IsAsked = true;
        if (check.Bulk == null) Find(check);
        if (check.Unfit is { } why) return why;
        return check.TooMuch is { } much ? $"{Declared.Table.A(type)} would {much}; put a List or a class between" : null;
    }

    TypeCheck CheckOf(TypeId type)
    {
        while (checks.Count <= type.Number) checks.Add(null);
        if (checks[type.Number] is { } known) return known;
        var check = new TypeCheck { Type = type };
        checks[type.Number] = check;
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
        check.Held = contents.Table.IsTooLong(check.Type) ? [] : contents.HeldBy(check.Type);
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
        if (table.IsTooLong(type)) return table.WhyTooLong(type);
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

    // ---- How much they hold

    // These hold something else now, and so does everything that has them in its values. Only what somebody asks for is found again.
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
        var asked = others.Where(check => check.IsAsked);
        var before = asked.Select<TypeCheck, string?>(check => check.TooMuch);
        foreach (var check in others) check.Bulk = null;
        for (var i = 0; i < asked.Count; i++)
        {
            if (asked[i].Bulk == null) Find(asked[i]);
            if (asked[i].TooMuch != before[i]) SetOther();
        }
    }

    // And with it each that stands in it.
    void Find(TypeCheck check)
    {
        turn++;
        List<TypeCheck> open = [];
        List<TypeCheck> found = []; // what stands in those and is found already
        Enter(open, check);
        for (var i = 0; i < open.Count && open.Count <= Bulk.Most; i++)
            foreach (var held in open[i].Held)
            {
                var inner = CheckOf(held.Type);
                inner.Holders.Add(open[i].Type);
                Enter(inner.Bulk == null ? open : found, inner);
            }
        var types = TypesIn(open, found);
        if (types > Bulk.Most)
        {
            check.Bulk = Bulk.TooMany;
            check.TooMuch = Bulk.TooMany.TooMuch();
            return;
        }
        for (var i = 0; i < open.Count; i++) open[i].Number = i;
        Measure(open, types);
    }

    // How many types these are with all that stands in them. When that can not be too many, no fewer than that: a type that has a large union in it is
    // found without going through the union again.
    int TypesIn(List<TypeCheck> open, List<TypeCheck> found)
    {
        var types = open.Count;
        foreach (var one in found)
        {
            var own = one.Bulk is { } bulk ? bulk.Types : 1;
            if (own > Bulk.Most) return own;
            types += own;
        }
        if (types <= Bulk.Most) return types;
        List<TypeCheck> all = [.. open, .. found];
        for (var i = open.Count; i < all.Count && all.Count <= Bulk.Most; i++)
            foreach (var held in all[i].Held) Enter(all, CheckOf(held.Type));
        return all.Count;
    }

    void Enter(List<TypeCheck> all, TypeCheck check)
    {
        if (check.Turn == turn) return;
        check.Turn = turn;
        check.Number = -1;
        all.Add(check);
    }

    // Each after all that stand in it.
    void Measure(List<TypeCheck> open, int types)
    {
        var edges = open.Select(check => EdgesOf(check));
        // Those that can hold each other have the same number here. A union has such a case elsewhere and only points to it.
        var circles = Components.Find(edges);
        for (var i = 0; i < open.Count; i++)
            if (open[i].IsUnion) edges[i] = Others(edges[i], circles, i);
        // A record struct can not hold itself, so there is no circle left, and each has a number of its own.
        var places = Components.Find(edges);
        var order = Lists.Repeat(0, open.Count);
        for (var i = 0; i < open.Count; i++) order[places[i]] = i;
        foreach (var number in order) Weigh(open[number], circles, types);
    }

    List<int> EdgesOf(TypeCheck check) => check.Held.Select(held => CheckOf(held.Type).Number).Where(number => number >= 0);

    static List<int> Others(List<int> numbers, List<int> circles, int own) => numbers.Where(number => circles[number] != circles[own]);

    void Weigh(TypeCheck check, List<int> circles, int types)
    {
        // A union has room for one of its cases at a time, or for what points to it.
        var bulk = check.IsUnion ? Bulk.Alone.With(Bulk.Alone) : Bulk.Alone;
        var isSaid = false; // whether that is said where one of those in it is declared
        foreach (var held in check.Held)
        {
            var inner = CheckOf(held.Type);
            if (check.IsUnion && inner.Number >= 0 && circles[inner.Number] == circles[check.Number]) continue;
            var inside = inner.Bulk ?? Bulk.Alone;
            bulk = check.IsUnion ? bulk.Or(Bulk.Alone.With(inside)) : bulk.With(inside);
            if (held.IsAsked && CheckOf(Declared.Table.InMaybe(held.Type) ?? held.Type).Bulk is { } asked && asked.TooMuch() != null) isSaid = true;
        }
        check.Bulk = bulk with { Types = types };
        check.TooMuch = isSaid ? null : bulk.TooMuch();
    }
}

class TypeCheck
{
    public required TypeId Type;
    public Reading? Reading = null;
    public string? Unfit = null; // why there can be no such type, whatever its values hold
    public bool IsUnion = false;
    public List<Inner> Held = []; // what stands in its values
    public bool IsAsked = false; // whether somebody has asked for it, and not only for one that has it in its values
    // How much that is. Not known until somebody needs it, and again when one of them holds something else.
    public Bulk? Bulk = null;
    public string? TooMuch = null; // see Bulk.TooMuch. null also when that is said where one of those in it is declared
    public HashSet<TypeId> Holders = []; // those that have it in their values, or had it once
    public int Turn = 0; // the last Find that has come to it
    public int Number = 0; // its place among those that this has to find, or -1
}
