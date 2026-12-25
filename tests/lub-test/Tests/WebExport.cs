#if WEB
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>`lub export web`: tests of tests/cs are exported, and what is written is checked.
/// The export needs the web tcs VM player (lub.js and lub.wasm) in wasm/vm next to the lub executable or in build/wasm/vm.
/// Built only with -p:Web=true (the pages are opened with the browser of the web tests).</summary>
public static class WebExport
{
    private static readonly string[] Exported = ["TestVertexPull", "TestDepthSample", "TestUiRender", "TestDupBinding", "TestWindowSize", "TestIoLibraryShipped"];

    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        // The files the game reads are in the snapshot as they are, at their paths from the project (tests/cs)
        yield return new Test("web-export.files", ["web-export"], async run =>
        {
            var dir = await Export(run);
            foreach (var stage in new[] { "", "_read" })
            {
                foreach (var kind in new[] { "vs", "fs" })
                {
                    var file = Path.Combine("data", $"test_depth_sample{stage}.{kind}.slang");
                    run.Check(File.ReadAllBytes(site.Path_("tests", "cs", file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(dir, "TestDepthSample", file))), file + " differs in the snapshot");
                }
            }
        });
        // The generated cache holds only WGSL: one shader of TestVertexPull, two of TestDepthSample, one of TestUiRender (the runtime UI)
        yield return new Test("web-export.shader-cache", ["web-export"], async run =>
        {
            var dir = await Export(run);
            static bool Wgsl(string file) => Encoding.Latin1.GetString(File.ReadAllBytes(file)).Contains("@fragment", StringComparison.Ordinal);
            string[] Cache(string name) => Directory.GetFiles(Path.Combine(dir, name, "cache", "shader"), "*.lubshader");
            int wgsl = new[] { "TestVertexPull", "TestDepthSample", "TestUiRender" }.Sum(n => Cache(n).Count(Wgsl));
            run.Check(wgsl >= 4, $"expected the WGSL of 4 shaders in the shader cache, got {wgsl}");
            var other = Exported.Where(n => Directory.Exists(Path.Combine(dir, n, "cache", "shader"))).SelectMany(Cache).Where(f => !Wgsl(f)).ToList();
            run.Check(other.Count == 0, "shader cache entries that are not WGSL: " + string.Join(" ", other));
        });
        // A page has the source of a library only where the game read it: the player in it does not compile
        yield return new Test("web-export.library", ["web-export"], async run =>
        {
            var dir = await Export(run);
            var source = Encoding.Latin1.GetString(File.ReadAllBytes(site.Path_("cs-lib", "Lub.ref.cs")));
            int Times(string name) => Packed(Path.Combine(dir, name, "index.html")).Split(source).Length - 1;
            run.Check(Times("TestDupBinding") == 0, "the page of a game that does not read cs-lib/Lub.ref.cs has it");
            run.Check(Times("TestIoLibraryShipped") == 1, $"the page of a game that reads cs-lib/Lub.ref.cs has it {Times("TestIoLibraryShipped")} times");
        });
        // In the console of the browser, only what lub could not do is an error: not what it says of how it goes, nor what the game writes
        yield return new Test("web-export.console", ["web-export"], Console_) { Timeout = TimeSpan.FromMinutes(10) };
        // The one written page, opened alone with no other file, runs the test to PASS. Its player has no slang, so the shaders come only from the cache in the page.
        // Only the tests that end with PASS are opened (the other two are judged by goldens)
        foreach (var name in new[] { "TestUiRender", "TestDupBinding", "TestWindowSize", "TestIoLibraryShipped" })
            yield return new Test("web-export.page." + name, ["web-export"], async run => await OpenPage(run, Path.Combine(await Export(run), name, "index.html")));
    }

    private static string? _dir;

    /// <summary>Exports the tests once (without a display: the export uses neither the GPU nor a window) and returns the directory of the snapshots.</summary>
    private static async Task<string> Export(Run run)
    {
        var site = run.Site;
        await site.Need("web-export", async () =>
        {
            await Prepare.Lub(run);
            var dir = Path.Combine(site.Logs, "web-export");
            foreach (var name in Exported)
                await run.Must(site.Lub, ["export", "web", Prepare.CsProject(site, name), "-o", Path.Combine(dir, name)],
                    new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null });
            _dir = dir;
        });
        return _dir!;
    }

    /// <summary>The files in a written page, the player and what the game used, one after another.</summary>
    private static string Packed(string page)
    {
        var data = Regex.Match(File.ReadAllText(page), "id=\"lub-data\">([^<]*)<").Groups[1].Value;
        using var files = new MemoryStream();
        using (var packed = new ZLibStream(new MemoryStream(Convert.FromBase64String(data)), CompressionMode.Decompress)) packed.CopyTo(files);
        return Encoding.Latin1.GetString(files.ToArray());
    }

    // Its third frame ends in an error
    private const string Stops = """
        using Lub;

        class Stops : IGame
        {
            int frames = 0;

            public void Init()
            {
            }

            public void Frame(float dt)
            {
                frames++;
                Console.WriteLine($"frame {frames}");
                List<int> none = [];
                if (frames == 3) Console.WriteLine($"{none[frames]}");
                if (frames == 5) App.Quit(0);
            }
        }
        """;

    private static async Task Console_(Run run)
    {
        await Prepare.Lub(run);
        File.WriteAllText(Path.Combine(run.Temp, "Stops.cs"), Stops);
        File.WriteAllText(Path.Combine(run.Temp, "Stops.csproj"), "<Project />");
        var dir = Path.Combine(run.Temp, "out");
        await run.Must(run.Site.Lub, ["export", "web", Path.Combine(run.Temp, "Stops.csproj"), "-o", dir],
            new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null });
        using var server = ServeAlone(run, Path.Combine(dir, "index.html"), out var url);
        var context = await (await Web.Browser(run)).NewContextAsync();
        try
        {
            var page = await context.NewPageAsync();
            var said = new List<(string Type, string Text)>();
            var last = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            page.Console += (_, m) =>
            {
                run.Log($"[{m.Type}] {m.Text}");
                lock (said) said.Add((m.Type, m.Text));
                if (m.Text == "frame 5") last.TrySetResult();
            };
            await page.GotoAsync(url);
            run.Check(await Task.WhenAny(last.Task, Task.Delay(TimeSpan.FromSeconds(60))) == last.Task, "the game did not reach its fifth frame");
            List<string> errors, others;
            lock (said) (errors, others) = ([.. said.Where(m => m.Type == "error").Select(m => m.Text)], [.. said.Where(m => m.Type == "log").Select(m => m.Text)]);
            // What stopped the game, and then the functions it was in
            run.Check(errors.Count > 1 && errors[0].StartsWith("the game stopped: ", StringComparison.Ordinal) && errors.Skip(1).All(l => l.StartsWith("  at Stops.", StringComparison.Ordinal)), "the errors in the console: " + string.Join(" | ", errors));
            run.Check(others.Contains("backend selected: webgpu") && others.Contains("frame 1"), "the other lines in the console: " + string.Join(" | ", others));
        }
        finally
        {
            await context.CloseAsync();
            server.Stop();
        }
    }

    /// <summary>Serves the page alone: every other path is 404, but for the icon of the site, which the browser asks for by itself.</summary>
    private static HttpListener ServeAlone(Run run, string file, out string url)
    {
        var html = File.ReadAllBytes(file);
        return WebTcsPlayer.Serve(run, path => path switch
        {
            "/" => (html, "text/html"),
            "/favicon.ico" => ([], "image/x-icon"),
            _ => null,
        }, out url);
    }

    private static async Task OpenPage(Run run, string file)
    {
        using var server = ServeAlone(run, file, out var url);
        var context = await (await Web.Browser(run)).NewContextAsync();
        var page = await context.NewPageAsync();
        try
        {
            // The game ends after PASS and SDL sets the canvas to 0x0, so the pixel size at the time a `canvas WxH` line appears is recorded inside the page
            await page.AddInitScriptAsync("""
                (() => {
                  const log = console.log;
                  console.log = (...args) => {
                    if (/^canvas \d+x\d+$/.test(String(args[0]))) {
                      const c = document.getElementById("canvas");
                      window.__canvasAtLine = `${c.width}x${c.height}`;
                    }
                    log.apply(console, args);
                  };
                })();
                """);
            var lines = new List<string>();
            var errors = new List<string>();
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            page.Console += (_, m) =>
            {
                // After its end, the runtime of Emscripten says as an error that the program exited
                lock (lines) (m.Type == "error" && !result.Task.IsCompleted ? errors : lines).Add(m.Text);
                run.Log(m.Text);
                if (m.Text == "PASS") result.TrySetResult("PASS");
                else if (m.Text.StartsWith("FAIL", StringComparison.Ordinal)) result.TrySetResult(m.Text);
            };
            page.PageError += (_, e) => result.TrySetResult("page error: " + e);
            await page.GotoAsync(url);
            var got = await Task.WhenAny(result.Task, Task.Delay(TimeSpan.FromSeconds(60))) == result.Task ? result.Task.Result : "timeout";
            var status = await page.Locator("#status").TextContentAsync();
            // If the test printed the size it draws at, the canvas has that many pixels
            Match? want;
            lock (lines) want = lines.Select(l => Regex.Match(l, @"^canvas (\d+)x(\d+)$")).LastOrDefault(m => m.Success);
            if (got == "PASS" && want != null)
            {
                var size = await page.EvaluateAsync<string?>("() => window.__canvasAtLine");
                var drawn = $"{want.Groups[1].Value}x{want.Groups[2].Value}";
                if (size != drawn) got = $"canvas is {size}, the game draws at {drawn}";
            }
            run.Check(got == "PASS", got + (string.IsNullOrEmpty(status) ? "" : $" (status: {status})"));
            lock (lines) run.Check(errors.Count == 0, "errors in the console of a page that runs well: " + string.Join(" | ", errors));
        }
        finally
        {
            await context.CloseAsync();
            server.Stop();
        }
    }
}
#endif
