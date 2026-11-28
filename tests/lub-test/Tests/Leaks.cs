namespace LubTest.Tests;

/// <summary>Leaks: a sample runs for many frames, and what it holds must not grow.
/// - It exits with 0.
/// - At shutdown no GPU resource is left: every `*_live` of the `LUB_GPU_STATS label=shutdown` line is 0.
/// - The counts of live GPU resources are the same halfway and at the end (these counts are the same on every run).
/// - The resident memory of the process does not grow from the third quarter of the run to the last one by more than a limit
///   (medians, so the capture at the end does not count). A run of a sample first grows while it warms up, then stays flat.
/// The run is on the CPU rasterizer without a display, so it is the same everywhere. Linux only: the memory is read from /proc.</summary>
public static class Leaks
{
    // Growth allowed from the third quarter to the last. Over 3000 frames the samples grew by 0 to 0.5 MB when measured
    private const long RssLimitKb = 1024;

    // Too slow on the CPU rasterizer to run by default (300 frames took from 18 seconds to more than 2 minutes). They have the label leak-slow, and run only when a person selects them
    private static readonly string[] Slow =
        ["12_sfb", "14_sponza", "18_coin_pusher", "19_sdf", "22_tonton", "23_crane_game", "24_baseball", "25_bowling", "26_renderer3d"];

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
        run.Check(site.Lavapipe != null, "the leak tests need Mesa lavapipe (install vulkan-swrast on Arch, mesa-vulkan-drivers on Debian)");
        int frames = site.LeakFrames;
        var env = await Prepare.TcsEnv(run);
        env["VK_ICD_FILENAMES"] = site.Lavapipe;
        env["VK_DRIVER_FILES"] = site.Lavapipe;
        env["SDL_VIDEO_DRIVER"] = "offscreen";
        env["DISPLAY"] = null;
        env["WAYLAND_DISPLAY"] = null;
        env["SDL_ASSERT"] = "abort";
        // Ten lines of statistics over the run
        env["LUB_GPU_STATS_EVERY"] = Math.Max(1, frames / 10).ToString();
        var lub = run.Start(site.Lub, [project, "--capture", Path.Combine(run.Temp, "end.png"), "--capture-frame", frames.ToString(), "--fixed-dt", CsRuntime.FixedDt], env);
        var rss = new List<long>();
        while (lub.Running)
        {
            try
            {
                // statm: total and resident size, in pages
                rss.Add(long.Parse(File.ReadAllText($"/proc/{lub.Id}/statm").Split(' ')[1]) * Environment.SystemPageSize / 1024);
            }
            catch (Exception e) when (e is IOException or FormatException or IndexOutOfRangeException) { }
            await Task.Delay(100);
        }
        await lub.Wait(TimeSpan.FromSeconds(30));
        run.Check(lub.ExitCode == 0, "lub exited with " + lub.ExitCode);

        static Dictionary<string, long> Live(string line) => line.Split(' ').Select(kv => kv.Split('=')).Where(kv => kv.Length == 2 && kv[0].EndsWith("_live", StringComparison.Ordinal))
            .ToDictionary(kv => kv[0], kv => long.Parse(kv[1]));
        var lines = lub.Text.Split('\n').Where(l => l.StartsWith("LUB_GPU_STATS ", StringComparison.Ordinal)).ToList();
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

        run.Check(rss.Count >= 8, "too few memory samples: " + rss.Count);
        static long Median(IEnumerable<long> values)
        {
            var sorted = values.Order().ToList();
            return sorted[sorted.Count / 2];
        }
        long third = Median(rss.Skip(rss.Count / 2).Take(rss.Count / 4)), last = Median(rss.Skip(rss.Count * 3 / 4));
        run.Log($"resident memory: {third} kB in the third quarter, {last} kB in the last ({rss.Count} samples)");
        run.Check(last - third <= RssLimitKb, $"resident memory grew by {last - third} kB from the third quarter to the last (limit {RssLimitKb} kB)");
    }
}
