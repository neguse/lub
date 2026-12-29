// App.Restart of an app that ended by itself (App.Quit), or is about to. Its last frame is over then, so the next Step runs Init and the first frame of the new game, and leaves no frame without a picture.
// Only the opener's App.Restart brings such an app back: not App.Step, App.Save and App.Load, and not a restart that the game asked for together with its end.
// TestAppRestartChild is asked by the mouse for what it does. It draws what frame it is in, and the opener reads that back.
using Lub;

static class TestAppRestartAsk
{
    public const int Nothing = 0;
    public const int Quit = 1;
    public const int Restart = 2;
    public const int RestartAndQuit = 3;
    public const int QuitInInit = 4;
}

class TestAppRestartChild : IGame
{
    public const int Code = 3;
    static int frame = 0;

    static int Asked() => (int)Input.MousePos().X;

    public void Init()
    {
        if (Asked() == TestAppRestartAsk.QuitInInit) App.Quit(Code);
    }

    public void Frame(float dt)
    {
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(frame * 16 / 255.0f, App.JustLoaded() ? 1 : 0, App.Quitting() ? 1 : 0) });
        Gfx.EndPass();
        if (Asked() == TestAppRestartAsk.Restart || Asked() == TestAppRestartAsk.RestartAndQuit) App.Restart(App.Self);
        if (Asked() == TestAppRestartAsk.Quit || Asked() == TestAppRestartAsk.RestartAndQuit) App.Quit(Code);
    }
}

// Before is what the opener does with the app before the Step, and Ask what the app does in it. Shown is the frame in the picture after it, which is the one of the Step if it Runs.
// Then the app has ended or not, and has started over Restarts times.
record struct TestAppRestartStep(string Before, int Ask, bool Runs, int Shown, bool First, bool Last, bool Ended, int Restarts);

class TestAppRestart : IGame
{
    static readonly List<TestAppRestartStep> steps =
    [
        new TestAppRestartStep("", TestAppRestartAsk.Quit, true, 1, true, false, false, 0),
        new TestAppRestartStep("", TestAppRestartAsk.Nothing, true, 2, false, true, true, 0),
        new TestAppRestartStep("", TestAppRestartAsk.Nothing, false, 2, false, true, true, 0),
        new TestAppRestartStep("save", TestAppRestartAsk.Nothing, false, 2, false, true, true, 0),
        new TestAppRestartStep("load", TestAppRestartAsk.Nothing, false, 2, false, true, true, 0),
        new TestAppRestartStep("restart", TestAppRestartAsk.Nothing, true, 1, true, false, false, 1),
        // The opener asks between App.Quit and the last frame, in which the game calls App.Quit again
        new TestAppRestartStep("", TestAppRestartAsk.Quit, true, 2, false, false, false, 1),
        new TestAppRestartStep("restart", TestAppRestartAsk.Quit, true, 3, false, true, false, 2),
        new TestAppRestartStep("", TestAppRestartAsk.Nothing, true, 1, true, false, false, 2),
        // Of what the game asks for itself, the end wins, as in a game that nobody opened
        new TestAppRestartStep("", TestAppRestartAsk.RestartAndQuit, true, 2, false, false, false, 2),
        new TestAppRestartStep("", TestAppRestartAsk.RestartAndQuit, true, 3, false, true, true, 2),
        new TestAppRestartStep("", TestAppRestartAsk.Nothing, false, 3, false, true, true, 2),
        new TestAppRestartStep("restart", TestAppRestartAsk.Restart, true, 1, true, false, false, 3),
        new TestAppRestartStep("", TestAppRestartAsk.Quit, true, 2, false, true, true, 3),
        new TestAppRestartStep("restart", TestAppRestartAsk.QuitInInit, true, 1, true, true, true, 4),
        new TestAppRestartStep("restart", TestAppRestartAsk.Nothing, true, 1, true, false, false, 5),
        new TestAppRestartStep("", TestAppRestartAsk.Nothing, true, 2, false, false, false, 5),
    ];

    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var target = Gfx.UseTextureEmpty("target", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var app = App.Use("app", "all.tcsb", "TestAppRestartChild");
        if (frame < steps.Count)
        {
            var step = steps[frame];
            if (step.Before == "restart") App.Restart(app);
            var error = step.Before == "save" ? App.Save(app, 0) : step.Before == "load" ? App.Load(app, 0) : null;
            Check.That(error == null, $"step {frame}: {step.Before}: {error ?? ""}");
            var runs = App.Step(app, target, dt, new StepInput { MouseAt = new Vec2(step.Ask, 0) });
            Check.That(runs == step.Runs, $"step {frame}: Step gave {runs}");
            var status = App.Status(app);
            var code = status.ExitCode ?? -1;
            Check.That(status.Running == !step.Ended && code == (step.Ended ? TestAppRestartChild.Code : -1), $"step {frame}: running {status.Running}, the exit code is {code}");
            Check.That(status.Restarts == step.Restarts, $"step {frame}: {status.Restarts} restarts, want {step.Restarts}");
            Gfx.RequestRead("app_restart", target, frame);
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        if (Gfx.TakeRead("app_restart") is { } read)
        {
            var step = steps[read.Id];
            Near(read, 0, step.Shown * 16, "the number of the frame");
            Near(read, 1, step.First ? 255 : 0, "App.JustLoaded");
            Near(read, 2, step.Last ? 255 : 0, "App.Quitting");
        }
        frame++;
        if (frame == steps.Count + 2) Check.Pass();
    }

    static void Near(TextureRead read, int channel, int want, string what)
    {
        var got = read.Pixels.At(channel);
        Check.That(Math.Abs(got - want) <= 1, $"step {read.Id}: {what} in the picture is {got}, want {want}");
    }
}
