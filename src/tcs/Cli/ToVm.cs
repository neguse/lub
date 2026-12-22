using Layers;
using Live;
using Machine;

namespace Cli;

// tcs vm <out> <file>...
static class ToVm
{
    public static int Run(List<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Host.Error("usage: tcs vm <out> <file>...");
            return 2;
        }
        if (Sources.ReadOrNull(arguments.Skip(1)) is not { } files) return 2;
        var path = arguments[0];
        switch (new Session { }.Update(files, []))
        {
            case Refused refused:
                Check.Report(files, refused.Errors);
                return 1;
            case List<byte> bytes:
                if (Host.Write(path, bytes)) return 0;
                Host.Error($"{path}: error: this file can not be written");
                return 2;
        }
        throw new Exception("neither bytes nor refused");
    }
}
