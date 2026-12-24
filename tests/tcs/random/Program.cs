using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RandomTests;

// tcs-random-tests <root> [arguments] [files]
//   --seed n        the number of the first program, 1 when it is left out. A number names the same program for good, as long as the author of
//                   the programs stays the same
//   --count n       how many programs, 300 when it is left out
//   --ways a,b      the ways to run them besides .NET (Native.cs has the names). When it is left out, all go through the VM, and each batch
//                   takes one of the other ways as well
//   --batch n       how many are compiled together
//   --in-c n        how many of each batch go through a C compiler
//   --shorten n     of how many different finds a small program is made
//   --go-on         does not stop at the first batch with a find
//   --write n       only prints the program with this number
//   --forms         also says how often each form was written
// With files, those are the programs. The name of each is its namespace.
static class Program
{
    // How many things at a time.
    public const int Threads = 3;
    // So long may a program run before it counts as one without an end.
    const int Seconds = 2;

    // A program from a file. It has the name of its namespace.
    static Source Read(string path)
    {
        var text = File.ReadAllText(path);
        var name = Regex.Match(text, @"^namespace (\w+);", RegexOptions.Multiline).Groups[1].Value;
        return name != "" ? new(name, text) : throw new InvalidOperationException($"{path} has no namespace, which names a program");
    }

    static int Main(string[] arguments)
    {
        var root = Path.GetFullPath(arguments[0]);
        long seed = 1;
        var (count, batch, inC, shorten) = (300, 50, 5, 3);
        var (goesOn, tellsForms) = (false, false);
        string[]? asked = null;
        List<Source> given = [];
        for (var i = 1; i < arguments.Length; i++)
            switch (arguments[i])
            {
                case "--seed": seed = long.Parse(arguments[++i]); break;
                case "--count": count = int.Parse(arguments[++i]); break;
                case "--batch": batch = int.Parse(arguments[++i]); break;
                case "--in-c": inC = int.Parse(arguments[++i]); break;
                case "--ways": asked = arguments[++i].Split(','); break;
                case "--shorten": shorten = int.Parse(arguments[++i]); break;
                case "--go-on": goesOn = true; break;
                case "--forms": tellsForms = true; break;
                case "--write": Console.Write(Author.Write(long.Parse(arguments[++i]))); return 0;
                default: given.Add(Read(arguments[i])); break;
            }
        if (given.CountBy(source => source.Name).FirstOrDefault(pair => pair.Value > 1) is { Key: { } twice }) throw new InvalidOperationException($"two programs have the namespace {twice}");
        string[] others = [.. Native.Names.Where(way => way != Trial.Guard)];
        string[] WaysOf(int number) => asked ?? [Trial.Guard, others[number % others.Length]];

        var clock = Stopwatch.StartNew();
        var batches = given.Count > 0 ? 1 : (count + batch - 1) / batch;
        var trial = new Trial(root, $"{root}/build-tcs-random/c", [.. Enumerable.Range(0, batches).SelectMany(WaysOf)]);
        List<Find> finds = [];
        for (var number = 0; number < batches && (finds.Count == 0 || goesOn); number++)
        {
            var first = number * batch;
            IReadOnlyList<Source> sources = given.Count > 0 ? given
                : [.. Enumerable.Range(first, Math.Min(batch, count - first)).Select(i => new Source(Author.NameOf(seed + i), Author.Write(seed + i)))];
            var some = trial.Look(sources, WaysOf(number), given.Count > 0 ? given.Count : inC, Seconds);
            foreach (var find in some) Console.WriteLine($"{find.Source.Name}: {find.What}");
            finds.AddRange(some);
            Console.WriteLine($"{first + sources.Count} programs, {finds.Count} finds, {clock.Elapsed.TotalSeconds:F0} s");
        }
        Console.WriteLine($"{trial.Copies} calls on a field that may change are made on a copy, as tcs asks for it");
        Console.WriteLine($"{trial.Stops.All} bugs stopped a program on .NET, which does not know the line of {trial.Stops.Hidden}");
        foreach (var find in finds.DistinctBy(find => find.Kind).Take(shorten))
        {
            var small = new Shorter(trial).Shorten(find);
            Console.WriteLine($"\n{find.Source.Name} made small, {clock.Elapsed.TotalSeconds:F0} s: {small.What}\n\n{small.Source.Text}");
        }
        Console.WriteLine(string.Join(", ", trial.Times.Select(pair => $"{pair.Key} {pair.Value.TotalSeconds:F1} s")));
        if (tellsForms) foreach (var (form, used) in Author.Used.OrderBy(pair => pair.Value)) Console.WriteLine($"{used} {form}");
        return finds.Count == 0 ? 0 : 1;
    }
}
