using Bind;
using Common;
using Il;
using Layers;

namespace LiveTests;

// A Binder that lives through a row of edits, and what has to be true of it after each.
sealed class Life
{
    readonly Binder binder = new() { };
    Il.Program? last;
    // Every name that has come up, with its number, and the other way round.
    readonly Dictionary<string, string> names = [];
    readonly Dictionary<string, string> numbers = [];
    string[]? helpers;

    // For the row as a whole: how many of its programs were right.
    public int Right { get; private set; }

    static TinySystem.List<Parsed> Read(Doc[] files) => [.. files.Select(file => file.Parsed)];

    // What the walk through the program writes calls to where the source has none.
    static string[] Helpers(Doc[] files) => [.. files.Where(file => Path.GetFileName(file.Path).EndsWith("Primitives.ref.cs"))
        .SelectMany(file => file.Outline.Members.Select(member => $"{file.Parsed.Syntax.Namespace?.Text}.{file.Outline.Types[member.Type].At.Name}.{member.At.Name}"))];

    // What a new Binder says that knows what the last program had. null where an edit of the library has taken away what the language needs: then it stops, or what it writes calls
    // methods that are others now. No game can do that.
    public Bound? Fresh(Doc[] files)
    {
        helpers ??= Helpers(files);
        if (helpers.Except(Helpers(files)).Any()) return null;
        var isOther = files.Any(file => file.IsLibrary && file.IsEdited);
        try
        {
            var made = Kept.Bind(Read(files), binder);
            if (isOther && made is Il.Program program && Sound.Check(program).Count > 0) return null;
            return made;
        }
        catch (Exception) when (isOther)
        {
            return null;
        }
    }

    // Why the Binder does not say what a new one says, or null.
    public string? Next(Doc[] files, Bound fresh)
    {
        Bound own;
        if (Kept.Forgotten(binder, last) is { } gone) return gone;
        try
        {
            own = binder.Bind(Read(files));
        }
        catch (Exception exception)
        {
            return $"it stops: {exception}";
        }
        if (Repeated(binder) is { } repeated) return repeated;
        switch (own, fresh)
        {
            case (Refused a, Refused b):
                return a.Errors.Count == b.Errors.Count && a.Errors.Zip(b.Errors).All(pair => pair.First == pair.Second)
                    ? null
                    : $"the errors are others\n  after the edits\n    {Show(files, a)}\n  from the start\n    {Show(files, b)}";
            case (Refused a, Il.Program): return $"it refuses what a new one takes\n    {Show(files, a)}";
            case (Il.Program, Refused b): return $"it takes what a new one refuses\n    {Show(files, b)}";
            case (Il.Program a, Il.Program b):
                Right++;
                var why = Same.Difference(a, b) ?? Unsound(a) ?? Changed(a) ?? Renumbered(a) ?? Unsettled(binder);
                last = a;
                return why;
        }
        return "neither a program nor refused";
    }

    static string Show(Doc[] files, Refused refused) => string.Join("\n    ", refused.Errors.Take(30).Select(error =>
    {
        var file = files[error.At.File];
        return $"{Path.GetFileName(file.Path)}:{Lines.At(file.Parsed.File.LineStarts, error.At.Start) + 1} ({error.At.Start}-{error.At.End}) {error.Text}";
    }));

    static string? Unsound(Il.Program program) => Sound.Check(program) is { Count: > 0 } wrong ? $"the program is not sound: {string.Join("; ", wrong.Take(5))}" : null;

    // However long the program stays wrong, what waits for a right one waits once.
    static string? Repeated(Binder binder) => binder.Kept is not { } steps ? null : Twice("piece", steps.Declared.Backlog.MovedPieces) ?? Twice("value", steps.Declared.Backlog.MovedValues);

    static string? Twice<T>(string what, TinySystem.List<T> all) => all.Distinct().Count() is var count && count != all.Count ? $"{all.Count} times a {what} waits to be moved, and they are {count}" : null;

    // What has once been wrong costs nothing any more after a right program.
    static string? Unsettled(Binder binder) => binder.Kept!.Types.HasWrong() ? "it still looks for types that can not be, and there are none" : null;

