// Checks that lider can pause the game, step back and forward 1 frame at a time, and continue from there.
// The game (game/Game.cs) increments a count by 1 every frame. The count is read through the same path lider uses to look at the game (GameVersion.Inspect).
// While paused, the game is recreated from the state of the paused frame, so the count stays at the value of the paused frame.
// Keys are fed to Lider.TakeEvent, the same as events that come from lub, and the following are also checked.
//   - Even if F5 is held down and repeated KeyDowns arrive, it pauses only once
//   - While paused, the space cools down (Effects.Cold rises above 0)
//   - F6 goes back and F7 goes forward. Pressing F6 at the oldest frame does not move
//   - Pressing F7 at the newest frame runs the game for 1 frame, adds it to the recorded frames, and pauses there
//   - F5 while lider is hidden, and F5 when nothing is recorded, do not pause
//   - No memory for the recorded frames (--rewind 0) turns recording off
// Checks run after lider advances the game (after Lider.Frame). Frames are counted from when the game starts running.
using Lub;
using LiderCore;

class TestRewind : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int at = 0;
    int kept = 0;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        // Wait for the game build
        if (lider.GameFrames() == 0 || Test.Failed)
            return;
        Step();
    }

    int Count() => lider.NumberOf(LiderTest.Game, "Count");

    void Step()
    {
        frames++;
        var fail = "";
        if (frames == 20)
        {
            at = Count();
            lider.KeyDown(Key.F5);
            lider.KeyDown(Key.F5);
            lider.KeyUp(Key.F5);
        }
        else if (frames == 22)
        {
            if (Count() != at || lider.FramesBack() != 0)
                fail = $"paused: count {Count()} at {lider.FramesBack()}, want {at} at 0";
            kept = lider.KeptFrames();
            lider.Press(Key.F7);
        }
        else if (frames == 24)
        {
            if (Count() != at + 1 || lider.FramesBack() != 0 || lider.KeptFrames() != kept + 1)
                fail = $"F7 on the newest frame: count {Count()} at {lider.FramesBack()} of {lider.KeptFrames()}, want {at + 1} at 0 of {kept + 1}";
            at = Count();
            lider.Press(Key.F6);
        }
        else if (frames == 26)
        {
            if (lider.Cold() <= 0)
                fail = "the space did not cool while paused";
            // While paused, the band of recorded frames appears at the bottom edge of the game view
            var sh = Gfx.Size().Height;
            var band = lider.TimelineViewport();
            if (fail == "" && (band.Z <= band.X || band.W > sh || band.Y < sh - 40))
                fail = $"the timeline is not at the bottom of the game: {band.X},{band.Y} - {band.Z},{band.W}";
            if (fail == "" && (Count() != at - 1 || lider.FramesBack() != 1))
                fail = $"one back: count {Count()} at {lider.FramesBack()}, want {at - 1} at 1";
            lider.Press(Key.F7);
        }
        else if (frames == 28)
        {
            if (Count() != at || lider.FramesBack() != 0)
                fail = $"forward again: count {Count()} at {lider.FramesBack()}, want {at} at 0";
            lider.Press(Key.F5);
        }
        else if (frames == 30)
        {
            if (lider.FramesBack() != -1 || Count() != at + 1)
                fail = $"resumed: count {Count()} at {lider.FramesBack()}, want {at + 1} at -1";
            if (fail == "" && lider.TimelineViewport().Z != 0)
                fail = "the timeline stayed after resuming";
            lider.FocusGame();
            lider.Press(Key.F5);
            if (fail == "" && lider.FramesBack() != -1)
                fail = "F5 while lider was hidden paused the game";
            lider.FocusCode();
            lider.Press(Key.F5);
            at = Count();
            for (var i = 0; i < lider.KeptFrames() + 2; i++)
                lider.Press(Key.F6);
            if (fail == "" && lider.FramesBack() != lider.KeptFrames() - 1)
                fail = $"F6 past the oldest frame moved to {lider.FramesBack()}, want {lider.KeptFrames() - 1}";
        }
        else if (frames == 32)
        {
            if (Count() != at - lider.FramesBack())
                fail = $"oldest: count {Count()}, want {at - lider.FramesBack()}";
            lider.KeepFramesIn(0);
            if (fail == "" && lider.KeptFrames() != 0)
                fail = $"--rewind 0 kept {lider.KeptFrames()} frames";
            lider.Press(Key.F5);
            if (fail == "" && lider.FramesBack() != -1)
                fail = $"F5 with no frames paused at {lider.FramesBack()}";
        }
        Test.Check(fail == "", fail);
        if (frames == 32)
            Test.Pass();
    }
}
