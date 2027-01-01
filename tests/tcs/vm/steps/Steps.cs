using System.Diagnostics;
using System.Text;
using Common;
using Layers;
using Live;
using Pack;
using LiveTests;

namespace VmTests;

// tcs-vm-tests rules <root of the repository> <folder>
// tcs-vm-tests debug <root> <folder>
// tcs-vm-tests wrong <root> <folder>
// tcs-vm-tests rows <root> <folder> [--check program] [--jobs n] [--edits n] [--rows n] [--seed n] [part of a name]
// tcs-vm-tests measure <root> <folder>
//
// Writes files for reload.c, debug.c and measure.c: a program, and what each edit makes of it. For each step there is a line `step <bytes> <bytes>` and behind it a
// Patch from the Session that has seen all steps so far, and one with everything, which owes nothing to them.
//
// `rules` takes tests/tcs/vm/rules/*.txt, and `debug` tests/tcs/vm/debug/*.txt. `wrong` writes the modules of Wrong.cs for damage.c. `rows` takes the programs in worlds and in tests/tcs/run through random edits
// (tests/tcs/live/Edits.cs). A file of a row is large, so with --check the program gets each as soon as it is written, and what it takes is
// deleted at once. `measure` makes one edit of each kind in a program of the size of tcs, and takes it back.
static class Steps
{
    static int Main(string[] arguments)
    {
        var (root, folder) = (arguments[1], arguments[2]);
        Directory.CreateDirectory(folder);
        return arguments[0] switch
        {
            "rules" => Rules(root, folder),
            "debug" => Debug(root, folder),
            "wrong" => Wrong.Write(folder),
            "rows" => Rows(root, folder, arguments[3..]),
            "measure" => Measure(root, folder),
            _ => throw new ArgumentException(arguments[0]),
        };
    }

    // ---- The rules, one by one

    // A file has cases. Each begins with a line `==== <what it shows>`, and lines `----` divide it into the program, what the edit makes of it,
    // what the writer is told, and what Main prints when it is called after the edit (a game has Init before the edit, and Frame after it). An edit with which the state can not go on is told as
    // `again: <why>`. The next edit can follow, with what it makes of the program and the same two behind it.
    static int Rules(string root, string folder)
    {
        var system = Library(root, [Path.Combine(root, "tests", "tcs", "run", "Toy.ref.cs")]);
        return Cases(system, Path.Combine(root, "tests", "tcs", "vm", "rules"), folder, parts =>
        {
            bool IsProgram(int i) => i == 0 || i % 3 == 1;
            return parts.Length > 1 && IsProgram(parts.Length)
                ? ([.. parts.Where((_, i) => IsProgram(i)).Select(text => $"using Lub; namespace Cave;\n{text}")], string.Concat(parts.Where((_, i) => !IsProgram(i))))
                : null;
        });
    }

    // The same with debug/*.txt, but `----` stands between the programs, each an edit of the one before, and in front of what debug.c is to do and
    // writes then. One that begins with `// wrong` is refused, and is no step. Behind a line `//---- Other.cs` stands another file, which debug.c does
    // not watch.
    static int Debug(string root, string folder)
    {
        var debug = Path.Combine(root, "tests", "tcs", "vm", "debug");
        return Cases(Library(root, Files(debug, "*.ref.cs")), debug, folder, parts => parts.Length > 1 ? (parts[..^1], parts[^1]) : null);
    }

