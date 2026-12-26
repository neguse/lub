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
    private static readonly string[] Exported = ["TestVertexPull", "TestDepthSample", "TestUiRender", "TestDupBinding", "TestIoLibraryShipped"];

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
        // The display is the window of the game, and MaxPixelDensity caps its pixels
        yield return new Test("web-export.window", ["web-export"], run => Window(run, "", 3)) { Timeout = TimeSpan.FromMinutes(10) };
        yield return new Test("web-export.window-density", ["web-export"], run => Window(run, "MaxPixelDensity = 2", 2)) { Timeout = TimeSpan.FromMinutes(10) };
        // The one written page, opened alone with no other file, runs the test to PASS. Its player has no slang, so the shaders come only from the cache in the page.
        // Only the tests that end with PASS are opened (the other two are judged by goldens)
        foreach (var name in new[] { "TestUiRender", "TestDupBinding", "TestIoLibraryShipped" })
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

    /// <summary>Exports a game that a test wrote, and returns its page.</summary>
    private static async Task<string> ExportGame(Run run, string name, string source)
    {
        await Prepare.Lub(run);
        var project = Path.Combine(run.Temp, name);
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, name + ".cs"), source);
        File.WriteAllText(Path.Combine(project, name + ".csproj"), "<Project />");
        var dir = Path.Combine(run.Temp, name + "-web");
        await run.Must(run.Site.Lub, ["export", "web", Path.Combine(project, name + ".csproj"), "-o", dir],
            new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null });
        return Path.Combine(dir, "index.html");
    }

    private static async Task Console_(Run run)
    {
        using var server = ServeAlone(run, await ExportGame(run, "Stops", Stops), out var url);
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

    // Writes the size it draws at and the resize that told of it, where the mouse goes down, and when the button of its UI is pressed. The key R makes it anew, and it does not call App.Config again
    private const string Watches = """
        using Lub;

        class Watches : IGame
        {
            int width = 0;
            int height = 0;

            public void Init()
            {
                if (Io.LoadText("save/watches/anew.txt").Text == null) App.Config(new ConfigOptions { Width = 640, Height = 360, SETTING });
            }

            public void Frame(float dt)
            {
                var told = "";
                foreach (var e in Input.Events())
                {
                    if (e is WindowResizeEvent resized) told = $", resized to {resized.Width}x{resized.Height}";
                    if (e is MouseDownEvent down) Console.WriteLine($"down at {down.Position.X},{down.Position.Y}");
                    if (e is KeyDownEvent key && key.Key == Key.R)
                    {
                        if (Io.SaveText("save/watches/anew.txt", "yes") is { } error) Console.WriteLine(error);
                        App.Restart(App.Self);
                    }
                }
                var (w, h) = Gfx.Size();
                if (w != width || h != height || told != "") Console.WriteLine($"size {w}x{h}{told}");
                width = w;
                height = h;
                // The button begins at 98,47: behind the padding of the window, and below its title
                Ui.SetNextWindow(90, 20, 100, 60);
                if (Ui.BeginWindow("ui") && Ui.Button("button")) Console.WriteLine("pressed the button");
                Ui.EndWindow();
                Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
                Ui.Render();
                Gfx.EndPass();
            }
        }
        """;

    /// <summary>The page on a phone whose display has 3 pixels in each unit of CSS, for a game that draws with density of them.</summary>
    private static async Task Window(Run run, string setting, int density)
    {
        using var server = ServeAlone(run, await ExportGame(run, "Watches", Watches.Replace("SETTING", setting, StringComparison.Ordinal)), out var url);
        var context = await (await Web.Browser(run)).NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 }, DeviceScaleFactor = 3 });
        try
        {
            var page = await context.NewPageAsync();
            var said = new List<string>();
            var errors = new List<string>();
            page.Console += (_, m) =>
            {
                run.Log($"[{m.Type}] {m.Text}");
                lock (said) (m.Type == "error" ? errors : said).Add(m.Text);
            };
            page.PageError += (_, e) =>
            {
                run.Log("[pageerror] " + e);
                lock (said) errors.Add(e);
            };
            // Waits for a line of the game, and then for the canvas, which is the picture stretched over its box
            async Task Expect(string what, string line, int x, int y, int w, int h)
            {
                for (var end = DateTime.Now.AddSeconds(60); ; await Task.Delay(50))
                {
                    string last;
                    lock (said) last = said.LastOrDefault(l => l.StartsWith("size ", StringComparison.Ordinal) || l.StartsWith("down ", StringComparison.Ordinal) || l.StartsWith("pressed ", StringComparison.Ordinal)) ?? "nothing";
                    var canvas = await page.EvaluateAsync<string>("""
                        () => {
                          const c = document.getElementById("canvas"), r = c.getBoundingClientRect(), all = document.documentElement;
                          return `${c.width}x${c.height} in ${r.x},${r.y} ${r.width}x${r.height}, the page ${all.scrollWidth <= innerWidth && all.scrollHeight <= innerHeight ? "stands" : "scrolls"}`;
                        }
                        """);
                    var want = $"{w * density}x{h * density} in {x},{y} {w}x{h}, the page stands";
                    if (last == line && canvas == want) return;
                    run.Check(DateTime.Now < end, $"{what}: the game wrote `{last}`, not `{line}`, and the canvas is {canvas}, not {want}");
                }
            }
            string Size(int w, int h) => $"size {w * density}x{h * density}";
            string Resized(int w, int h) => $"{Size(w, h)}, resized to {w * density}x{h * density}";
            // Presses the button of the UI, whose place in the picture is the same whatever its density is
            async Task Press(string what, int x, int y, int w, int h)
            {
                await page.Mouse.MoveAsync(x + 100, y + 50);
                await page.Mouse.DownAsync();
                await Expect(what, $"down at {100 * density},{50 * density}", x, y, w, h);
                await page.Mouse.UpAsync();
                await Expect(what, "pressed the button", x, y, w, h);
            }

            // What a notch and the home bar cover
            var browser = await context.NewCDPSessionAsync(page);
            Task Cover(int top, int side, int bottom) =>
                browser.SendAsync("Emulation.setSafeAreaInsetsOverride", new() { ["insets"] = new { top, left = side, right = side, bottom } });

            await page.GotoAsync(url);
            // Until App.Config the game draws with all pixels of the display
            await Expect("at the start", density == 3 ? Size(390, 844) : Resized(390, 844), 0, 0, 390, 844);
            await Press("pressed", 0, 0, 390, 844);
            await Cover(47, 0, 34);
            await Expect("below a notch", Resized(390, 763), 0, 47, 390, 763);
            await Press("pressed below the notch", 0, 47, 390, 763);
            await Cover(0, 47, 21);
            await page.SetViewportSizeAsync(844, 390);
            await Expect("turned on its side", Resized(750, 369), 47, 0, 750, 369);
            // The page may lay the canvas out anew at any time
            await page.EvaluateAsync("() => { const c = document.getElementById('canvas'); c.style.width = '400px'; c.style.height = '200px'; }");
            await Expect("laid out by the page", Resized(400, 200), 47, 0, 400, 200);
            await Press("pressed in the new box", 47, 0, 400, 200);
            // The settings of the last App.Config are gone
            density = 3;
            await page.Keyboard.PressAsync("r");
            await Expect("made anew", Size(400, 200), 47, 0, 400, 200);
            // The same page on a display with one pixel in each unit
            density = 1;
            await browser.SendAsync("Emulation.setDeviceMetricsOverride", new() { ["width"] = 844, ["height"] = 390, ["deviceScaleFactor"] = 1, ["mobile"] = false });
            await Expect("on another display", Resized(400, 200), 47, 0, 400, 200);
            await Press("pressed on the other display", 47, 0, 400, 200);
            lock (said) run.Check(errors.Count == 0, "errors of a page that runs well: " + string.Join(" | ", errors));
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
