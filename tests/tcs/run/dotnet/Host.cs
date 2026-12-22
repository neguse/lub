// Not TinyC#. `run <name> [times]` runs the Main of the namespace of that name like host.c does, says the same of a bug and ends the same way.
static class Host
{
    static int Main(string[] arguments)
    {
        var main = typeof(Host).Assembly.GetType($"{arguments[0]}.Program", true)!
            .GetMethod("Main", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<System.Action>();
        var end = 0;
        for (var times = arguments.Length > 1 ? int.Parse(arguments[1]) : 1; times > 0; times--)
        {
            try
            {
                main();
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

    // .NET has words of its own for what the processor stops.
    static string TextOf(System.Exception stop) => stop switch
    {
        System.DivideByZeroException => "divided by zero",
        System.OverflowException => "the lowest number divided by -1",
        _ => stop.Message,
    };

    // The innermost line of TinyC#. What stands in the folder dotnet does the work of C.
    static string PlaceOf(System.Exception stop)
    {
        foreach (var frame in new System.Diagnostics.StackTrace(stop, true).GetFrames())
            if (frame.GetFileName() is { } file && !file.Contains("/tcs-system/dotnet/")) return $"{System.IO.Path.GetFileName(file)}:{frame.GetFileLineNumber()}";
        return "nowhere";
    }
}