    static int Cases(Doc[] system, string from, string folder, Func<string[], (string[] Programs, string Expected)?> read)
    {
        var refused = 0;
        foreach (var path in Files(from, "*.txt"))
        {
            var number = 0;
            foreach (var one in File.ReadAllText(path).Split("==== ").Skip(1))
            {
                var name = $"{Path.GetFileNameWithoutExtension(path)}-{++number:D2}";
                var title = one[..one.IndexOf('\n')];
                var parts = one[(title.Length + 1)..].Split("----\n");
                if (read(parts) is not var (programs, expected)) throw new FormatException($"{name} has {parts.Length} parts");
                var writer = new Writer(Path.Combine(folder, name + ".steps"));
                foreach (var text in programs)
                {
                    var files = text.Split("//---- ").Select((part, i) =>
                        new Doc(system.Length + i, i == 0 ? "Cave.cs" : part[..part.IndexOf('\n')], false, i == 0 ? part : part[(part.IndexOf('\n') + 1)..]));
                    var isWrong = text.StartsWith("// wrong");
                    if (writer.Add([.. system, .. files]) != isWrong) continue;
                    Console.Error.WriteLine($"{name} ({title}): {(isWrong ? "nothing is wrong" : writer.Why)}");
                    refused++;
                }
                writer.Close();
                File.WriteAllText(Path.Combine(folder, name + ".expected"), expected);
                File.WriteAllText(Path.Combine(folder, name + ".title"), title);
            }
        }
        return refused == 0 ? 0 : 1;
    }

    // ---- Rows of edits

