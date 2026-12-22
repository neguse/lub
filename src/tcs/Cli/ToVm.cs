using Code;
using Emit;
using Machine;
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
        if (Host.Write(path, Packer.Pack(Whole(Emitter.Join(program, program.Functions.Select(function => Emitter.Emit(function))))))) return 0;
        Host.Error($"{path}: error: this file can not be written");
        return 2;
    }

    // For a VM that has nothing yet.
    static Patch Whole(Module module) => new Patch
    {
        Module = module,
        Files = Numbers(module.Files.Count),
        Types = Numbers(module.Types.Count),
        Statics = Numbers(module.Statics.Count),
        Functions = Numbers(module.Functions.Count),
        Homes = Numbers(module.Homes.Count),
        Externals = Numbers(module.Externals.Count),
        Plan = null,
    };

    static List<int> Numbers(int count)
    {
        List<int> numbers = [];
        for (var i = 0; i < count; i++) numbers.Add(i);
        return numbers;
    }
}
