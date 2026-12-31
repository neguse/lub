using Bind;
using Common;
using Il;
using Layers;
using Machine;
using Parse;
using Split;

namespace Cli;

// tcs check [--gpu <form>]... <file>...
static class Check
{
    public static int Run(List<string> arguments)
    {
        if (Gpu.ReadOrNull(arguments) is not { } gpu || Sources.ReadOrNull(gpu.Rest) is not { } files) return 2;
        return BindOrNull(files, gpu.Splitter) == null ? 1 : 0;
    }

    // tcs il [--gpu <form>]... <file>...: what Bind makes of the program, as text, and whether it keeps what it promises.
    public static int ShowIl(List<string> arguments)
    {
        if (Gpu.ReadOrNull(arguments) is not { } gpu || Sources.ReadOrNull(gpu.Rest) is not { } files) return 2;
        if (BindOrNull(files, gpu.Splitter) is not { } program) return 1;
        foreach (var function in program.Functions)
            foreach (var line in IlText.Lines(program, function)) Console.WriteLine(line);
        var wrong = Sound.Check(program);
        foreach (var line in wrong) Host.Error($"unsound: {line}");
        return wrong.Count == 0 ? 0 : 3;
    }

    // null when the program has mistakes. Then they have been written out. The functions that it hands to the GPU are taken apart, as in a game that runs.
    public static Program? BindOrNull(List<SourceFile> files, Splitter splitter)
    {
        List<Parsed> parsed = [];
        foreach (var file in files) parsed.Add(Parser.Parse(parsed.Count, file));
        var bound = new Binder { }.Bind(parsed);
        if (bound is Program whole) bound = splitter.Split(whole, parsed);
        switch (bound)
        {
            case Program program: return program;
            case Refused refused:
                Report(parsed, refused.Errors);
                return null;
        }
        throw new Exception("neither a program nor refused");
    }

    // `files` by the numbers that the places of the errors have.
    public static void Report(List<Parsed> files, List<Error> errors)
    {
        foreach (var error in errors)
        {
            var file = files[error.At.File];
            var spot = Spots.Of(file, error.At.Start);
            Host.Mistake(file.File.Path, spot.Line, spot.Column, error.Text);
        }
    }
}
