// Not TinyC#. `run <name> [times]` runs the program of the namespace of that name like host.c does, says the same of a bug and ends the same way.
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

static class Host
{
    static int Main(string[] arguments)
    {
        System.Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var types = System.Array.FindAll(typeof(Host).Assembly.GetTypes(), type => type.Namespace == arguments[0]);
        System.Action? run = null;
        if (!Runs(() => TinyInside.Statics.Make(types)) || !Runs(() => run = MainOf(types) ?? GameOf(types))) return 3;
        var end = 0;
        for (var times = arguments.Length > 1 ? int.Parse(arguments[1]) : 1; times > 0; times--)
            if (!Runs(run!)) end = 3;
        return end;
    }

    static bool Runs(System.Action part)
    {
        try
        {
            part();
            return true;
        }
        catch (System.Exception stop)
        {
            System.Console.Out.Flush();
            System.Console.Error.WriteLine($"stopped: {TextOf(stop)}");
            System.Console.Error.WriteLine($"  at {PlaceOf(stop)}");
            return false;
        }
    }

    static System.Action? MainOf(System.Type[] types) => System.Array.Find(types, type => type.Name == "Program")
        ?.GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.CreateDelegate<System.Action>();

    static System.Action GameOf(System.Type[] types)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = System.Array.Find(types, type => type.IsAssignableTo(typeof(Lub.IGame)))!;
        var game = (Lub.IGame)System.Activator.CreateInstance(type, Any | BindingFlags.DoNotWrapExceptions, null, null, null)!;
        game.Init();
        return () => game.Frame(0.125f);
    }

    // .NET has words of its own for what the processor stops.
    static string TextOf(System.Exception stop) => stop switch
    {
        System.DivideByZeroException => "divided by zero",
        System.OverflowException => "the lowest number divided by -1",
        _ => stop.Message,
    };

    // The innermost line of TinyC#. What stands in a folder dotnet does the work of C. Only the text of the trace has the lines of a static's initial value.
    static string PlaceOf(System.Exception stop)
    {
        foreach (Match line in Regex.Matches(stop.StackTrace ?? "", @" in (.*):line (\d+)"))
            if (Path.GetFileName(Path.GetDirectoryName(line.Groups[1].Value)) != "dotnet") return $"{Path.GetFileName(line.Groups[1].Value)}:{line.Groups[2].Value}";
        return "nowhere";
    }
}
