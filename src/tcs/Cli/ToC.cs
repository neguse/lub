using Emit;
using Machine;
using WriteC;

namespace Cli;

// tcs c <out> <file>...
static class ToC
{
    public static int Run(List<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Host.Error("usage: tcs c <out> <file>...");
            return 2;
        }
        if (Sources.ReadOrNull(arguments.Skip(1)) is not { } files) return 2;
        if (Check.BindOrNull(files) is not { } program) return 1;
        var path = arguments[0];
        if (Host.Write(path, CWriter.Write(Emitter.Join(program, program.Functions.Select(function => Emitter.Emit(function)))).Utf8())) return 0;
        Host.Error($"{path}: error: this file can not be written");
        return 2;
    }
}
