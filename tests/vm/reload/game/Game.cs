// Saves its own source while it runs. The code changes and the state stays, also when the saved text does not build.
// lub writes a line for each save (../expect.txt). The texts that are searched for are taken apart, so that each of them is in this file once.
using Lub;

class Tree
{
    public int Hp = 40;
}

class Game : IGame
{
    int frame = 0;
    bool failed = false;
    int counted = 0;
    int loads = 0; // the frames that were the first with their code
    int saved = 1; // the loads when the last text was saved
    float savedAt = 0;
    Tree planted = new Tree { };
    static readonly Vec2 Start = new Vec2(1, 2);
    Vec2 at = Start;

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
        if (App.JustLoaded()) loads += 1;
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
                Save("Start = new Vec2(1, ", "2);", "5);");
                break;
            case 30:
                Expect("the new start", Start.Y == 5);
                Expect("where it is", at.Y == 2);
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
            default: break;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    void Save(string before, string old, string new_)
    {
        Expect($"the loads: {loads}", loads == saved);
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
