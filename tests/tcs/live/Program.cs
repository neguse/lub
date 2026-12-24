using System.Collections.Concurrent;
using System.Diagnostics;
using Il;
using Layers;

namespace LiveTests;

// tcs-live-tests <root of the repository> [--edits n] [--rows n] [--seed n] [--out folder] [part of a name]
// tcs-live-tests <root of the repository> --each [--part n/m] [--out folder] [part of a name]
// tcs-live-tests <root> --again <folder>
//
// Takes the programs in tests/tcs/run and tests/tcs/accept and tcs itself through rows of random edits. After each edit a Binder that has seen
// all of them has to say what a new one says, and whatever is as it was before the edit has to be the very same object, with its old number. A row
// in which it is not so is made short, printed and kept in the folder of --out; --again runs it once more. The rows in rows/ were wrong once, and
// go first. With --each the edits are those of Each and not random ones; with --part 2/5 it takes the second of every five.
static class Program
{
    const int Threads = 3;

    static int Main(string[] arguments)
    {
        var root = arguments[0];
        int edits = 200, rows = 1, seed = 1;
        string output = Path.Combine(Path.GetTempPath(), "tcs-live"), part = "", again = "";
        (int First, int Of)? each = null;
        for (var i = 1; i < arguments.Length; i++)
            switch (arguments[i])
            {
                case "--edits": edits = int.Parse(arguments[++i]); break;
                case "--rows": rows = int.Parse(arguments[++i]); break;
                case "--seed": seed = int.Parse(arguments[++i]); break;
                case "--out": output = arguments[++i]; break;
                case "--again": again = arguments[++i]; break;
                case "--each": each ??= (0, 1); break;
                case "--part": each = arguments[++i].Split('/') is [{ } number, { } all] ? (int.Parse(number) - 1, int.Parse(all)) : throw new Exception("--part is written as 2/5"); break;
                default: part = arguments[i]; break;
            }
        if (again != "")
        {
            var row = Row.Load(again);
            if (row.Fails() is not var (at, why))
            {
                Console.WriteLine($"{row.States.Count} states, nothing is wrong");
                return 0;
            }
            Console.WriteLine($"state {at}: {why}\n{row.Text()}");
            return 1;
        }

        var failures = 0;
        var known = Directory.GetFiles(Path.Combine(root, "tests", "tcs", "live", "rows"), "*.txt").Order(StringComparer.Ordinal).Where(path => $"rows/{Path.GetFileNameWithoutExtension(path)}".Contains(part)).ToArray();
        foreach (var path in known)
            if (Row.Read(path, Docs(Library(root), [])) is var row && row.Fails() is var (at, why))
            {
                failures++;
                Console.WriteLine($"FAIL rows/{Path.GetFileNameWithoutExtension(path)} in the state {at}\n{why}");
            }
        var programs = Programs(root).Where(program => program.Name.Contains(part)).ToArray();
        var totals = new ConcurrentQueue<(int Edits, int Right)>();
        var watch = Stopwatch.StartNew();
        var others = 0;
        if (each is var (own, of))
        {
            // tcs itself is as large as all the others together.
            var jobs = programs.SelectMany(program => Enumerable.Range(0, program.Name == "tcs" ? 24 : 1).Select(slice => (program.Name, program.Files, Slice: slice, Slices: program.Name == "tcs" ? 24 : 1))).ToArray();
            others = jobs.Length;
            InParallel(jobs, job =>
            {
                foreach (var (row, why) in RunEach(job.Files(), number => number % of == own && number / of % job.Slices == job.Slice, totals)) Report(row, $"{job.Name}-{job.Slice}-{row.States.Count}", why);
            });
        }
        else
        {
            var jobs = programs.SelectMany(program => Enumerable.Range(seed, rows).Select(number => (program.Name, program.Files, Seed: number))).ToArray();
            others = jobs.Length;
            InParallel(jobs, job =>
            {
                var row = new Row { States = [job.Files()] };
                if (Run(row, job.Seed, edits, totals) is { } why) Report(row, $"{job.Name}-{job.Seed}", why);
            });
        }
        Console.WriteLine($"{known.Length} rows of rows/ and {others} others, {totals.Sum(total => total.Edits)} edits, {totals.Sum(total => total.Right)} right programs, {failures} failures, {watch.Elapsed.TotalSeconds:F0} s");
        return failures == 0 && known.Length + others > 0 ? 0 : 1;

        void Report(Row row, string name, string why)
        {
            Interlocked.Increment(ref failures);
            var folder = Path.Combine(output, name.Replace('/', '-'));
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            var small = row.Shorter(TimeSpan.FromMinutes(2));
            small.Save(folder);
            var text = small.Text();
            Console.WriteLine($"FAIL {name} after {row.States.Count - 1} edits, kept in {folder}\n{small.Fails()?.Why ?? why}\n{(text.Length > 6000 ? text[..6000] : text)}");
        }
    }

