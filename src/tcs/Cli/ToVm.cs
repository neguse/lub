using Emit;
using Pack;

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
        if (Check.BindOrNull(files) is not { } program) return 1;
        var path = arguments[0];
        if (Host.Write(path, Packer.Pack(Emitter.Emit(program)))) return 0;
        Host.Error($"{path}: error: this file can not be written");
        return 2;
    }
}
