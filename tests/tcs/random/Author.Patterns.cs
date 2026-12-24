namespace RandomTests;

// `switch`, as an expression and as a statement.
sealed partial class Author
{
    // What a switch can tell apart in one of the things that it looks at. Text is the pattern for it, null for all the values that no pattern names.
    sealed record Atom(string? Text, Type? Case = null);

    // IsNear: the patterns name 0, 1, 2 and so on, and what is looked at should be one of them.
    sealed record Column(Type Type, IReadOnlyList<Atom> Atoms, bool IsNear = false);

    // What a line takes in one column. Without a Pattern those are the names of the atoms, with `or` between them.
    sealed record Taken(string? Pattern, Variable? Variable, IReadOnlyList<int> Atoms);

    sealed record Row(string Pattern, IReadOnlyList<Variable> Known);

    Type? SomeSwitched(Body b)
    {
        var type = SomeType(b, one => !one.IsOpen && IsSwitched(one));
        return IsSwitched(type) ? type : null;
    }

    static bool IsSwitched(Type type) =>
        type.IsWhole || type.Kind is Kind.Bool or Kind.String or Kind.Enum or Kind.Union || type.Kind == Kind.Maybe && IsSwitched(type.Of[0]);

    Column ColumnOf(Type type)
    {
        List<Atom> atoms = [];
        var inner = type;
        var isNear = chance.Is(0.6);
        if (type.Kind == Kind.Maybe)
        {
            atoms.Add(new("null"));
            inner = type.Of[0];
        }
        switch (inner.Kind)
        {
            case Kind.Bool:
                atoms.AddRange([new("true"), new("false")]);
                break;
            case Kind.Enum:
                atoms.AddRange(inner.Declared!.Names.Select(name => new Atom($"{inner}.{name}")));
                break;
            case Kind.Union:
                atoms.AddRange(types.CasesOf(inner).Select(one => new Atom(one.Name, one)));
                break;
            case Kind.String:
                atoms.AddRange(chance.Mixed(Texts).DistinctBy(word => word == "\\u00e9" ? "é" : word).Take(chance.From(1, 4)).Select(word => new Atom($"\"{word}\"")));
                atoms.Add(new(null));
                break;
            default:
                HashSet<long> numbers = [];
                for (var left = chance.From(1, 5); left > 0; left--) numbers.Add(isNear ? numbers.Count : Whole(inner, 0).Value);
                atoms.AddRange(numbers.Select(number => new Atom(number is 97 or 48 && inner.Kind != Kind.Byte ? $"'{(char)number}'" : $"{number}{(number is > int.MaxValue or < int.MinValue ? "L" : "")}")));
                atoms.Add(new(null));
                break;
        }
        return new(type, atoms, isNear && inner.IsWhole);
    }

    // The patterns of a switch over these columns, in an order in which each gets something. The last one gets what is left. isWhole says whether
    // that is asked for with `_` or `default`.
    (List<Row> Rows, bool IsWhole) Rows(Body b, IReadOnlyList<Column> columns)
    {
        // Every mix of atoms is a number: the first column counts fastest.
        var all = columns.Aggregate(1, (count, column) => count * column.Atoms.Count);
        HashSet<int> open = [.. Enumerable.Range(0, all)];
        List<Row> rows = [];
        for (var left = chance.From(1, 7); left > 0 && open.Count > 0; left--)
        {
            List<Taken> parts = [];
            foreach (var column in columns)
            {
                if (PatternFor(b, column, columns.Count == 1 ? open : null) is not { } part) return (rows, open.Count == 0);
                parts.Add(part);
            }
            int[][] got = [.. open.Select(mix => AtomsOf(mix, columns)).Where(atoms => atoms.Zip(parts).All(one => one.Second.Atoms.Contains(one.First)))];
            if (got.Length == 0) continue;
            open.RemoveWhere(mix => AtomsOf(mix, columns).Zip(parts).All(one => one.Second.Atoms.Contains(one.First)));
            // Of an `or`, each side has to get something. Behind a name, C# reads `or -1` in another way, so numbers below 0 stand first.
            string[] patterns = [.. parts.Select((part, i) => part.Pattern ?? string.Join(" or ", part.Atoms.Where(atom => got.Any(atoms => atoms[i] == atom)).Select(atom => Spelled(b, columns[i], columns[i].Atoms[atom])).OrderBy(text => text[0] != '-')))];
            rows.Add(new(columns.Count == 1 ? patterns[0] : $"({string.Join(", ", patterns)})", [.. parts.Select(part => part.Variable).OfType<Variable>()]));
        }
        return (rows, open.Count == 0);
    }

    // A value as it is written, or the name of a new constant for it.
    string Spelled(Body b, Column column, Atom atom)
    {
        var type = column.Type.Kind == Kind.Maybe ? column.Type.Of[0] : column.Type;
        if (atom.Text == "null" || atom.Case != null || b.In is not { Variables.Count: 0 } owner || !chance.Is(0.25)) return atom.Text!;
        var name = $"K{owner.Statics.Count}";
        owner.Statics.Add(new Static(name, type, atom.Text!, true, false));
        constants.UnionWith([owner.Name, name]);
        return name;
    }