    static void InParallel<T>(T[] jobs, Action<T> run) =>
        Parallel.ForEach(Partitioner.Create(jobs, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Threads }, run);

    // The edits of Each whose numbers `takes` takes. After one that went wrong it begins with a new Binder, and gives up after a few.
    static IEnumerable<(Row Row, string Why)> RunEach(Doc[] first, Func<int, bool> takes, ConcurrentQueue<(int, int)> totals)
    {
        var (made, right, wrong) = (0, 0, 0);
        var row = new Row { States = [first] };
        var life = new Life();
        if (life.Fresh(first) is not Il.Program start)
        {
            yield return (row, "the program is refused before any edit");
            yield break;
        }
        if (life.Next(first, start) is { } early)
        {
            yield return (row, early);
            yield break;
        }
        // Two states for each edit: with it, and as it was before.
        var number = 0;
        foreach (var files in Each.Of(first, start))
        {
            if (!takes(number++ / 2)) continue;
            if (life.Fresh(files) is not { } fresh) continue;
            made++;
            row.States.Add(files);
            if (life.Next(files, fresh) is not { } why) continue;
            yield return (row, why);
            if (++wrong == 3) break;
            right += life.Right;
            life = new Life();
            row = new Row { States = [first] };
            if (life.Fresh(first) is { } again) _ = life.Next(first, again);
        }
        totals.Enqueue((made, right + life.Right));
    }

    // Edits until something is wrong or it is enough. The row grows by each edit.
    static string? Run(Row row, int seed, int edits, ConcurrentQueue<(int, int)> totals)
    {
        var random = new Random(seed);
        var maker = new Edits(random, row.States[0]);
        var life = new Life();
        if (life.Fresh(row.States[0]) is not { } start) return "a new Binder stops at the program";
        if (start is Refused) return "the program is refused before any edit";
        if (life.Next(row.States[0], start) is { } first) return first;
        var right = row.States[0];
        var wrong = 0;
        for (var i = 0; i < edits; i++)
        {
            // Few edits leave a right program right, so one that is wrong does not stay for long.
            var files = wrong > 0 && random.Next(5) < wrong ? [.. right, .. row.States[^1].Skip(right.Length).Select(doc => doc.With(""))] : maker.Next(row.States[^1]).Files;
            if (life.Fresh(files) is not { } fresh) continue;
            row.States.Add(files);
            if (life.Next(files, fresh) is { } why)
            {
                totals.Enqueue((i + 1, life.Right));
                return why;
            }
            if (fresh is Refused) wrong++;
            else
            {
                wrong = 0;
                right = files;
            }
        }
        totals.Enqueue((edits, life.Right));
        return null;
    }

    // A row has its files for itself, because each is read when it is first asked for.
    static IEnumerable<(string Name, Func<Doc[]> Files)> Programs(string root)
    {
        var library = Library(root);
        var self = Path.Combine(root, "src", "tcs");
        string[] own = [.. Directory.GetFiles(self, "*.cs", SearchOption.AllDirectories).Where(path => !IsIn(path, "dotnet") && !IsIn(path, "bin") && !IsIn(path, "obj")).Order(StringComparer.Ordinal)];
        yield return ("tcs", () => Docs(library, own));
        var run = Path.Combine(root, "tests", "tcs", "run");
        string[] beside = [.. library, .. Files(run).Where(IsLibrary)];
        foreach (var path in Files(run).Where(path => !IsLibrary(path))) yield return ($"run/{Path.GetFileNameWithoutExtension(path)}", () => Docs(beside, [path]));
        foreach (var path in Files(Path.Combine(root, "tests", "tcs", "accept"))) yield return ($"accept/{Path.GetFileNameWithoutExtension(path)}", () => Docs(library, [path]));
    }

    static string[] Library(string root)
    {
        var system = Path.Combine(root, "src", "tcs-system");
        return [.. Files(system), .. Files(Path.Combine(system, "tcs"))];
    }

    static string[] Files(string folder) => [.. Directory.GetFiles(folder, "*.cs").Order(StringComparer.Ordinal)];
    static bool IsIn(string path, string folder) => path.Replace('\\', '/').Contains($"/{folder}/");
    static bool IsLibrary(string path) => path.EndsWith(".ref.cs");

    static Doc[] Docs(string[] library, string[] own) => [.. library.Concat(own).Select((path, number) => new Doc(number, path, number < library.Length || IsLibrary(path), File.ReadAllText(path)))];
}
