// Compiles a small game with the tcs inside lub (Tcs.ref.cs, TcsSession) and applies it to the app opened with App.Use.
//   - Opening writes the module, and the opened app runs
//   - Changing the text writes a batch, which is applied without recreating the app (the module of the applied version is also written, but that does not recreate the app)
//   - Text that does not compile is an error, returns diagnostics, and writes nothing
//   - Removing a static initializer is a restart, and the app is recreated
//   - A session with another name is compiled separately
//   - Adding a file and replacing text are compiled in one go, and removing a file is a restart (because types disappear)
using Lub;
using LiderCore;

class TestTcs : IGame
{
    const string Body = "Count += Step;";
    const string Source = """
        public static class Tiny
        {
            public static int Step = 1;
            public static int Count;

            public static void OnFrame(float dt)
            {
                Count += Step;
            }
        }

        """;
    string dir = "";
    TcsSession a = new TcsSession { Name = "a" };
    TcsSession b = new TcsSession { Name = "b" };
    bool opened = false;
    int stage = 0;
    int frames = 0;
    int before = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
        dir = $"{Options.Root}/.lub";
    }

    string ModuleOf(string name)
    {
        return $"{dir}/{name}/Tiny.tcsb";
    }

    string BatchOf(string name)
    {
        return $"{dir}/{name}/Tiny.batch";
    }

    void Open(TcsSession s)
    {
        s.Open("Tiny", ModuleOf(s.Name), BatchOf(s.Name), [], [], [],
            ["Tiny.cs"], [Source]);
    }

    public void Frame(float dt)
    {
        var target = Gfx.UseTextureEmpty("tiny_target", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        AppRef? appOrNull = null;
        if (opened)
        {
            var a = App.Use("tiny", ModuleOf("a"), "");
            appOrNull = a;
            _ = App.Step(a, target, dt, new StepInput { });
        }
        frames++;
        if (frames > 600)
            Fail($"stopped at stage {stage}");
        if (stage == 0)
        {
            Open(a);
            var r = One(a, "module");
            if (r == null)
                return;
            Check(Disk.Stat(ModuleOf("a")) != null, "the module was not written");
            opened = true;
            stage = 1;
        }
        else if (stage == 1 && appOrNull is { } appNow && Count(appNow) >= 10)
        {
            a.UpdateFile("Tiny.cs", Source.Replace(Body, "Count += Step * 100;"));
            if (One(a, "batch") == null)
                return;
            Check(Disk.Stat(BatchOf("a")) != null, "the batch was not written");
            before = Count(appNow);
            stage = 2;
            frames = 0;
        }
        else if (stage == 2 && appOrNull is { } app && frames == 3)
        {
            var status = App.Status(app);
            Check(status.Reloads == 1 && status.Restarts == 0, $"the batch was not applied in place: reloads {status.Reloads}, restarts {status.Restarts}");
            Check(Disk.Stat(BatchOf("a")) == null, "the batch was not consumed");
            Check(Count(app) >= before + 100, $"the edit is not running: count {Count(app)} after {before}");
            a.UpdateFile("Tiny.cs", Source.Replace(Body, "Count += ;"));
            var rOrNull = One(a, "error");
            if (rOrNull is not { } r)
                return;
            Check(r.Errors.Count > 0 && r.Revision == 2, $"a broken edit should report errors and keep revision 2: {r.Errors.Count} errors, revision {r.Revision}");
            Check(Disk.Stat(BatchOf("a")) == null, "a broken edit wrote a batch");
            a.UpdateFile("Tiny.cs", Source.Replace("Step = 1;", "Step;"));
            rOrNull = One(a, "restart");
            if (rOrNull is not { } rNow)
                return;
            Check(rNow.Reasons.Count > 0, "a restart should say why");
            before = Count(app);
            stage = 3;
            frames = 0;
        }
        else if (stage == 3 && appOrNull is { } a2 && frames == 3)
        {
            var status = App.Status(a2);
            Check(status.Restarts == 1 && Count(a2) < before, $"the restart did not start the game again: restarts {status.Restarts}, count {Count(a2)} after {before}");
            Open(b);
            if (One(b, "module") == null)
                return;
            a.Update([], ["Tiny.cs", "Extra.cs"],
                [Source.Replace(Body, "Count += Step * 1000;"), "public static class Extra\n{\n    public static int X;\n}\n"]);
            var rOrNull = One(a, "batch");
            if (rOrNull is not { } r)
                return;
            Check(r.Revision == 4, $"the other session changed this one, or one update compiled twice: revision {r.Revision}");
            a.Update(["Extra.cs"], [], []);
            rOrNull = One(a, "restart");
            if (rOrNull is not { } rNow)
                return;
            Check(rNow.Revision == 5, $"removing a file should compile once: revision {rNow.Revision}");
            Console.WriteLine("PASS");
            App.Quit(0);
            stage = 4;
        }
    }

    // Current value of the game's Count (-1 if it cannot be read)
    static int Count(AppRef app)
    {
        foreach (var n in Sys.Inspect(app, "Tiny", 0, 100))
            if (n.Name == "Count" && n.Text.ToIntOrNull() is { } count)
                return count;
        return -1;
    }

    // Receive exactly one result, and stop if it is not kind
    static TcsResult? One(TcsSession s, string kind)
    {
        var got = s.Take();
        if (got.Count != 1 || got[0].Kind != kind)
        {
            Fail($"session {s.Name}: want one {kind}, got {got.Count}{(got.Count > 0 ? $" ({got[0].Kind} {got[0].Errors.Join(" | ")})" : "")}");
            return null;
        }
        return got[0];
    }

    static void Check(bool ok, string message)
    {
        if (!ok)
            Fail(message);
    }

    static void Fail(string message)
    {
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