    // One atom of each column.
    static int[] AtomsOf(int mix, IReadOnlyList<Column> columns)
    {
        var atoms = new int[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            atoms[i] = mix % columns[i].Atoms.Count;
            mix /= columns[i].Atoms.Count;
        }
        return atoms;
    }

    // Whether a part or a field has the name of the type. A pattern of that word alone asks for it.
    static bool IsHidden(Body b, Type type) => b.In!.Parts.Any(part => part.Name == type.Name);

    // alone: what is left for the only column of the line.
    Taken? PatternFor(Body b, Column column, HashSet<int>? alone)
    {
        var isAlone = alone != null;
        int[] all = [.. Enumerable.Range(0, column.Atoms.Count)];
        if (!isAlone && chance.Is(0.25)) return new("_", null, all);
        if (chance.Is(isAlone ? 0.05 : 0.12))
        {
            var name = b.NewName("v");
            return new($"var {name}", new(name, column.Type), all);
        }
        if (column.Type.Kind == Kind.Maybe && chance.Is(0.15))
        {
            var name = b.NewName("v");
            return new($"{{ }} {name}", new(name, column.Type.Of[0]), [.. all.Where(atom => atom > 0)]);
        }
        var named = all.Where(atom => column.Atoms[atom].Text != null && (alone == null || alone.Contains(atom))).ToArray();
        if (named.Length == 0) return null;
        var first = chance.Pick(named);
        if (column.Atoms[first].Case is { } one && (chance.Is(0.75) || IsHidden(b, one)))
        {
            var name = b.NewName("v");
            return new($"{one} {name}", new(name, one), [first]);
        }
        var some = chance.Is(0.3) ? chance.Mixed(named.Where(atom => column.Atoms[atom].Case is not { } other || !IsHidden(b, other))).Take(chance.From(1, 3)).ToArray() : [first];
        return new(null, null, some);
    }

    // What is looked at: one value, or two or three side by side.
    (string On, List<Column> Columns)? Switched(Body b, int depth)
    {
        List<Column> columns = [];
        for (var left = chance.Is(0.7) ? 1 : chance.From(2, 3); left > 0; left--)
        {
            if (SomeSwitched(b) is not { } type) return null;
            columns.Add(ColumnOf(type));
        }
        while (columns.Count > 1 && columns.Aggregate(1, (count, column) => count * column.Atoms.Count) > 100) columns.RemoveAt(columns.Count - 1);
        List<Ex> on = [.. columns.Select(column => NotConstant(column.IsNear ? Near(b, column.Type, Less(depth)) : Exactly(b, column.Type, Less(depth))))];
        return (on.Count == 1 ? In(on[0], Level.Unary) : $"({Commas(on)})", columns);
    }

    // A number from 0 to 3, about.
    Ex Near(Body b, Type type, int depth)
    {
        if (type.Kind == Kind.Int && chance.Is(0.4)) return chance.Is(0.5) ? new("Aid.Round", Level.Primary, type) : new($"Aid.Round % {chance.From(2, 4)}", Level.Multiplicative, type);
        if (type.Kind is Kind.Int or Kind.Long) return new($"{In(Exactly(b, type, depth), Level.And)} & {(type.Kind == Kind.Long ? "3L" : "3")}", Level.And, type);
        return Exactly(b, type, depth);
    }

    Ex? SwitchExpression(Body b, Type wanted, int depth)
    {
        if (Switched(b, depth) is not var (on, columns)) return null;
        var isLoose = IsLoose(wanted);
        var (rows, isWhole) = Rows(b, columns);
        if (!isWhole) rows.Add(new("_", []));
        List<string> arms = [];
        foreach (var row in rows)
            arms.Add($"{row.Pattern} => {(row != rows[^1] && Dares(0.05) ? Thrown(b) : Scoped(b, row.Known, () => Make(b, wanted, Less(depth), !isLoose || wanted.Kind == Kind.Tuple)).Text)}");
        return new Ex($"{on} switch {{ {string.Join(", ", arms)}{(chance.Is(0.1) ? "," : "")} }}", Level.Choice, isLoose ? null : wanted);
    }

    // Whether the program can come behind it.
    bool? SwitchStatement(Body b, int depth)
    {
        if (Switched(b, 2) is not var (on, columns)) return null;
        var (rows, isWhole) = Rows(b, columns);
        b.Say($"switch ({on})");
        b.Say("{");
        b.Indent++;
        var around = new Around(null, true);
        b.Around.Add(around);
        // Without a `default`, tcs takes for granted that there is a way past all of them.
        around.IsLeft = isWhole;
        if (!isWhole) rows.Add(new("", []));
        foreach (var row in rows)
        {
            b.Say(row.Pattern == "" ? "default:" : $"case {row.Pattern}:");
            b.Indent++;
            if (Scoped(b, row.Known, () => Statements(b, chance.From(1, 2), depth - 1)))
            {
                b.Say("break;");
                around.IsLeft = true;
            }
            b.Indent--;
        }
        b.Around.RemoveAt(b.Around.Count - 1);
        b.Indent--;
        b.Say("}");
        return around.IsLeft;
    }
}
