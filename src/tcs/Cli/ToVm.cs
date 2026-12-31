using Layers;
using Live;
using Machine;

namespace Cli;

// tcs vm <out> [--gpu <form>]... [--gone <path>]... <file>...
//
// A tcs that stays, as the one in lub does, goes on with the program that it has: the first `vm` names every file, and each later one only the
// files that are new or that say something else, and those that are gone. The bytes that it writes fit to a VM that has taken all before them.
static class ToVm
{
    static Session session = new Session { };

    public static int Run(List<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Host.Error($"usage: tcs vm <out> {Gpu.Usage()} [--gone <path>]... <file>...");
            return 2;
        }
        if (Gpu.ReadOrNull(arguments.Skip(1)) is not { } gpu || Sources.ChangesOrNull(gpu.Rest) is not { } changes) return 2;
        // What was taken apart stays with the forms that it was written in
        if (!gpu.Splitter.WritesAs(session.Splitter)) session.Splitter = gpu.Splitter;
        var path = arguments[0];
        switch (session.Update(changes.Files, changes.Gone))
        {
            case Refused refused:
                Check.Report(session.Files.All, refused.Errors);
                return 1;
            case List<byte> bytes:
                if (Host.Write(path, bytes)) return 0;
                Host.Error($"{path}: error: this file can not be written");
                return 2;
        }
        throw new Exception("neither bytes nor refused");
    }
}
