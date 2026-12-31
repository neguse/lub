using Layers;
using Live;
using Machine;

namespace Cli;

// tcs vm <out> [--gone <path>]... [--gpu <form>]... <file>...
//
// A tcs that stays, as the one in lub does, goes on with the program that it has: the first `vm` names every file, and each later one only the
// files that are new or that say something else, and those that are gone. The bytes that it writes fit to a VM that has taken all before them.
static class ToVm
{
    static Session session = new Session { };

    public static int Run(List<string> arguments)
    {
        List<string> gone = [];
        var next = 1;
        while (next + 1 < arguments.Count && arguments[next] == "--gone")
        {
            gone.Add(arguments[next + 1]);
            next += 2;
        }
        if (arguments.Count < 2)
        {
            Host.Error($"usage: tcs vm <out> [--gone <path>]... {Gpu.Usage()} <file>...");
            return 2;
        }
        if (Gpu.ReadOrNull(arguments.Skip(next)) is not { } gpu || Sources.ReadOrNull(gpu.Files) is not { } files) return 2;
        // What was taken apart stays with the forms that it was written in
        if (!gpu.Splitter.WritesAs(session.Splitter)) session.Splitter = gpu.Splitter;
        var path = arguments[0];
        switch (session.Update(files, gone))
        {
            case Refused refused:
                Check.Report(session.Files, refused.Errors);
                return 1;
            case List<byte> bytes:
                if (Host.Write(path, bytes)) return 0;
                Host.Error($"{path}: error: this file can not be written");
                return 2;
        }
        throw new Exception("neither bytes nor refused");
    }
}
