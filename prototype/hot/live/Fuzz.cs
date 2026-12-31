// Throwaway. live fuzz <edits.json> <first seed> <seeds> <saves>: random saves through one Session. After every one the program has to say the same as
// the one of a Session that starts with that source: every function by its name, as text of the IL, with the shaders in it, and every mistake with its place.
using System.Linq;
using Common;
using Layers;
using Live;
using Il;
using Split;
using Names = System.Collections.Generic.Dictionary<string, string>;
static class Fuzz
{
    record Edit(string Name, string[][] Pairs, bool IsBad);
    public static void Run(TinySystem.List<SourceFile> library, string[] a)
    {
        var json = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(a[0])).RootElement;
        var source = json.GetProperty("source").GetString()!; var file = json.GetProperty("file").GetString()!;
        var edits = json.GetProperty("edits").EnumerateArray().Select(e => new Edit(e[0].GetString()!, e[1].EnumerateArray().Select(p => p.EnumerateArray().Select(x => x.GetString()!).ToArray()).ToArray(), e[2].GetBoolean())).ToArray();
        int saves = 0, refused = 0, wrong = 0, functions = 0, reached = 0; var kept = 0; var said = new System.Collections.Generic.List<string>(); var began = System.Diagnostics.Stopwatch.StartNew();
        System.Threading.Tasks.Parallel.For(int.Parse(a[1]), int.Parse(a[1]) + int.Parse(a[2]), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 12 }, seed =>
        {
            var random = new System.Random(seed); var on = new System.Collections.Generic.SortedSet<int>(); var session = new Session { }; var isFirst = true; var history = new System.Collections.Generic.List<string>();
            for (var i = 0; i < int.Parse(a[3]); i++)
            {
                if (began.Elapsed.TotalSeconds > int.Parse(a[4])) return;
                on.RemoveWhere(k => edits[k].IsBad);
                for (var n = random.Next(1, 4); n > 0; n--) { var k = random.Next(edits.Length); if (edits[k].IsBad && random.Next(3) > 0) continue; if (!on.Remove(k)) on.Add(k); }
                var text = source; foreach (var k in on) foreach (var p in edits[k].Pairs) text = text.Replace(p[0], p[1]);
                history.Add(string.Join("+", on.Select(k => edits[k].Name)));
                object now, fresh;
                try { now = Say(session, library, isFirst, file, text); } catch (System.Exception e) { now = "stopped: " + e; }
                isFirst = false;
                try { fresh = Say(new Session { }, library, true, file, text); } catch (System.Exception e) { fresh = "stopped anew: " + e; }
                var other = Compare(now, fresh);
                lock (said)
                {
                    saves++; if (fresh is string) refused++; else { functions += ((Names)fresh).Count; reached++; }
                    if (other is { }) { wrong++; if (said.Count < 6) said.Add($"seed {seed}, save {i}: {other}\n     after {string.Join(" | ", history.Skip(System.Math.Max(0, history.Count - 6)))}"); }
                }
                if (now is string stop && stop.StartsWith("stopped")) return;
            }
        });
        System.Console.WriteLine($"{(wrong > 0 || reached < saves / 3 ? "FAILED" : "ok")} {System.IO.Path.GetFileName(a[0])}: {saves} saves, {refused} of them with mistakes, {wrong} other than anew; {functions / System.Math.Max(1, reached)} functions each; {began.Elapsed.TotalSeconds:0} s");
        foreach (var one in said) System.Console.WriteLine("  " + one[..System.Math.Min(one.Length, 1500)]);
    }
    static object Say(Session session, TinySystem.List<SourceFile> library, bool isFirst, string file, string text)
    {
        TinySystem.List<SourceFile> files = []; if (isFirst) foreach (var one in library) files.Add(one); files.Add(new SourceFile(file, text, false));
        session.Files.Take(files, []);
        if (session.Bind() is not Il.Program program) return session.Bind() is Refused r ? Errors(r) : "";
        if (session.Splitter.Split(program, session.Files.All) is not Il.Program split) return session.Splitter.Split(program, session.Files.All) is Refused r2 ? Errors(r2) : "";
        var all = new Names();
        foreach (var function in split.Functions) if (function.Name != "") all[function.Name] = string.Join("\n", IlText.Lines(split, function).Select(x => x));
        return all;
    }
    static string Errors(Refused r) => string.Join("\n", r.Errors.Select(e => $"{e.At.File == 0} {e.At.Start} {e.At.End} {e.Text}"));
    static string? Compare(object now, object fresh)
    {
        if (now is string a && fresh is string b) { static string Bare(string s) => string.Join("\n", s.Split('\n').Select(x => x[(x.IndexOf(' ') + 1)..])); return Bare(a) == Bare(b) ? null : $"mistakes differ:\n   now {a[..System.Math.Min(a.Length, 500)]}\n   anew {b[..System.Math.Min(b.Length, 500)]}"; }
        if (now is string c) return "only now: " + c[..System.Math.Min(c.Length, 900)];
        if (fresh is string d) return "only anew: " + d[..System.Math.Min(d.Length, 900)];
        var (x, y) = ((Names)now, (Names)fresh);
        foreach (var name in y.Keys) if (!x.ContainsKey(name)) return "missing " + name;
        foreach (var name in x.Keys) if (!y.ContainsKey(name) && !name.StartsWith("initial(")) return "too much " + name;
        foreach (var name in y.Keys) if (x[name] != y[name]) { var (p, q) = (x[name].Split('\n'), y[name].Split('\n')); for (var i = 0; i < System.Math.Min(p.Length, q.Length); i++) if (p[i] != q[i]) return $"{name} line {i}\n   now  {p[i][..System.Math.Min(p[i].Length, 260)]}\n   anew {q[i][..System.Math.Min(q[i].Length, 260)]}"; return $"{name} has {p.Length} lines and not {q.Length}"; }
        return null;
    }
}
