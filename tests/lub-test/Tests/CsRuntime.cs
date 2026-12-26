using System.Text.Json;

namespace LubTest.Tests;

/// <summary>The list of the runtime tests in tests/cs (tests/cs/tests.json).</summary>
public sealed class CsList
{
    public string[] Args { get; }
    public string[] Runtime { get; }
    public string[] Visual { get; }
    public HashSet<string> DotnetSkip { get; }
    public HashSet<string> CSkip { get; }

    public CsList(Site site)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(site.Path_("tests", "cs", "tests.json")));
        string[] Names(string key) => [.. doc.RootElement.GetProperty(key).EnumerateArray().Select(e => e.GetString()!)];
        Args = Names("args");
        Runtime = Names("runtime");
        Visual = Names("visual");
        HashSet<string> Skips(string key) => [.. doc.RootElement.GetProperty(key).EnumerateObject().Select(p => p.Name)];
        DotnetSkip = Skips("dotnetSkip");
        CSkip = Skips("cSkip");
    }
}

/// <summary>The runtime tests of tests/cs: lub runs the project of the test, and the exit code is the result.
/// Each runs on every backend and device pair of the OS with the tcs VM player, and once on .NET execution and once as C (the backend is inside the C runtime, which all of them share).</summary>
public static class CsRuntime
{
    // The frame time that makes a run the same on every machine
    public const string FixedDt = "0.0166666666666667";

    public static IEnumerable<Test> All(Site site)
    {
        var list = new CsList(site);
        foreach (var name in list.Runtime)
        {
            foreach (var pair in site.Backends)
                yield return new Test($"cs.{name}.{Site.BackendOf(pair)}", ["cs", "cs-vm", Site.BackendOf(pair)], run => OnVm(run, name, pair, list.Args));
            // .NET execution and the C of tcs share the C runtime with the tcs VM player, so they are run on one OS
            if (!site.Linux) continue;
            if (!list.DotnetSkip.Contains(name)) yield return new Test($"cs.{name}.dotnet", ["cs", "cs-dotnet"], run => OnDotnet(run, name, list.Args));
            if (!list.CSkip.Contains(name)) yield return new Test($"cs.{name}.c", ["cs", "cs-c"], run => OnC(run, name, list.Args)) { Timeout = TimeSpan.FromHours(1) };
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> Entries = new();

    private sealed class Released(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    /// <summary>The runs of one entry do not overlap: some tests write files at fixed paths under the repo (tests/cs/.lub/...), and the same test on another backend
    /// or on .NET execution would write the same ones at the same time.</summary>
    private static async Task<IDisposable> OneAtATime(string entry)
    {
        var gate = Entries.GetOrAdd(entry, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        return new Released(gate);
    }

    /// <summary>Runs one entry on the tcs VM player, drawing with the backend and device pair (with --headless unless window is set), and returns the output.
    /// Fails unless it exits with 0 (and, on D3D12, unless the debug layer stays silent). SDL ends lub when it is used wrongly.</summary>
    public static async Task<Output> OnVm(Run run, string entry, string pair, IEnumerable<string> args, IDictionary<string, string?>? env = null,
        string? cwd = null, string? module = null, bool window = false)
    {
        await Prepare.Lub(run);
        // The tests of App.Use open this module, whatever they are started from
        if (module == null) await Prepare.CsTests(run);
        bool d3d12 = Site.BackendOf(pair) == "d3d12";
        bool sdlgpu = Site.BackendOf(pair) == "sdlgpu";
        // The debug layer of D3D12 reports what the backend did wrong; an error there fails the test. On SDL_GPU, SDL asserts on it
        if (d3d12 || sdlgpu) args = Run.Options(args, ["--gpu-validation"]);
        // SDL would turn on the layer of Vulkan too. It checks what SDL does, and it makes the frames slower: on a busy machine, the 20,000 draws of TestManyDraws take longer than lub lets a frame take.
        // The loader looks for layers only where VK_LAYER_PATH says, and there is nothing
        if (sdlgpu) env = new Dictionary<string, string?>(env ?? new Dictionary<string, string?>()) { ["VK_LAYER_PATH"] = Path.Combine(run.Temp, "no-layers") };
        Output output;
        string[] vmArgs = [module ?? Prepare.CsProject(run.Site, entry), .. args];
        using (await OneAtATime(entry))
            output = window ? await run.Windowed(run.Site.Lub, vmArgs, pair, env, cwd) : await run.Headless(run.Site.Lub, vmArgs, pair, env, cwd);
        run.Check(output.Ok, $"{entry} ({pair}) exited with {output.ExitCode}");
        if (d3d12)
        {
            run.Check(!System.Text.RegularExpressions.Regex.IsMatch(output.Text, @"d3d12\[[^]]*\] (CORRUPTION|ERROR):"), "the D3D12 debug layer reported errors");
            // The GPU time of each pass is measured with timestamp queries (Sys.TakeGpuPasses)
            if (entry == "TestGpuPassTime") run.Check(output.Text.Contains("gpu pass time: timed", StringComparison.Ordinal), "d3d12 did not time the GPU passes");
        }
        return output;
    }

    /// <summary>Runs one entry in one of the three ways that a game runs: "vm" (OnVm), "dotnet" (OnDotnet) or "c" (OnC).</summary>
    public static Task<Output> On(Run run, string runner, string entry, IEnumerable<string> args, IDictionary<string, string?>? env = null, bool window = false) =>
        runner switch
        {
            "vm" => OnVm(run, entry, run.Site.Backend, args, env, window: window),
            "dotnet" => OnDotnet(run, entry, args, env, window),
            _ => OnC(run, entry, args, env, window),
        };

    /// <summary>Runs one entry as the C of `tcs c`, which has no project file when it runs, and returns the output. pair: as OnVm, the first of the OS by default.</summary>
    public static async Task<Output> OnC(Run run, string entry, IEnumerable<string> args, IDictionary<string, string?>? env = null, bool window = false, string? pair = null)
    {
        var tests = await Prepare.CsTestsInC(run);
        Output output;
        using (await OneAtATime(entry))
            output = await InTestsDirectory(run, tests, entry, args, env, window, pair);
        run.Check(output.Ok, $"{entry} (C) exited with {output.ExitCode}");
        return output;
    }

    /// <summary>Runs one entry on .NET execution and returns the output.
    /// .NET execution has no project file when it runs: its relative paths go to the working directory, which is tests/cs as for the tcs VM player.
    /// pair: as OnVm, the first of the OS by default.</summary>
    public static async Task<Output> OnDotnet(Run run, string entry, IEnumerable<string> args, IDictionary<string, string?>? env = null, bool window = false, string? pair = null)
    {
        var tests = await Prepare.CsTestsOnDotnet(run);
        Output output;
        using (await OneAtATime(entry))
            output = await InTestsDirectory(run, tests, entry, args, env, window, pair);
        run.Check(output.Ok, $"{entry} (.NET) exited with {output.ExitCode}");
        return output;
    }

    private static Task<Output> InTestsDirectory(Run run, string tests, string entry, IEnumerable<string> args, IDictionary<string, string?>? env, bool window, string? pair)
    {
        string[] all = ["--entry", entry, .. args];
        var directory = run.Site.Path_("tests", "cs");
        pair ??= run.Site.Backend;
        return window ? run.Windowed(tests, all, pair, env, directory) : run.Headless(tests, all, pair, env, directory);
    }
}
