// Shift+F5 recreates the game from the start (passes the opened game to lub's App.Restart), while it runs and also after it has ended by itself (App.Quit).
// Recreating resets the game's values to their initial ones. lider is not recreated, so the open windows remain.
using Lub;
using LiderCore;

// When to press: the count of the game, and for how many frames of lider it has been the same
record struct Moment(int Count, int Stood);

class TestRestart : IGame
{
    // In the middle of the run, and after the last frame of the game
    static readonly List<Moment> moments = [new Moment(30, 1), new Moment(61, 10)];

    LiderTest lider = new LiderTest { };
    int frames = 0;
    int done = 0;
    int stood = 0;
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
        if (lider.GameFrames() == 0 || done == moments.Count)
            return;
        frames++;
        var w = lider.Work();
        if (frames == 1)
            w.FocusOn($"{Options.Root}/TestRestart.cs");
        var moment = moments[done];
        var count = Count();
        if (pressed && count >= 0 && count < moment.Count)
        {
            Test.Check(w.Windows().Count == 1, $"the restart closed lider's window: {w.Windows().Count} windows");
            pressed = false;
            stood = 0;
            done++;
            if (done == moments.Count)
                Test.Pass();
            return;
        }
        stood = count == moment.Count ? stood + 1 : 0;
        if (!pressed && stood == moment.Stood)
        {
            pressed = true;
            lider.Press(Key.F5, KeyMods.Shift);
        }
        Test.Check(frames < 600, $"Shift+F5 at {moment.Count} did not restart the game: count {count}");
    }

    int Count() => lider.NumberOf(LiderTest.Game, "Count");
}
