// Saves its own source while it runs. The code changes and the state stays, also when the saved text does not build.
// lub writes a line for each save (../expect.txt). The texts that are searched for are taken apart, so that each of them is in this file once.
using Lub;

class Tree
{
    public int Hp = 40;
}

class Game : IGame
{
    static readonly Color background = new Color(0.25f, 0, 0, 1);

    int frame = 0;
    bool failed = false;
    int counted = 0;
    int reloads = 0;
    int saved = 0; // the reloads when the last text was saved
    float savedAt = 0;
    Tree planted = new Tree { };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    int Step() => 1;

    public void Frame(float dt)
    {
        // An error is told once nothing else has changed for a while
        if (frame != 20 || Sys.Seconds() > savedAt + 0.5f) frame += 1;
        counted += Step();
        if (App.Reloaded()) reloads += 1;
        switch (frame)
        {
            case 5: Save("Step() => ", "1;", "1000;"); break;
            case 10:
                Expect("the new code", counted > 5000 && counted < 7000);
                Save("Hp = ", "40;", "100;");
                break;
            case 15:
                Expect("the planted tree", planted.Hp == 40);
                Expect("a new tree", new Tree { }.Hp == 100);
                Save("Step() => ", "1000;", "oops;");
                break;
            case 21:
                Expect("the old code", counted > 15_000);
                Save("Step() => ", "oops;", "0;");
                break;
            case 25:
                Expect("the last text", Step() == 0);
                Save("= new Color(", "0.25f", "0.5f");
                break;
            case 30:
                // The code that reads the value goes on with the same state
                Expect("the new value", background.R == 0.5f);
                Expect("the tree is there yet", planted.Hp == 40 && counted > 15_000);
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
            default: break;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = background });
        Gfx.EndPass();
    }

    void Save(string before, string old, string new_)
    {
        Expect($"the reloads: {reloads}", reloads == saved);
        saved += new_ == "oops;" ? 0 : 1;
        savedAt = Sys.Seconds();
        var text = Io.LoadText("Game.cs").Text ?? "";
        Expect($"the text {before}{old}", text.Contains($"{before}{old}"));
        Expect("the save", Io.SaveText("Game.cs", text.Replace($"{before}{old}", $"{before}{new_}")) == null);
    }

    void Expect(string what, bool isSo)
    {
        if (isSo) return;
        Console.WriteLine($"FAIL {what} in frame {frame}, counted {counted}");
        failed = true;
    }
}