    // What is as it was has to be the very same object.
    string? Changed(Il.Program now)
    {
        if (last is not { } before) return null;
        var same = Same.OfOneBinder(before, now);
        for (var i = 0; i < before.Functions.Count; i++)
            if (before.Functions[i] != now.Functions[i] && same.IsFunction(before.Functions[i], now.Functions[i])) return $"the function {now.Functions[i].Name} is a new object, and nothing in it is different";
        for (var i = 0; i < before.Types.Count; i++)
            if (before.Types[i] != now.Types[i] && same.IsType(before.Types[i], now.Types[i], i)) return $"the type {now.Types[i].Name} is a new object, and nothing in it is different";
        for (var i = 0; i < before.Statics.Count; i++)
            if (before.Statics[i] != now.Statics[i] && same.IsStatic(before.Statics[i], now.Statics[i])) return $"the static {now.Statics[i].Name} is a new object, and nothing in it is different";
        for (var i = 0; i < before.Externals.Count; i++)
            if (before.Externals[i] != now.Externals[i] && same.IsExternal(before.Externals[i], now.Externals[i])) return $"the external {now.Externals[i].Name} is a new object, and nothing in it is different";
        return null;
    }

    // A number belongs to one name for ever, and a name has one number.
    string? Renumbered(Il.Program now)
    {
        for (var i = 0; i < now.Types.Count; i++)
        {
            if (Taken("type", i, now.Types[i].Name) is { } why) return why;
            if (now.Types[i].Shape is not Shapes.ClassShape made) continue;
            for (var j = 0; j < made.Fields.Count; j++)
                if (Taken($"field of {now.Types[i].Name}", j, made.Fields[j].Name) is { } field) return field;
        }
        for (var i = 0; i < now.Functions.Count; i++)
            if (Taken("function", i, now.Functions[i].Name) is { } why) return why;
        for (var i = 0; i < now.Statics.Count; i++)
            if (Taken("static", i, now.Statics[i].Name) is { } why) return why;
        for (var i = 0; i < now.Externals.Count; i++)
        {
            // One function of C has a number for each set of types, so there the name does not tell the number.
            var one = now.Externals[i];
            if (one.Name != "" && numbers.TryAdd($"external {i}", one.Name) is false && numbers[$"external {i}"] != one.Name) return $"the external {i} was {numbers[$"external {i}"]} and is {one.Name}";
            var whole = $"external {one.Name}({string.Join(", ", one.Parameters.Select(type => type.Number))}) {one.Result.Number}";
            if (one.Name != "" && names.TryAdd(whole, $"{i}") is false && names[whole] != $"{i}") return $"the {whole} was {names[whole]} and is {i}";
        }
        return null;
    }

    string? Taken(string what, int number, string name)
    {
        if (name == "") return null;
        if (names.TryAdd($"{what} {name}", $"{number}") is false && names[$"{what} {name}"] != $"{number}") return $"the {what} {name} was {names[$"{what} {name}"]} and is {number}";
        if (numbers.TryAdd($"{what} {number}", name) is false && numbers[$"{what} {number}"] != name) return $"the {what} {number} was {numbers[$"{what} {number}"]} and is {name}";
        return null;
    }
}

// A type and a static that were in the program stay in it for as long as they are declared, used or not. A new Binder knows none of them, so it
// is told what the last program had, and then has to say the same.
static class Kept
{
    public static Bound Bind(TinySystem.List<Parsed> files, Binder old)
    {
        var fresh = new Binder { };
        var made = fresh.Bind(files);
        if (made is Refused || old.Kept is not { } known || known.Gatherer.Kept.Count == 0) return made;
        var from = known.Table;
        var steps = fresh.Kept!;
        // Some may be declared nowhere now.
        var most = steps.Names.Types.Count + known.Names.Types.Count;
        while (steps.Names.Types.Count < most) steps.Names.Types.Add(null);
        foreach (var entry in known.Gatherer.Kept)
            if (entry.Source is TypeSource type) steps.Gatherer.Kept.Add(steps.Gatherer.Entries.EntryOfType(Moved(from, steps.Table, type.Type)));
            else if (entry.Source is InitialSource { Field: var field } && StaticIn(steps, from.WholeNameOf(field.In), field.Syntax.Name.Text) is { } there) steps.Gatherer.Kept.Add(steps.Gatherer.Entries.EntryOfStatic(there));
        steps.Declared.HasOtherNames = true;
        return fresh.Bind(files);
    }

