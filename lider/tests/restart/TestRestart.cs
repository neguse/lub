// Shift+F5 recreates the game from the start (passes the opened game to lub's App.Restart).
// Recreating resets the game's statics to their initial values. lider is not recreated, so the open windows remain.
using Lub;
using LiderCore;

class TestRestart : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    int before = 0;
    bool pressed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
        lider.Init();
    }

    public void Frame(float dt)
    {
        lider.Frame(dt);
        // Wait for the game build
        if (GameApp.Frames == 0)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        if (frames == 1)
            w.FocusOn($"{Options.Root}/TestRestart.cs");
        if (!pressed && Count() >= 30)
        {
            before = Count();
            pressed = true;
            lider.OnEvent(new KeyDownEvent(Keys.F5, Keys.ModShift, 0, 0));
            lider.OnEvent(new KeyUpEvent(Keys.F5, 0, 0, 0));
            return;
        }
        if (pressed && Count() >= 0 && Count() < before)
        {
            if (w.Windows().Count != 1)
            {
                Console.WriteLine($"FAIL the restart closed lider's window: {w.Windows().Count} windows");
                App.Quit(1);
                return;
            }
            Console.WriteLine("PASS");
            App.Quit(0);
        }
        if (frames == 600)
        {
            Console.WriteLine($"FAIL Shift+F5 did not restart the game: count {Count()} after {before}");
            App.Quit(1);
        }
    }

    // Current value of the game's Count (-1 if it cannot be read)
    static int Count()
    {
        foreach (var n in GameApp.Inspect("Game", 0, 100))
            if (n.Name == "Count" && n.Text.ToIntOrNull() is { } count)
                return count;
        return -1;
    }
}
