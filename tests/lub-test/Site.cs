using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace LubTest;

/// <summary>Where the tests run: the repo, the build directory, the OS, and the preparations shared by tests.</summary>
public sealed class Site
{
    public string Root { get; }
    public string Build { get; }
    public bool Windows { get; } = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public bool Mac { get; } = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    public bool Linux => !Windows && !Mac;
    /// <summary>linux, macos or windows (the names `lub export` takes).</summary>
    public string Os => Windows ? "windows" : Mac ? "macos" : "linux";
    public int Jobs { get; }
    public bool UpdateGoldens { get; init; }
    /// <summary>The targets of the lub build are taken as they are, without asking cmake to bring them up to date (--no-build): for a build made elsewhere.</summary>
    public bool NoBuild { get; init; }
    /// <summary>The release kit to test (--kit): lub-<target>.tar.gz or lub-<target>.zip.</summary>
    public string? Kit { get; init; }
    /// <summary>The address of the served web site, for the tests on the player page (--web-url, or the environment variable LUB_URL).</summary>
    public string? WebUrl { get; init; }
    /// <summary>How many frames the leak tests run (--leak-frames).</summary>
    public int LeakFrames { get; init; } = 3000;
    /// <summary>How many inputs the fuzz tests generate, and the first seed (--fuzz-count, --fuzz-seed). null for the default of each test.</summary>
    public int? FuzzCount { get; init; }
    public int? FuzzSeed { get; init; }
    public string Logs { get; }

    private readonly ConcurrentDictionary<string, Lazy<Task>> _prepared = new();
    private readonly SemaphoreSlim _cmake = new(1, 1);
    private readonly SemaphoreSlim _dotnetBuild = new(1, 1);
    private int _display = 300;

    public Site(string root, string? build, int jobs, string? logs)
    {
        Root = root;
        Build = Path.GetFullPath(build ?? Path.Combine(root, Windows ? "build-release" : Mac ? "build-mac" : "build-release-linux"));
        Jobs = jobs;
        Logs = Path.GetFullPath(logs ?? Path.Combine(Path.GetTempPath(), "lub-test-" + Environment.ProcessId));
        Directory.CreateDirectory(Logs);
    }

    public string Path_(params string[] parts) => Path.Combine([Root, .. parts]);

    /// <summary>An executable in the build directory (`lub`, a smoke test).</summary>
    public string Exe(string name) => Path.Combine(Build, Windows ? name + ".exe" : name);

    public string Lub => Exe("lub");

    /// <summary>The graphics backend and device pairs the tests draw with here, as LUB_BACKEND takes them.
    /// Where the OS has a CPU rasterizer the tests draw with it, so that what they draw is the same on every machine: Linux Mesa lavapipe (both backends render through it), Windows WARP.
    /// macOS draws with the real GPU. Linux without lavapipe draws with the machine's Vulkan driver, and its captures do not match the goldens.
    /// A test is named and labeled by the backend part, as the goldens are.</summary>
    public string[] Backends => Windows ? ["d3d12:warp"] : Mac ? ["metal"] : Lavapipe ? ["sdlgpu:lavapipe", "vulkan:lavapipe"] : ["sdlgpu", "vulkan"];

    /// <summary>The pair used when a test needs only one.</summary>
    public string Backend => Backends[0];

    /// <summary>The pair of Backends that draws with the backend.</summary>
    public string Pair(string backend) => Backends.First(pair => BackendOf(pair) == backend);

    /// <summary>The backend part of a pair ("vulkan" of "vulkan:lavapipe").</summary>
    public static string BackendOf(string pair) => pair.Split(':')[0];

    /// <summary>Runs a preparation once, however many tests ask for it. A failed preparation fails every test that asked.</summary>
    public Task Need(string key, Func<Task> prepare) =>
        _prepared.GetOrAdd(key, _ => new Lazy<Task>(async () =>
        {
            try { await prepare(); }
            catch (TestFailed e) { throw new TestFailed($"the preparation `{key}` failed ({e.Message}); its output is in the log of the first test that needed it"); }
        })).Value;

