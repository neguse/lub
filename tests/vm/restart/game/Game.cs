// App.Restart: one more frame that knows it is the last one, and then Init with a new game. What is declared under a key stays.
using Lub;

class Game : IGame
{
    static int statics = 0;
    int frames = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        if (frames != 0 || statics != 0) Fail($"Init after {frames} frames, the static is {statics}");
    }

    public void Frame(float dt)
    {
        frames += 1;
        statics += 1;
        var isSecond = Io.LoadText("first").Status == IoStatus.Ready;
        if (App.Quitting() != (frames == 4)) Fail($"frame {frames} is {(App.Quitting() ? "" : "not ")}the last one");
        if (frames == 1 && isSecond && Gfx.KeepBuffer("kept", 1) == null) Fail("the buffer is gone");
        if (!isSecond) _ = Gfx.UseBuffer<float>("kept", [1.0f, 2.0f, 3.0f], 1);
        if (frames == 3 && isSecond)
        {
            if (!failed) Console.WriteLine("PASS");
            App.Quit(failed ? 1 : 0);
        }
        else if (frames == 3)
        {
            App.Restart(App.Self);
        }
        if (frames == 4 && !isSecond) _ = Io.SaveText("first", "over");
        if (frames == 3 && failed) App.Quit(1);
        if (frames > 5) Fail("no restart came");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    void Fail(string message)
    {
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
