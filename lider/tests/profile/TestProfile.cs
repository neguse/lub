// Per-line cost (Lider.Costs, LoadProfile). The values counted by lub's Sys.ProfileLines are kept per line, per frame.
//   - Normally only 1 frame in 30 is counted, and the average over 4 samples is shown
//   - The line of the game (game/Game.cs) that repeats additions gets a time, the line that creates an array every frame and stores it in a static gets allocations and carry-over (the field that holds it is Game.keep), and the pass to MainTex started on line 18 appears with target main, 2 draws, and the GPU time (run with vulkan)
// Frames are counted from when the game starts running.
using Lub;
using LiderCore;

class TestProfile : IGame
{
    // Lines of game/Game.cs
    const int WorkLine = 17;
    const int KeepLine = 18;
    const int PassLine = 20;

    LiderTest lider = new LiderTest { };
    int frames = 0;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        // Wait for the game build
        if (lider.GameFrames() == 0)
            return;
        frames++;
        LineCost? workOrNull = null;
        LineCost? allocOrNull = null;
        PassCost? pass = null;
        foreach (var p in lider.Costs().Passes)
            if (p.Path.EndsWith("Game.cs") && p.Line == PassLine && p.Name == "main" && p.Draws == 2 && p.Gpu > 0)
                pass = p;
        foreach (var c in lider.Costs().Lines)
        {
            if (c.Path.EndsWith("Game.cs") && c.Line == WorkLine)
                workOrNull = c;
            if (c.Path.EndsWith("Game.cs") && c.Line == KeepLine)
                allocOrNull = c;
        }
        if (workOrNull is { } work && work.Ms > 0 && allocOrNull is { } alloc && alloc.Bytes >= 4000 && alloc.Carry >= 1 && alloc.Holder == "Game.keep" && pass != null)
        {
            Test.Pass();
        }
        else if (frames > 400)
        {
            Test.Check(false, $"no time on line {WorkLine}, no allocation and kept object on line {KeepLine}, or no timed pass begun at line {PassLine} ({lider.Costs().Lines.Count} lines{(allocOrNull is { } a ? $", line {KeepLine} kept {a.Carry} in '{a.Holder}'" : "")}, {lider.Costs().Passes.Count} passes)");
        }
    }
}
