using System.Globalization;
using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>lub --control (docs/manual/11-export-and-run.md) on the template game (templates/game), as a program that checks a game drives it:
/// input that changes a frame, captures, waiting for a reload (applied and with build errors), the lines the game writes and its errors, inspect and quit.
/// The same commands run twice under --virtual (which fixes the frame time) give the same lines and the same captures, byte for byte, a game that reads the clock (Sys.Seconds) too.
/// lider under lub edit takes the same commands: keys and text open a file in lider, edit it and save it.
/// A game made with tcs c takes the same commands too, and gives the same lines and captures as the player with the VM.</summary>
public static class Control
{
    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("control.template", ["tools", "control", "process"], Template);
        yield return new Test("control.contract", ["tools", "control", "process"], Contract);
        yield return new Test("control.clock", ["tools", "control", "process"], Clock);
        yield return new Test("control.pad-tick", ["tools", "control", "process"], PadTick);
        yield return new Test("control.unread", ["tools", "control", "process"], Unread);
        yield return new Test("control.lider", ["lider", "control"], Lider);
        yield return new Test("control.tcs-c", ["tools", "control", "process"], TcsC) { Timeout = TimeSpan.FromMinutes(30) };
        yield return new Test("control.dotnet", ["tools", "control", "process"], Dotnet) { Timeout = TimeSpan.FromMinutes(30) };
    }

    // The first line of Frame in the template, behind which the tests put their own
    private const string Step = "time += dt;";

    // The frame time of the game that reads the clock: --fixed-dt wins over the one of --virtual
    private const string FixedDt = "0.02";

    /// <summary>What one run gave: every line of stdout, and the captures by name.</summary>
    private sealed record Transcript(List<string> Lines, Dictionary<string, byte[]> Captures);

    private static async Task Template(Run run)
    {
        await Prepare.Lub(run);
        var first = await Script(run, flap: true);
        var second = await Script(run, flap: true);
        run.Check(first.Lines.SequenceEqual(second.Lines), "two runs of the same commands wrote different lines:\n"
            + string.Join("\n", first.Lines) + "\n---\n" + string.Join("\n", second.Lines));
        foreach (var (name, bytes) in first.Captures)
            run.Check(bytes.AsSpan().SequenceEqual(second.Captures[name]), "two runs of the same commands captured different " + name);

        // The key is what changes the frame: without it, the same frame is another picture
        var still = await Script(run, flap: false);
        run.Check(!still.Captures["flap.png"].AsSpan().SequenceEqual(first.Captures["flap.png"]), "the frame after the key is the same without the key");
        run.Check(still.Captures["before.png"].AsSpan().SequenceEqual(first.Captures["before.png"]), "the frames before the key differ between runs");
    }

    /// <summary>One run of the commands on a fresh copy of the template, always in the same directory (the diagnostics name its files).</summary>
    private static async Task<Transcript> Script(Run run, bool flap)
    {
        var site = run.Site;
        var dir = Path.Combine(run.Temp, "game");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        CopyTree(site.Path_("templates", "game"), dir);
        var source = Path.Combine(dir, "Game.cs");
        var original = File.ReadAllText(source);

        var env = new Dictionary<string, string?>();
        var lub = run.Control(site.Lub, ["Game.csproj"], env, dir);
        try
        {
            var start = await lub.Must("""{"cmd":"run","frames":10,"capture":"before.png"}""", TimeSpan.FromMinutes(5));
            run.Check(Frame(start) == 10, "run 10 answered frame " + Frame(start));
            run.Check(Velocity(run, await lub.Must("""{"cmd":"inspect","path":"game(Game)"}""")) < 0, "the cube is not falling before the key");

            // The key goes down for the next frame: KeyPressed is true in it, and the cube flaps
            if (flap) await lub.Must("""{"cmd":"key","key":"space","down":true}""");
            var flapped = await lub.Must("""{"cmd":"run","frames":1,"capture":"flap.png"}""");
            run.Check(Frame(flapped) == 11, "run 1 answered frame " + Frame(flapped));
            var velocity = Velocity(run, await lub.Must("""{"cmd":"inspect","path":"game(Game)"}"""));
            run.Check(flap ? velocity > 0 : velocity < 0, $"the velocity after the frame is {velocity}");
            if (!flap) return await Quit(run, lub, dir);
            await lub.Must("""{"cmd":"key","key":"space","down":false}""");

            // Misuse is answered with an error, and nothing changes
            var wrong = await lub.Send("""{"cmd":"key","key":"space","down":false}""");
            run.Check(wrong["ok"]!.GetValue<bool>() == false && Frame(wrong) == 11, "releasing a key not held: " + wrong.ToJsonString());
            run.Check((await lub.Send("{\"cmd\":"))["ok"]!.GetValue<bool>() == false, "a broken line was taken");

            // A reload is applied only when the program waits for it, between frames: the next frame is the new code's, and it knows it (App.JustLoaded).
            // It stops there, and the frame after it runs as if nothing had been
            File.WriteAllText(source, original
                .Replace("ClearColor = new Color(0.05f, 0.05f, 0.15f)", "ClearColor = new Color(1, 0, 0)")
                .Replace(Step, Step + """

                            Console.WriteLine($"t={time}");
                            int zero = 0;
                            if (App.JustLoaded()) Console.WriteLine($"reloaded {1 / zero}");
                    """));
            var events = lub.Events.Count;
            var reloaded = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(reloaded["reload"]?.GetValue<string>() == "applied" && Frame(reloaded) == 11, "the reload: " + reloaded.ToJsonString());
            var after = await lub.Must("""{"cmd":"run","frames":2,"capture":"after.png"}""");
            run.Check(Frame(after) == 13, "run 2 answered frame " + Frame(after));
            var seen = lub.Events.Skip(events).Select(e => (Kind: e["event"]?.GetValue<string>(), Frame: Frame(e), In: e["in"]?.GetValue<string>(), Text: e["text"]?.GetValue<string>() ?? "")).ToList();
            run.Check(seen.Count == 3 && seen[0].Kind == "log" && seen[0].Frame == 12 && seen[0].Text.StartsWith("t=", StringComparison.Ordinal)
                && seen[1].Kind == "error" && seen[1].Frame == 12 && seen[1].In == "Frame" && seen[1].Text.Contains("Game.cs:", StringComparison.Ordinal)
                && seen[2].Kind == "log" && seen[2].Frame == 13 && seen[2].Text.StartsWith("t=", StringComparison.Ordinal),
                "the events of the two frames after the reload: " + string.Join(" ", lub.Events.Skip(events).Select(e => e.ToJsonString())));
            var corner = PngDiff.Load(Path.Combine(dir, "after.png")).Rgb(0, 0);
            run.Check(corner == (255, 0, 0), $"the frame after the reload has the old clear color {corner}");
            run.Check(PngDiff.Load(Path.Combine(dir, "before.png")).Rgb(0, 0) != (255, 0, 0), "the frame before the reload has the new clear color");

            // wait log runs frames until the game writes a line with the text
            var line = await lub.Must("""{"cmd":"wait","for":"log","text":"t=","frames":5}""");
            run.Check(Frame(line) == 14 && line["text"]!.GetValue<string>().StartsWith("t=", StringComparison.Ordinal), "wait log: " + line.ToJsonString());
            var none = await lub.Must("""{"cmd":"wait","for":"log","text":"never written","frames":3}""");
            run.Check(Frame(none) == 17 && !none.ContainsKey("text"), "wait log without the line: " + none.ToJsonString());

            // A save that does not build ends the wait with the diagnostics, and the old code keeps running
            File.WriteAllText(source, original.Replace("score++;", "score = score + ;"));
            var broken = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(broken["reload"]?.GetValue<string>() == "build_failed" && broken["errors"]?.GetValue<string>().Contains("Game.cs", StringComparison.Ordinal) == true,
                "the reload of a broken save: " + broken.ToJsonString());
            await lub.Must("""{"cmd":"text","text":"Hi!"}""");
            await lub.Must("""{"cmd":"pad","slot":0,"connected":true}""");
            await lub.Must("""{"cmd":"pad","slot":0,"axis":"LeftX","value":0.5}""");
            await lub.Must("""{"cmd":"mouse","x":640,"y":360}""");
            await lub.Must("""{"cmd":"mouse","button":1,"down":true}""");
            var still = await lub.Must("""{"cmd":"run","frames":1}""");
            run.Check(lub.Events.Last()["text"]?.GetValue<string>().StartsWith("t=", StringComparison.Ordinal) == true && Frame(still) == 18,
                "the old code did not run after the broken save");
            return await Quit(run, lub, dir);
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>lub ends with exit code 1 when it cannot write a line, as nobody reads them any more. After quit it ends as it was asked to, and nobody missed an answer but that of quit.
    /// So it does whichever way it was started: a program that .NET starts ignores SIGPIPE, and one that a shell starts does not.</summary>
    private static async Task Unread(Run run)
    {
        await Prepare.Lub(run);
        // It writes a line in every frame, also in the last
        var dir = Talking(run);
        string[][] starts = OperatingSystem.IsWindows() ? [[run.Site.Lub]] : [[run.Site.Lub], ["perl", "-e", "$SIG{PIPE} = 'DEFAULT'; exec @ARGV", run.Site.Lub]];
        foreach (var start in starts)
        {
            foreach (var (command, want) in new[] { ("""{"cmd":"run","frames":1}""", 1), ("""{"cmd":"quit"}""", 0) })
            {
                var lub = run.Drive(start[0], [.. start[1..], .. run.GameArgs(["Game.csproj", "--virtual"], null)], cwd: dir);
                try
                {
                    await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                    lub.CloseOutput();
                    await lub.Write(command);
                    var code = await lub.Ended(TimeSpan.FromMinutes(1));
                    run.Check(code == want, $"started by {start[0]}, lub ended with {code}, not {want}, when it could not answer {command}");
                    run.Check(lub.Stderr.Contains("lub: --control cannot write to stdout", StringComparison.Ordinal), "lub does not say why it ends");
                }
                finally
                {
                    lub.Kill();
                }
            }
        }
    }

    /// <summary>A button of a gamepad that is pressed and released in frames without a tick reaches the next tick of FixedStep, and only that one.
    /// So does the release that comes with a pad that is unplugged.</summary>
    private static async Task PadTick(Run run)
    {
        await Prepare.Lub(run);
        File.WriteAllText(Path.Combine(run.Temp, "Pad.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        File.WriteAllText(Path.Combine(run.Temp, "Pad.cs"), """
            using Lub;
            using Lubx;

            class Pad : IGame
            {
                FixedStep step = new FixedStep { Hz = 12.5f };
                int tick = 0;

                public void Init() { }

                public void Frame(float dt)
                {
                    step.Add(dt);
                    while (step.Next())
                    {
                        tick += 1;
                        for (var slot = 0; slot < 4; slot++)
                        {
                            foreach (var button in Enum.GetValues<InputPadButton>())
                            {
                                if (step.GamepadPressed(slot, button)) Console.WriteLine($"tick {tick}: {button} of {slot} pressed");
                                if (step.GamepadReleased(slot, button)) Console.WriteLine($"tick {tick}: {button} of {slot} released");
                            }
                        }
                    }
                    Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
                    Gfx.EndPass();
                }
            }
            """);
        var lub = run.Control(run.Site.Lub, [Path.Combine(run.Temp, "Pad.csproj"), "--fixed-dt", FixedDt]);
        try
        {
            // Four frames are one tick: the last one of them has it
            async Task Expect(int frames, params string[] lines)
            {
                var first = lub.Events.Count;
                await lub.Must($$"""{"cmd":"run","frames":{{frames}}}""", TimeSpan.FromMinutes(5));
                var seen = lub.Events.Skip(first).Where(e => e["event"]?.GetValue<string>() == "log").Select(e => e["text"]!.GetValue<string>()).ToList();
                run.Check(seen.SequenceEqual(lines), "the lines: " + string.Join(", ", seen));
            }
            await lub.Must("""{"cmd":"pad","slot":2,"connected":true}""");
            await Expect(4);
            await lub.Must("""{"cmd":"pad","slot":2,"button":"South","down":true}""");
            await Expect(1);
            await lub.Must("""{"cmd":"pad","slot":2,"button":"South","down":false}""");
            await Expect(1);
            await Expect(2, "tick 2: South of 2 pressed", "tick 2: South of 2 released");
            await Expect(4);
            await lub.Must("""{"cmd":"pad","slot":2,"button":"Start","down":true}""");
            await Expect(1);
            await lub.Must("""{"cmd":"pad","slot":2,"connected":false}""");
            await Expect(3, "tick 4: Start of 2 pressed", "tick 4: Start of 2 released");
            await Expect(4);
            await Quit(run, lub, run.Temp);
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>A game that reads the clock: it writes Sys.Seconds and turns the cube by it. Under --fixed-dt the clock is the sum of the dt of the frames,
    /// so two runs of the same commands write the same lines and capture the same frames, and the clock in frame N is N * dt.</summary>
    private static async Task Clock(Run run)
    {
        await Prepare.Lub(run);
        var first = await ClockScript(run);
        var second = await ClockScript(run);
        run.Check(first.Lines.SequenceEqual(second.Lines), "two runs of the same commands on a game that reads the clock wrote different lines:\n"
            + string.Join("\n", first.Lines) + "\n---\n" + string.Join("\n", second.Lines));
        foreach (var (name, bytes) in first.Captures)
            run.Check(bytes.AsSpan().SequenceEqual(second.Captures[name]), "two runs of the same commands on a game that reads the clock captured different " + name);
        var dt = float.Parse(FixedDt, CultureInfo.InvariantCulture);
        foreach (var line in first.Lines.Select(l => JsonNode.Parse(l)!.AsObject()).Where(l => l["event"]?.GetValue<string>() == "log"))
        {
            var text = line["text"]!.GetValue<string>();
            if (!text.StartsWith("seconds=", StringComparison.Ordinal)) continue;
            var seconds = float.Parse(text["seconds=".Length..], CultureInfo.InvariantCulture);
            run.Check(seconds == (float)(Frame(line) * (double)dt), $"the clock in frame {Frame(line)} is {seconds}");
        }

        // The commands pace the frame loop, whatever SDL_MAIN_CALLBACK_RATE says: with waitevent, SDL would wait for an OS event before each iteration
        var paced = await ClockScript(run, new() { ["SDL_MAIN_CALLBACK_RATE"] = "waitevent" });
        run.Check(paced.Lines.SequenceEqual(first.Lines), "SDL_MAIN_CALLBACK_RATE=waitevent changed the lines:\n"
            + string.Join("\n", first.Lines) + "\n---\n" + string.Join("\n", paced.Lines));
    }

    private static async Task<Transcript> ClockScript(Run run, Dictionary<string, string?>? extraEnv = null)
    {
        var site = run.Site;
        var dir = Path.Combine(run.Temp, "clock");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        CopyTree(site.Path_("templates", "game"), dir);
        var source = Path.Combine(dir, "Game.cs");
        File.WriteAllText(source, File.ReadAllText(source)
            .Replace(Step, "time = Sys.Seconds();\n        Console.WriteLine($\"seconds={time}\");")
            .Replace("cube = Cube();", "cube = Cube();\n        Console.WriteLine($\"seconds={Sys.Seconds()}\");"));
        var env = new Dictionary<string, string?>();
        foreach (var (key, value) in extraEnv ?? []) env[key] = value;
        var lub = run.Control(site.Lub, ["Game.csproj", "--fixed-dt", FixedDt], env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":10,"capture":"ten.png"}""", TimeSpan.FromMinutes(5));
            // Time between commands is not the game's time
            await Task.Delay(200);
            await lub.Must("""{"cmd":"run","frames":5,"capture":"fifteen.png"}""");
            return await Quit(run, lub, dir);
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>What a program that drives lub in lockstep relies on: one answer per line, a failed command changes nothing (not even the frame or the devices),
    /// every line is JSON in UTF-8, a reload that the state cannot follow is answered as restarted, and one that leaves no game as failed, the end of stdin ends lub even while it waits
    /// for a reload, the answer to quit is the last line, after what the last frame wrote, and a signal while stdout is full loses no line.</summary>
    private static async Task Contract(Run run)
    {
        await Prepare.Lub(run);
        var site = run.Site;
        var dir = Path.Combine(run.Temp, "game");
        CopyTree(site.Path_("templates", "game"), dir);
        var source = Path.Combine(dir, "Game.cs");
        var original = File.ReadAllText(source).Replace(Step, Step + """

                    if (App.Quitting()) Console.WriteLine("bye");
                    foreach (var e in Input.Events())
                        if (e is MouseMoveEvent move) Console.WriteLine($"move {move.Delta.X},{move.Delta.Y}");
            """);
        File.WriteAllText(source, original);
        var env = new Dictionary<string, string?>();
        var limit = TimeSpan.FromSeconds(30);

        var lub = run.Control(site.Lub, ["Game.csproj"], env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));

            // Every line is answered, a blank one too
            foreach (var blank in new[] { "", "   ", "\t" })
            {
                var answer = await lub.Send(blank, limit);
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 1, $"the blank line \"{blank}\": " + answer.ToJsonString());
            }

            // A string with U+0000 is refused whole: a name, a path or a field name never stops short at it
            foreach (var nul in new[]
            {
                """{"cmd":"key","key":"a\u0000junk","down":true}""",
                """{"cmd":"key","key":"a","down\u0000junk":true}""",
                """{"cmd":"run\u0000junk","frames":1}""",
                """{"cmd":"run","frames":1,"capture":"nul.png\u0000junk"}""",
            })
            {
                var answer = await lub.Send(nul, limit);
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 1, nul + ": " + answer.ToJsonString());
            }
            run.Check(!File.Exists(Path.Combine(dir, "nul.png")), "a capture path with U+0000 wrote nul.png");

            // A failed input command moves no device: the commands after it find the devices as they were
            foreach (var bad in new[]
            {
                """{"cmd":"key","key":"a","down":true,"oops":1}""",
                """{"cmd":"pad","slot":0,"connected":true,"oops":1}""",
                """{"cmd":"mouse","x":100,"y":50,"oops":1}""",
            })
            {
                var answer = await lub.Send(bad, limit);
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 1, bad + ": " + answer.ToJsonString());
            }
            run.Check((await lub.Send("""{"cmd":"key","key":"a","down":false}""", limit))["ok"]!.GetValue<bool>() == false, "the failed key command left the key held");
            await lub.Must("""{"cmd":"pad","slot":0,"connected":true}""", limit);
            await lub.Must("""{"cmd":"mouse","x":10,"y":20}""", limit);
            var moved = lub.Events.Count;
            run.Check(Frame(await lub.Must("""{"cmd":"run","frames":1}""", limit)) == 2, "the frame after the input");
            var moves = lub.Events.Skip(moved).Select(e => e["text"]?.GetValue<string>()).Where(t => t?.StartsWith("move ", StringComparison.Ordinal) == true);
            run.Check(moves.SequenceEqual(["move 10,20"]), "the mouse moves after the failed move: " + string.Join(" ", moves));

            // Every line is JSON in UTF-8: bytes of a command that are not UTF-8 come back as U+FFFD
            var invalid = await lub.Send([.. "{\"cmd\":\"x"u8, 0xFF, .. "\"}"u8], limit);
            run.Check(invalid["ok"]!.GetValue<bool>() == false && invalid["error"]!.GetValue<string>().Contains("x\uFFFD", StringComparison.Ordinal) && Frame(invalid) == 2,
                "a command that is not UTF-8: " + invalid.ToJsonString());

            // A capture that cannot be written fails before any frame runs
            var missing = await lub.Send("""{"cmd":"run","frames":1,"capture":"missing/x.png"}""", limit);
            run.Check(missing["ok"]!.GetValue<bool>() == false && Frame(missing) == 2, "a capture into a missing directory: " + missing.ToJsonString());
            run.Check(!Directory.Exists(Path.Combine(dir, "missing")), "the failed capture made its directory");
            run.Check(Frame(await lub.Must("""{"cmd":"run","frames":1,"capture":"x.png"}""")) == 3, "the frames after the failed capture");

            // wait log that sees no such line ran its frames, and says so without a text
            var none = await lub.Must("""{"cmd":"wait","for":"log","text":"never written","frames":3}""", limit);
            run.Check(Frame(none) == 6 && !none.ContainsKey("text"), "wait log without the line: " + none.ToJsonString());

            // inspect fails on a path that cannot be followed, and a value with no children has none
            run.Check((await lub.Send("""{"cmd":"inspect","path":"game(Game).nothing"}""", limit))["ok"]!.GetValue<bool>() == false, "inspect followed game(Game).nothing");
            run.Check((await lub.Send("""{"cmd":"inspect","path":"Nothing"}""", limit))["ok"]!.GetValue<bool>() == false, "inspect followed Nothing");
            var leaf = await lub.Must("""{"cmd":"inspect","path":"game(Game).score"}""", limit);
            run.Check(leaf["nodes"]!.AsArray().Count == 0, "the children of game(Game).score: " + leaf.ToJsonString());

            // A save that leaves no game in the program changes nothing, and the answer says so
            File.WriteAllText(source, original.Replace("class Game : IGame", "class Game"));
            var events = lub.Events.Count;
            var failed = await lub.Must("""{"cmd":"wait","for":"reload","timeout":60}""", TimeSpan.FromMinutes(2));
            run.Check(failed["reload"]?.GetValue<string>() == "failed" && failed["errors"] != null && Frame(failed) == 6 && lub.Events.Count == events,
                "the reload of a program without a game: " + failed.ToJsonString());

            // Objects that lack a value which has none of its own cannot go on: the game has its last frame, and begins again with Init
            File.WriteAllText(source, Restarts(original));
            var restarted = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(restarted["reload"]?.GetValue<string>() == "restarted" && Frame(restarted) == 7, "the reload that needs a restart: " + restarted.ToJsonString());
            run.Check(lub.Events.Skip(events).Select(e => e["text"]?.GetValue<string>()).SequenceEqual(["bye"]), "no last frame came before the restart");

            // The answer to quit is the last line, after the lines of the last frame
            events = lub.Events.Count;
            await lub.Must("""{"cmd":"quit"}""", limit);
            run.Check(lub.Events.Skip(events).Any(e => e["text"]?.GetValue<string>() == "bye"), "the answer to quit came before the last frame");
            var code = await lub.Exit(TimeSpan.FromMinutes(1));
            run.Check(code == 0, "lub exited with " + code + " after quit");
            run.Check(lub.Lines[^1].Contains("\"ok\":true", StringComparison.Ordinal), "a line after the answer to quit: " + lub.Lines[^1]);
        }
        finally
        {
            lub.Kill();
        }

        // A signal while lub is blocked writing into a full stdout: the line is written whole, and lub ends as it does on quit.
        // Every frame that the run asks for writes a digest, so a lost line is a frame missing before the answer, whose frame is the last one of the game
        if (!OperatingSystem.IsWindows())
        {
            lub = run.Control(site.Lub, ["Game.csproj", "--digest"], env, dir);
            try
            {
                await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                var lines = lub.Lines.Count;
                await lub.Write("""{"cmd":"run","frames":1000000}""");
                await lub.Blocked(TimeSpan.FromMinutes(2));
                lub.Signal("TERM"); // a job in the background of a shell has INT ignored
                await lub.Exit(TimeSpan.FromMinutes(1));
                var rest = lub.Lines.Skip(lines).Select(l => JsonNode.Parse(l) as JsonObject ?? throw new TestFailed("not a JSON object on stdout: " + l)).ToList();
                var digests = rest.Where(e => e["event"]?.GetValue<string>() == "digest").Select(Frame).ToList();
                var answer = rest[^1];
                run.Check(answer["ok"]?.GetValue<bool>() == false && digests.SequenceEqual(Enumerable.Range(2, (int)Frame(answer) - 2).Select(f => (long)f)),
                    $"the lines after the signal: digests of frames {string.Join(",", digests.Take(3))} .. {string.Join(",", digests.TakeLast(3))} ({digests.Count}), then {answer.ToJsonString()}");
            }
            finally
            {
                lub.Kill();
            }
        }

        lub = run.Control(site.Lub, ["Game.csproj"], env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));

            // The end of stdin ends a wait for a reload with no timeout: it is answered, and lub ends with the last frame of the game
            var lines = lub.Lines.Count;
            await lub.Write("""{"cmd":"wait","for":"reload"}""");
            lub.CloseInput();
            var code = await lub.Exit(limit);
            run.Check(code == 0, "lub exited with " + code + " after stdin ended");
            var rest = lub.Lines.Skip(lines).ToList();
            run.Check(rest.Count == 2 && JsonNode.Parse(rest[0]) is JsonObject wait && wait["ok"]!.GetValue<bool>() == false && Frame(wait) == 1
                && rest[1] == """{"event":"log","frame":2,"text":"bye"}""",
                "the lines after stdin ended: " + string.Join(" ", rest));
        }
        finally
        {
            lub.Kill();
        }

        // A module does not change while it runs, so waiting for it is answered at once
        var shipped = Path.Combine(run.Temp, "shipped");
        await run.Must(site.Lub, ["export", site.Os, Path.Combine(dir, "Game.csproj"), "-o", shipped]);
        lub = run.Control(site.Lub, [Path.Combine(shipped, "Game.tcsb")], env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", limit);
            var answer = await lub.Send("""{"cmd":"wait","for":"reload"}""", limit);
            run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 1, "waiting for the reload of a module: " + answer.ToJsonString());
        }
        finally
        {
            lub.Kill();
        }

        // A game that has not started (its first build has errors, then its first values stop) answers every command:
        // what needs the game fails with why, input waits for the first frame, and a reload starts the game from Init with its App.Config
        var later = Path.Combine(run.Temp, "later");
        CopyTree(site.Path_("templates", "game"), later);
        var laterSource = Path.Combine(later, "Game.cs");
        var small = File.ReadAllText(laterSource).Replace("Width = 1280, Height = 720", "Width = 320, Height = 240");
        var unbuilt = small.Replace("int score = 0;", "int score = 0");
        File.WriteAllText(laterSource, unbuilt);
        lub = run.Control(site.Lub, ["Game.csproj"], env, later);
        try
        {
            var down = await lub.Send("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            run.Check(down["ok"]!.GetValue<bool>() == false && Frame(down) == 0 && down["errors"]?.GetValue<string>().Contains("Game.cs", StringComparison.Ordinal) == true,
                "run while the first build has errors: " + down.ToJsonString());
            foreach (var needsGame in new[] { """{"cmd":"wait","for":"log","text":"x","frames":1}""", """{"cmd":"inspect","path":""}""" })
            {
                var answer = await lub.Send(needsGame, limit);
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 0 && answer["errors"] != null, needsGame + " before the game started: " + answer.ToJsonString());
            }
            await lub.Must("""{"cmd":"mouse","x":10,"y":20}""", limit);

            File.WriteAllText(laterSource, small.Replace("int score = 0;", "int score = 0;\n    static readonly Count none = new Count(0);\n    static int endless = 1 / none.Number;")
                .Replace("class Game : IGame", "record struct Count(int Number);\n\nclass Game : IGame"));
            var unloaded = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(unloaded["reload"]?.GetValue<string>() == "failed" && unloaded["errors"] != null && Frame(unloaded) == 0, "the reload of a program whose first values stop: " + unloaded.ToJsonString());
            down = await lub.Send("""{"cmd":"run","frames":1}""", limit);
            run.Check(down["ok"]!.GetValue<bool>() == false && Frame(down) == 0 && down["errors"]?.GetValue<string>().Contains("Game.cs", StringComparison.Ordinal) == true,
                "run while the first values stop: " + down.ToJsonString());

            File.WriteAllText(laterSource, small);
            var started = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(started["reload"]?.GetValue<string>() == "restarted" && Frame(started) == 0, "the reload that starts the game: " + started.ToJsonString());
            run.Check(Frame(await lub.Must("""{"cmd":"run","frames":1,"capture":"first.png"}""", limit)) == 1, "the first frame of the game");
            var first = PngDiff.Load(Path.Combine(later, "first.png"));
            run.Check(first.Width == 320 && first.Height == 240, $"the game that started late draws {first.Width}x{first.Height}, not the size of its App.Config");
            lub.CloseInput();
            var code = await lub.Exit(limit);
            run.Check(code == 0, "lub exited with " + code + " after stdin ended");
        }
        finally
        {
            lub.Kill();
        }

        // The end of stdin and a signal end lub before the game started, whenever they come
        File.WriteAllText(laterSource, unbuilt);
        lub = run.Control(site.Lub, ["Game.csproj"], env, later);
        try
        {
            lub.CloseInput();
            var code = await lub.Exit(TimeSpan.FromMinutes(5));
            run.Check(code == 0 && lub.Lines.Count == 0, $"lub exited with {code} after stdin ended before the game started, and wrote: " + string.Join(" ", lub.Lines));
        }
        finally
        {
            lub.Kill();
        }
        if (!OperatingSystem.IsWindows())
        {
            foreach (var building in new[] { true, false })
            {
                lub = run.Control(site.Lub, ["Game.csproj"], env, later);
                try
                {
                    if (!building)
                        run.Check((await lub.Send("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5)))["ok"]!.GetValue<bool>() == false, "run while the first build has errors");
                    lub.Signal("TERM");
                    await lub.Exit(limit);
                }
                finally
                {
                    lub.Kill();
                }
            }
        }
    }

    /// <summary>The game with a field in Pipe that is `required`: the pipe that a running game holds has no value for it.</summary>
    private static string Restarts(string game) => game
        .Replace("record struct Pipe(float X, float GapY);", "class Gate { public required float Gap; }\n\nrecord struct Pipe(float X, float GapY, Gate Gate);")
        .Replace("new Pipe(PipeStart, 0)", "new Pipe(PipeStart, 0, new Gate { Gap = 1 })")
        .Replace("new Pipe(PipeStart, Math.Sin(time * 1.7f) * 1.5f)", "new Pipe(PipeStart, Math.Sin(time * 1.7f) * 1.5f, new Gate { Gap = 1 })");

    /// <summary>The template game, with a line from Init, every frame, a mouse move and the last frame. A mouse button divides by zero.
    /// While V is down, a frame runs a physics step whose filter divides by zero. While H is down, a frame never ends.</summary>
    private static string TalkingGame(string original) => original
        .Replace("int score = 0;", "int score = 0;\n    static int zero = 0;")
        .Replace("cube = Cube();", "cube = Cube();\n        Console.WriteLine(\"init\");")
        .Replace(Step, Step + """

                    Console.WriteLine($"t={time}");
                    if (App.Quitting()) Console.WriteLine("bye");
                    foreach (var e in Input.Events())
                    {
                        if (e is MouseMoveEvent move) Console.WriteLine($"move {move.Delta.X},{move.Delta.Y}");
                        if (e is MouseDownEvent) Console.WriteLine($"{1 / zero}");
                    }
                    while (Input.KeyDown(Key.H)) { }
                    if (Input.KeyDown(Key.V)) Touch();
            """)
        .Replace("    void Restart()", """
                void Touch()
                {
                    var world = Phys2d.World("w", new WorldOptions2d { FixedDt = 0.02f, Substeps = 1, MaxSteps = 1 });
                    Phys2d.Begin(world);
                    List<string> names = ["a", "b"];
                    foreach (var name in names)
                    {
                        var body = Phys2d.Body(world, name, new BodyOptions2d { Type = Phys2dBodyType.Dynamic });
                        Phys2d.Shape(body, "s", new CircleShape2d { Radius = 1 }, new ShapeOptions { });
                    }
                    Phys2d.Step(world, 0.02f, filter: (one, other) => Touches());
                    Console.WriteLine($"stepped {Phys2d.StepInfo(world).Steps}");
                }

                static bool Touches()
                {
                    Console.WriteLine("filter");
                    return 1 / zero == 0;
                }

                void Restart()
            """);

    /// <summary>The template game that talks, in a directory of its own.</summary>
    private static string Talking(Run run)
    {
        var dir = Path.Combine(run.Temp, "game");
        CopyTree(run.Site.Path_("templates", "game"), dir);
        var source = Path.Combine(dir, "Game.cs");
        File.WriteAllText(source, TalkingGame(File.ReadAllText(source)));
        return dir;
    }

    /// <summary>The first line of the text of an error, without the places after it.</summary>
    private static string Reason(JsonNode? text) => text!.GetValue<string>().Split('\n')[0].TrimEnd('\r');

    /// <summary>The template game in another execution mode answers the same commands with the same lines and captures as on the player with the VM.
    /// What only the VM can do (reload, inspect) fails and changes nothing, and a fault is an error event that says divided.</summary>
    private static async Task SameAsVm(Run run, string dir, string mode, Func<Controlled> start, string divided)
    {
        async Task<Transcript> Play(Controlled lub)
        {
            try
            {
                run.Check(Frame(await lub.Must("""{"cmd":"run","frames":10,"capture":"ten.png"}""", TimeSpan.FromMinutes(5))) == 10, "run 10");
                await lub.Must("""{"cmd":"key","key":"space","down":true}""");
                await lub.Must("""{"cmd":"run","frames":1,"capture":"flap.png"}""");
                await lub.Must("""{"cmd":"key","key":"space","down":false}""");
                await lub.Must("""{"cmd":"mouse","x":10,"y":20}""");
                await lub.Must("""{"cmd":"run","frames":1}""");
                var line = await lub.Must("""{"cmd":"wait","for":"log","text":"t=","frames":5}""");
                run.Check(Frame(line) == 13 && line["text"]!.GetValue<string>().StartsWith("t=", StringComparison.Ordinal), "wait log: " + line.ToJsonString());
                var played = await Quit(run, lub, dir);
                foreach (var png in Directory.GetFiles(dir, "*.png")) File.Delete(png);
                return played;
            }
            finally
            {
                lub.Kill();
            }
        }
        await Prepare.Lub(run);
        var other = await Play(start());
        var vm = await Play(run.Control(run.Site.Lub, ["Game.csproj"], cwd: dir));
        run.Check(other.Lines.SequenceEqual(vm.Lines), $"{mode} and the VM wrote different lines:\n" + string.Join("\n", other.Lines) + "\n---\n" + string.Join("\n", vm.Lines));
        foreach (var (name, bytes) in vm.Captures)
            run.Check(other.Captures.TryGetValue(name, out var picture) && bytes.AsSpan().SequenceEqual(picture), $"{mode} and the VM captured different {name}");
        run.Check(other.Lines[0] == """{"event":"log","frame":0,"text":"init"}""", "the first line is not what Init wrote: " + other.Lines[0]);
        run.Check(other.Lines[^2] == """{"event":"log","frame":14,"text":"bye"}""", "the line before the answer to quit is not what the last frame wrote: " + other.Lines[^2]);
        run.Check(other.Lines.Contains("""{"event":"log","frame":12,"text":"move 10,20"}"""), "no line of the mouse move in frame 12");

        var lub = start();
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            foreach (var cannot in new[] { """{"cmd":"wait","for":"reload"}""", """{"cmd":"inspect","path":"Game"}""" })
            {
                var answer = await lub.Send(cannot);
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 1, cannot + ": " + answer.ToJsonString());
            }
            await lub.Must("""{"cmd":"mouse","button":1,"down":true}""");
            var events = lub.Events.Count;
            run.Check(Frame(await lub.Must("""{"cmd":"run","frames":1}""")) == 2, "the frame that stops");
            var errors = lub.Events.Skip(events).Where(e => e["event"]?.GetValue<string>() == "error").ToList();
            run.Check(errors.Count == 1 && errors[0]["in"]?.GetValue<string>() == "Frame" && Reason(errors[0]["text"]) == divided && Frame(errors[0]) == 2,
                "the error of the frame: " + string.Join(" ", errors.Select(e => e.ToJsonString())));
            await lub.Must("""{"cmd":"run","frames":1}""");
            lub.CloseInput();
            var code = await lub.Exit(TimeSpan.FromMinutes(1));
            run.Check(code == 0, $"{mode}: the game exited with {code} after stdin ended");
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>The template game on .NET, which has --control but not --virtual, so each option of a virtual run is given.</summary>
    private static async Task Dotnet(Run run)
    {
        var dir = Talking(run);
        var exe = await Prepare.GameOnDotnet(run, "control", Path.Combine(dir, "Game.csproj"));
        int runs = 0;
        await SameAsVm(run, dir, "the game on .NET",
            () => run.Drive(exe, run.GameArgs(["--control", "--headless", "--fixed-dt", "0.0166666666666667", "--state-dir", Path.Combine(run.Temp, "state" + runs++)], null),
                Prepare.NativeLib(run.Site), dir),
            "System.DivideByZeroException: Attempted to divide by zero.");
    }

    /// <summary>The template game made with tcs c, driven with --virtual. Beyond what every mode does, a bug in a function that the engine calls and a frame that never ends
    /// have the same answers as on the player with the VM.</summary>
    private static async Task TcsC(Run run)
    {
        var site = run.Site;
        var env = new Dictionary<string, string?>();
        var dir = Talking(run);
        var exe = await Prepare.GameInC(run, "control", dir);
        await SameAsVm(run, dir, "the tcs C game", () => run.Control(exe, [], env, dir), "divided by zero");
        var both = await run.Exec(exe, ["--control", "--capture", Path.Combine(run.Temp, "x.png"), "--headless"], cwd: dir);
        run.Check(!both.Ok && both.Text.Contains("under --control", StringComparison.Ordinal), "--control with --capture was taken");

        // A bug in a function that the engine calls stops the frame, and the game goes on. Both players write the same lines, but for where the bug was,
        // which only the VM knows
        async Task<List<string>> Faulted(string player, string[] args)
        {
            var lub = run.Control(player, args, env, dir);
            try
            {
                await lub.Must("""{"cmd":"key","key":"v","down":true}""");
                await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                await lub.Must("""{"cmd":"key","key":"v","down":false}""");
                await lub.Must("""{"cmd":"run","frames":1}""");
                await lub.Must("""{"cmd":"quit"}""");
                var code = await lub.Exit(TimeSpan.FromMinutes(1));
                run.Check(code == 0, "lub exited with " + code + " after the bug in the filter");
                return [.. lub.Lines.Select(line =>
                {
                    var json = JsonNode.Parse(line)!.AsObject();
                    if (json["text"] is { } text) json["text"] = Reason(text);
                    return json.ToJsonString();
                })];
            }
            finally
            {
                lub.Kill();
            }
        }
        var cLines = await Faulted(exe, []);
        var vmLines = await Faulted(site.Lub, ["Game.csproj"]);
        run.Check(cLines.SequenceEqual(vmLines), "the bug in the filter: the tcs C game and the player with the VM wrote different lines:\n"
            + string.Join("\n", cLines) + "\n---\n" + string.Join("\n", vmLines));
        run.Check(cLines.Contains("""{"event":"error","frame":1,"in":"Frame","text":"divided by zero"}"""), "no error of the filter in:\n" + string.Join("\n", cLines));

        // A frame that never ends: the watchdog answers the run that waits on it, and the player ends with 1, on both players alike
        async Task<List<string>> Hung(string player, string[] args)
        {
            var lub = run.Control(player, args, env, dir);
            try
            {
                await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                await lub.Must("""{"cmd":"key","key":"h","down":true}""");
                var took = System.Diagnostics.Stopwatch.StartNew();
                var answer = await lub.Send("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(1));
                var code = await lub.Exit(TimeSpan.FromSeconds(30));
                run.Log($"the hung frame was answered after {took.Elapsed.TotalSeconds:F2} s");
                run.Check(answer["ok"]!.GetValue<bool>() == false && Frame(answer) == 2
                    && answer["error"]!.GetValue<string>() == "Frame has not returned in 10 seconds, so lub ends (exit code 1)", "the answer to the hung frame: " + answer.ToJsonString());
                run.Check(took.Elapsed >= TimeSpan.FromSeconds(10) && took.Elapsed < TimeSpan.FromSeconds(15), $"the hung frame was answered after {took.Elapsed}");
                run.Check(code == 1, "lub exited with " + code + " after the hung frame");
                run.Check(lub.Stderr.Contains("lub: Frame has not returned in 10 seconds", StringComparison.Ordinal), "no line on stderr says which call did not return");
                return [.. lub.Lines];
            }
            finally
            {
                lub.Kill();
            }
        }
        var cHung = await Hung(exe, []);
        var vmHung = await Hung(site.Lub, ["Game.csproj"]);
        run.Check(cHung.SequenceEqual(vmHung), "hang: the tcs C game and the player with the VM wrote different lines:\n"
            + string.Join("\n", cHung) + "\n---\n" + string.Join("\n", vmHung));
    }

    private static async Task Lider(Run run)
    {
        await Prepare.Lub(run);
        var first = await LiderScript(run);
        var second = await LiderScript(run);
        run.Check(first.Lines.SequenceEqual(second.Lines), "two runs of lider wrote different lines:\n"
            + string.Join("\n", first.Lines) + "\n---\n" + string.Join("\n", second.Lines));
        foreach (var (name, bytes) in first.Captures)
            run.Check(bytes.AsSpan().SequenceEqual(second.Captures[name]), "two runs of lider captured different " + name);
        run.Check(!first.Captures["start.png"].AsSpan().SequenceEqual(first.Captures["saved.png"]), "the keys did not change what lider shows");
    }

    /// <summary>lider (lub edit, the lider lub embeds) on a copy of its flappy sample: Ctrl+P, the file name and Enter open Bird.cs, a typed line goes in front, and Ctrl+S saves it.</summary>
    private static async Task<Transcript> LiderScript(Run run)
    {
        var site = run.Site;
        var dir = Path.Combine(run.Temp, "lider");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        CopyTree(site.Path_("lider", "samples", "flappy"), Path.Combine(dir, "flappy"));
        var bird = Path.Combine(dir, "flappy", "Bird.cs");
        var original = File.ReadAllText(bird);

        // lider sees the game's directory as work/; --virtual keeps its data directory (liderdata/) in the run's own state directory
        var lider = run.Control(site.Lub, ["edit", Path.Combine("flappy", "Flappy.csproj"), "--", "--active"], cwd: dir);
        try
        {
            await lider.Must("""{"cmd":"run","frames":30,"capture":"start.png"}""", TimeSpan.FromMinutes(5));
            await Chord(lider, "p");
            await lider.Must("""{"cmd":"text","text":"Bird.cs\n"}""");
            await lider.Must("""{"cmd":"run","frames":5}""");
            var tabs = await lider.Must("""{"cmd":"inspect","path":"game(Lider).Stage.Work.FocusWindow.Content.Tabs"}""");
            var nodes = tabs["nodes"]!.AsArray();
            run.Check(nodes.Count == 1 && nodes[0]!["type"]!.GetValue<string>() == "LiderCore.Document", "the focused window has no open file: " + tabs.ToJsonString());
            await lider.Must("""{"cmd":"text","text":"// typed\n"}""");
            await lider.Must("""{"cmd":"run","frames":2}""");
            await Chord(lider, "s");
            await lider.Must("""{"cmd":"run","frames":2,"capture":"saved.png"}""");
            run.Check(File.ReadAllText(bird) == "// typed\n" + original, "Bird.cs after the save:\n" + File.ReadAllText(bird));
            return await Quit(run, lider, dir);
        }
        finally
        {
            lider.Kill();
        }
    }

    /// <summary>Ctrl and the key, pressed in one frame and released in the next.</summary>
    private static async Task Chord(Controlled lub, string key)
    {
        await lub.Must("""{"cmd":"key","key":"left ctrl","down":true}""");
        await lub.Must($$"""{"cmd":"key","key":"{{key}}","down":true}""");
        await lub.Must("""{"cmd":"run","frames":1}""");
        await lub.Must($$"""{"cmd":"key","key":"{{key}}","down":false}""");
        await lub.Must("""{"cmd":"key","key":"left ctrl","down":false}""");
        await lub.Must("""{"cmd":"run","frames":3}""");
    }

    private static async Task<Transcript> Quit(Run run, Controlled lub, string dir)
    {
        await lub.Must("""{"cmd":"quit"}""");
        var code = await lub.Exit(TimeSpan.FromMinutes(1));
        run.Check(code == 0, "lub exited with " + code + " after quit");
        foreach (var line in lub.Lines)
            run.Check(JsonNode.Parse(line) is JsonObject, "not a JSON object on stdout: " + line);
        var captures = Directory.GetFiles(dir, "*.png").ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
        return new Transcript([.. lub.Lines], captures);
    }

    internal static long Frame(JsonObject line) => line["frame"]!.GetValue<long>();

    private static float Velocity(Run run, JsonObject inspect)
    {
        var node = inspect["nodes"]!.AsArray().FirstOrDefault(n => n!["name"]!.GetValue<string>() == "velocityY");
        if (node == null) run.Fail("inspect has no velocityY: " + inspect.ToJsonString());
        return float.Parse(node!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture);
    }

    /// <summary>Copies the sources of a game: everything but what a build leaves in it (bin, obj and the directories whose names start with '.',
    /// such as .lub), which lub does not read as sources either. Another test may be building the game in place at that moment, and a build left
    /// by an earlier run is not part of the game.</summary>
    internal static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from))
        {
            var name = Path.GetFileName(dir);
            if (name is "bin" or "obj" || name.StartsWith('.')) continue;
            CopyTree(dir, Path.Combine(to, name));
        }
    }
}
