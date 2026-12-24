// Shift+F5 recreates the game from the start (passes the opened game to lub's App.Restart).
// Recreating resets the game's statics to their initial values. lider is not recreated, so the open windows remain.
using Lub;
using LiderCore;

class TestRestart : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int before = 0;
    bool pressed = false;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        // Wait for the game build
        if (lider.GameFrames() == 0)
            return;
        frames++;
        var w = lider.Work();
        if (frames == 1)
            w.FocusOn($"{Options.Root}/TestRestart.cs");
        if (!pressed && Count() >= 30)
        {
            before = Count();
            pressed = true;
            lider.Press(Key.F5, KeyMods.Shift);
            return;
        }
        if (pressed && Count() >= 0 && Count() < before)
        {
            Test.Check(w.Windows().Count == 1, $"the restart closed lider's window: {w.Windows().Count} windows");
            Test.Pass();
        }
        Test.Check(frames < 600, $"Shift+F5 did not restart the game: count {Count()} after {before}");
    }

    int Count() => lider.NumberOf(LiderTest.Game, "Count");
}
