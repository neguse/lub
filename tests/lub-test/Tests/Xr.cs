using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>How a game in XR ends: tests/xr on an OpenXR runtime without a headset (tests/c/openxr_runtime.c), to which each test gives what happens.
/// The game says what each frame drew, and writes a record in its last one, which has to come whatever ends it. The runtime writes down what it was asked for,
/// and WRONG for a call that OpenXR does not allow then, which a real runtime can answer by never coming back.</summary>
public static class Xr
{
    public static IEnumerable<Test> All(Site site)
    {
        // Built only where OpenXR is
        if (!site.Linux) yield break;
        // The player ends the game in the menu of the headset. A frame that is not seen draws nothing, but it is a frame
        yield return One("exiting", "ready synchronized frames 1 visible focused frames 1 stopping idle polls 2 exiting",
            ["drew 0 eyes", "drew 2 eyes", "no session, the last"],
            "ready, begin session, synchronized, no picture, visible, focused, picture, stopping, end session, idle, exiting");
        // A stop alone ends nothing: the game goes on when the session is ready again. The C of tcs and .NET run the same game
        foreach (var (name, player) in new (string, Func<Run, Task<string>>?)[]
        {
            ("stopping", null),
            ("tcs-c", run => Prepare.GameInC(run, "xr", Path.GetDirectoryName(Project(run.Site))!)),
            ("dotnet", run => Prepare.GameOnDotnet(run, "xr", Project(run.Site))),
        })
        {
            yield return One(name, "ready focused frames 1 stopping idle polls 2 ready focused frames 1 stopping idle exiting",
                ["drew 2 eyes", "drew 2 eyes", "no session, the last"],
                "ready, begin session, focused, picture, stopping, end session, idle, ready, begin session, focused, picture, stopping, end session, idle, exiting",
                player: player);
        }
        yield return One("loss-pending", "ready focused frames 1 loss_pending",
            ["drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, loss_pending");
        yield return One("instance-loss", "ready focused frames 1 instance_loss",
            ["drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, instance_loss");
        yield return One("poll-fails", "ready focused frames 1 fail xrPollEvent",
            ["drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, xrPollEvent fails, xrPollEvent fails");
        // The frame in which the runtime fails is not the last one, which asks it for nothing
        yield return One("wait-fails", "ready focused frames 1 fail xrWaitFrame",
            ["drew 2 eyes", "no session", "no session, the last"], "ready, begin session, focused, picture, xrWaitFrame fails");
        yield return One("begin-fails", "ready focused frames 1 fail xrBeginFrame",
            ["drew 2 eyes", "no session", "no session, the last"], "ready, begin session, focused, picture, xrBeginFrame fails");
        yield return One("end-fails", "ready focused frames 1 fail xrEndFrame",
            ["drew 2 eyes", "drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, xrEndFrame fails");
        yield return One("begin-session-fails", "ready focused frames 1 stopping idle fail xrBeginSession ready",
            ["drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, stopping, end session, idle, ready, xrBeginSession fails");
        // Asked to end while the session runs, the last frame is one like the others. lub sees the signal behind the frame that it comes in
        yield return One("signal", "ready focused frames 1 sigterm",
            ["drew 2 eyes", "drew 2 eyes", "drew 2 eyes, the last"], "ready, begin session, focused, picture, sigterm, picture, picture");
        yield return One("signal-stopped", "ready focused frames 1 stopping idle polls 2 sigterm",
            ["drew 2 eyes", "no session, the last"], "ready, begin session, focused, picture, stopping, end session, idle, sigterm");
        yield return One("signal-first", "idle polls 2 sigterm", [], "idle, sigterm");
        yield return One("quit", "ready focused", ["drew 2 eyes", "drew 2 eyes", "drew 2 eyes, the last"],
            "ready, begin session, focused, picture, picture, picture", quitsIn: 2);
        yield return One("quit-stopped", "ready focused frames 2 stopping idle", ["drew 2 eyes", "drew 2 eyes", "no session, the last"],
            "ready, begin session, focused, picture, picture, stopping, end session, idle", quitsIn: 2);
        yield return new Test("xr.control", Labels, Control);
    }

    private static readonly string[] Labels = ["xr", "tools"];

    private static string Project(Site site) => site.Path_("tests", "xr", "Game.csproj");

    // The game ends with this when it quits by itself
    private const int QuitCode = 3;

    /// <summary>script is what happens (openxr_runtime.c). frames is what the game says of each frame, and log what the runtime writes down until lub lets go of it.</summary>
    private static Test One(string name, string script, string[] frames, string log, int quitsIn = 0, Func<Run, Task<string>>? player = null) => new("xr." + name, Labels, async run =>
    {
        var runtime = await Runtime.Make(run, script);
        // lub is given the game that it plays, and the others are the game
        var exe = player == null ? run.Site.Lub : await player(run);
        string[] game = player == null ? [Project(run.Site)] : [];
        string[] quit = quitsIn > 0 ? ["--", quitsIn.ToString(System.Globalization.CultureInfo.InvariantCulture)] : [];
        var output = await run.Exec(exe, [.. game, .. runtime.Args, .. quit], runtime.Env, timeout: TimeSpan.FromMinutes(3));
        run.Check(output.ExitCode == (quitsIn > 0 ? QuitCode : 0), "lub exited with " + output.ExitCode);
        Same(run, "the game said", [.. frames.Select((what, i) => $"frame {i + 1}: {what}")],
            [.. output.Stdout.Split('\n').Where(line => line.Length > 0)]);
        runtime.Check(run, log, frames.Length);
    });

    /// <summary>The command quit is one more thing that ends a game, while its session runs and while it does not.</summary>
    private static async Task Control(Run run)
    {
        foreach (var stopped in new[] { false, true })
        {
            var runtime = await Runtime.Make(run, "ready focused frames 2" + (stopped ? " stopping idle" : ""));
            var lub = run.Drive(run.Site.Lub, [Project(run.Site), .. runtime.Args, "--control"], runtime.Env);
            try
            {
                await lub.Must("""{"cmd":"run","frames":2}""");
                await lub.Must("""{"cmd":"quit"}""");
                run.Check(await lub.Exit(TimeSpan.FromMinutes(1)) == 0, "lub failed");
            }
            finally
            {
                lub.Kill();
            }
            var last = stopped ? "no session, the last" : "drew 2 eyes, the last";
            Same(run, "the game said", ["frame 1: drew 2 eyes", "frame 2: drew 2 eyes", "frame 3: " + last],
                [.. lub.Events.Where(e => e["event"]?.GetValue<string>() == "log").Select(e => e["text"]!.GetValue<string>())]);
            runtime.Check(run, "ready, begin session, focused, picture, picture, " + (stopped ? "stopping, end session, idle" : "picture"), 3);
        }
    }

    private static void Same(Run run, string what, string[] want, string[] got) =>
        run.Check(got.SequenceEqual(want), $"{what}\n{string.Join("\n", got)}\n--- not\n{string.Join("\n", want)}");

    /// <summary>A manifest that names the runtime, the script beside it, and what makes lub play the game on it.</summary>
    private sealed record Runtime(string Dir, string[] Args, Dictionary<string, string?> Env)
    {
        private const string Manifest = "runtime.json";

        public static async Task<Runtime> Make(Run run, string script)
        {
            var site = run.Site;
            run.Check(site.Lavapipe, "needs Mesa lavapipe (install vulkan-swrast on Arch, mesa-vulkan-drivers on Debian)");
            await Prepare.Lub(run);
            await Prepare.Target(run, "lub_openxr_runtime");
            var dir = Directory.CreateDirectory(Path.Combine(run.Temp, Guid.NewGuid().ToString("N"))).FullName;
            var manifest = Path.Combine(dir, Manifest);
            File.WriteAllText(manifest, new JsonObject
            {
                ["file_format_version"] = "1.0.0",
                ["runtime"] = new JsonObject { ["name"] = "no headset", ["library_path"] = Path.Combine(site.Build, "liblub_openxr_runtime.so") },
            }.ToJsonString());
            File.WriteAllText(manifest + ".script", script);
            // The runtime chooses the GPU, so the CPU has to be the only one there
            var drivers = string.Join(':', Directory.GetFiles("/usr/share/vulkan/icd.d", "lvp_icd*.json"));
            return new Runtime(dir,
                ["--backend", "openxr", "--state-dir", Path.Combine(dir, "state")],
                new Dictionary<string, string?>(Prepare.NativeLib(site))
                {
                    ["XR_RUNTIME_JSON"] = manifest,
                    ["VK_DRIVER_FILES"] = drivers,
                    ["VK_ICD_FILENAMES"] = drivers,
                    ["SDL_VIDEO_DRIVER"] = "offscreen",
                    ["SDL_AUDIO_DRIVER"] = "dummy",
                    ["SDL_ASSERT"] = "abort",
                });
        }

        /// <summary>That the runtime was asked for this and let go of, and that the last of the frames wrote its record.</summary>
        public void Check(Run run, string log, int frames)
        {
            Same(run, "the runtime was asked for", [.. log.Split(", "), "destroy session", "destroy instance"], File.ReadAllLines(Path.Combine(Dir, Manifest + ".log")));
            var record = Path.Combine(Dir, "state", "save", "game", "frames.txt");
            var saved = File.Exists(record) ? File.ReadAllText(record) : "nothing";
            run.Check(saved == (frames > 0 ? $"{frames}" : "nothing"), $"the game saved {saved} after {frames} frames");
        }
    }
}
