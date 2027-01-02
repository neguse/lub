namespace LubTest.Tests;

/// <summary>Leaks: a sample or a game of tests/leak runs for many frames, and what it holds must not grow.
/// - It exits with 0.
/// - At shutdown no GPU resource is left: every `*_live` of the `LUB_GPU_STATS label=shutdown` line is 0.
/// - At the end no more GPU resources are live than at some time in the first half (these counts are the same on every run).
///   They are not always the same: lub lets go of what a game has not used for a while, and makes it again when the game uses it again.
/// - The resident memory of the process does not grow from the middle frame of the run to the last one by more than a limit.
///   A run of a sample first grows while it warms up, then stays flat.
///   MALLOC_PERTURB_ makes glibc write on all memory that it gives out, so a page of the heap counts from then on. Otherwise it would count only from when somebody writes on it,
///   and a run that gives back all that it takes would go on growing for thousands of frames.
///   lub runs the frames under --control, a tenth of them per command, and the memory is read while lub waits for the next command,
///   so a reading belongs to a frame, not to a share of the wall time (the build of the sample before the first frame and the warm-up take a share that changes with the load of the machine).
/// - The memory regions of the process (the lines of /proc/&lt;pid&gt;/maps), read at the same frames, do not grow either.
///   Descriptor sets of the CPU rasterizer are regions of their own, and at the limit of Linux (vm.max_map_count) the driver gets no more memory and crashes.
/// The run is on the CPU rasterizer without a display, so it is the same everywhere. Linux only: the memory is read from /proc.</summary>
public static class Leaks
{
    // Growth allowed from the middle frame to the last
    private const long RssLimitKb = 1024;
    // A frame more that waits for the rasterizer adds the descriptor sets of its draws, also late in a run
    private const int RegionLimit = 1024;

    // Too slow on the CPU rasterizer to run by default (300 frames took from 18 seconds to more than 2 minutes). They have the label leak-slow, and run only when a person selects them
    private static readonly string[] Slow =
        ["12_sfb", "14_sponza", "18_coin_pusher", "19_sdf", "22_tonton", "23_crane_game", "24_baseball", "25_bowling", "26_renderer3d", "27_many_lights", "28_ibl", "29_raytrace"];

    // These run so many times as long, to be full behind half of it:
    // - 18_coin_pusher: the coins get more until frame 4500, and with them what the rasterizer holds
    // - shader-edits: the compiler in the driver takes memory for every edit and gives it back. How much it holds at a time depends on what its threads do at the same time,
    //   so for thousands of edits the heap may still have to become a little larger than ever before
    private static readonly Dictionary<string, int> Longer = new() { ["18_coin_pusher"] = 4, ["shader-edits"] = 4 };

    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        foreach (var dir in Directory.GetDirectories(site.Path_("samples")).Order(StringComparer.Ordinal))
        {
            var project = Directory.GetFiles(dir, "*.csproj").Order(StringComparer.Ordinal).FirstOrDefault();
            if (project == null) continue;
            var name = Path.GetFileName(dir);
            bool slow = Slow.Contains(name);
            yield return new Test("leak." + name, [slow ? "leak-slow" : "leak"], run => One(run, project, "vulkan:lavapipe")) { Timeout = TimeSpan.FromHours(3), OnRequest = slow };
        }
        // The backends differ in how they send the contents of buffers to the GPU, and in what they make of a shader and when they let go of it, so these run on each of them
        foreach (var (name, project) in new[] { ("uploads", "Uploads.csproj"), ("shader-edits", "ShaderEdits.csproj") })
        {
            foreach (var pair in site.Backends)
                yield return new Test($"leak.{name}.{Site.BackendOf(pair)}", ["leak"], run => One(run, site.Path_("tests", "leak", name, project), pair)) { Timeout = TimeSpan.FromHours(3) };
        }
    }

    private static async Task One(Run run, string project, string pair)
    {
        var site = run.Site;
        await Prepare.Lub(run);
        int frames = site.LeakFrames * Longer.GetValueOrDefault(Path.GetFileName(Path.GetDirectoryName(project)!), 1);
        int tenth = Math.Max(1, frames / 10);
        var env = new Dictionary<string, string?> { ["SDL_ASSERT"] = "abort", ["MALLOC_PERTURB_"] = "1" };
        // The resident memory and the regions after each tenth of the frames
        var held = new List<(int Frame, long Kb, int Regions)>();
        // Ten lines of statistics over the run
        var lub = run.Drive(site.Lub, run.GameArgs([project, "--headless", "--control", "--fixed-dt", CsRuntime.FixedDt, "--gpu-stats", tenth.ToString()], pair), env);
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
                long kb = long.Parse(File.ReadAllText($"/proc/{lub.Id}/statm").Split(' ')[1]) * Environment.SystemPageSize / 1024;
                held.Add((done, kb, File.ReadLines($"/proc/{lub.Id}/maps").Count()));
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
        var firstHalf = perFrame.Take(perFrame.Count / 2).Select(Live).ToList();
        long Most(string count) => firstHalf.Max(live => live.GetValueOrDefault(count));
        var grown = Live(perFrame[^1]).Where(kv => kv.Value > Most(kv.Key)).Select(kv => $"{kv.Key} {Most(kv.Key)} -> {kv.Value}").ToList();
        run.Check(grown.Count == 0, "more GPU resources are live at the end than ever in the first half: " + string.Join(", ", grown));

        run.Log("resident memory by frame: " + string.Join(" ", held.Select(h => $"{h.Frame}:{h.Kb}kB")));
        run.Log("memory regions by frame: " + string.Join(" ", held.Select(h => $"{h.Frame}:{h.Regions}")));
        var middle = held[4];
        var last = held[^1];
        run.Check(last.Kb - middle.Kb <= RssLimitKb, $"resident memory grew by {last.Kb - middle.Kb} kB from frame {middle.Frame} to frame {last.Frame} (limit {RssLimitKb} kB)");
        run.Check(last.Regions - middle.Regions <= RegionLimit,
            $"the memory regions grew from {middle.Regions} at frame {middle.Frame} to {last.Regions} at frame {last.Frame} (limit {RegionLimit} more)");
    }
}
