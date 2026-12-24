namespace LubTest.Tests;

/// <summary>Leaks: a sample runs for many frames, and what it holds must not grow.
/// - It exits with 0.
/// - At shutdown no GPU resource is left: every `*_live` of the `LUB_GPU_STATS label=shutdown` line is 0.
/// - The counts of live GPU resources are the same halfway and at the end (these counts are the same on every run).
/// - The resident memory of the process does not grow from the middle frame of the run to the last one by more than a limit.
///   A run of a sample first grows while it warms up, then stays flat.
///   lub runs the frames under --control, a tenth of them per command, and the memory is read while lub waits for the next command,
///   so a reading belongs to a frame, not to a share of the wall time (the build of the sample before the first frame and the warm-up take a share that changes with the load of the machine).
/// The run is on the CPU rasterizer without a display, so it is the same everywhere. Linux only: the memory is read from /proc.</summary>
public static class Leaks
{
    // Growth allowed from the middle frame to the last
    private const long RssLimitKb = 1024;

    // Too slow on the CPU rasterizer to run by default (300 frames took from 18 seconds to more than 2 minutes). They have the label leak-slow, and run only when a person selects them
    private static readonly string[] Slow =
        ["12_sfb", "14_sponza", "18_coin_pusher", "19_sdf", "22_tonton", "23_crane_game", "24_baseball", "25_bowling", "26_renderer3d"];

    // These run so many times as long, to be full behind half of it: the coins of 18_coin_pusher get more until frame 4500, and with them what the rasterizer holds
    private static readonly Dictionary<string, int> Longer = new() { ["18_coin_pusher"] = 4 };

    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        foreach (var dir in Directory.GetDirectories(site.Path_("samples")).Order(StringComparer.Ordinal))
        {
            var project = Directory.GetFiles(dir, "*.csproj").Order(StringComparer.Ordinal).FirstOrDefault();
            if (project == null) continue;
            var name = Path.GetFileName(dir);
            bool slow = Slow.Contains(name);
            yield return new Test("leak." + name, [slow ? "leak-slow" : "leak"], run => One(run, project)) { Timeout = TimeSpan.FromHours(3), OnRequest = slow };
        }
    }

    private static async Task One(Run run, string project)
    {
        var site = run.Site;
        await Prepare.Lub(run);
        int frames = site.LeakFrames * Longer.GetValueOrDefault(Path.GetFileName(Path.GetDirectoryName(project)!), 1);
        int tenth = Math.Max(1, frames / 10);
        var env = new Dictionary<string, string?>();
        env["SDL_ASSERT"] = "abort";
        // Ten lines of statistics over the run
        env["LUB_GPU_STATS_EVERY"] = tenth.ToString();
        // The resident memory after each tenth of the frames (the frame, kB)
        var rss = new List<(int Frame, long Kb)>();
        var lub = run.Drive(site.Lub, run.GameArgs([project, "--headless", "--control", "--fixed-dt", CsRuntime.FixedDt], "vulkan:lavapipe"), env);
        try
        {
            // The first frame waits for the first build of the sample. The test's timeout bounds the frames
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            int done = 1;
            for (int k = 1; k <= 10; k++)
            {
                int to = k == 10 ? frames : k * tenth;
                if (to > done)
                {
                    await lub.Must($$"""{"cmd":"run","frames":{{to - done}}}""", TimeSpan.FromHours(3));
                    done = to;
                }
                // statm: total and resident size, in pages
                rss.Add((done, long.Parse(File.ReadAllText($"/proc/{lub.Id}/statm").Split(' ')[1]) * Environment.SystemPageSize / 1024));
            }
            await lub.Must("""{"cmd":"quit"}""");
            var code = await lub.Exit(TimeSpan.FromMinutes(1));
            run.Check(code == 0, "lub exited with " + code);
        }
        finally
        {
            lub.Kill();
        }

        static Dictionary<string, long> Live(string line) => line.Split(' ').Select(kv => kv.Split('=')).Where(kv => kv.Length == 2 && kv[0].EndsWith("_live", StringComparison.Ordinal))
            .ToDictionary(kv => kv[0], kv => long.Parse(kv[1]));
        var lines = lub.Stderr.Split('\n').Where(l => l.StartsWith("LUB_GPU_STATS ", StringComparison.Ordinal)).ToList();
        var shutdown = lines.LastOrDefault(l => l.Contains("label=shutdown", StringComparison.Ordinal));
        run.Check(shutdown != null, "lub printed no GPU statistics at shutdown");
        var left = Live(shutdown!).Where(kv => kv.Value != 0).Select(kv => kv.Key + "=" + kv.Value).ToList();
        run.Check(left.Count == 0, "GPU resources left at shutdown: " + string.Join(" ", left));
        var perFrame = lines.Where(l => l.Contains("label=frame", StringComparison.Ordinal)).ToList();
        run.Check(perFrame.Count >= 4, "too few lines of GPU statistics: " + perFrame.Count);
        var half = Live(perFrame[perFrame.Count / 2 - 1]);
        var end = Live(perFrame[^1]);
        var grown = end.Where(kv => half.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => $"{kv.Key} {half.GetValueOrDefault(kv.Key)} -> {kv.Value}").ToList();
        run.Check(grown.Count == 0, "the counts of live GPU resources changed between half way and the end: " + string.Join(", ", grown));

        run.Log("resident memory by frame: " + string.Join(" ", rss.Select(r => $"{r.Frame}:{r.Kb}kB")));
        var middle = rss[4];
        var last = rss[^1];
        run.Check(last.Kb - middle.Kb <= RssLimitKb, $"resident memory grew by {last.Kb - middle.Kb} kB from frame {middle.Frame} to frame {last.Frame} (limit {RssLimitKb} kB)");
    }
}
