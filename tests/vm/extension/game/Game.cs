// C of the game: Ext.ref.cs declares it, and lub finds it in the library beside that file. Values go both ways, and C stops the game as a bug does.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        frame += 1;
        if (frame == 1)
        {
            Expect("Add", $"{Ext.Add(2, 3)}", "5");
            Expect("Greet", $"{Ext.Greet("vm") ?? "null"} {Ext.Greet("") ?? "null"}", "hello vm null");
            Expect("Pairs", Ext.Pairs(3).Select(pair => $"{pair.Id} {pair.Name}").Join(", "), "0 even, 1 odd, 2 even");
            Expect("RealPath", Ext.RealPath("data/x.png"), Io.RealPath("data/x.png") ?? "none");
            Expect("RealPath of what is inside of lub", Ext.RealPath("cs-lib/Lub.ref.cs"), "nowhere");
            _ = Ext.Pairs(-1); // the frame ends here
        }
        Expect("the error", App.TakeError() ?? "none", "Ext.Pairs: there is no list of -1\n  at Game.Frame (Game.cs:25)");
        if (!failed) Console.WriteLine("PASS");
        App.Quit(failed ? 1 : 0);
    }

    void Expect(string what, string got, string want)
    {
        if (got == want) return;
        Console.WriteLine($"FAIL {what}: {got}, not {want}");
        failed = true;
    }
}