    static DeclaredField? StaticIn(Steps steps, string type, string name) => steps.Names.InOrder.Where(one => steps.Table.WholeNameOf(one.Number) == type)
        .SelectMany(one => one.Fields).FirstOrDefault(field => field.Initial is { IsThere: true } && field.Syntax.Kind is not Syntax.FieldKind.Instance && field.Syntax.Name.Text == name);

    // The same type in another table.
    static Shapes.TypeId Moved(TypeTable from, TypeTable to, Shapes.TypeId type)
    {
        TinySystem.List<Shapes.TypeId> every(TinySystem.List<Shapes.TypeId> types) => [.. types.Select(one => Moved(from, to, one))];
        return from.Of(type) switch
        {
            Declared x => to.MakeDeclared(to.Named(SpaceOf(from, x.Type), from.NameOf(x.Type), x.Arguments.Count), every(x.Arguments)),
            Maybe x => to.MakeMaybe(Moved(from, to, x.Of)),
            Bind.Tuple x => to.MakeTuple(every(x.Types), x.Names),
            Callable x => to.MakeCallable(every(x.Parameters), Moved(from, to, x.Result)),
            _ => type,
        };
    }

    static string SpaceOf(TypeTable table, TypeNumber type)
    {
        var whole = table.WholeNameOf(type);
        return whole.Length == table.NameOf(type).Length ? "" : whole[..(whole.Length - table.NameOf(type).Length - 1)];
    }

    // Whether the Binder still knows all that the last program had.
    public static string? Forgotten(Binder binder, Il.Program? last)
    {
        if (last == null) return null;
        var names = binder.Kept!.Gatherer.Kept.Select(entry => entry.Name).ToHashSet();
        return last.Types.Select(type => type.Name).Concat(last.Statics.Select(one => one.Name)).FirstOrDefault(name => name != "" && !name.StartsWith("game(") && !names.Contains(name)) is { } gone ? $"nobody remembers {gone}" : null;
    }
}

// A row of programs, each the one before it after an edit.
sealed class Row
{
    public required List<Doc[]> States;

    // The first state in which something is wrong and what it is, or null.
    public (int At, string Why)? Fails()
    {
        var life = new Life();
        for (var i = 0; i < States.Count; i++)
            if (life.Fresh(States[i]) is not { } fresh) return null;
            else if (life.Next(States[i], fresh) is { } why) return (i, why);
        return null;
    }

    // A short row of small programs in which something is still wrong.
    public Row Shorter(TimeSpan time)
    {
        var end = DateTime.UtcNow + time;
        var best = this;
        bool isBetter(Row row)
        {
            if (DateTime.UtcNow > end || row.Fails() is not var (at, _)) return false;
            best = new Row { States = row.States[..(at + 1)] };
            return true;
        }
        best.WithoutStates(isBetter, () => best);
        while (DateTime.UtcNow < end)
        {
            var before = best;
            best.WithoutText(isBetter, () => best);
            best.WithoutStates(isBetter, () => best);
            if (best == before) break;
        }
        return best;
    }

    void WithoutStates(Func<Row, bool> isBetter, Func<Row> best)
    {
        for (var size = States.Count / 2; size > 0; size /= 2)
            for (var i = 0; i + size < best().States.Count;)
                if (!isBetter(new Row { States = [.. best().States[..i], .. best().States[(i + size)..]] })) i += size;
    }

