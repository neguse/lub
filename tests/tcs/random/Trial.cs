using System.Diagnostics;
using System.Text.RegularExpressions;
using TcsTests;

namespace RandomTests;

// One program: a file with a namespace of its own, which is also its name.
sealed record Source(string Name, string Text)
{
    public string Path => $"{Name}.cs";

    public string PlaceAt(int start)
    {
        var end = Text.IndexOf('\n', start);
        var line = Text.AsSpan(0, start).Count('\n') + 1;
        return $"line {line} `{Text[start..Math.Min(start + 60, end < 0 ? Text.Length : end)]}`";
    }
}

// Something that is not as it has to be. Kind is the same for two programs that show the same. Way is the one that the program has to go to show it,
// null when tcs or C# already refuses it.
sealed record Find(Source Source, string Kind, string What, string? Way);

// Runs programs in every way and compares.
sealed partial class Trial
{
    // The start and some frames: what one leaves behind, the next one takes up.
    const int Frames = 4;

    // This way runs first, and what does not come to an end there runs in no other: no thread of .NET can be stopped from outside.
    public const string Guard = "vm";
    static readonly string[] Ends = ["\ntoo long\n", "stopped: out of memory\n", "stopped: the calls are nested too deep\n"];

    readonly Compiler compiler;
    readonly DotNet dotnet;
    readonly Native native;

    public Trial(string root, string @out, IReadOnlyList<string> ways)
    {
        var system = $"{root}/src/tcs-system";
        SourceText Library(string path) => new(path, File.ReadAllText(path), true);
        var aid = Library($"{root}/tests/tcs/random/Aid.ref.cs");
        compiler = new Compiler([.. new[] { system, $"{system}/tcs" }.SelectMany(folder => Directory.GetFiles(folder, "*.cs").Order()).Select(Library), aid]);
        dotnet = new DotNet(system, [aid]);
        native = new Native(root, @out);
        native.Build(ways.Append(Guard).Distinct());
    }

    // How long each way took so far.
    public readonly Dictionary<string, TimeSpan> Times = [];

    // How many calls tcs refused as it should, see Compiler.MaySet.
    public int Copies => compiler.Copies;

    // How many bugs stopped the programs on .NET, and of how many of them it does not know the line.
    public (int All, int Hidden) Stops => (dotnet.Places, dotnet.HiddenPlaces);

    T Timed<T>(string what, Func<T> run)
    {
        var clock = Stopwatch.StartNew();
        var made = run();
        lock (Times) Times[what] = Times.GetValueOrDefault(what) + clock.Elapsed;
        return made;
    }

