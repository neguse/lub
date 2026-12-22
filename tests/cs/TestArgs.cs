// App.Args: what follows "--" on the command line, which lub passes on without reading it.
// Prints them, each in brackets, on one line: the runtime tests run this without "--" (no arguments),
// and backend.app-args.* gives some, an option of lub among them, and reads the line.
using Lub;

class TestArgs : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var line = "args:";
        foreach (var a in App.Args())
            line = $"{line} [{a}]";
        Console.WriteLine(line);
        Check.Pass();
    }
}
