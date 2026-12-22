using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace TcsTests;

// tcs-tests <root of the repository> [part of a name]
//
//   accept/*.cs   tcs and the C# compiler take the file, and both read the same tree
//   refuse/*.cs   cases, each behind a line `//---- title`. A line that ends in `//! text` gives one error with that text in it, no other line gives any
//   run/*.cs      programs that print; nothing runs them yet
//   the repo      all TinyC# in it: tcs reads the tree that the C# compiler reads
//   edits         the accepted files with one token taken out, doubled or moved: never a crash, few errors for one mistake, and what tcs still
//                 takes, the C# compiler reads as the same tree
//
// A file that ends in .ref.cs is a file of a library.
static class Program
{
    // As many as one removed token can give: the place itself, and what the text behind it then is.
    const int MostErrors = 3;

    // Of one file with edits; the rest is left out.
    const int MostFailures = 20;

    static readonly ConcurrentQueue<string> failures = [];
    static int waiting;

    static int Main(string[] arguments)
    {
        var root = arguments[0];
        var part = arguments.ElementAtOrDefault(1) ?? "";
        var tests = Path.Combine(root, "tests", "tcs");
        var system = Path.Combine(root, "src", "tcs-system");
        var repo = Files(Path.Combine(root, "src", "tcs"), "*").Where(file => !file.IsIn("dotnet"))
            .Concat(Files(system, "").Concat(Files(Path.Combine(system, "tcs"), "")).Select(file => file with { IsLibrary = true })).ToArray();
        var watch = Stopwatch.StartNew();
        foreach (var file in repo) Tcs.Read(file.Text, file.IsLibrary);
        var reading = watch.ElapsedMilliseconds;

        var csharp = new Lazy<CSharp>(() => new CSharp(system));
        var accept = Files(Path.Combine(tests, "accept"), "");
        var all = new List<(string Name, Action<string> Run)>();
        foreach (var file in repo) all.Add((file.NameIn(root), name => Same(name, file)));
        foreach (var file in accept) all.Add((file.NameIn(tests), name => Accept(name, file, csharp.Value)));
        foreach (var file in Files(Path.Combine(tests, "refuse"), ""))
            foreach (var one in Case.Split(file)) all.Add(($"{file.NameIn(tests)}: {one.Title}", name => Refuse(name, one)));
        foreach (var file in accept) all.Add(($"edits of {file.NameIn(tests)}", name => Edits(name, file)));

        var chosen = all.Where(test => test.Name.Contains(part)).ToArray();
        Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = 4 }, test =>
        {
            try
            {
                test.Run(test.Name);
            }
            catch (Exception exception)
            {
                Fail(test.Name, exception.ToString());
            }
        });

        foreach (var failure in failures.Order()) Console.WriteLine(failure);
        if (waiting > 0) Console.WriteLine($"{waiting} cases of refuse/ wait for Bind");
        Console.WriteLine($"{chosen.Length} tests, {failures.Count} failures, {watch.Elapsed.TotalSeconds:F1} s. tcs read the {repo.Length} files of the repo in {reading} ms, its first run");
        return failures.IsEmpty && chosen.Length > 0 ? 0 : 1;
    }

    static void Fail(string name, string why) => failures.Enqueue($"FAIL {name}\n  {why}");

    // The .cs files of the folder; those of the folders in it too, when `below` is "*".
    static IEnumerable<SourceText> Files(string folder, string below) =>
        Directory.GetFiles(folder, "*.cs", below == "*" ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .Select(path => new SourceText(path, File.ReadAllText(path), Tcs.IsLibrary(path)))
            .Where(file => !file.IsIn("obj") && !file.IsIn("bin"))
            .ToArray();

    static void Same(string name, SourceText file)
    {
        var parsed = Tcs.Read(file.Text, file.IsLibrary);
        if (parsed.Errors.Count > 0) Fail(name, Show(Tcs.Check(file.Text, file.IsLibrary)));
        else if (Tcs.Difference(file.Text, parsed, CSharp.Read(file.Text)) is { } difference) Fail(name, difference);
    }

    static void Accept(string name, SourceText file, CSharp csharp)
    {
        if (Tcs.Check(file.Text, file.IsLibrary) is { Count: > 0 } mistakes) Fail(name, Show(mistakes));
        else Same(name, file);
        if (csharp.Compile(CSharp.Read(file.Text, file.Path), file.IsLibrary).ToArray() is { Length: > 0 } errors) Fail(name, $"the C# compiler refuses it\n  {string.Join("\n  ", errors)}");
    }

    static void Refuse(string name, Case one)
    {
        var mistakes = Tcs.Check(one.Text, one.IsLibrary);
        TcsOutline.Of(Tcs.Read(one.Text, one.IsLibrary).Syntax);
        if (one.Expected.Count == 0) Fail(name, "no line says //!");
        else if (!Tcs.HasBind && mistakes.Count == 0 && !name.StartsWith("refuse/parse-")) Interlocked.Increment(ref waiting);
        else
        {
            var wrong = one.Expected
                .Where(expected => mistakes.Count(mistake => mistake.Line == expected.Line && mistake.Text.Contains(expected.Text)) != 1)
                .Select(expected => $"line {expected.Line} does not say: {expected.Text}")
                .ToList();
            if (wrong.Count > 0 || mistakes.Count != one.Expected.Count) Fail(name, $"{string.Join("\n  ", wrong)}\n  tcs says\n  {Show(mistakes)}");
        }
    }

    static string Show(IEnumerable<Mistake> mistakes) => string.Join("\n  ", mistakes.Select(mistake => $"line {mistake.Line}: {mistake.Text}"));

    static void Edits(string name, SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        var tokens = Tcs.TokensOf(file.Text);
        var before = failures.Count;
        for (var i = 0; i < tokens.Count && failures.Count < before + MostFailures; i++)
        {
            var token = tokens[i];
            var word = bytes[token.Start..token.End];
            Edit(name, file, $"without token {i + 1}", bytes, token, []);
            Edit(name, file, $"with token {i + 1} twice", bytes, token, [.. word, (byte)' ', .. word]);
            if (i + 1 == tokens.Count) continue;
            var next = tokens[i + 1];
            Edit(name, file, $"with token {i + 1} behind the next", bytes, new(token.Start, next.End), [.. bytes[next.Start..next.End], .. bytes[token.End..next.Start], .. word]);
        }
    }

    static void Edit(string name, SourceText file, string what, byte[] bytes, Span at, byte[] instead)
    {
        var text = Encoding.UTF8.GetString([.. bytes[..at.Start], .. instead, .. bytes[at.End..]]);
        what = $"{what} ({Encoding.UTF8.GetString(bytes[at.Start..at.End])}, line {bytes.Take(at.Start).Count(b => b == '\n') + 1}): ";
        var parsed = Tcs.Read(text, file.IsLibrary);
        if (parsed.Errors.Count > 0)
        {
            TcsOutline.Of(parsed.Syntax);
            if (instead.Length == 0 && parsed.Errors.Count > MostErrors) Fail(name, $"{what}\n  {Show(Tcs.Check(text, file.IsLibrary))}");
            return;
        }
        var tree = CSharp.Read(text);
        if (CSharp.FirstSyntaxError(tree) is { } error) Fail(name, $"{what}tcs takes it, the C# compiler says\n  {error}");
        else if (Tcs.Difference(text, parsed, tree) is { } difference) Fail(name, $"{what}{difference}");
    }
}

record SourceText(string Path, string Text, bool IsLibrary)
{
    public string NameIn(string root) => System.IO.Path.GetRelativePath(root, Path).Replace('\\', '/');
    public bool IsIn(string folder) => Path.Replace('\\', '/').Contains($"/{folder}/");
}

// One case of a file in refuse/. Its lines keep the numbers they have in the file.
record Case(string Title, string Text, bool IsLibrary, IReadOnlyList<Mistake> Expected)
{
    const string Begin = "//----";
    const string Mark = "//!";

    public static IEnumerable<Case> Split(SourceText file)
    {
        var lines = file.Text.Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(Begin)).ToArray();
        for (var i = 0; i < starts.Length; i++)
        {
            var end = i + 1 < starts.Length ? starts[i + 1] : lines.Length;
            var own = lines[..end].Select((line, number) => number < starts[i] ? "" : line).ToArray();
            var expected = own.Index()
                .Where(line => line.Item.Contains(Mark))
                .Select(line => new Mistake(line.Index + 1, line.Item[(line.Item.IndexOf(Mark) + Mark.Length)..].Trim()));
            yield return new Case(lines[starts[i]][Begin.Length..].Trim(), string.Join('\n', own), file.IsLibrary, expected.ToArray());
        }
    }
}
