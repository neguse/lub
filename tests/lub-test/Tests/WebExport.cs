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

    private static async Task OpenPage(Run run, string file)
    {
        var html = File.ReadAllBytes(file);
        // Serves the page alone: every other path is 404
        using var server = new HttpListener();
        int port = 0;
        for (int tries = 0; tries < 20 && port == 0; tries++)
        {
            int candidate = Random.Shared.Next(20000, 60000);
            try
            {
                server.Prefixes.Clear();
                server.Prefixes.Add($"http://127.0.0.1:{candidate}/");
                server.Start();
                port = candidate;
            }
            catch (HttpListenerException) { }
        }
        run.Check(port != 0, "no free port for the page");
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var request = await server.GetContextAsync();
                    if (request.Request.Url!.AbsolutePath == "/")
                    {
                        request.Response.ContentType = "text/html";
                        request.Response.ContentLength64 = html.Length;
                        await request.Response.OutputStream.WriteAsync(html);
                    }
                    else request.Response.StatusCode = 404;
                    request.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        });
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
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            page.Console += (_, m) =>
            {
                lock (lines) lines.Add(m.Text);
                run.Log(m.Text);
                if (m.Text == "PASS") result.TrySetResult("PASS");
                else if (m.Text.StartsWith("FAIL", StringComparison.Ordinal)) result.TrySetResult(m.Text);
            };
            page.PageError += (_, e) => result.TrySetResult("page error: " + e);
            await page.GotoAsync($"http://127.0.0.1:{port}/");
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
        }
        finally
        {
            await context.CloseAsync();
            server.Stop();
        }
    }
}
#endif
