using System.Collections.Concurrent;

namespace LubTest.Tests;

/// <summary>The samples and the template, played on the tcs VM, as the C of `tcs c` and on .NET with the same commands (--control).
/// Each frame calls the engine the same way (--digest), and the game writes the same lines and draws the same pictures.</summary>
public static class Samples
{
    /// <summary>After which frames a picture is taken. The last one ends the play.</summary>
    private static int[] Pictures(string name) => name switch
    {
        // A frame of these takes seconds on the CPU
        "14_sponza" or "28_ibl" => [1, 12],
        "12_sfb" => [1, 20, 40],
        // Up to just after the key that gives each pixel its first ray
        "29_raytrace" => [1, 20, 70],
        _ => [1, 20, 60, 100, 150],
    };

    /// <summary>The input: what is sent when that many frames have run. The mouse, then the keys that the samples ask for, then both.</summary>
    private static readonly (int Frame, string Command)[] Input =
    [
        Mouse(8, 640, 360), Button(10, true), Button(13, false),
        Mouse(20, 400, 300), Button(21, true), Mouse(23, 460, 330), Mouse(25, 520, 360), Mouse(27, 580, 390), Button(29, false),
        Wheel(32, 1), Wheel(34, -2),
        .. Press(38, 48, "left"), .. Press(50, 62, "right"), .. Press(64, 66, "space"), .. Press(68, 74, "a"), .. Press(76, 82, "d"),
        .. Press(84, 88, "w"), .. Press(90, 94, "s"), .. Press(96, 98, "e"), .. Press(102, 104, "q"), .. Press(106, 108, "tab"), .. Press(110, 112, "f2"),
        .. Press(114, 116, "r"),
        .. Press(120, 122, "space"), .. Press(122, 136, "right"), Mouse(124, 760, 420), Button(125, true), Button(128, false), .. Press(138, 140, "space"),
    ];

    private static (int, string) Mouse(int frame, int x, int y) => (frame, $$"""{"cmd":"mouse","x":{{x}},"y":{{y}}}""");
    private static (int, string) Button(int frame, bool down) => (frame, $$"""{"cmd":"mouse","button":1,"down":{{(down ? "true" : "false")}}}""");
    private static (int, string) Wheel(int frame, int y) => (frame, $$"""{"cmd":"mouse","wheel_x":0,"wheel_y":{{y}}}""");
    private static (int, string)[] Press(int from, int to, string key) =>
        [(from, $$"""{"cmd":"key","key":"{{key}}","down":true}"""), (to, $$"""{"cmd":"key","key":"{{key}}","down":false}""")];

    public static IEnumerable<Test> All(Site site)
    {
        // The three modes share the C of the engine, so they are compared on one OS. On Windows one sample shows that .NET finds the engine there
        if (site.Mac) yield break;
        var games = Directory.GetDirectories(site.Path_("samples")).Where(dir => site.Linux || Path.GetFileName(dir) == "00_hello").Append(site.Path_("templates", "game"));
        foreach (var dir in games.Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);
            // A directory without one is no sample: an ignored obj/ outlives the sample it was made for
            if (Directory.GetFiles(dir, "*.csproj") is not [var project]) continue;
            yield return new Test("samples." + name + ".dotnet", ["samples"], async run => await Same(run, project, ".NET", await Prepare.GameOnDotnet(run, name, project), []));
            if (site.Linux) yield return new Test("samples." + name + ".c", ["samples"], async run => await Same(run, project, "C", await Prepare.GameInC(run, name, dir), ["--debug"]));
        }
        // A game that opens two others (App.Use), which stand outside of its own directory
        if (!site.Linux) yield break;
        var apps = site.Path_("tests", "apps");
        yield return new Test("samples.apps.c", ["samples"], async run =>
        {
            var launcher = Path.Combine(apps, "launcher");
            var program = await Prepare.GameInC(run, "apps", launcher, [.. new[] { "one", "two" }.Select(app => ($"apps/{app}/Game.csproj", Path.Combine(apps, app)))]);
            await Same(run, Path.Combine(launcher, "Launcher.csproj"), "C", program, ["--debug"], "--mount", "apps=" + apps);
        });
    }

    private sealed record Played(List<string> Lines, Dictionary<int, byte[]> Pictures);

    /// <summary>What each project did on the VM, which both tests of it compare with.</summary>
    private static readonly ConcurrentDictionary<string, Played> OnVm = new();

    // --debug: on a busy machine the first frame, which loads and compiles everything, can take longer than lub lets a frame take. .NET sets no limit
    private static async Task Same(Run run, string project, string mode, string program, string[] args, params string[] both)
    {
        await run.Site.Need("sample:" + project, async () =>
        {
            await Prepare.Lub(run);
            OnVm[project] = await Play(run, project, "VM", run.Site.Lub, [project, "--debug", .. both]);
        });
        var vm = OnVm[project];
        var other = await Play(run, project, mode, program, [.. args, .. both]);
        for (int i = 0; i < Math.Max(vm.Lines.Count, other.Lines.Count); i++)
        {
            var (a, b) = (vm.Lines.ElementAtOrDefault(i), other.Lines.ElementAtOrDefault(i));
            run.Check(a == b, $"line {i + 1} differs:\n  the VM: {a}\n  {mode}: {b}");
        }
        foreach (var (frame, picture) in vm.Pictures)
            run.Check(picture.AsSpan().SequenceEqual(other.Pictures[frame]), $"the picture of frame {frame} differs");
    }

    private static async Task<Played> Play(Run run, string project, string mode, string program, string[] game)
    {
        var dir = Path.Combine(run.Temp, mode);
        Directory.CreateDirectory(dir);
        // Without a project the paths of a game go to the directory it is started in
        var lub = run.Drive(program, run.GameArgs([.. game, "--control", "--headless", "--digest", "--readback-fixed-latency", "--fixed-dt", CsRuntime.FixedDt,
            "--state-dir", Path.Combine(dir, "state")], null), cwd: Path.GetDirectoryName(project));
        try
        {
            var at = Pictures(Path.GetFileName(Path.GetDirectoryName(project)!));
            var pictures = new Dictionary<int, byte[]>();
            int frame = 0;
            async Task RunTo(int to)
            {
                if (to == frame) return;
                var capture = at.Contains(to) ? $", \"capture\":{System.Text.Json.JsonSerializer.Serialize(Path.Combine(dir, to + ".png"))}" : "";
                await lub.Must($$"""{"cmd":"run","frames":{{to - frame}}{{capture}}}""", TimeSpan.FromMinutes(20));
                if (capture != "") pictures[to] = File.ReadAllBytes(Path.Combine(dir, to + ".png"));
                frame = to;
            }
            foreach (var stop in Input.Select(i => i.Frame).Concat(at).Distinct().Where(frame => frame <= at[^1]).Order())
            {
                await RunTo(stop);
                foreach (var (_, command) in Input.Where(i => i.Frame == stop)) await lub.Must(command);
            }
            await lub.Must("""{"cmd":"quit"}""");
            var code = await lub.Exit(TimeSpan.FromMinutes(1));
            run.Check(code == 0, mode + " exited with " + code);
            run.Check(!lub.Events.Any(e => e["event"]?.GetValue<string>() == "error"), mode + ": the game stopped in the middle of a frame");
            return new Played(lub.Lines, pictures);
        }
        finally
        {
            lub.Kill();
        }
    }
}