    /// <summary>One cmake --build at a time on the build directory.</summary>
    public async Task<T> WithCmake<T>(Func<Task<T>> action)
    {
        await _cmake.WaitAsync();
        try { return await action(); }
        finally { _cmake.Release(); }
    }

    /// <summary>One dotnet build at a time. The projects share references (src/tcs-system, src/tcs, dotnet/Lub), and each build writes the obj/ of the projects it references:
    /// two builds that reach the same project at once remove and copy the same files, and one of them fails with MSB3030 (Could not copy the file ... because it was not found).</summary>
    public async Task<T> WithDotnetBuild<T>(Func<Task<T>> action)
    {
        await _dotnetBuild.WaitAsync();
        try { return await action(); }
        finally { _dotnetBuild.Release(); }
    }

    /// <summary>An X display number for an Xvfb of one run. Never given twice: a server that is still shutting down holds its number, and a new one with the same number fails to start.</summary>
    public int TakeDisplay() => Interlocked.Increment(ref _display);

    /// <summary>Whether Mesa lavapipe (the CPU Vulkan the Linux captures are defined by) is installed.</summary>
    public bool Lavapipe { get; } = Directory.Exists("/usr/share/vulkan/icd.d") && Directory.GetFiles("/usr/share/vulkan/icd.d", "lvp_icd*.json").Length > 0;

    /// <summary>The manifest of the SwiftShader Vulkan ICD that Chrome brings (Google Chrome, or a Chromium of Playwright). null if there is none.</summary>
    public string? SwiftShader { get; } = OperatingSystem.IsLinux()
        ? new[] { "/opt/google/chrome" }
            .Concat(Directory.Exists(Playwright) ? Directory.GetDirectories(Playwright).Order(StringComparer.Ordinal).SelectMany(Directory.GetDirectories) : [])
            .Select(dir => Path.Combine(dir, "vk_swiftshader_icd.json")).FirstOrDefault(File.Exists)
        : null;

    private static string Playwright => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright");

    /// <summary>How to start a program that opens a window where there may be no display: fills env, and returns the program and the arguments to start.
    /// The program draws with the pair that env or the environment names in LUB_BACKEND, else with the first of Backends.
    /// On Linux the window goes to the display that is there, else to an X server of its own (xvfb-run), else nowhere (SDL_VIDEO_DRIVER=offscreen).
    /// Without lavapipe the window always goes nowhere.</summary>
    public (string Program, string[] Arguments) Headless(string exe, string[] args, IDictionary<string, string?> env)
    {
        if (!env.ContainsKey("LUB_BACKEND") && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LUB_BACKEND"))) env["LUB_BACKEND"] = Backend;
        if (!Linux) return (exe, args);
        if (!Lavapipe)
        {
            env.TryAdd("SDL_VIDEO_DRIVER", "offscreen");
            return (exe, args);
        }
        string? Current(string name) => env.TryGetValue(name, out var set) ? set : Environment.GetEnvironmentVariable(name);
        if (Current("DISPLAY") is { Length: > 0 } || Current("WAYLAND_DISPLAY") is { Length: > 0 }) return (exe, args);
        if (Which("xvfb-run") == null)
        {
            env.TryAdd("SDL_VIDEO_DRIVER", "offscreen");
            return (exe, args);
        }
        // xvfb-run -a races when instances start at the same time (two pick the same display), so each run gets a number of its own
        return ("xvfb-run", ["-n", TakeDisplay().ToString(), exe, .. args]);
    }

    public static string? Which(string name)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            foreach (var ext in RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? new[] { ".exe", ".cmd", ".bat", "" } : [""])
            {
                var path = Path.Combine(dir, name + ext);
                if (File.Exists(path)) return path;
            }
        }
        return null;
    }
}
