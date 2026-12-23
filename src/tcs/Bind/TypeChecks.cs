using Common;
using Shapes;
using Syntax;

namespace Bind;

// Whether the types that stand for the T's of a type are good for it. Its declaration alone can not say that.
class TypeChecks
{
    public required DeclarationReader Declared;
    List<TypeCheck?> checks = []; // by TypeId; null where nobody has asked
    int wrong = 0;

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
                foreach (var mention in reading.Mentions ?? []) _ = WhyNot(mention.Type);
    }

    static bool IsStale(TypeCheck check) => check.Reading is not { } reading || reading.IsStale;

    public bool HasWrong() => wrong > 0;

    // The types that can not be, wherever they are written. `said` gets them.
    public void AddErrors(List<Reading> readings, List<Error> errors, HashSet<TypeId> said)
    {
        foreach (var reading in readings)
            foreach (var mention in reading.Mentions ?? [])
                if (WhyNot(mention.Type) is { } why)
                {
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
        if (check.Why != null) wrong--;
        check.Why = Ask(new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading }, check.Type);
        if (check.Why != null) wrong++;
        if (before != check.Why) Declared.HasOtherNames = true;
    }

    // How many values one holds, and how deep they stand in each other. .NET runs no method that has a value of 64 KB, and the VM goes no deeper.
    const int Most = 4096;
    const int Deepest = 100;
    const int TooDeep = int.MaxValue;

    // `count` and all values in this one, itself too. It stops when there are too many, or at one that stands too deep. The outermost is at depth 1.
    static int CountIn(Contents contents, TypeId type, int count, int depth)
    {
        if (count > Most) return count;
        if (depth > Deepest) return TooDeep;
        if (contents.Table.InMaybe(type) is { } inside && !contents.IsObject(inside)) return CountIn(contents, inside, count + 1, depth + 1);
        var all = count + 1;
        foreach (var part in contents.PartsOf(type) ?? []) all = CountIn(contents, part, all, depth + 1);
        return all;
    }

    // Whether there can be no such type as one of its parts is declared with. That is said where it is declared.
    bool HasWrongPart(Contents contents, TypeId type)
    {
        var table = contents.Table;
        if (table.Of(type) is not Declared declared || contents.HeadOf(declared.Type) is not { } head) return false;
        return (contents.PartsOf(head.Self) ?? []).Any(part => !table.IsOpen(part) && WhyNot(table.InMaybe(part) ?? part) != null);
    }

    string? Ask(Contents contents, TypeId type)
    {
        var table = contents.Table;
        var kind = contents.ContainerOf(type);
        if (kind == ContainerKind.Dictionary || kind == ContainerKind.HashSet)
            if (contents.NoAnswer(Ability.Same, contents.ArgumentsOf(type)[0]) is { } why) return $"no {table.Show(type)}: {why}";
        var count = CountIn(contents, type, 0, 1);
        if (count > Most && !HasWrongPart(contents, type))
            return count == TooDeep
                ? $"{table.A(type)} would have values more than {Deepest} deep in each other; put a List or a class between"
                : $"{table.A(type)} would hold too much: with those inside of its values it is more than {Most}; put a List or a class between";
        if (contents.CasesOf(type) is not { } cases) return null;
        for (var i = 0; i < cases.Count; i++)
        {
            if (contents.NoCase(cases[i]) is { } none) return $"no {table.Show(type)}: {none}";
            if (cases.Take(i).Any(other => contents.Bare(other) == contents.Bare(cases[i]))) return $"no {table.Show(type)}: {table.Show(cases[i])} would be a case twice";
        }
        return null;
    }
}

class TypeCheck
{
    public required TypeId Type;
    public required Reading? Reading;
    public string? Why = null;
}