    static int Rows(string root, string folder, string[] arguments)
    {
        int edits = 40, rows = 1, seed = 1, jobs = 4;
        var (part, check) = ("", "");
        for (var i = 0; i < arguments.Length; i++)
            switch (arguments[i])
            {
                case "--check": check = arguments[++i]; break;
                case "--jobs": jobs = int.Parse(arguments[++i]); break;
                case "--edits": edits = int.Parse(arguments[++i]); break;
                case "--rows": rows = int.Parse(arguments[++i]); break;
                case "--seed": seed = int.Parse(arguments[++i]); break;
                default: part = arguments[i]; break;
            }
        var run = Path.Combine(root, "tests", "tcs", "run");
        var system = Library(root, Files(run, "*.ref.cs"));
        // What Engine.cs calls keeps a state in C, which no VM knows of.
        string[] sources = [.. Files(Path.Combine(root, "tests", "tcs", "vm", "worlds"), "*.cs"), .. Files(run, "*.cs")];
        var programs = sources.Where(path => Path.GetFileName(path) is var name && !name.EndsWith(".ref.cs") && name != "Engine.cs" && name.Contains(part));
        var all = programs.SelectMany(path => Enumerable.Range(seed, rows).Select(number => (Path: path, Seed: number))).ToArray();
        var failed = 0;
        Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = jobs }, job =>
        {
            var file = new Doc(system.Length, job.Path, false, File.ReadAllText(job.Path));
            var steps = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(job.Path)}-{job.Seed}.steps");
            Row([.. system, file], job.Seed, edits, steps);
            if (check == "") return;
            if (IsTaken(check, steps)) File.Delete(steps);
            else Interlocked.Increment(ref failed);
        });
        Console.WriteLine($"{all.Length} rows, {failed} failures");
        return failed == 0 ? 0 : 1;
    }

    static bool IsTaken(string check, string steps)
    {
        using var run = Process.Start(new ProcessStartInfo(check, [steps]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var error = run.StandardError.ReadToEndAsync();
        var said = run.StandardOutput.ReadToEnd() + error.Result;
        run.WaitForExit();
        if (run.ExitCode == 0) return true;
        Console.WriteLine($"FAIL {steps}\n{said[..Math.Min(said.Length, 3000)]}");
        return false;
    }

    static void Row(Doc[] files, int seed, int edits, string path)
    {
        var random = new Random(seed);
        var maker = new Edits(random, files);
        var writer = new Writer(path);
        if (!writer.Add(files)) throw new FormatException($"{path}: {writer.Why}");
        var (now, wrong) = (files, 0);
        while (writer.Count <= edits)
        {
            // Few edits leave a right program right, so one that is wrong does not stay for long.
            var next = wrong > 0 && random.Next(5) < wrong ? [.. writer.Right, .. now.Skip(writer.Right.Length).Select(doc => doc.With(""))] : maker.Next(now).Files;
            now = [.. next.Select(file => OfTheWriter(files, file))];
            wrong = writer.Add(now) ? 0 : wrong + 1;
        }
        writer.Close();
    }

    // The writer of a game does not edit the library.
    static Doc OfTheWriter(Doc[] first, Doc file) =>
        !file.IsLibrary ? file : file.Number < first.Length ? first[file.Number] : new Doc(file.Number, file.Path, false, "");

    // ---- What takes time

    static int Measure(string root, string folder)
    {
        string[] layers = ["Contract", "Parse", "Bind", "Split", "Emit", "Pack", "Live", "WriteC"];
        // The tree of a commit from before a layer came has no folder for it
        var tcs = layers.Select(layer => Path.Combine(root, "src", "tcs", layer)).Where(Directory.Exists).SelectMany(folder => Files(folder, "*.cs"));
        var system = Library(root);
        Doc[] files = [.. system, .. tcs.Select((path, number) => new Doc(system.Length + number, path, false, File.ReadAllText(path)))];
        var world = new Doc(files.Length, "World.cs", false, File.ReadAllText(Path.Combine(root, "tests", "tcs", "vm", "measure", "World.cs")));
        (string Name, string Was, string Now)[] edits =
        [
            ("method", "number % 3 == 0", "number % 5 == 0"),
            ("static", """["one", "two"]""", """["one", "two", "three"]"""),
            ("type", "public int Health = 100;", "public int Health = 100; public int Armor = 5;"),
        ];
        foreach (var (name, was, now) in edits)
        {
            var writer = new Writer(Path.Combine(folder, name + ".steps"));
            var edited = world.With(world.Text.Replace(was, now));
            if (edited.Text == world.Text) throw new FormatException($"World.cs has no {was}");
            foreach (var file in new[] { world, edited, world })
                if (!writer.Add([.. files, file])) throw new FormatException(writer.Why);
            writer.Close();
        }
        return 0;
    }

    static string[] Files(string folder, string pattern) => [.. Directory.GetFiles(folder, pattern).Order(StringComparer.Ordinal)];

    static Doc[] Library(string root, params string[] more)
    {
        var system = Path.Combine(root, "src", "tcs-system");
        string[] all = [.. Files(system, "*.cs"), .. Files(Path.Combine(system, "tcs"), "*.cs"), .. more];
        return [.. all.Select((path, number) => new Doc(number, path, true, File.ReadAllText(path)))];
    }
}

// The steps of one program. A program that is refused is no step, and the next one is an edit of it all the same.
sealed class Writer(string path)
{
    readonly FileStream into = File.Create(path);
    readonly Session session = new Session { };
    Doc[] given = []; // to the Session

    public Doc[] Right { get; private set; } = [];
    public int Count { get; private set; }
    public string Why { get; private set; } = "";

    public bool Add(Doc[] files)
    {
        SourceFile[] changed = [.. files.Where((file, i) => i >= given.Length || file.Text != given[i].Text).Select(Source)];
        given = files;
        // It keeps what has once been in the program, and so the new one has to know of that.
        var whole = Kept.Bind([.. files.Select(file => file.Parsed)], session.Binder);
        switch (session.Update([.. changed], []), whole)
        {
            case (Refused refused, Refused):
                Why = string.Join("; ", refused.Errors.Select(error => $"{files[error.At.File].Path}: {error.Text} at \"{files[error.At.File].Of(error.At)}\""));
                return false;
            case (TinySystem.List<byte> patch, Il.Program program):
                var all = Packer.Pack(new Session { }.Take(program));
                into.Write(Encoding.UTF8.GetBytes($"step {patch.Count} {all.Count}\n"));
                into.Write([.. patch]);
                into.Write([.. all]);
                Right = files;
                Count++;
                return true;
            default: throw new InvalidOperationException($"{path}, step {Count}: one Session refuses it, and the other one does not");
        }
    }

    static SourceFile Source(Doc doc) => new(doc.Path, doc.Text, doc.IsLibrary);

    public void Close() => into.Dispose();
}
