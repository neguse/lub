using Machine;

namespace Cli;

static class Tcs
{
    static void Main()
    {
        var arguments = Host.Arguments();
        Host.SetExitCode(Run(arguments.FirstOrNull(argument => true) ?? "", arguments.Skip(1)));
    }

    // Each command takes what stands behind its name and gives the exit code: 1 when the program has mistakes, 2 when the command line has.
    static int Run(string command, List<string> arguments) => command switch
    {
        "check" => Check.Run(arguments),
        "il" => Check.ShowIl(arguments),
        "c" => ToC.Run(arguments),
        "vm" => ToVm.Run(arguments),
        "names" => NamesAt.Run(arguments),
        "format" => Format.Run(arguments),
        _ => Usage(),
    };

    static int Usage()
    {
        Host.Error("usage: tcs check <file>...    says what is wrong in a program");
        Host.Error("       tcs il <file>...       shows what the program means to the layers behind Bind");
        Host.Error("       tcs c <out> <file>...  writes the program as one file of C");
        Host.Error("       tcs vm <out> [--gone <path>]... <file>... writes the program as the module that the tcs VM runs");
        Host.Error("       tcs names <path> <line> <column> [--gone <path>]... <file>... says which names can stand there");
        Host.Error("       tcs format <file>...   writes each file anew with its white space as `dotnet format whitespace` has it");
        Host.Error("  A file that ends in .ref.cs, or that has --lib in front of it, is a file of a library.");
        Host.Error($"  check, il, c and vm take {Gpu.Usage()} in front of --gone and the files: the forms that a function for the GPU is written in.");
        return 2;
    }
}
