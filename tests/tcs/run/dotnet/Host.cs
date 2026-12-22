// Not TinyC#. `run <name> [times]` runs the program of the namespace of that name like host.c does, says the same of a bug and ends the same way.
static class Host
{
    static int Main(string[] arguments)
    {
        System.Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var run = MainOf(arguments[0]) ?? GameOf(arguments[0]);
        var end = 0;
        for (var times = arguments.Length > 1 ? int.Parse(arguments[1]) : 1; times > 0; times--)
        {
            try
            {
                run();
            }
            catch (System.Exception stop)
            {
                System.Console.Out.Flush();
                System.Console.Error.WriteLine($"stopped: {TextOf(stop)}");
                System.Console.Error.WriteLine($"  at {PlaceOf(stop)}");
                end = 3;
            }
        }
        return end;
    }

    static System.Action? MainOf(string name) => typeof(Host).Assembly.GetType($"{name}.Program")
        ?.GetMethod("Main", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.CreateDelegate<System.Action>();

    static System.Action GameOf(string name)
    {
        var game = (Toy.IGame)System.Activator.CreateInstance(System.Array.Find(typeof(Host).Assembly.GetTypes(), type => type.Namespace == name && type.IsAssignableTo(typeof(Toy.IGame)))!)!;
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

    // The innermost line of TinyC#. What stands in a folder dotnet does the work of C.
    static string PlaceOf(System.Exception stop)
    {
        foreach (var frame in new System.Diagnostics.StackTrace(stop, true).GetFrames())
            if (frame.GetFileName() is { } file && System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file)) != "dotnet") return $"{System.IO.Path.GetFileName(file)}:{frame.GetFileLineNumber()}";
        return "nowhere";
    }
}
