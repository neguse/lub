using Common;
using Shapes;
using Syntax;

namespace Bind;

// Whether the types that stand for the T's of a type are good for it. Its declaration alone can not say that.
class TypeChecks
{
    public required DeclarationReader Declared;
    List<TypeCheck?> checks = []; // by TypeId; null where nobody has asked
    // Whether one that is written somewhere may be wrong. What is wrong stays in `checks` when nobody writes it any more.
    bool hasWrong = false;

    // Asks for the types that are written in what has been read since the last time, and again where a fact is another one.
    public void Update()
    {
        var stale = Declared.Backlog.Checks;
        Declared.Backlog.Checks = [];
        foreach (var check in stale)
            if (IsStale(check)) Read(check);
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

    // Why there can be no such type, or null.
    public string? WhyNot(TypeId type)
    {
        while (checks.Count <= type.Number) checks.Add(null);
        if (checks[type.Number] is { } known)
        {
            if (IsStale(known)) Read(known);
            return known.Why;
        }
        var check = new TypeCheck { Type = type, Reading = null };
        checks[type.Number] = check;
        Read(check);
        return check.Why;
    }

    void Read(TypeCheck check)
    {
        Declared.Backlog.Drop(check.Reading);
        var reading = Declared.Backlog.Begin(check, 0);
        check.Reading = reading;
        var before = check.Why;
        check.Why = Ask(new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading }, check.Type);
        if (check.Why != null) hasWrong = true;
        if (before != check.Why) Declared.HasOtherNames = true;
    }

    // `outside` is how many values it stands in. At the deepest one it looks no further.
    static Bulk BulkOf(Contents contents, TypeId type, Dictionary<TypeId, Bulk> known, int outside)
    {
        if (known.GetOrNull(type) is { } there) return there;
        var alone = new Bulk(1, 1);
        if (outside == Bulk.Deepest) return alone;
        List<TypeId> parts = contents.Table.InMaybe(type) is { } inside && !contents.IsObject(inside) ? [inside] : contents.PartsOf(type) ?? [];
        var all = alone;
        foreach (var part in parts) all = all.With(BulkOf(contents, part, known, outside + 1));
        // A union has room for one of its cases at a time.
        foreach (var one in contents.CasesOf(type) ?? []) all = all.Or(alone.With(contents.LeadsBack(one, type) ? alone : BulkOf(contents, one, known, outside + 1)));
        known[type] = all;
        return all;
    }

    // Whether there can be no such type as one of its parts is declared with. That is said where it is declared.
    bool HasWrongPart(Contents contents, TypeId type)
    {
        var table = contents.Table;
        if (table.Of(type) is not Declared declared || contents.HeadOf(declared.Type) is not { } head) return false;
        return (contents.PartsOf(head.Self) ?? contents.CasesOf(head.Self) ?? []).Any(part => !table.IsOpen(part) && WhyNot(table.InMaybe(part) ?? part) != null);
    }

    string? Ask(Contents contents, TypeId type)
    {
        var table = contents.Table;
        var kind = contents.ContainerOf(type);
        if (kind == ContainerKind.Dictionary || kind == ContainerKind.HashSet)
            if (contents.NoAnswer(Ability.Same, contents.ArgumentsOf(type)[0]) is { } why) return $"no {table.Show(type)}: {why}";
        var bulk = BulkOf(contents, type, [], 0);
        if ((bulk.Count > Bulk.Most || bulk.Depth > Bulk.Deepest) && !HasWrongPart(contents, type))
            return bulk.Depth > Bulk.Deepest
                ? $"{table.A(type)} would have values more than {Bulk.Deepest} deep in each other; put a List or a class between"
                : $"{table.A(type)} would hold too much: with those inside of its values it is more than {Bulk.Most}; put a List or a class between";
        if (contents.CasesOf(type) is not { } cases) return null;
        for (var i = 0; i < cases.Count; i++)
        {
            if (contents.NoCase(cases[i]) is { } none) return $"no {table.Show(type)}: {none}";
            if (cases.Take(i).Any(other => contents.Bare(other) == contents.Bare(cases[i]))) return $"no {table.Show(type)}: {table.Show(cases[i])} would be a case twice";
        }
        return null;
    }
}

// How many values one is made of, itself too, and how deep they stand in each other. .NET runs no method that has a value of 64 KB, and the VM goes
// no deeper.
record struct Bulk(int Count, int Depth)
{
    public const int Most = 4096;
    public const int Deepest = 100;

    // With this one inside as well. It counts no further than to one too many.
    public Bulk With(Bulk inside) => new Bulk(Math.Min(Count + inside.Count, Most + 1), Math.Max(Depth, inside.Depth + 1));
    public Bulk Or(Bulk other) => new Bulk(Math.Max(Count, other.Count), Math.Max(Depth, other.Depth));
}

class TypeCheck
{
    public required TypeId Type;
    public required Reading? Reading;
    public string? Why = null;
}
