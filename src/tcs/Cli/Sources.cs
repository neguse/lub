using Common;
using Machine;

namespace Cli;

// The files that the command line names.
static class Sources
{
    // null when one of them can not be read. Then the reason has been written out.
    public static List<SourceFile>? ReadOrNull(List<string> arguments)
    {
        List<SourceFile> files = [];
        var isLibrary = false;
        var isWhole = true;
        foreach (var argument in arguments)
        {
            if (argument == "--lib") isLibrary = true;
            else
            {
                if (TextOrNull(argument) is { } text) files.Add(new SourceFile(argument, text, isLibrary || argument.EndsWith(".ref.cs")));
                else isWhole = false;
                isLibrary = false;
            }
        }
        return isWhole ? files : null;
    }

    static string? TextOrNull(string path)
    {
        var bytes = Host.ReadOrNull(path);
        if (bytes is not { } read)
        {
            Host.Error($"{path}: error: this file can not be read");
            return null;
        }
        var text = read.ToTextOrNull();
        if (text == null) Host.Error($"{path}: error: this file is not UTF-8");
        return text;
    }
}
