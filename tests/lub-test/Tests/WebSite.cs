#if WEB
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>The entry page of the site (index.html, the page that runs lider), driven in headless chromium with WebGPU on swiftshader.
/// The tcs inside lub (the editor wasm, lub_edit) builds the game, and lub writes to the console what came of it; the checks read those lines.
/// It does not check that lider shows compile errors in its window.
///   L1. Startup: the page shows `ready`, the canvas is not black, the page takes no command from outside, and lub measures the GPU passes.
///   L2. lider and the game: at startup the lider window is drawn over the game, and the command screen:hide leaves only the game (the picture changes).
///   L3. A save: when a project file (Render.cs) is rewritten in MEMFS, the running game is reloaded, not started again, and draws the change.
///   L4. A compile error: for a file that does not compile lub says what is wrong, and the running game does not change.
///   L5. The fix: a file that compiles again is reloaded, and the background color changes.
///   L10. Formatting: a .cs with squeezed whitespace that is opened in lider and saved with Ctrl+S is written formatted, and the game is built once for it.
///   L6. Reopening a failing project: after a file that does not compile is saved and the page is reloaded, lider starts, lub says what is wrong, and fixing the file starts the game.
///   L7. Side by side: Alt+D while editing makes lider run the version being edited (`lider: draft state copied`), and two games appear on the left and the right, showing the same scene.
///   L8. Samples: the old lider page (lider.html#sample=17_flappy) moves to the entry keeping the hash, the lub sample becomes the project and starts, and an edit to it is applied.
///   L9. The menu has a Doc link, a link to the introduction and the list of samples, and the Doc page renders the guides and links the introduction.
///   No request to the same origin gets 404.
/// The introduction (intro/) is a page of its own, with a test of its own.
/// The site must be served first (cd web &amp;&amp; npm run preview, or npm run dev), and its address given with --web-url. Built only with -p:Web=true.</summary>
public static class WebSite
{
    // Time limit for startup (loading lub, compiling the project), and from a save until it is compiled and applied
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ApplyLimit = TimeSpan.FromMinutes(1);
    private const string Source = "/lider/project/Render.cs";
    private const string Sample = "17_flappy";
    private const string SampleSource = "/lider/samples/" + Sample + "/Flappy17.cs";
    // The background of the pass of the sample, and that of the project
    private const string SampleBackground = "ClearColor = new Color(0.05f, 0.05f, 0.15f)";
    private const string Background = "Background = new Color(0.05f, 0.05f, 0.15f)";

    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("web-site.entry", ["web-site"], Entry_) { Timeout = TimeSpan.FromMinutes(10) };
        yield return new Test("web-site.control", ["web-site"], Control) { Timeout = TimeSpan.FromMinutes(10) };
        yield return new Test("web-site.intro", ["web-site"], Introduction) { Timeout = TimeSpan.FromMinutes(10) };
    }

    /// <summary>The introduction, a deck that is a lub game: the right key goes through its pages to the last one, and neither the game nor the page has an error to tell.</summary>
    private static async Task Introduction(Run run)
    {
        await using var entry = await EntryPage.Make(run);
        var page = entry.Page;
        await page.GotoAsync(entry.Url + "intro/", new() { WaitUntil = WaitUntilState.Load });
        var title = await page.TitleAsync();
        entry.Check("the page has its title", title == "lub in Motion", title);

        // At the bottom of the deck is a dash for each page, and the one of the page that is shown is orange. Its place in the picture, or -1
        async Task<int> DashAt(string name)
        {
            var png = await entry.Shot(name);
            // A dash is longer than a spark that flies by
            int y = png.Height * 858 / 900, longest = png.Width / 64, middle = -1;
            for (int x = 0, lit = 0; x < png.Width; x++)
            {
                var (r, g, b) = png.Rgb(x, y);
                lit = Math.Abs(r - 240) + Math.Abs(g - 138) + Math.Abs(b - 60) < 30 ? lit + 1 : 0;
                if (lit <= longest) continue;
                longest = lit;
                middle = x - lit / 2;
            }
            return middle;
        }
        // Presses a key and waits until the dash is where test wants it. Where it is then
        async Task<int> Press(string key, string name, Func<int, bool> test)
        {
            await page.Keyboard.PressAsync(key);
            int dash = await DashAt(name);
            for (var end = DateTime.Now.AddSeconds(20); !test(dash) && DateTime.Now < end; await Task.Delay(100)) dash = await DashAt(name);
            return dash;
        }

        int first = await DashAt("intro-start");
        for (var end = DateTime.Now + ReadyLimit; first < 0 && DateTime.Now < end; await Task.Delay(250)) first = await DashAt("intro-start");
        entry.Check("the deck is drawn", first >= 0, "status: " + await page.Locator("#status").TextContentAsync());
        if (first < 0) throw new TestFailed("the deck did not start");
        // A game gives its name to its window when it starts, and on the web that is the title of the page
        title = await page.TitleAsync();
        entry.Check("the page keeps its title when the game runs", title == "lub in Motion", title);
        int last = await Press("End", "intro-end", dash => dash > first);
        entry.Check("the last page is another", last > first, $"dashes at {first} and {last}");
        int home = await Press("Home", "intro-home", dash => dash == first);
        entry.Check("back to the first page", home == first, $"dash at {home}");

        List<int> pages = [first];
        // More presses than there are stops of the camera: some pages have several
        for (int i = 1; i <= 30 && pages[^1] != last; i++)
        {
            await page.Keyboard.PressAsync("ArrowRight");
            // What comes late on a page is drawn, too
            await Task.Delay(1500);
            int dash = await DashAt($"intro-{i:00}");
            if (dash != pages[^1]) pages.Add(dash);
        }
        entry.Check("the right key goes through the pages in their order", pages.Count > 2 && pages[^1] == last && pages.SequenceEqual(pages.Order()), string.Join(" ", pages));

        var errors = entry.Errors();
        entry.Check("no errors", errors.Length == 0, string.Join(" | ", errors));
        var missing = entry.Missing();
        entry.Check("no 404 on the same origin", missing.Length == 0, string.Join(" ", missing));
        entry.Finish();
    }

    /// <summary>The entry page opened with ?control: lider runs the frames that the commands of window.lubControl.send say and no other, and the capture of one has what it drew.</summary>
    private static async Task Control(Run run)
    {
        await using var entry = await EntryPage.Make(run);
        var page = entry.Page;
        async Task<string> Send(string line) => (await page.EvaluateAsync<string[]>("(line) => window.lubControl.send(line)", line))[^1];
        await page.GotoAsync(entry.Url + "?control", new() { WaitUntil = WaitUntilState.Load });
        var ready = await entry.WaitSettled(ReadyLimit);
        entry.Check("the page reports ready", ready == "ready", "status: " + ready);
        if (ready != "ready") throw new TestFailed("the page did not start");
        var answer = await Send("""{"cmd":"run","frames":2}""");
        entry.Check("a run is answered", answer == """{"ok":true,"frame":2}""", answer);
        await Task.Delay(500);
        answer = await Send("""{"cmd":"run","frames":60,"capture":"/lider.png"}""");
        entry.Check("no frame ran without a command", answer == """{"ok":true,"frame":62}""", answer);
        var png = Convert.FromBase64String(await page.EvaluateAsync<string>("() => btoa(Array.from(window.Module.FS.readFile('/lider.png'), (b) => String.fromCharCode(b)).join(''))"));
        var lit = EntryPage.Fraction(PngDiff.Decode(png, "/lider.png"), (r, g, b) => r + g + b > 24);
        entry.Check("the capture is not black", lit >= 0.01, "non-black " + EntryPage.Pct(lit));
        answer = await Send("""{"cmd":"quit"}""");
        entry.Check("quit is answered", answer == """{"ok":true,"frame":63}""", answer);
        entry.Finish();
    }

    private static bool Green(int r, int g, int b) => g > 150 && r < 80 && b < 80;
    private static bool Magenta(int r, int g, int b) => r > 150 && b > 150 && g < 80;

    private static async Task Entry_(Run run)
    {
        await using var entry = await EntryPage.Make(run);
        var page = entry.Page;
        var baseUrl = entry.Url;
        // What lub says of a save: the game took it, or not (the lines after it say why)
        static Func<string, bool> Reloaded(string file) => t => t.Contains("lub: reloaded ", StringComparison.Ordinal) && t.Contains(file, StringComparison.Ordinal);
        static bool Refused(string t) => t.Contains(", because of this:", StringComparison.Ordinal);
        bool Restarted(int from) => entry.Lines(from).Any(t => t.Contains("lub: restarted", StringComparison.Ordinal));
        // Waits until the pixels that satisfy pred are more than 30% of the screen; the last fraction seen
        async Task<double> WaitColor(string name, Func<int, int, int, bool> pred, TimeSpan limit)
        {
            double got = 0;
            for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(300))
            {
                got = EntryPage.Fraction(await entry.Shot(name), pred);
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

        await page.GotoAsync(baseUrl, new() { WaitUntil = WaitUntilState.Load });

        // L1
        var ready = await entry.WaitSettled(ReadyLimit);
        entry.Check("L1 page reports ready", ready == "ready", "status: " + ready);
        if (ready != "ready") throw new TestFailed("the page did not start");
        // Waits for the first frame to be drawn
        var first = await entry.Shot("start");
        static bool Lit(int r, int g, int b) => r + g + b > 24;
        for (int i = 0; i < 40 && EntryPage.Fraction(first, Lit) < 0.01; i++)
        {
            await Task.Delay(250);
            first = await entry.Shot("start");
        }
        var lit = EntryPage.Fraction(first, Lit);
        entry.Check("L1 canvas is not black", lit >= 0.01, "non-black " + EntryPage.Pct(lit));

        var refused = await page.EvaluateAsync<string>("() => window.lubControl.send('{\"cmd\":\"quit\"}').then(() => 'answered', (e) => e.message)");
        entry.Check("L1 a page opened without ?control takes no command", refused == "the page was not opened with ?control", refused);
        var measures = await page.EvaluateAsync<bool>("async () => (await navigator.gpu.requestAdapter()).features.has('timestamp-query')");
        var made = entry.Lines().FirstOrDefault(l => l.StartsWith("[webgpu] backend init OK", StringComparison.Ordinal)) ?? "";
        entry.Check("L1 lub measures the time of the GPU passes if the browser can", made != "" && made.EndsWith("(GPU pass times)", StringComparison.Ordinal) == measures, made);

        // L2
        await page.Locator("#canvas").FocusAsync();
        await HideLider();
        await Task.Delay(1000);
        var gameOnly = await entry.Shot("game-only");
        int changed = 0;
        for (int y = 0; y < first.Height; y++)
            for (int x = 0; x < first.Width; x++)
                if (EntryPage.Differ(first.Rgb(x, y), gameOnly.Rgb(x, y))) changed++;
        var overlay = (double)changed / (first.Width * first.Height);
        entry.Check("L2 lider is drawn over the game at startup (screen:hide leaves the game only)", overlay > 0.1, "changed " + EntryPage.Pct(overlay));
        var before = EntryPage.Fraction(gameOnly, Green);
        entry.Check("L2 the game is not green yet", before < 0.05, "green " + EntryPage.Pct(before));

        // L3
        var original = await ReadSource();
        entry.Check("L3 the source has the color to edit", original.Contains(Background, StringComparison.Ordinal));
        string Edit(string color) => original.Replace(Background, $"Background = new Color({color})");
        int from = entry.Count();
        await WriteSource(Edit("0, 0.8f, 0"));
        int at = await entry.WaitLog(from, Reloaded("Render.cs"), ApplyLimit);
        entry.Check("L3 the game takes the save", at >= 0, entry.At(at));
        var greenNow = await WaitColor("green", Green, TimeSpan.FromSeconds(10));
        entry.Check("L3 the game draws the edit", greenNow > 0.3, "green " + EntryPage.Pct(greenNow));
        entry.Check("L3 the game was not started again", !Restarted(from));

        // L4
        from = entry.Count();
        await WriteSource(Edit("nope"));
        at = await entry.WaitLog(from, Refused, ApplyLimit);
        entry.Check("L4 lub reports the compile error", at >= 0, entry.At(at));
        entry.Check("L4 the error names the place", await entry.WaitLog(from, t => t.Contains("Render.cs(", StringComparison.Ordinal) && t.Contains("nope", StringComparison.Ordinal), TimeSpan.FromSeconds(5)) >= 0);
        var kept = EntryPage.Fraction(await entry.Shot("broken"), Green);
        entry.Check("L4 the running game is unchanged", kept > 0.3, "green " + EntryPage.Pct(kept));

        // L5
        from = entry.Count();
        await WriteSource(Edit("0.8f, 0, 0.8f"));
        at = await entry.WaitLog(from, Reloaded("Render.cs"), ApplyLimit);
        entry.Check("L5 the game takes the fix", at >= 0, entry.At(at));
        var magentaNow = await WaitColor("fixed", Magenta, TimeSpan.FromSeconds(10));
        entry.Check("L5 the game draws the fix", magentaNow > 0.3, "magenta " + EntryPage.Pct(magentaNow));

        // L10
        from = entry.Count();
        await WriteSource(Edit("0.7f,0,0.7f"));
        await entry.WaitLog(from, Reloaded("Render.cs"), ApplyLimit);
        await page.Keyboard.PressAsync("F1");
        await page.Keyboard.PressAsync("Control+p");
        await page.Keyboard.TypeAsync("Render.cs");
        await page.Keyboard.PressAsync("Enter");
        from = entry.Count();
        var saved = DateTime.Now;
        await page.Keyboard.PressAsync("Control+s");
        at = await entry.WaitLog(from, Reloaded("Render.cs"), ApplyLimit);
        var took = DateTime.Now - saved;
        var formatted = await ReadSource();
        entry.Check("L10 a save formats the source", at >= 0 && formatted == Edit("0.7f, 0, 0.7f"),
            formatted.Split('\n').FirstOrDefault(l => l.Contains("Background =", StringComparison.Ordinal)) ?? "");
        // A second build would come within a few looks at the files
        await Task.Delay(2000);
        int builds = entry.Lines(from).Count(Reloaded("Render.cs"));
        entry.Check("L10 one save is one build", builds == 1, $"{builds} builds, the first {took.TotalMilliseconds:0} ms after the save");

        // L6
        await WriteSource(Edit("nope"));
        await entry.WaitLog(entry.Count(), Refused, ApplyLimit);
        // The saved file is copied to IndexedDB
        await Task.Delay(1000);
        entry.ForgetLogs();
        await page.ReloadAsync(new() { WaitUntil = WaitUntilState.Load });
        var reopened = await entry.WaitSettled(ReadyLimit);
        at = await entry.WaitLog(0, Refused, ApplyLimit);
        entry.Check("L6 a project that does not compile still starts", reopened == "ready" && at >= 0, $"status: {reopened}, {(at >= 0 ? entry.At(at) : "no build error")}");
        await WriteSource(Edit("0, 0.8f, 0"));
        await page.Locator("#canvas").FocusAsync();
        await HideLider();
        var reloaded = await WaitColor("reopened", Green, TimeSpan.FromSeconds(10));
        entry.Check("L6 the game draws the project", reloaded > 0.3, "green " + EntryPage.Pct(reloaded));

        // L7
        from = entry.Count();
        await page.Keyboard.PressAsync("F1");
        await page.Keyboard.PressAsync("Alt+d");
        at = await entry.WaitLog(from, t => t == "lider: draft state copied", ApplyLimit);
        entry.Check("L7 lider runs the draft", at >= 0, entry.At(at));
        await HideLider();
        // Both the left and the right halves turn the green of the game
        (double Left, double Right) both = (0, 0);
        for (var end = DateTime.Now.AddSeconds(15); DateTime.Now < end; await Task.Delay(300))
        {
            var png = await entry.Shot("compare");
            both = (EntryPage.Fraction(png, Green, 0, png.Width / 2), EntryPage.Fraction(png, Green, png.Width / 2, png.Width));
            if (both.Left > 0.3 && both.Right > 0.3) break;
        }
        entry.Check("L7 both games are drawn side by side", both.Left > 0.3 && both.Right > 0.3, $"green left {EntryPage.Pct(both.Left)}, right {EntryPage.Pct(both.Right)}");
        // The state was copied, so the two halves show nearly the same picture (both are drawn into textures of the same size and aspect ratio)
        var last = await entry.Shot("compare");
        int halfW = last.Width / 2, apartCount = 0;
        for (int y = 0; y < last.Height; y++)
            for (int x = 0; x < halfW; x++)
                if (EntryPage.Differ(last.Rgb(x, y), last.Rgb(x + halfW, y))) apartCount++;
        var apart = (double)apartCount / (halfW * last.Height);
        entry.Check("L7 the two halves show the same scene", apart < 0.05, "differ " + EntryPage.Pct(apart));

        // L8
        entry.ForgetLogs();
        await page.GotoAsync("about:blank");
        await page.GotoAsync(new Uri(new Uri(baseUrl), "lider.html#sample=" + Sample).ToString(), new() { WaitUntil = WaitUntilState.Load });
        await page.WaitForURLAsync(u => !new Uri(u).AbsolutePath.EndsWith("lider.html", StringComparison.Ordinal), new() { Timeout = 10000 });
        var moved = new Uri(page.Url);
        entry.Check("L8 lider.html moves to the entry with the hash", moved.AbsolutePath == new Uri(baseUrl).AbsolutePath && moved.Fragment == "#sample=" + Sample, page.Url);
        var sampleReady = await entry.WaitSettled(ReadyLimit);
        entry.Check("L8 the page is ready", sampleReady == "ready", "status: " + sampleReady);
        await page.Locator("#canvas").FocusAsync();
        await HideLider();
        var sampleText = await ReadSource(SampleSource);
        entry.Check("L8 the sample source has the pass to edit", sampleText.Contains(SampleBackground, StringComparison.Ordinal));
        from = entry.Count();
        await WriteSource(sampleText.Replace(SampleBackground, "ClearColor = new Color(0, 0.8f, 0)"), SampleSource);
        at = await entry.WaitLog(from, Reloaded("Flappy17.cs"), ApplyLimit);
        entry.Check("L8 the sample takes the edit", at >= 0, entry.At(at));
        var sampleGreen = await WaitColor("sample-green", Green, TimeSpan.FromSeconds(10));
        entry.Check("L8 the sample draws the edit", sampleGreen > 0.3, "green " + EntryPage.Pct(sampleGreen));

        // L9
        var docs = await page.EvaluateAsync<string?>("() => document.getElementById('docs')?.getAttribute('href')");
        var intro = await page.EvaluateAsync<string?>("() => document.getElementById('intro')?.getAttribute('href')");
        var samples = await page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('#samples a')].map((a) => a.textContent)");
        var own = await page.EvaluateAsync<bool>("() => !document.getElementById('own')?.hidden");
        entry.Check("L9 the menu links the docs", docs == "docs.html", docs ?? "");
        entry.Check("L9 the menu links the introduction", intro == "intro/", intro ?? "");
        entry.Check("L9 the menu lists the samples", samples.Contains(Sample), $"{samples.Length} samples");
        entry.Check("L9 the menu goes back to the own project from a sample", own);
        // docs.html reads api-docs.json relative to the base and renders the guide sections
        var docsPage = await entry.Context.NewPageAsync();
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
        var introLinks = await docsPage.Locator("#topbar a[href='intro/']").CountAsync();
        await docsPage.CloseAsync();
        entry.Check("L9 the docs page renders the guides", guides);
        entry.Check("L9 the docs page links the introduction", introLinks == 1, $"{introLinks} links");

        var missing = entry.Missing();
        entry.Check("no 404 on the same origin", missing.Length == 0, string.Join(" ", missing));
        entry.Finish();
    }
}
#endif
