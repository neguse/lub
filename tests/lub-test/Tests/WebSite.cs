#if WEB
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>The entry page of the site (index.html, the page that runs lider), driven in headless chromium with WebGPU on swiftshader.
/// The compiling is done by the tcs inside lub (the editor wasm, lub_edit), and lider writes the result to the console (its GameBuild); the checks read those lines.
/// It does not check that lider shows compile errors in its window (only up to lider receiving the diagnostic).
///   L1. Startup: the page shows `ready` and the canvas is not black.
///   L2. lider and the game: at startup the lider window is drawn over the game, and the command screen:hide leaves only the game (the picture changes).
///   L3. A diff: when the body of a function in a project file (Render.cs) is rewritten in MEMFS, lider compiles it (`lider: build saved batch`) and applies it without starting the game again, and the game draws the change.
///   L4. A compile error: a file that does not compile gives `lider: build saved error` and a diagnostic, and the running game does not change.
///   L5. The fix: a file that compiles again gives `lider: build saved batch`, and the background color changes.
///   L10. Formatting: a .cs saved with squeezed whitespace is formatted by the page (the .NET wasm of tcs-format) and written back, with no warning that the formatter cannot run.
///   L6. Reopening a failing project: after a file that does not compile is saved and the page is reloaded, lider starts and reports the error, and fixing the file starts the game.
///   L7. Side by side: Alt+D while editing makes lider compile the version being edited (`lider: build draft module`), and two games appear on the left and the right, showing the same scene.
///   L8. Samples: the old lider page (lider.html#sample=17_flappy) moves to the entry keeping the hash, the lub sample becomes the project and starts, and an edit to it is applied.
///   L9. The menu has a Doc link and the list of samples, and the Doc page renders the guides.
///   No request to the same origin gets 404.
/// The site must be served first (cd web &amp;&amp; npm run preview, or npm run dev), and its address given with --web-url. Built only with -p:Web=true.</summary>
public static class WebSite
{
    // Time limit for startup (loading tcs and the formatting runtime, compiling the project), and from a save until it is compiled and applied
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ApplyLimit = TimeSpan.FromMinutes(1);
    private const string Entry = "Flappy";
    private const string Source = "/lider/project/Render.cs";
    private const string Module = "/lider/project/.lub/" + Entry + ".tcsb";
    private const string Sample = "17_flappy";
    private const string SampleSource = "/lider/samples/" + Sample + "/Flappy17.cs";
    // The background of the screen pass of the sample, and of the non-XR pass of the project (in the body of Render.Frame)
    private const string SampleBackground = "ClearColor = new float[] { 0.05f, 0.05f, 0.15f, 1.0f }";
    private const string Background = "ClearColor = background }";

    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("web-site.entry", ["web-site"], Entry_) { Timeout = TimeSpan.FromMinutes(10) };
    }

    private static bool Green(int r, int g, int b) => g > 150 && r < 80 && b < 80;
    private static bool Magenta(int r, int g, int b) => r > 150 && b > 150 && g < 80;
    private static string Pct(double v) => $"{v * 100:0.0}%";

    /// <summary>The fraction of the pixels that satisfy pred.</summary>
    private static double Fraction(PngDiff.Image png, Func<int, int, int, bool> pred, int x0 = 0, int x1 = -1)
    {
        if (x1 < 0) x1 = png.Width;
        int n = 0;
        for (int y = 0; y < png.Height; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                var (r, g, b) = png.Rgb(x, y);
                if (pred(r, g, b)) n++;
            }
        }
        return (double)n / ((x1 - x0) * png.Height);
    }

    private static bool Differ((int R, int G, int B) a, (int R, int G, int B) b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 48;

    private static async Task Entry_(Run run)
    {
        var site = run.Site;
        run.Check(site.WebUrl != null, "give the address of the served site with --web-url (cd web && npm run preview)");
        var baseUrl = site.WebUrl!.EndsWith('/') ? site.WebUrl : site.WebUrl + "/";
        var origin = new Uri(baseUrl).GetLeftPart(UriPartial.Authority);
        var context = await (await Web.Browser(run)).NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 720 }, DeviceScaleFactor = 1 });
        var page = await context.NewPageAsync();
        // The lines printed to the console (lider's compile results)
        var logs = new List<string>();
        page.Console += (_, m) =>
        {
            lock (logs) logs.Add(m.Text);
            if (m.Type == "error") run.Log("[console error] " + m.Text);
        };
        page.PageError += (_, e) => run.Log("[pageerror] " + e);
        var missing = new List<string>();
        context.Response += (_, r) =>
        {
            if (r.Status == 404 && r.Url.StartsWith(origin, StringComparison.Ordinal)) lock (missing) missing.Add(r.Url);
        };
        int Count() { lock (logs) return logs.Count; }
        string At(int i) { lock (logs) return i >= 0 && i < logs.Count ? logs[i] : ""; }

        var failures = new List<string>();
        void Check(string label, bool ok, string detail = "")
        {
            run.Log($"{(ok ? "PASS" : "FAIL")}: {label}{(detail == "" ? "" : $" ({detail})")}");
            if (!ok) failures.Add(label);
        }
        Task<string> Status() => page.EvaluateAsync<string>("() => document.getElementById('status').textContent");
        // Waits until the status of the page satisfies pred; the status that did, or null
        async Task<string?> WaitStatus(Func<string, bool> pred, TimeSpan limit)
        {
            for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(100))
            {
                var text = await Status();
                if (pred(text)) return text;
            }
            return null;
        }
        static bool Settled(string t) => t == "ready" || t.Contains("error", StringComparison.Ordinal) || t.Contains("使えません", StringComparison.Ordinal) || t.Contains("取れません", StringComparison.Ordinal);
        // Waits for a line that satisfies pred from position from on; its position, or -1
        async Task<int> WaitLog(int from, Func<string, bool> pred, TimeSpan limit)
        {
            for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(100))
            {
                lock (logs)
                {
                    for (int i = from; i < logs.Count; i++)
                        if (pred(logs[i])) return i;
                }
            }
            return -1;
        }
        // The line with the compile result of the version lider saved (`lider: build saved <kind> (revision N)`)
        static Func<string, bool> Built(string kind) => t => t.StartsWith($"lider: build saved {kind} (revision ", StringComparison.Ordinal);
        // A line saying the game module was loaded again and the game started again (not applied as a diff)
        bool Restarted(int from)
        {
            lock (logs) return logs.Skip(from).Any(t => t.Contains("starting the VM again", StringComparison.Ordinal) && t.Contains(Module, StringComparison.Ordinal));
        }
        async Task<PngDiff.Image> Shot(string name)
        {
            var file = Path.Combine(run.Temp, $"lider-{name}.png");
            return PngDiff.Decode(await page.Locator("#canvas").ScreenshotAsync(new() { Path = file }), file);
        }
        // Waits until the pixels that satisfy pred are more than 30% of the screen; the last fraction seen
        async Task<double> WaitColor(string name, Func<int, int, int, bool> pred, TimeSpan limit)
        {
            double got = 0;
            for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(300))
            {
                got = Fraction(await Shot(name), pred);
                if (got > 0.3) break;
            }
            return got;
        }
        Task<string> ReadSource(string file = Source) => page.EvaluateAsync<string>("(p) => window.Module.FS.readFile(p, { encoding: 'utf8' })", file);
        Task WriteSource(string text, string file = Source) => page.EvaluateAsync("([p, t]) => window.Module.FS.writeFile(p, t)", new[] { file, text });
        // Hides the screens that are not the game: the command has no key, so it is called by name from the Ctrl+P search
        async Task HideLider()
        {
            await page.Keyboard.PressAsync("Control+p");
            await page.Keyboard.TypeAsync(">screen:hide");
            await page.Keyboard.PressAsync("Enter");
        }

        try
        {
            await page.GotoAsync(baseUrl, new() { WaitUntil = WaitUntilState.Load });

            // L1
            var ready = await WaitStatus(Settled, ReadyLimit);
            Check("L1 page reports ready", ready == "ready", "status: " + ready);
            if (ready != "ready") throw new TestFailed("the page did not start");
            // Waits for the first frame to be drawn
            var first = await Shot("start");
            static bool Lit(int r, int g, int b) => r + g + b > 24;
            for (int i = 0; i < 40 && Fraction(first, Lit) < 0.01; i++)
            {
                await Task.Delay(250);
                first = await Shot("start");
            }
            var lit = Fraction(first, Lit);
            Check("L1 canvas is not black", lit >= 0.01, "non-black " + Pct(lit));

            // L2
            await page.Locator("#canvas").FocusAsync();
            await HideLider();
            await Task.Delay(1000);
            var gameOnly = await Shot("game-only");
            int changed = 0;
            for (int y = 0; y < first.Height; y++)
                for (int x = 0; x < first.Width; x++)
                    if (Differ(first.Rgb(x, y), gameOnly.Rgb(x, y))) changed++;
            var overlay = (double)changed / (first.Width * first.Height);
            Check("L2 lider is drawn over the game at startup (screen:hide leaves the game only)", overlay > 0.1, "changed " + Pct(overlay));
            var before = Fraction(gameOnly, Green);
            Check("L2 the game is not green yet", before < 0.05, "green " + Pct(before));

            // L3
            var original = await ReadSource();
            Check("L3 the source has the pass to edit", original.Contains(Background, StringComparison.Ordinal));
            string Edit(string color) => original.Replace(Background, $"ClearColor = new float[] {{ {color} }} }}");
            int from = Count();
            await WriteSource(Edit("0, 0.8f, 0, 1"));
            int at = await WaitLog(from, Built("batch"), ApplyLimit);
            Check("L3 lider builds the edit as a batch", at >= 0, At(at));
            var greenNow = await WaitColor("green", Green, TimeSpan.FromSeconds(10));
            Check("L3 the game draws the edit", greenNow > 0.3, "green " + Pct(greenNow));
            Check("L3 the game was not started again", !Restarted(from));

            // L4
            from = Count();
            await WriteSource(Edit("nope"));
            at = await WaitLog(from, Built("error"), ApplyLimit);
            Check("L4 lider reports the compile error", at >= 0, At(at));
            Check("L4 the diagnostic names the error", await WaitLog(from, t => t.Contains("CS0103", StringComparison.Ordinal), TimeSpan.FromSeconds(5)) >= 0);
            var kept = Fraction(await Shot("broken"), Green);
            Check("L4 the running game is unchanged", kept > 0.3, "green " + Pct(kept));

            // L5
            from = Count();
            await WriteSource(Edit("0.8f, 0, 0.8f, 1"));
            at = await WaitLog(from, Built("batch"), ApplyLimit);
            Check("L5 the fixed source is built as a batch", at >= 0, At(at));
            var magentaNow = await WaitColor("fixed", Magenta, TimeSpan.FromSeconds(10));
            Check("L5 the game draws the fix", magentaNow > 0.3, "magenta " + Pct(magentaNow));

            // L10
            await WriteSource(Edit("0.8f,0,0.8f,1"));
            var formatted = "";
            for (var end = DateTime.Now + ApplyLimit; DateTime.Now < end; await Task.Delay(200))
            {
                formatted = await ReadSource();
                if (!formatted.Contains("0.8f,0,0.8f,1", StringComparison.Ordinal)) break;
            }
            Check("L10 the page formats the saved source", formatted.Contains("{ 0.8f, 0, 0.8f, 1 }", StringComparison.Ordinal),
                formatted.Split('\n').FirstOrDefault(l => l.Contains("ClearColor", StringComparison.Ordinal)) ?? "");
            string? cannotFormat;
            lock (logs) cannotFormat = logs.FirstOrDefault(t => t.Contains("整形できない", StringComparison.Ordinal));
            Check("L10 the formatter runs", cannotFormat == null, cannotFormat ?? "");

            // L6
            await WriteSource(Edit("nope"));
            await WaitLog(Count(), Built("error"), ApplyLimit);
            // The saved file is copied to IndexedDB
            await Task.Delay(1000);
            lock (logs) logs.Clear();
            await page.ReloadAsync(new() { WaitUntil = WaitUntilState.Load });
            var reopened = await WaitStatus(Settled, ReadyLimit);
            at = await WaitLog(0, Built("error"), ApplyLimit);
            Check("L6 a project that does not compile still starts", reopened == "ready" && at >= 0, $"status: {reopened}, {(at >= 0 ? At(at) : "no build error")}");
            from = Count();
            await WriteSource(Edit("0, 0.8f, 0, 1"));
            at = await WaitLog(from, Built("module"), ApplyLimit);
            Check("L6 the fixed project is built", at >= 0, At(at));
            await page.Locator("#canvas").FocusAsync();
            await HideLider();
            var reloaded = await WaitColor("reopened", Green, TimeSpan.FromSeconds(10));
            Check("L6 the game draws the project", reloaded > 0.3, "green " + Pct(reloaded));

            // L7
            from = Count();
            await page.Keyboard.PressAsync("F1");
            await page.Keyboard.PressAsync("Alt+d");
            at = await WaitLog(from, t => t.StartsWith("lider: build draft module (revision ", StringComparison.Ordinal), ApplyLimit);
            Check("L7 lider builds the draft", at >= 0, At(at));
            await HideLider();
            // Both the left and the right halves turn the green of the game
            (double Left, double Right) both = (0, 0);
            for (var end = DateTime.Now.AddSeconds(15); DateTime.Now < end; await Task.Delay(300))
            {
                var png = await Shot("compare");
                both = (Fraction(png, Green, 0, png.Width / 2), Fraction(png, Green, png.Width / 2, png.Width));
                if (both.Left > 0.3 && both.Right > 0.3) break;
            }
            Check("L7 both games are drawn side by side", both.Left > 0.3 && both.Right > 0.3, $"green left {Pct(both.Left)}, right {Pct(both.Right)}");
            // The state was copied, so the two halves show nearly the same picture (both are drawn into textures of the same size and aspect ratio)
            var last = await Shot("compare");
            int halfW = last.Width / 2, apartCount = 0;
            for (int y = 0; y < last.Height; y++)
                for (int x = 0; x < halfW; x++)
                    if (Differ(last.Rgb(x, y), last.Rgb(x + halfW, y))) apartCount++;
            var apart = (double)apartCount / (halfW * last.Height);
            Check("L7 the two halves show the same scene", apart < 0.05, "differ " + Pct(apart));

            // L8
            lock (logs) logs.Clear();
            await page.GotoAsync("about:blank");
            await page.GotoAsync(new Uri(new Uri(baseUrl), "lider.html#sample=" + Sample).ToString(), new() { WaitUntil = WaitUntilState.Load });
            await page.WaitForURLAsync(u => !new Uri(u).AbsolutePath.EndsWith("lider.html", StringComparison.Ordinal), new() { Timeout = 10000 });
            var moved = new Uri(page.Url);
            Check("L8 lider.html moves to the entry with the hash", moved.AbsolutePath == new Uri(baseUrl).AbsolutePath && moved.Fragment == "#sample=" + Sample, page.Url);
            var sampleReady = await WaitStatus(Settled, ReadyLimit);
            at = await WaitLog(0, Built("module"), ApplyLimit);
            Check("L8 the sample starts", sampleReady == "ready" && at >= 0, $"status: {sampleReady}, {(at >= 0 ? At(at) : "no build")}");
            await page.Locator("#canvas").FocusAsync();
            await HideLider();
            var sampleText = await ReadSource(SampleSource);
            Check("L8 the sample source has the pass to edit", sampleText.Contains(SampleBackground, StringComparison.Ordinal));
            from = Count();
            await WriteSource(sampleText.Replace(SampleBackground, "ClearColor = new float[] { 0, 0.8f, 0, 1 }"), SampleSource);
            at = await WaitLog(from, Built("batch"), ApplyLimit);
            Check("L8 the sample edit is applied", at >= 0, At(at));
            var sampleGreen = await WaitColor("sample-green", Green, TimeSpan.FromSeconds(10));
            Check("L8 the sample draws the edit", sampleGreen > 0.3, "green " + Pct(sampleGreen));

            // L9
            var docs = await page.EvaluateAsync<string?>("() => document.getElementById('docs')?.getAttribute('href')");
            var samples = await page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('#samples a')].map((a) => a.textContent)");
            var own = await page.EvaluateAsync<bool>("() => !document.getElementById('own')?.hidden");
            Check("L9 the menu links the docs", docs == "docs.html", docs ?? "");
            Check("L9 the menu lists the samples", samples.Contains(Sample), $"{samples.Length} samples");
            Check("L9 the menu goes back to the own project from a sample", own);
            // docs.html reads api-docs.json relative to the base and renders the guide sections
            var docsPage = await context.NewPageAsync();
            await docsPage.GotoAsync(new Uri(new Uri(baseUrl), "docs.html").ToString(), new() { WaitUntil = WaitUntilState.Load });
            bool guides;
            try
            {
                await docsPage.WaitForSelectorAsync("#content section", new() { Timeout = 20000 });
                guides = true;
            }
            catch (TimeoutException)
            {
                guides = false;
            }
            await docsPage.CloseAsync();
            Check("L9 the docs page renders the guides", guides);

            lock (missing) Check("no 404 on the same origin", missing.Count == 0, string.Join(" ", missing));
        }
        finally
        {
            await context.CloseAsync();
        }
        run.Check(failures.Count == 0, string.Join("; ", failures));
    }
}
#endif
