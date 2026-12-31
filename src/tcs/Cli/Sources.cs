using Common;
using Machine;

namespace Cli;

// What a command line says about a program that this tcs may know already: the files that are new or that say something else, and the paths of those that are gone.
record struct Changes(List<SourceFile> Files, List<string> Gone);

// The files that the command line names.
static class Sources
{
    // [--gone <path>]... <file>..., and null like ReadOrNull.
    public static Changes? ChangesOrNull(List<string> arguments)
    {
        List<string> gone = [];
        var next = 0;
        while (next + 1 < arguments.Count && arguments[next] == "--gone")
        {
            gone.Add(arguments[next + 1]);
            next += 2;
        }
        return ReadOrNull(arguments.Skip(next)) is { } files ? new Changes(files, gone) : null;
    }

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
                if (Host.ReadOrNull(argument) is { } bytes) files.Add(new SourceFile(argument, bytes.ToTextOrNull(), isLibrary || argument.EndsWith(".ref.cs")));
                else
                {
                    Host.Error($"{argument}: error: this file can not be read");
                    isWhole = false;
                }
                isLibrary = false;
            }
        }
        return isWhole ? files : null;
    }
}
