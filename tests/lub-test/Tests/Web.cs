#if WEB
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>The tests/cs tests on the web player page (player.html), opened in headless chromium with WebGPU on swiftshader.
/// The list is tests/cs/tests.json: the web runs all of runtime, visual and special, except webSkip.
/// Pass or fail is the exit code, as on native. The page returns no exit code, so the value the runtime wrote to the file that --exit-file names (in MEMFS) is read.
/// Even with exit code 0, a WebGPU validation error or a page error fails the test.
/// The visual tests capture the same frame as the native golden and end; the picture is checked by the native golden tests.
/// The site must be served first (cd web &amp;&amp; npm run preview, or npm run dev), and its address given with --web-url.
/// Built only with -p:Web=true, which adds Playwright to the runner:
///   dotnet run -p:Web=true --project tests/lub-test -- --label web --web-url http://localhost:4173/
/// The browser is CHROMIUM_PATH, else the chromium Playwright installed, else the system chromium.</summary>
public static class Web
{
    // The page is the window of the test. It is small because swiftshader takes time in proportion to the pixels drawn, but not as small as 64x64: chromium shows such a page only once a second
    private static readonly ViewportSize Small = new() { Width = 256, Height = 144 };
    private const string ExitFile = "/tmp/lub-exit";
    private const string CaptureFile = "/capture.png";

    /// <summary>What the page reported after a run.</summary>
    private sealed record Report(List<string> Log, List<string> GpuErrors, int DestroyedBuffers, int DestroyedTextures, int CaptureBytes);

    /// <summary>One opening of the page: launch arguments after the common ones, words for the game (App.Args), a script inserted before the page's own,
    /// the expected exit code, a further check of what the page reported (null if it passes), and the pixels that the display has for a unit of CSS.</summary>
    private sealed record Launch(string Label = "", string[]? Args = null, string[]? Words = null, string? Init = null,
        int ExitCode = 0, Func<Report, string?>? Check = null, string? Entry = null, int Density = 1);

    private static readonly string[] FixedDt = ["--fixed-dt", CsRuntime.FixedDt];

    // Used GPUBuffer and GPUTexture objects are freed with destroy (it fails if they are only released and left to the JS GC)
    private static string? Destroys(Report r) => r.DestroyedBuffers > 0 && r.DestroyedTextures > 0 ? null : $"no destroy: buffer {r.DestroyedBuffers}, texture {r.DestroyedTextures}";

    private static string? Captured(Report r) => r.CaptureBytes > 0 ? null : CaptureFile + " was not captured";

    /// <summary>The tests with launches other than the default one (once, with only the common arguments). The launches of a test run in order.</summary>
    private static Dictionary<string, Launch[]> Launches() => new()
    {
        ["TestFixedDt"] = [.. new[] { "0.0125", CsRuntime.FixedDt }.Select(dt => new Launch(dt, ["--fixed-dt", dt]))],
        ["TestAudioDevice"] = [new(Words: ["opens=at-once"])],
        // The test checks the capture PNG in its last frame, through the mount out (the top of the page's file system)
        ["TestReadbackCapture"] = [.. new[] { "load", "no-load" }.Select(word => new Launch(word,
            ["--capture", "/readback.png", "--capture-frame", "5", "--mount", "out=/", .. FixedDt], ["out=out/readback.png", word]))],
        ["TestBindingsDigest"] = [.. new[] { "new", "reuse", "clear" }.Select(mode => new Launch(mode, Words: ["mode=" + mode]))],
        ["TestTextureRecordingOrder"] = [new(Check: Destroys)],
        ["TestBufferRecordingOrder"] = [new(Check: Destroys)],
        // The GPU time of a pass is measured with timestamp-query (the swiftshader of chromium has it)
        ["TestGpuPassTime"] = [new(Check: r => r.Log.Any(l => l.Contains("gpu pass time: timed", StringComparison.Ordinal)) ? null : "the GPU pass times were not measured")],
        ["TestUiDensity"] = [new(Words: ["dense"], Density: 3)],
        ["TestGamepad"] = [new(Init: "mock-gamepad.js")],
        ["TestKeyMods"] = [new(Init: "mock-remapped-ctrl.js")],
        // A saving page and a reading page are opened in order: the files in save/ persist across pages (IndexedDB is shared by the pages of one browser context).
        // The game reaches /save of the page's file system through the mount top
        ["TestSaveDir"] =
        [
            new("write", ["--mount", "top=/"], ["save=write"]),
            new("read", Words: ["save=read"]),
            new("mount-fails", ["--mount", "top=/"], ["save=mount-fails"]),
            new("load-fails", Words: ["save=load-fails"], Init: "block-indexeddb.js"),
        ],
        ["TestXrCapture"] = [new(Args: ["--capture", "/xr.png", "--capture-frame", "4", "--mount", "out=/"], Words: ["out=out/xr.png"], Init: "mock-xr.js")],
        ["TestXrColors"] = [new(Args: ["--capture", "/xr.png", "--capture-frame", "6", "--mount", "out=/"], Words: ["out=out/xr.png"], Init: "mock-xr.js")],
    };

