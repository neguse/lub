// Tab names in the title bar are drawn even for tabs toward the right of the bar.
// Opens 4 files, shows the first tab, reads back the title texture, and checks that every tab name area has text pixels
// (the background of tabs not shown is transparent, so the pixels are 0 if the name is not drawn).
using Lub;
using LiderCore;

class TestTabLabels : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    Window? window = null;
    bool asked = false;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed)
            return;
        Test.Check(frames < 600, "the readback did not arrive");
        var w = lider.Work();
        var target = Options.TestFile;
        if (frames == 1)
        {
            w.FocusOn(target);
            w.FocusOn(target.Replace("Target.cs", "SecondLongName.cs"));
            w.FocusOn(target.Replace("Target.cs", "ThirdLongName.cs"));
            w.FocusOn(target.Replace("Target.cs", "FourthLongName.cs"));
            window = lider.FocusWindow();
            lider.ShowTab(lider.FocusWindow(), 0);
            return;
        }
        // Wait until the glyph atlas is complete and the title is redrawn
        if (frames < 20)
            return;
        var panel = lider.TitleOf(window ?? throw new Exception("no window"));
        var labels = panel.Tabs;
        Test.Check(labels.Count == 4 && panel.Tab == 0, $"the title has {labels.Join("|")} at tab {panel.Tab}");
        if (Test.Failed)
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
            Test.Check(ink > 0, $"tab {i} ({panel.Tabs[i]} at x {panel.TabX(i)}) has no letters");
        }
        Test.Pass();
    }
}
