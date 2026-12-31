using Cli;
using Common;
using Il;
using Layers;
using Live;
using Machine;
using Pack;
using Parse;
using Syntax;

namespace Measure;

// Text that takes the place of what stands from Start to End of a file. One file behind the last is a new one.
record struct Change(int File, int Start, int End, string Text);

// One edit of a program and the way back, both of them measured.
record struct Edit(string Kind, bool IsMistake, List<Change> Changes);

class Sample
{
    public required string Kind;
    public required double Parse;
    public required double Bind;
    public required double Emit; // and the plan
    public required double Pack;
    public double Collect = 0; // what the heap needs behind the call
    public required int Read; // how much of the source Bind has read
    public required int Written; // and how much of the program it has written
    public required int Functions; // how many of them went through Emit
}

// `measure <edits of each kind> <part of a kind> <file>...` drives a Session through edits of the program that the files make. The host calls Main again and
// again until there is nothing left to do: each call is one save, and what a save leaves behind is collected between two calls.
static class Measurement
{
    static Session session = new Session { };
    static List<SourceFile> files = [];
    static List<Edit> edits = [];
    static List<Sample> samples = [];
    static int step = 0;
    static double end = 0;

    static void Main()
    {
        var begin = Clock.Now();
        if (samples.Count > 0) samples[samples.Count - 1].Collect = begin - end;
        if (step == 0) Start();
        else if (step <= edits.Count * 2) Save((step - 1) / 2, step % 2 == 0);
        else Report();
        step++;
        end = Clock.Now();
    }

    static void Start()
    {
        var arguments = Host.Arguments();
        var most = arguments[0].ToIntOrNull() ?? throw new Exception($"{arguments[0]} is not a number of edits");
        files = Sources.ReadOrNull(arguments.Skip(2)) ?? throw new Exception("the files can not be read");
        samples.Add(Measured("the first time", files, []));
        edits = new Maker { Files = session.Files.All, Most = most }.All().Where(edit => edit.Kind.Contains(arguments[1]));
        if (edits.Count == 0) throw new Exception($"there is no kind of edit with {arguments[1]} in its name");
    }

    static void Save(int number, bool isBack)
    {
        var edit = edits[number];
        List<SourceFile> changed = [];
        for (var i = 0; i < files.Count; i++)
        {
            var own = edit.Changes.Where(change => change.File == i);
            if (own.Count > 0) changed.Add(isBack ? files[i] : files[i] with { Text = Changed((files[i].Text ?? "").Utf8(), own) });
        }
        List<string> gone = [];
        foreach (var change in edit.Changes)
            if (change.File == files.Count && isBack) gone.Add("Zz.cs");
            else if (change.File == files.Count) changed.Add(new SourceFile("Zz.cs", change.Text, false));
        samples.Add(Measured(isBack && edit.IsMistake ? $"{edit.Kind}, taken back" : edit.Kind, changed, gone));
    }

    static string Changed(List<byte> old, List<Change> changes)
    {
        List<byte> bytes = [];
        var at = 0;
        foreach (var change in changes)
        {
            for (var i = at; i < change.Start; i++) bytes.Add(old[i]);
            foreach (var one in change.Text.Utf8()) bytes.Add(one);
            at = change.End;
        }
        for (var i = at; i < old.Count; i++) bytes.Add(old[i]);
        return bytes.ToTextOrNull() ?? throw new Exception("a change has cut a character");
    }

    static Sample Measured(string kind, List<SourceFile> changed, List<string> gone)
    {
        var start = Clock.Now();
        session.Files.Take(changed, gone);
        var parsed = Clock.Now();
        var before = Made();
        var bound = session.Bind();
        var known = Clock.Now();
        var emitted = known;
        var functions = 0;
        switch (bound)
        {
            case Program program:
                var patch = session.Take(program);
                emitted = Clock.Now();
                _ = Packer.Pack(patch);
                functions = patch.Functions.Count;
                break;
            case Refused refused: break;
        }
        return new Sample { Kind = kind, Parse = parsed - start, Bind = known - parsed, Emit = emitted - known, Pack = Clock.Now() - emitted, Read = Made().Read - before.Read, Written = Made().Written - before.Written, Functions = functions };
    }

    // How much Bind has made since it began.
    static (int Read, int Written) Made() =>
        session.Binder.Kept is { } steps ? (steps.Declared.Backlog.ReadCount, steps.Declared.Backlog.WrittenCount) : (0, 0);

    // For each kind the least, the median and the most of every step.
    static void Report()
    {
        List<string> kinds = [];
        foreach (var sample in samples)
            if (!kinds.Contains(sample.Kind)) kinds.Add(sample.Kind);
        Console.WriteLine($"{Left("milliseconds: least median most", 34)} saves {Left("parse", 22)} {Left("bind", 22)} {Left("emit and plan", 22)} {Left("pack", 22)} {Left("collect", 22)} {Left("read", 16)} {Left("written", 16)} functions");
        foreach (var kind in kinds)
        {
            var own = samples.Where(sample => sample.Kind == kind);
            Console.WriteLine($"{Left(kind, 34)} {Right($"{own.Count}", 5)} {Three(own.Select(sample => sample.Parse))} {Three(own.Select(sample => sample.Bind))} {Three(own.Select(sample => sample.Emit))} {Three(own.Select(sample => sample.Pack))} {Three(own.Select(sample => sample.Collect))} {Counts(own.Select(sample => sample.Read))} {Counts(own.Select(sample => sample.Written))} {Counts(own.Select(sample => sample.Functions))}");
        }
        Console.WriteLine($"in use at the end: {Clock.Memory()} KiB");
    }

    static string Three(List<double> times)
    {
        var sorted = times.OrderBy(time => time);
        return $"{Right($"{sorted[0]:F2}", 6)} {Right($"{sorted[sorted.Count / 2]:F2}", 7)} {Right($"{sorted[sorted.Count - 1]:F2}", 7)}";
    }

    static string Counts(List<int> counts)
    {
        var sorted = counts.OrderBy(count => count);
        return $"{Right($"{sorted[0]}", 4)} {Right($"{sorted[sorted.Count / 2]}", 5)} {Right($"{sorted[sorted.Count - 1]}", 5)}";
    }

    static string Left(string text, int width) => $"{text}{Spaces(width - text.ByteCount())}";
    static string Right(string text, int width) => $"{Spaces(width - text.ByteCount())}{text}";
    static string Spaces(int count) => Lists.Repeat(" ", Math.Max(count, 0)).Join("");
}