    public static IEnumerable<Test> All(Site site)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(site.Path_("tests", "cs", "tests.json")));
        var root = doc.RootElement;
        string[] Names(string key) => [.. root.GetProperty(key).EnumerateArray().Select(e => e.GetString()!)];
        string[] common = Names("args"), visual = Names("visual");
        string[] all = [.. Names("runtime"), .. visual, .. root.GetProperty("special").EnumerateObject().Select(p => p.Name)];
        var skip = root.GetProperty("webSkip").EnumerateObject().Select(p => p.Name).ToHashSet();
        var launches = Launches();
        foreach (var name in visual)
            launches[name] = [new(Args: ["--capture", CaptureFile, "--capture-frame", "30", .. FixedDt], Check: Captured)];
        var unknown = launches.Keys.Concat(skip).Where(n => !all.Contains(n)).ToList();
        if (unknown.Count > 0) throw new InvalidOperationException("not in tests/cs/tests.json: " + string.Join(" ", unknown));
        foreach (var name in all)
        {
            if (skip.Contains(name)) continue;
            var runs = launches.GetValueOrDefault(name) ?? [new()];
            yield return new Test("web." + name, ["web"], run => One(run, name, common, runs)) { Timeout = TimeSpan.FromMinutes(10) };
        }
        // The judging works: a player that fails to start writes exit code 1 (so a 0 is not read as a pass)
        yield return new Test("web.TestMissingEntry", ["web"], run => One(run, "TestMissingEntry", common, [new(ExitCode: 1)])) { Timeout = TimeSpan.FromMinutes(10) };
        // What WebGPU cannot do ends the player there too
        yield return new Test("web.backend-options", ["web"], run => One(run, "TestIndexedDraw", common,
            [.. new[] { "--gpu-validation", "--vulkan-render-pass" }.Select(option => new Launch(option, [option], ExitCode: 1,
                Check: r => r.Log.Any(l => l.Contains($"lub: {option} needs the backend vulkan", StringComparison.Ordinal) && l.Contains("not webgpu", StringComparison.Ordinal)) ? null : "no line says that WebGPU cannot do it"))])) { Timeout = TimeSpan.FromMinutes(10) };
    }

    private static readonly SemaphoreSlim Starting = new(1, 1);
    private static IBrowser? _browser;
    private static Dictionary<string, string>? _files;

    /// <summary>One browser for all the web tests. Each test opens a context of its own in it and closes it at the end.
    /// The pages of one context share its HTTP cache, which is in memory and too small to hold the slang wasm.
    /// A server that compresses the slang wasm sends it without a length, so the cache starts to store it and fails partway, and then every page but one of those reading it at the same time fails to load it.</summary>
    public static async Task<IBrowser> Browser(Run run)
    {
        await Starting.WaitAsync();
        try
        {
            if (_browser != null) return _browser;
            var playwright = await Playwright.CreateAsync();
            string?[] candidates = [Environment.GetEnvironmentVariable("CHROMIUM_PATH"), playwright.Chromium.ExecutablePath, "/usr/bin/chromium", "/usr/bin/google-chrome"];
            var executable = candidates.FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));
            run.Check(executable != null, "no chromium was found (set CHROMIUM_PATH)");
            run.Log("chromium: " + executable);
            return _browser = await playwright.Chromium.LaunchAsync(new()
            {
                ExecutablePath = executable,
                Headless = Environment.GetEnvironmentVariable("HEADLESS") != "0",
                Args =
                [
                    // WebGPU with swiftshader (Vulkan): what the tests draw with
                    "--enable-unsafe-webgpu", "--enable-features=Vulkan,WebGPU", "--use-vulkan=swiftshader", "--use-angle=swiftshader", "--disable-vulkan-fallback-to-gl-for-testing",
                    // Audio goes to a fake output, so that the Web Audio clock advances on a machine with no audio device or one that does not respond.
                    // AudioContext suspend() and resume() complete asynchronously as the spec says (close() rejects the promises that have not completed).
                    // Always on, so the behavior does not change with the browser version or experimental settings
                    "--disable-audio-output", "--enable-blink-features=AudioContextAsyncStateTransitions",
                    "--no-sandbox",
                ],
            });
        }
        finally
        {
            Starting.Release();
        }
    }

    /// <summary>The files the tests read, as base64 by their path in the page's file system, which has the layout of the repository from its root.
    /// tests/cs is one program, so every test is given every file that any C# in tests/cs may read: the paths are picked from the C# string literals,
    /// and those that do not exist (such as the ones made at run time) are left out. Io.LoadText and LoadBytes read them by the same paths, relative to tests/cs (the project of the module).
    /// The module of all of tests/cs goes with them; the entry is chosen with --entry.</summary>
    private static Dictionary<string, string> Files(Site site)
    {
        var files = new Dictionary<string, string>();
        var project = site.Path_("tests", "cs");
        foreach (var source in Directory.GetFiles(project, "*.cs").Order(StringComparer.Ordinal))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(source), "\"((?:[\\w.-]+/)*[\\w.-]+)\""))
            {
                var path = Path.GetFullPath(Path.Combine(project, m.Groups[1].Value));
                var key = "/" + Path.GetRelativePath(site.Root, path).Replace('\\', '/');
                if (!files.ContainsKey(key) && File.Exists(path)) files[key] = Convert.ToBase64String(File.ReadAllBytes(path));
            }
        }
        files["/tests/cs/all.tcsb"] = Convert.ToBase64String(File.ReadAllBytes(Prepare.AllTcsb(site)));
        return files;
    }

    public static string Script(Site site, string name) => "(() => {\n" + File.ReadAllText(site.Path_("tests", "lub-test", "Web", name)) + "\n})();";

    /// <summary>One entry of tests/cs on the page, with these words for it. What it prints is in the log of the run.</summary>
    public static Task One(Run run, string entry, params string[] words) => One(run, entry, [], [new(Words: words)]);

    private static async Task One(Run run, string name, string[] common, Launch[] launches)
    {
        run.Check(run.Site.WebUrl != null, "give the address of the served site with --web-url (cd web && npm run preview)");
        await Prepare.CsTests(run);
        lock (Starting) _files ??= Files(run.Site);
        var failures = new List<string>();
        var context = await (await Browser(run)).NewContextAsync(new() { ViewportSize = Small });
        try
        {
            foreach (var launch in launches)
            {
                var errors = await Open(run, context, name, common, launch);
                failures.AddRange(errors.Select(e => (launch.Label == "" ? "" : launch.Label + ": ") + e));
            }
        }
        finally
        {
            await context.CloseAsync();
        }
        run.Check(failures.Count == 0, string.Join("; ", failures.Take(5)));
    }

    /// <summary>Opens the page, starts the player with setFiles, and waits until the exit code file is written or the page fails. Returns what is wrong (nothing if it passed).</summary>
    private static async Task<List<string>> Open(Run run, IBrowserContext context, string name, string[] common, Launch launch)
    {
        var site = run.Site;
        var page = await context.NewPageAsync();
        var pageErrors = new List<string>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Console += (_, m) => run.Log($"[{m.Type}] {m.Text}");
        page.PageError += (_, e) =>
        {
            lock (pageErrors) pageErrors.Add(e);
            failed.TrySetResult();
        };
        try
        {
            if (launch.Density != 1)
                await (await context.NewCDPSessionAsync(page)).SendAsync("Emulation.setDeviceMetricsOverride",
                    new() { ["width"] = Small.Width, ["height"] = Small.Height, ["deviceScaleFactor"] = launch.Density, ["mobile"] = false });
            await page.AddInitScriptAsync(Script(site, "instrument.js"));
            if (launch.Init != null) await page.AddInitScriptAsync(Script(site, launch.Init));
            await page.GotoAsync(site.WebUrl!.TrimEnd('/') + "/player.html", new() { WaitUntil = WaitUntilState.Load });
            var entry = launch.Entry ?? name;
            string[] argv = ["tests/cs/all.tcsb", "--entry", entry, "--exit-file", ExitFile, .. common, .. launch.Args ?? [], .. launch.Words is { } words ? ["--", .. words] : Array.Empty<string>()];
            // The module stays base64 (the page decodes .tcsb itself); the other files become bytes here
            await page.EvaluateAsync("""
                ({ files, entry, argv }) => {
                  const decoded = {};
                  for (const [path, content] of Object.entries(files)) {
                    if (path.endsWith(".tcsb")) { decoded[path] = content; continue; }
                    const raw = atob(content);
                    const bytes = new Uint8Array(raw.length);
                    for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
                    decoded[path] = bytes;
                  }
                  window.postMessage({ type: "setFiles", files: decoded, entry, argv }, "*");
                }
                """, new { files = _files, entry, argv });
            const string readExit = "(file) => { try { return window.FS.readFile(file, { encoding: 'utf8' }); } catch { return null; } }";
            var exited = page.WaitForFunctionAsync(readExit, ExitFile, new() { PollingInterval = 50, Timeout = 60000 });
            await Task.WhenAny(exited, failed.Task);
            // Even when the wait stops on a page error, an exit code that is already written is used
            string? code = null;
            try
            {
                code = await page.EvaluateAsync<string?>(readExit, ExitFile);
            }
            catch (PlaywrightException e)
            {
                run.Log("reading the exit code: " + e.Message);
            }
            // Validation errors arrive asynchronously from the GPU process: those of the commands issued so far arrive before the work of the queue completes
            var report = await page.EvaluateAsync<JsonElement>("""
                async (capture) => {
                  await window.__lub.device?.queue.onSubmittedWorkDone();
                  await new Promise((resolve) => setTimeout(resolve, 0));
                  let captureBytes = 0;
                  try { captureBytes = window.FS.stat(capture).size; } catch {}
                  return { log: window.__lub.log, gpuErrors: window.__lub.gpuErrors, destroyed: window.__lub.destroyed, captureBytes };
                }
                """, CaptureFile);
            List<string> Strings(string key) => [.. report.GetProperty(key).EnumerateArray().Select(e => e.GetString() ?? "")];
            var r = new Report(Strings("log"), Strings("gpuErrors"), report.GetProperty("destroyed").GetProperty("buffer").GetInt32(),
                report.GetProperty("destroyed").GetProperty("texture").GetInt32(), report.GetProperty("captureBytes").GetInt32());
            foreach (var line in r.Log) run.Log(line);
            var errors = new List<string>();
            if (code == null) errors.Add("did not exit");
            else if (code.Trim() != launch.ExitCode.ToString()) errors.Add($"exit code {code.Trim()}, want {launch.ExitCode}");
            errors.AddRange(r.GpuErrors.Select(e => "[webgpu-validation] " + e));
            lock (pageErrors) errors.AddRange(pageErrors.Select(e => "[pageerror] " + e));
            if (launch.Check?.Invoke(r) is { } extra) errors.Add(extra);
            return errors;
        }
        catch (Exception e) when (e is PlaywrightException or TimeoutException)
        {
            return ["threw: " + e.Message];
        }
        finally
        {
            await page.CloseAsync();
        }
    }
}
#endif