    // Files, types, members and statements leave all states at once, wherever their text stands.
    void WithoutText(Func<Row, bool> isBetter, Func<Row> best)
    {
        for (var i = best().States[^1].Length - 1; i >= 0; i--)
        {
            var number = i;
            if (best().States.Any(state => number < state.Length && state[number].Text != "")) isBetter(best().Mapped(doc => doc.Number == number ? doc.With("") : doc));
        }
        foreach (var find in new Func<Doc, IEnumerable<string>>[] {
            doc => doc.Outline.Types.Select(type => doc.Between(type.At.Start, type.At.End)),
            doc => doc.Outline.Members.Select(member => doc.Between(member.At.Start, member.At.End)),
            doc => doc.Outline.Blocks.SelectMany(block => block.Select(one => doc.Of(one.At))),
            doc => doc.Parsed.Syntax.Usings.Select(name => $"using {name.Text};")})
            foreach (var text in best().States.SelectMany(state => state).DistinctBy(doc => (doc.Number, doc.Text)).SelectMany(find).Where(text => text.Length > 1).Distinct().OrderByDescending(text => text.Length).ToArray())
                if (best().States.Any(state => state.Any(doc => doc.Text.Contains(text)))) isBetter(best().Mapped(doc => doc.Text.Contains(text) ? doc.With(doc.Text.Replace(text, "")) : doc));
    }

    // One document stays one object, as it is while a program is edited.
    Row Mapped(Func<Doc, Doc> change)
    {
        var made = new Dictionary<Doc, Doc>();
        return new Row { States = [.. States.Select(state => state.Select(doc => made.TryGetValue(doc, out var known) ? known : made[doc] = change(doc)).ToArray())] };
    }

    // The first state whole, and of the others what is different.
    public string Text()
    {
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < States.Count; i++)
            foreach (var doc in States[i])
            {
                var old = i > 0 && doc.Number < States[i - 1].Length ? States[i - 1][doc.Number] : null;
                if (old == null ? doc.Text.Trim() == "" : old.Text == doc.Text) continue;
                text.AppendLine($"---- state {i}, {Path.GetFileName(doc.Path)}{(doc.IsLibrary ? " (library)" : "")}");
                text.AppendLine(old == null || old.Text.Length < 400 ? doc.Text.Trim() : Difference(old.Text.Split('\n'), doc.Text.Split('\n')));
            }
        return text.ToString();
    }

    static string Difference(string[] before, string[] now)
    {
        var start = 0;
        while (start < before.Length && start < now.Length && before[start] == now[start]) start++;
        var end = 0;
        while (end < before.Length - start && end < now.Length - start && before[^(end + 1)] == now[^(end + 1)]) end++;
        return $"at line {start + 1}\n{string.Join("\n", before[start..^end].Take(40).Select(line => $"- {line}"))}\n{string.Join("\n", now[start..^end].Take(40).Select(line => $"+ {line}"))}";
    }

    // Each state as a folder, so that the row can be looked at and run again.
    public void Save(string folder)
    {
        for (var i = 0; i < States.Count; i++)
            foreach (var doc in States[i])
            {
                var path = Path.Combine(folder, $"{i:D3}", $"{doc.Number:D3}{(doc.IsLibrary ? "-library" : "")}-{Path.GetFileName(doc.Path)}");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, doc.Text);
            }
    }

    // One of rows/: `==== what happens` begins a state and `---- Name.cs` a file in it. A file of which a state says nothing stays as it was.
    public static Row Read(string path, Doc[] library)
    {
        var files = new List<Doc>(library);
        var states = new List<Doc[]>();
        foreach (var state in Sections(File.ReadAllText(path), "==== "))
        {
            foreach (var (name, text) in Sections(state.Text, "---- "))
            {
                var number = files.FindIndex(file => file.Path == name);
                if (number < 0) files.Add(new Doc(files.Count, name, name.EndsWith(".ref.cs"), text));
                else files[number] = files[number].With(text);
            }
            states.Add([.. files]);
        }
        return new Row { States = states };
    }

    static IEnumerable<(string Name, string Text)> Sections(string text, string mark) =>
        $"\n{text}".Split($"\n{mark}").Skip(1).Select(section => (section.Split('\n')[0], section[section.Split('\n')[0].Length..]));

    public static Row Load(string folder)
    {
        var states = new List<Doc[]>();
        var last = new Dictionary<(int, string), Doc>();
        foreach (var state in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
            states.Add([.. Directory.GetFiles(state).Order(StringComparer.Ordinal).Select((path, number) =>
            {
                var text = File.ReadAllText(path);
                return last.TryGetValue((number, text), out var known) ? known : last[(number, text)] = new Doc(number, path, path.Contains("-library-"), text, states.Count > 0);
            })]);
        return new Row { States = states };
    }
}