    // What is wrong with them, at most one thing for each. A C compiler takes long, so only the first `most` of them go through C. No program may
    // run longer than these seconds. With `like`, only what is needed to see whether they show the same as that one.
    public List<Find> Look(IReadOnlyList<Source> sources, IReadOnlyList<string> ways, int most, int seconds, Find? like = null)
    {
        Dictionary<string, Find> finds = [];
        void Add(Source source, string kind, string what, string? way = null) => finds.TryAdd(source.Name, new(source, kind, what, way));

        void AddByCSharp(string name, string why) => Add(sources.First(source => source.Name == name), $"C# refuses {KindOf(why)}", $"C# refuses it: {why}\n  tcs takes it");

        Dictionary<string, string> byTcs = [];
        var compiled = Timed("tcs", () => compiler.Compile(sources, byTcs));
        Source[] refused = [.. sources.Where(source => byTcs.TryGetValue(source.Name, out var why) && (like == null || like.Kind.StartsWith("both") || like.Kind == ByTcs(why)))];
        var also = Timed("C# about them", () => dotnet.Ask(refused));
        foreach (var source in refused)
        {
            var why = byTcs[source.Name];
            if (also.TryGetValue(source.Name, out var other)) Add(source, $"both refuse {KindOf(other)}", $"tcs refuses it: {why}\n  C# refuses it: {other}");
            else Add(source, ByTcs(why), $"tcs refuses it: {why}\n  C# takes it");
        }
        if (compiled is not var (taken, module)) return [.. finds.Values];

        if (like is { Way: null })
        {
            foreach (var (name, why) in dotnet.Ask(taken)) AddByCSharp(name, why);
            return [.. finds.Values];
        }
        var bytes = Compiler.BytesOf(module);
        var first = Timed(Guard, () => native.RunVm(Guard, bytes, Frames, seconds, false));
        foreach (var source in taken)
            if (Ends.FirstOrDefault(first.GetValueOrDefault(source.Name, "").Contains) is { } end) Add(source, $"does not end: {end.Trim()}", $"on the VM it does not end: {end.Trim()}", Guard);
        Source[] whole = [.. taken.Where(source => !finds.ContainsKey(source.Name))];
        Source[] inC = [.. whole.Take(most)];
        string[] ofC = inC.Length == 0 ? [] : [.. ways.Where(way => !Native.IsVm(way))];
        var text = ofC.Length == 0 ? "" : CTextOf(inC);
        using var gate = new SemaphoreSlim(Program.Threads - 1);
        var made = ofC.Select(way => Task.Run(() =>
        {
            gate.Wait();
            try
            {
                return Timed(way, () => native.RunC(way, text, Frames, seconds));
            }
            finally
            {
                gate.Release();
            }
        })).ToArray();
        var (expected, byCSharp) = Timed(".NET", () => dotnet.Run(whole, Frames, seconds * 10));
        foreach (var (name, why) in byCSharp) AddByCSharp(name, why);
        void Compare(string way, IReadOnlyList<Source> some, Dictionary<string, string> printed)
        {
            foreach (var source in some)
                if (expected.TryGetValue(source.Name, out var right) && !IsSame(right, printed.GetValueOrDefault(source.Name, ""))) Add(source, $"{way} differs", Difference(way, right, printed.GetValueOrDefault(source.Name, "")), way.Split(',')[0]);
        }
        foreach (var way in ways.Where(Native.IsVm))
        {
            Compare(way, whole, way == Guard ? first : Timed(way, () => native.RunVm(way, bytes, Frames, seconds, false)));
            Compare($"{way}, not joined", whole, Timed($"{way}, not joined", () => native.RunVm(way, bytes, Frames, seconds, true)));
        }
        foreach (var (way, all) in ofC.Zip(made))
        {
            if (all.Result.Printed is { } printed)
            {
                Compare(way, inC, printed);
                continue;
            }
            // The C compiler refuses the C of all of them, so it is asked about each.
            foreach (var source in inC)
            {
                var alone = inC.Length == 1 ? all.Result : native.RunC(way, CTextOf([source]), Frames, seconds);
                if (alone.Printed is { } own) Compare(way, [source], own);
                else Add(source, $"{way} refuses {KindOf(alone.Refused)}", $"{way} refuses the C: {alone.Refused}", way);
            }
        }
        return [.. finds.Values];
    }

    // Where .NET does not know the line of a bug, any will do.
    static bool IsSame(string right, string printed)
    {
        const string Unknown = $"  at {DotNet.Hidden}";
        if (!right.Contains(Unknown)) return right == printed;
        var (lines, others) = (right.Split('\n'), printed.Split('\n'));
        return lines.Length == others.Length && lines.Zip(others).All(pair => pair.First == pair.Second || pair.First == Unknown && pair.Second.StartsWith("  at "));
    }

    string CTextOf(IReadOnlyList<Source> sources) => Timed("writing C", () => Compiler.COf(compiler.Compile(sources, [])!.Value.Module));

    public Microsoft.CodeAnalysis.SemanticModel ModelOf(Microsoft.CodeAnalysis.SyntaxTree tree) => dotnet.ModelOf(tree);

    static string ByTcs(string why) => $"tcs refuses {KindOf(why)}";

    // What was said without the names in it.
    static string KindOf(string why) => Names().Replace(why.Split(": line ")[0], "_");

    [GeneratedRegex("""\b[A-Z]\w*\d\w*\b|\d+|'[^']*'|\([^)]*\)|<[^>]*>""")]
    private static partial Regex Names();

    static string Difference(string way, string expected, string got)
    {
        var (a, b) = (expected.Split('\n'), got.Split('\n'));
        var at = 0;
        while (at < a.Length && at < b.Length && a[at] == b[at]) at++;
        string Around(string[] lines) => string.Join("", lines.Skip(Math.Max(at - 1, 0)).Take(4).Select(line => $"\n    {line}"));
        return $"from line {at + 1} of the output on\n  .NET prints{Around(a)}\n  {way} prints{Around(b)}";
    }
}
