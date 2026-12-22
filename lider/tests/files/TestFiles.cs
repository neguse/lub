// Checks the list of files lider searches.
//   - An added .cs appears in the list searched again while lider is shown
using Lub;
using LiderCore;

class TestFiles : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    float waited = 0;
    string added = "";
    bool failed = false;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work;
        var root = Options.Root;
        Check(w != null && root != "", "--root or the workspace is missing");
        if (failed)
            return;
        if (frames == 1)
        {
            added = $"{root}/added/Added.cs";
            var wNow = w ?? throw new Exception("no w");
            Check(!wNow.Files.Contains(added), $"the workspace lists {added} before it is saved");
            _ = Io.SaveText(added, "public static class Added\n{\n}\n");
            return;
        }
        waited += dt;
        var wNow2 = w ?? throw new Exception("no w");
        if (!wNow2.Files.Contains(added))
        {
            Check(waited < 10, $"the workspace did not list {added} in 10 seconds");
            return;
        }
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // Report only the first failure and exit
    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
