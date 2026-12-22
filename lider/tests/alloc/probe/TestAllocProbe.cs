// The app that TestAlloc.cs opens with App.Use. Every frame, it calls lider's search and monospace text drawing on fixed lines.
// Search.Refresh, which reads declarations, allocates every time it reads a file, so it is not called after reading finishes.
// SpriteBatch allocates on the first quad after Begin, so one character is drawn before MonoText.Draw.
// TestAlloc.cs looks at the line numbers, so update it when adding lines.
using Lub;
using Lubx;
using LiderCore;

class TestAllocProbe : IGame
{
    Workspace? work = null;
    Search search = new Search { };
    SpriteBatch? sb = null;
    MonoText? mono = null;
    List<int>? keep = null;
    // Whether search has finished reading declarations (read by TestAlloc.cs)
    bool Scanned = false;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (work == null)
        {
            var workNow = Workspace.Make(".");
            work = workNow;
            search.Open(workNow);
        }
        var w = work ?? throw new Exception("no work");
        if (!Scanned)
            search.Refresh(w);
        var s = sb ?? new SpriteBatch { Key = "test_alloc_sb", LogicalW = 320, LogicalH = 180 };
        sb = s;
        var m = mono ?? MonoText.Make("test_alloc_mono", "data/UDEVGothic-Regular.ttf", 15, 2);
        mono = m;
        keep = Lists.Repeat(0, 8);
        _ = search.Find("NoSuchDeclaration");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        s.Begin();
        _ = m.Glyphs.DrawGlyph(s, 'x', 0, 0);
        m.Draw(s, "abcdef", 0, 20, new Color(1, 1, 1));
        m.Draw(s, "fedcba", 0, 40, new Color(1, 1, 1));
        s.Flush();
        Gfx.EndPass();
        Scanned = search.Find("TestAllocProbe") != null;
    }
}
