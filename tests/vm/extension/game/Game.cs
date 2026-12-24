// C and C++ of the game: Ext.ref.cs and Cpp.ref.cs declare it, and lub finds it in the library beside that file. Values go both ways, and C stops the game as a bug does.
// Then the game writes the declaration of more C and calls it: the program that runs has not got that C, so lub compiles the whole project again and says why (../expect.txt), and the state stays.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;
    int before = 0;

    static int Twice(int x) => x;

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
            Expect("Cpp.Sum", $"{Cpp.Sum([1, 2, 4])}", "7");
            Expect("Cpp.Upper", Cpp.Upper("vm"), "VM");
            _ = Ext.Pairs(-1); // the frame ends here
        }
        if (frame == 2)
        {
            Expect("the error", App.TakeError() ?? "none", "Ext.Pairs: there is no list of -1\n  at Game.Frame (Game.cs:31)");
            before = Twice(4);
            Save("More.ref.cs", "static partial class More { public static partial int Twice(int x); }\n");
            Save("Game.cs", (Io.LoadText("Game.cs").Text ?? "").Replace("Twice(int x) =>", "Twice(int x) => More.Twice(x) + 0 *"));
        }
        if (!App.JustLoaded() && frame < 3000) return;
        Expect("Twice", $"{before} {Twice(4)}", "4 8");
        if (!failed) Console.WriteLine("PASS");
        App.Quit(failed ? 1 : 0);
    }

    void Save(string path, string text)
    {
        if (Io.SaveText(path, text) is { } error) Expect("the save", error, "");
    }

    void Expect(string what, string got, string want)
    {
        if (got == want) return;
        Console.WriteLine($"FAIL {what}: {got}, not {want}");
        failed = true;
    }
}
