#if WEB
using System.Net;
using System.Text;
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>The order in which a page tears down the web player of src/tcs_host.c (the C that tcs c makes of a game, linked with lub for the browser).
/// When the page calls Module._lub_tcs_shutdown(), the game's OnQuit runs exactly once and no frame runs after it,
/// even when it is called twice, or again right when the output of OnQuit arrives, and when input arrives after it.
/// The player is built by scripts/web-tcs-host-build.sh from tests/c/tcs_shutdown.cs into build/wasm-tcs/.
/// Built only with -p:Web=true.</summary>
public static class WebTcsPlayer
{
    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        yield return new Test("web-tcs.shutdown", ["web-tcs"], Shutdown) { Timeout = TimeSpan.FromMinutes(5) };
    }

    // The player gets the WebGPU device through Module.preinitializedWebGPUDevice (as web/player/main.ts gives it)
    private const string Page = """
        <!doctype html>
        <canvas id="canvas" width="64" height="64"></canvas>
        <script type="module">
        const adapter = await navigator.gpu.requestAdapter();
        const features = ["depth32float-stencil8", "float32-filterable", "timestamp-query"].filter((f) => adapter.features.has(f));
        window.Module = {
          canvas: document.getElementById("canvas"),
          preinitializedWebGPUDevice: await adapter.requestDevice({ requiredFeatures: features }),
          print: (t) => {
            console.log(t);
            if (t.startsWith("quit after ")) Module._lub_tcs_shutdown();
          },
          printErr: (t) => console.error(t),
        };
        const script = document.createElement("script");
        script.src = "lub.js";
        document.body.appendChild(script);
        </script>
        """;

    private static async Task Shutdown(Run run)
    {
        var dir = run.Site.Path_("build", "wasm-tcs");
        run.Check(File.Exists(Path.Combine(dir, "lub.js")), Path.Combine(dir, "lub.js") + " is missing (build it with scripts/web-tcs-host-build.sh)");
        using var server = Serve(run, path =>
        {
            if (path == "/") return (Encoding.UTF8.GetBytes(Page), "text/html");
            var file = Path.Combine(dir, Path.GetFileName(path));
            if (!File.Exists(file)) return null;
            var type = Path.GetExtension(file) switch { ".js" => "text/javascript", ".wasm" => "application/wasm", _ => "application/octet-stream" };
            return (File.ReadAllBytes(file), type);
        }, out var url);
        var context = await (await Web.Browser(run)).NewContextAsync();
        var page = await context.NewPageAsync();
        var log = new List<string>();
        void Add(string line)
        {
            lock (log) log.Add(line);
            run.Log(line);
        }
        page.Console += (_, m) => Add(m.Text);
        page.PageError += (_, e) => Add("[pageerror] " + e);
        List<string> Lines()
        {
            lock (log) return [.. log];
        }
        try
        {
            await page.GotoAsync(url);
            await page.WaitForFunctionAsync("() => window.Module && window.Module.calledRun", null, new() { Timeout = 60000 });
            for (var end = DateTime.Now.AddSeconds(60); !Lines().Contains("frame 3"); await Task.Delay(100))
                run.Check(DateTime.Now < end, "the game did not reach frame 3");
            await page.EvaluateAsync("() => { Module._lub_tcs_shutdown(); Module._lub_tcs_shutdown(); }");
            // Input that arrives after the shutdown must not break it
            await page.Mouse.MoveAsync(10, 10);
            await page.Mouse.ClickAsync(20, 20);
            await page.Keyboard.PressAsync("a");
            // If the player has not stopped, frames run in this time
            await Task.Delay(1000);
            var lines = Lines();
            var quits = lines.Count(l => l.StartsWith("quit after ", StringComparison.Ordinal));
            var quitAt = lines.FindIndex(l => l.StartsWith("quit after ", StringComparison.Ordinal));
            var after = lines.Skip(quitAt + 1).Where(l => l.StartsWith("frame ", StringComparison.Ordinal)).ToList();
            run.Check(quits == 1, $"OnQuit ran {quits} times (want 1)");
            run.Check(after.Count == 0, "frames ran after the shutdown: " + string.Join(", ", after.Take(3)));
            var errors = lines.Where(l => l.StartsWith("[pageerror]", StringComparison.Ordinal)).ToList();
            run.Check(errors.Count == 0, errors.FirstOrDefault() ?? "");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    /// <summary>A local HTTP server on a free port that answers with what serve returns for a path (404 for null).</summary>
    public static HttpListener Serve(Run run, Func<string, (byte[] Body, string Type)?> serve, out string url)
    {
        var server = new HttpListener();
        url = "";
        for (int tries = 0; tries < 20 && url == ""; tries++)
        {
            int port = Random.Shared.Next(20000, 60000);
            try
            {
                server.Prefixes.Clear();
                server.Prefixes.Add($"http://127.0.0.1:{port}/");
                server.Start();
                url = $"http://127.0.0.1:{port}/";
            }
            catch (HttpListenerException) { }
        }
        run.Check(url != "", "no free port for a local server");
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var request = await server.GetContextAsync();
                    var answer = serve(request.Request.Url!.AbsolutePath);
                    if (answer is { } a)
                    {
                        request.Response.ContentType = a.Type;
                        request.Response.ContentLength64 = a.Body.Length;
                        await request.Response.OutputStream.WriteAsync(a.Body);
                    }
                    else request.Response.StatusCode = 404;
                    request.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        });
        return server;
    }
}
#endif
