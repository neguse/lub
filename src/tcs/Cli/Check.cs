using Bind;
using Common;
using Emit;
using Il;
using Layers;
using Parse;
using WriteC;

namespace Cli;

// tcs check <file>...
static class Check
{
    public static int Run(List<string> arguments)
    {
        if (Sources.ReadOrNull(arguments) is not { } files) return 2;
        return BindOrNull(files) == null ? 1 : 0;
    }

    // tcs il <file>...: what Bind makes of the program, as text, and whether it keeps what it promises.
    public static int ShowIl(List<string> arguments)
    {
        if (Sources.ReadOrNull(arguments) is not { } files) return 2;
        if (BindOrNull(files) is not { } program) return 1;
        foreach (var function in program.Functions)
            foreach (var line in IlText.Lines(program, function)) Console.WriteLine(line);
        var wrong = Sound.Check(program);
        foreach (var line in wrong) Host.Error($"unsound: {line}");
        return wrong.Count == 0 ? 0 : 3;
    }

    // tcs c <file>...
    public static int ShowC(List<string> arguments)
    {
        if (Sources.ReadOrNull(arguments) is not { } files) return 2;
        if (BindOrNull(files) is not { } program) return 1;
        Console.WriteLine(CWriter.Write(Emitter.Emit(program)));
        return 0;
    }

    // null when the program has mistakes. Then they have been written out.
    public static Program? BindOrNull(List<SourceFile> files)
    {
        List<Parsed> parsed = [];
        foreach (var file in files) parsed.Add(Parser.Parse(parsed.Count, file));
        switch (Binder.Bind(parsed))
        {
            case Program program: return program;
            case Refused refused:
                Report(files, parsed.Select(file => file.File), refused.Errors);
                return null;
        }
        throw new Exception("neither a program nor refused");
    }

    // path(line,column): error: text. Lines and columns count from 1, and a column is a character.
    static void Report(List<SourceFile> files, List<FileInfo> infos, List<Error> errors)
    {
        var number = -1;
        List<byte> bytes = [];
        foreach (var error in errors)
        {
            if (error.At.File != number)
            {
                number = error.At.File;
                bytes = files[number].Text.Utf8();
            }
            var lineStarts = infos[number].LineStarts;
            var line = Lines.At(lineStarts, error.At.Start);
            var column = 1;
            for (var i = lineStarts[line]; i < error.At.Start; i++)
                if ((bytes[i] & 0xC0) != 0x80) column++; // the first byte of a character
            Host.Error($"{infos[number].Path}({line + 1},{column}): error: {error.Text}");
        }
    }
}
