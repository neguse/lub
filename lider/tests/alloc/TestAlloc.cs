// lider's drawing and search, called every frame, do not allocate (checked with the per-line allocations of Sys.ProfileLines).
//   - Search.Refresh makes no text of a file that has not changed. All the sources of a game are megabytes
//   - Search.Find allocates nothing, even for a name that matches no declaration
//   - MonoText.Draw does not create a string per character, even when the density is not 1 (only for characters seen for the first time)
// Per-line load is attached only to apps opened from a .csproj with App.Use, so this entry does not run lider; it opens an app that calls lider's search and drawing (probe/TestAllocProbe.cs) and counts.
// The opened app also counts lider source lines, so allocations inside lider are attributed to lider lines, and allocations inside lub's cs-lib to the calling line.
// Checks that there are no allocations on the calling lines (RefreshLine, FindLine, DrawLine) or on any lider line, and that there are allocations on the line that creates an array (ControlLine).
// Frames are counted from when the opened app starts running.
// Line numbers are positions in TestAllocProbe.cs, so if lines are added there, update these numbers.
using Lub;
using LiderCore;

class TestAlloc : IGame
{
    const int RefreshLine = 31;
    const int ControlLine = 32;
    const int FindLine = 33;
    const int DrawLine = 37;
    int frames = 0;
    bool done = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (done)
            return;
        var target = Gfx.UseTextureEmpty("test_alloc_target", 320, 180, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var probe = App.Use("test_alloc_probe", $"{(Options.Root != "" ? Options.Root : ".")}/probe/TestAllocProbe.csproj", "");
        var ok = App.Step(probe, target, dt, new StepInput { });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        // Step is false while waiting for the build
        if (!ok)
            return;
        frames++;
        if (frames == 3)
            Sys.ProfileLines(probe, true);
        if (frames < 8)
            return;
        var refresh = 0;
        var control = 0;
        var find = 0;
        var draw = 0;
        var inside = "";
        foreach (var p in Sys.TakeProfile(probe))
        {
            // lider source lines
            if (!p.Site.Contains("TestAllocProbe.cs:") && p.Allocs > 0)
                inside = $"{inside} {p.Allocs} at {p.Site}";
            if (p.Site.EndsWith($"TestAllocProbe.cs:{RefreshLine}"))
                refresh = p.Allocs;
            if (p.Site.EndsWith($"TestAllocProbe.cs:{ControlLine}"))
                control = p.Allocs;
            if (p.Site.EndsWith($"TestAllocProbe.cs:{FindLine}"))
                find = p.Allocs;
            if (p.Site.EndsWith($"TestAllocProbe.cs:{DrawLine}"))
                draw = p.Allocs;
        }
        Sys.ProfileLines(probe, false);
        var scanned = LiderTest.TextIn(Sys.Inspect(probe, "game(TestAllocProbe)", 0, 100), "Scanned") == "true";
        done = true;
        Test.Check(control != 0 && refresh == 0 && find == 0 && draw == 0 && inside == "" && scanned,
            $"allocations over 4 frames: control {control}, Search.Refresh {refresh}, Search.Find {find}, MonoText.Draw {draw}, inside lider{(inside == "" ? " 0" : inside)}{(scanned ? "" : " (no declarations scanned)")}");
        Test.Pass();
    }
}
