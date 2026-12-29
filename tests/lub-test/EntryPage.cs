#if WEB
using System.Diagnostics;
using LubTest.Tests;
using Microsoft.Playwright;

namespace LubTest;

/// <summary>The entry page of the site (index.html, the page that runs lider), or a page that a test goes to from there, opened in a browser context of its own: its status, what it printed to the console, pictures of its canvas,
/// and the checks a test makes on it. A failed check does not stop the test, so that one run shows all that is wrong; Finish then fails it.</summary>
public sealed class EntryPage : IAsyncDisposable
{
    public required IBrowserContext Context { get; init; }
    public required IPage Page { get; init; }
    /// <summary>The address of the entry page, with a slash at the end.</summary>
    public required string Url { get; init; }

    private readonly Run _run;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // Lines printed to the console, such as what lub says of a build
    private readonly List<string> _logs = [];
    private readonly List<string> _errors = [];
    private readonly List<string> _missing = [];
    private readonly List<string> _failures = [];

    private EntryPage(Run run) => _run = run;

    /// <summary>Makes the page without going to it. init is a script of tests/lub-test/Web that runs before those of the page.</summary>
    public static async Task<EntryPage> Make(Run run, string? init = null)
    {
        var site = run.Site;
        run.Check(site.WebUrl != null, "give the address of the served site with --web-url (cd web && npm run preview)");
        var url = site.WebUrl!.EndsWith('/') ? site.WebUrl : site.WebUrl + "/";
        var origin = new Uri(url).GetLeftPart(UriPartial.Authority);
        var context = await (await Web.Browser(run)).NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 720 }, DeviceScaleFactor = 1 });
        var entry = new EntryPage(run) { Context = context, Page = await context.NewPageAsync(), Url = url };
        entry.Page.Console += (_, m) =>
        {
            lock (entry._logs) entry._logs.Add(m.Text);
            if (m.Type != "error") return;
            run.Log($"[console error] {m.Text} ({m.Location})");
            // The browser asks for the icon of the site by itself, and the site has none
            if (m.Location.StartsWith(origin + "/favicon.ico", StringComparison.Ordinal)) return;
            lock (entry._errors) entry._errors.Add($"{m.Text} ({m.Location})");
        };
        entry.Page.PageError += (_, e) =>
        {
            run.Log("[pageerror] " + e);
            lock (entry._errors) entry._errors.Add(e);
        };
        context.Response += (_, r) =>
        {
            if (r.Status == 404 && r.Url.StartsWith(origin, StringComparison.Ordinal)) lock (entry._missing) entry._missing.Add(r.Url);
        };
        if (init != null) await entry.Page.AddInitScriptAsync(Web.Script(site, init));
        return entry;
    }

    public async ValueTask DisposeAsync() => await Context.CloseAsync();

    // ---- Checks

    public void Check(string label, bool ok, string detail = "")
    {
        _run.Log($"{(ok ? "PASS" : "FAIL")} {_clock.Elapsed.TotalSeconds:0.0}s: {label}{(detail == "" ? "" : $" ({detail})")}");
        if (!ok) _failures.Add(label);
    }

    /// <summary>Fails the test if a check failed.</summary>
    public void Finish() => _run.Check(_failures.Count == 0, string.Join("; ", _failures));

    /// <summary>The addresses of the same origin that gave 404.</summary>
    public string[] Missing()
    {
        lock (_missing) return [.. _missing];
    }

    /// <summary>What the page threw, and the lines that the console has as errors: those of the page, and one from the browser for each file it can not get.</summary>
    public string[] Errors()
    {
        lock (_errors) return [.. _errors];
    }

    // ---- The console

    public int Count() { lock (_logs) return _logs.Count; }
    public string At(int i) { lock (_logs) return i >= 0 && i < _logs.Count ? _logs[i] : ""; }
    public void ForgetLogs() { lock (_logs) _logs.Clear(); }

    /// <summary>The lines from position from on.</summary>
    public string[] Lines(int from = 0) { lock (_logs) return [.. _logs.Skip(from)]; }

    /// <summary>Waits for a line that satisfies pred from position from on; its position, or -1.</summary>
    public async Task<int> WaitLog(int from, Func<string, bool> pred, TimeSpan limit)
    {
        for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(100))
        {
            lock (_logs)
            {
                for (int i = from; i < _logs.Count; i++)
                    if (pred(_logs[i])) return i;
            }
        }
        return -1;
    }

    // ---- The page

    /// <summary>Waits until the page is ready or says why it is not. The status it settled on, or null.</summary>
    public async Task<string?> WaitSettled(TimeSpan limit)
    {
        for (var end = DateTime.Now + limit; DateTime.Now < end; await Task.Delay(100))
        {
            var t = await Page.EvaluateAsync<string>("() => document.getElementById('status').textContent");
            if (t == "ready" || t.Contains("error", StringComparison.Ordinal) || t.Contains("使えません", StringComparison.Ordinal) || t.Contains("取れません", StringComparison.Ordinal)) return t;
        }
        return null;
    }

    public async Task<PngDiff.Image> Shot(string name)
    {
        var file = Path.Combine(_run.Temp, $"lider-{name}.png");
        return PngDiff.Decode(await Page.Locator("#canvas").ScreenshotAsync(new() { Path = file }), file);
    }

    /// <summary>The fraction of the pixels between the columns x0 and x1 that satisfy pred.</summary>
    public static double Fraction(PngDiff.Image png, Func<int, int, int, bool> pred, int x0 = 0, int x1 = -1)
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

    /// <summary>Whether two colors are clearly not the same.</summary>
    public static bool Differ((int R, int G, int B) a, (int R, int G, int B) b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 48;

    public static string Pct(double v) => $"{v * 100:0.0}%";
}
#endif
