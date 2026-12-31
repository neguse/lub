// Not TinyC#: the .NET side of src/tcs/Cli/Host.ref.cs.
namespace Machine;

static partial class Host
{
    public static partial List<string> Arguments() => List<string>.Of(System.Environment.GetCommandLineArgs()[1..]);

    public static partial List<byte>? ReadOrNull(string path)
    {
        try { return List<byte>.Of(System.IO.File.ReadAllBytes(path)); }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { return null; }
    }

    public static partial bool Write(string path, List<byte> bytes)
    {
        try { System.IO.File.WriteAllBytes(path, List<byte>.Storage(bytes)); return true; }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { return false; }
    }

    public static partial void Error(string line) => System.Console.Error.WriteLine(line);

    public static partial void Mistake(string path, int line, int column, string text) =>
        System.Console.Error.WriteLine($"{path}({line},{column}): error: {text}");

    public static partial void Place(bool onlyNames)
    {
        if (onlyNames) System.Console.WriteLine("only a name can stand there");
    }

    public static partial void Call(string name, List<string> parameters, int at, string doc, int others) =>
        System.Console.WriteLine($"in {name}({parameters.Join(", ")}): {at + 1}: {doc.Replace("\n", " ")}{(others > 0 ? $" +{others}" : "")}");

    public static partial void Name(string name, string kind, string parameters, string then, string type, string doc, bool fits, string path, int line, int column) =>
        System.Console.WriteLine($"{path}({line},{column}): {(fits ? "*" : "")}{name}{parameters}: {kind} {type}: {doc.Replace("\n", " ")}");

    public static partial void SetExitCode(int code) => System.Environment.ExitCode = code;
}
