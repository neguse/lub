using Common;
using Layers;
using Parse;

namespace Cli;

// tcs check <file>...
static class Check
{
    public static int Run(List<string> arguments)
    {
        if (Sources.ReadOrNull(arguments) is not { } files) return 2;
        List<Parsed> parsed = [];
        foreach (var file in files) parsed.Add(Parser.Parse(parsed.Count, file));
        List<Error> errors = [];
        foreach (var file in parsed)
            foreach (var error in file.Errors) errors.Add(error);
        Report(files, parsed.Select(file => file.File), errors);
        return errors.Count == 0 ? 0 : 1;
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
