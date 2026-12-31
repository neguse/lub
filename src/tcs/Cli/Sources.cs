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
