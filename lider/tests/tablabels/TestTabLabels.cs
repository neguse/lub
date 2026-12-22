// Tab names in the title bar are drawn even for tabs toward the right of the bar.
// Opens 4 files, shows the first tab, reads back the title texture, and checks that every tab name area has text pixels
// (the background of tabs not shown is transparent, so the pixels are 0 if the name is not drawn).
using Lub;
using LiderCore;

class TestTabLabels : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;
    Window? window = null;
    bool asked = false;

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
        frames++;
        if (failed)
            return;
        Check(frames < 600, "the readback did not arrive");
        var w = Lider.Work ?? throw new Exception("no work");
        var target = Options.TestFile;
        if (frames == 1)
        {
            w.FocusOn(target);
            w.FocusOn(target.Replace("Target.cs", "SecondLongName.cs"));
            w.FocusOn(target.Replace("Target.cs", "ThirdLongName.cs"));
            w.FocusOn(target.Replace("Target.cs", "FourthLongName.cs"));
            var windowNow = w.FocusWindow ?? throw new Exception("no focus window");
            window = windowNow;
            Lider.ShowTab(windowNow, 0);
            return;
        }
        // Wait until the glyph atlas is complete and the title is redrawn
        if (frames < 20)
            return;
        var panel = Lider.TitleOf(window ?? throw new Exception("no window"));
        var labels = panel.Tabs;
        Check(labels.Count == 4 && panel.Tab == 0, $"the title has {labels.Join("|")} at tab {panel.Tab}");
        if (failed)
            return;
        if (!asked)
        {
            Read(panel, 1);
            asked = true;
            return;
        }
        Read(panel, null);
    }

    void Read(TitleView panel, int? idOrNull)
    {
        if (idOrNull is { } id) _ = Gfx.RequestRead("test_tablabels_rb", panel.Texture ?? throw new Exception("no texture"), id);
        if (Gfx.TakeRead("test_tablabels_rb") is not { } read)
            return;
        var density = read.Width / panel.PxW;
        for (var i = 1; i < panel.Tabs.Count; i++)
        {
            // About the first 3 columns of the name
            var from = (int)(panel.TabX(i) * density);
            var to = from + 32 * density;
            var ink = 0;
            for (var y = 0; y < read.Height; y++)
                for (var x = from; x < to && x < read.Width; x++)
                    if (read.Pixels.At(y * read.Stride + x * 4 + 3) > 0)
                        ink++;
            Check(ink > 0, $"tab {i} ({panel.Tabs[i]} at x {panel.TabX(i)}) has no letters");
        }
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
