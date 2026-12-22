// Per-line cost (Lider.Costs, LoadProfile). The values counted by lub's Sys.ProfileLines are kept per line, per frame.
//   - Normally only 1 frame in 30 is counted, and the average over 4 samples is shown
//   - The line of the game (game/Game.cs) that repeats additions gets a time, the line that creates an array every frame and stores it in a static gets allocations and carry-over (the field that holds it is Game.keep), and the pass to MainTex started on line 18 appears with target main, 2 draws, and the GPU time (run with vulkan)
// Frames are counted from when the game starts running.
using Lub;
using LiderCore;

class TestProfile : IGame
{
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
            if (p.Path.EndsWith("Game.cs") && p.Line == 18 && p.Name == "main" && p.Draws == 2 && p.Gpu > 0)
                pass = p;
        foreach (var c in lider.Costs().Lines)
        {
            if (c.Path.EndsWith("Game.cs") && c.Line == 13)
                workOrNull = c;
            if (c.Path.EndsWith("Game.cs") && c.Line == 14)
                allocOrNull = c;
        }
        if (workOrNull is { } work && work.Ms > 0 && allocOrNull is { } alloc && alloc.Bytes >= 4000 && alloc.Carry >= 1 && alloc.Holder == "Game.keep" && pass != null)
        {
            Test.Pass();
        }
        else if (frames > 400)
        {
            Console.WriteLine($"FAIL no time on line 13, no allocation and kept object on line 14, or no timed pass begun at line 18 ({lider.Costs().Lines.Count} lines{(allocOrNull is { } a ? $", line 14 kept {a.Carry} in '{a.Holder}'" : "")}, {lider.Costs().Passes.Count} passes)");
            App.Quit(1);
        }
    }
}
