#if WEB
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>--control on the web player page (player.html; that of the entry page is in WebSite.cs): the page's window.lubControl.send takes the same lines as stdin of the native players,
/// and resolves with the lines lub writes up to the answer, in the same form (docs/manual/11-export-and-run.md).
/// A small game writes a line in each frame and clears the screen to a color that a held key and the time choose: the commands run its frames, give it input, capture,
/// wait for a line, inspect, and quit, and two runs of the same commands give the same lines and the same captures, byte for byte.
/// The site must be served (--web-url), as for the other tests of label web. Built only with -p:Web=true.</summary>
public static class WebControl
{
    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("web.control", ["web"], Control) { Timeout = TimeSpan.FromMinutes(10) };
    }

    private const string Game = """
        using Lub;

        class Game : IGame
        {
            float t = 0;

            public void Init()
            {
                App.Config(new ConfigOptions { Width = 64, Height = 64 });
                Console.WriteLine("init");
            }

            public void Frame(float dt)
            {
                if (App.Quitting())
                {
                    Console.WriteLine("bye");
                    return;
                }
                t += dt;
                foreach (var e in Input.Events())
                    if (e is MouseMoveEvent move) Console.WriteLine($"move {move.Delta.X},{move.Delta.Y}");
                Console.WriteLine($"t={t}");
                Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(Input.KeyDown(Key.Space) ? 1 : 0, t, 0.5f) });
                Gfx.EndPass();
            }
        }
        """;

    // Quits before any frame: lub ends while it starts
    private const string QuitGame = """
        using Lub;

        class Game : IGame
        {
            public void Init()
            {
                Console.WriteLine("init");
                App.Quit(0);
            }

            public void Frame(float dt)
            {
                Console.WriteLine("bye");
            }
        }
        """;

    private sealed record Transcript(List<string> Lines, Dictionary<string, byte[]> Captures);

    // settled(promise): how a send settled, or that it had not settled in 30 seconds
    private const string Settled = """
        const settled = (sent) => Promise.race([
          sent.then(() => "answered", (e) => "rejected: " + e.message),
          new Promise((r) => setTimeout(() => r("not settled"), 30000))]);
        """;

    // settledLines(promise): as settled, with the lines a rejection carries (JSON; "undefined" if it has none)
    private const string SettledLines = """
        const settledLines = (sent) => Promise.race([
          sent.then(() => "answered", (e) => "rejected: " + e.message + " " + JSON.stringify(e.lines)),
          new Promise((r) => setTimeout(() => r("not settled"), 30000))]);
        """;

    private static async Task<IPage> OpenPlayer(Run run, IBrowserContext context)
    {
        var page = await context.NewPageAsync();
        page.Console += (_, m) => run.Log($"[{m.Type}] {m.Text}");
        return page;
    }

    private static Task GotoPlayer(Run run, IPage page) =>
        page.GotoAsync(run.Site.WebUrl!.TrimEnd('/') + "/player.html?w=64&h=64", new() { WaitUntil = WaitUntilState.Load });

    /// <summary>Sends that lub will never answer reject: to a player started without --control (sent before setFiles too), to one that did not start
    /// (--control with --capture), and to one whose lub.js does not start lub: not found, a page of HTML in its place, a script that throws, one cut short,
    /// and one that does nothing.</summary>
    private static async Task Refused(Run run, IBrowserContext context, string module)
    {
        string[] control = ["control/Game.tcsb", "--control"];
        foreach (var (name, argv, lubJs, why) in new (string, string[], (int Status, string Type, string Body)?, string)[]
        {
            ("no --control", ["control/Game.tcsb", "--fixed-dt", "0.02"], null, "the player was not started with --control"),
            ("--control --capture", ["control/Game.tcsb", "--control", "--capture", "/x.png"], null, "lub ended"),
            ("lub.js not found", control, (404, "text/plain", "not found"), "lub ended"),
            ("lub.js is a page of HTML", control, (200, "text/html", "<!doctype html><html><body>not found</body></html>"), "lub ended"),
            ("lub.js throws", control, (200, "text/javascript", "throw new Error('lub.js broke');"), "lub ended"),
            ("lub.js is cut short", control, (200, "text/javascript", "var Module = typeof Module != 'undefined' ? Module : {}; function f( {"), "lub ended"),
            ("lub.js does nothing", control, (200, "text/javascript", ""), "lub ended"),
        })
        {
            var page = await OpenPlayer(run, context);
            if (lubJs is var (status, type, body))
                await page.RouteAsync("**/wasm/vm/lub.js", route => route.FulfillAsync(new() { Status = status, ContentType = type, Body = body }));
            try
            {
                await GotoPlayer(run, page);
                var got = await page.EvaluateAsync<string[]>("""
                    async ([module, argv]) => {
                    """ + Settled + """
                      const before = settled(window.lubControl.send('{"cmd":"run","frames":1}'));
                      window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game", argv, env: {} }, "*");
                      const same = settled(window.lubControl.send('{"cmd":"run","frames":1}'));
                      return [await before, await same];
                    }
                    """, new object[] { module, argv });
                foreach (var g in got)
                    run.Check(g == "rejected: " + why, name + ": a send was " + g + ", not rejected with " + why);
            }
            finally
            {
                await page.CloseAsync();
            }
        }
    }

    /// <summary>A game that quits in Init ends lub before any answer, as on native, where stdout gives the lines of Init and then ends (no frame has run, so there is no last one):
    /// the first send rejects with those lines, and the others with none.</summary>
    private static async Task QuitInInit(Run run, IBrowserContext context, string module)
    {
        var page = await OpenPlayer(run, context);
        try
        {
            await GotoPlayer(run, page);
            var got = await page.EvaluateAsync<string[]>("""
                async (module) => {
                """ + SettledLines + """
                  const sent = [settledLines(window.lubControl.send('{"cmd":"run","frames":1}'))];
                  window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game", argv: ["control/Game.tcsb", "--control"], env: {} }, "*");
                  for (let i = 0; i < 3; i++) sent.push(settledLines(window.lubControl.send('{"cmd":"run","frames":1}')));
                  const out = [];
                  for (const s of sent) out.push(await s);
                  out.push(await settledLines(window.lubControl.send('{"cmd":"run","frames":1}')));
                  return out;
                }
                """, module);
            const string lines = """["{\"event\":\"log\",\"frame\":0,\"text\":\"init\"}"]""";
            run.Check(got[0] == "rejected: lub ended " + lines, "the first send of a game that quits in Init: " + got[0]);
            foreach (var g in got.Skip(1))
                run.Check(g == "rejected: lub ended []", "a later send of a game that quits in Init: " + g);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>An error out of lub_control (as a wasm trap in it would be), here on the second of the lines the page held until lub started:
    /// lub has ended, and every send settles, those the page had not given lub yet too.</summary>
    private static async Task ControlThrows(Run run, IBrowserContext context, string module)
    {
        var page = await OpenPlayer(run, context);
        // lub.js puts its exports on the page's Module: wrap _lub_control as it arrives
        await page.AddInitScriptAsync("""
            (() => {
              let m;
              Object.defineProperty(window, "Module", { configurable: true, get: () => m, set(v) {
                m = v;
                let f, calls = 0;
                Object.defineProperty(v, "_lub_control", { configurable: true, set(x) { f = x; }, get: () => f && ((...a) => {
                  if (++calls === 2) throw new WebAssembly.RuntimeError("unreachable");
                  return f(...a);
                }) });
              } });
            })();
            """);
        try
        {
            await GotoPlayer(run, page);
            var got = await page.EvaluateAsync<string[]>("""
                async (module) => {
                """ + Settled + """
                  const sent = [];
                  for (let i = 0; i < 5; i++) sent.push(settled(window.lubControl.send('{"cmd":"run","frames":1}')));
                  window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game", argv: ["control/Game.tcsb", "--control"], env: {} }, "*");
                  const out = [];
                  for (const s of sent) out.push(await s);
                  out.push(await settled(window.lubControl.send('{"cmd":"run","frames":1}')));
                  return out;
                }
                """, module);
            run.Check(got.All(g => g == "rejected: lub ended"), "the sends when lub_control throws: " + string.Join(", ", got));
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>An error out of an iteration of lub's frame loop that does not go through abort (a wasm trap; here a GPU call that throws) stops lub:
    /// the send it cut short rejects with the lines lub wrote before the error, and a later send rejects.</summary>
    private static async Task Stopped(Run run, IBrowserContext context, string module)
    {
        var page = await OpenPlayer(run, context);
        try
        {
            await GotoPlayer(run, page);
            var got = await page.EvaluateAsync<string[]>("""
                async (module) => {
                """ + Settled + SettledLines + """
                  window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game",
                    argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"], env: {} }, "*");
                  const first = await settled(window.lubControl.send('{"cmd":"run","frames":1}'));
                  GPUQueue.prototype.submit = () => { throw new Error("submit failed"); };
                  const cut = settledLines(window.lubControl.send('{"cmd":"run","frames":1}'));
                  return [first, await cut, await settled(window.lubControl.send('{"cmd":"run","frames":1}'))];
                }
                """, module);
            run.Check(got[0] == "answered", "the first run was " + got[0]);
            // The frame wrote its line before the GPU call threw: the line comes with the send the error cut short
            run.Check(got[1] == """rejected: lub ended ["{\"event\":\"log\",\"frame\":2,\"text\":\"t=0.04\"}"]""" && got[2] == "rejected: lub ended",
                "the sends after the frame loop stopped: " + got[1] + ", " + got[2]);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>A trap in what the browser calls outside of lub's frame loop, here as the pixels of a capture arrive: the loop goes on, but lub never answers the run that waits for them.
    /// lub has ended: the send of that run rejects, and a later one too.</summary>
    private static async Task Trapped(Run run, IBrowserContext context, string module)
    {
        var page = await OpenPlayer(run, context);
        try
        {
            await GotoPlayer(run, page);
            // The trap: lub reads a line at an address that its memory does not have
            var got = await page.EvaluateAsync<string[]>("""
                async (module) => {
                """ + Settled + """
                  window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game",
                    argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"], env: {} }, "*");
                  const first = await settled(window.lubControl.send('{"cmd":"run","frames":1}'));
                  GPUBuffer.prototype.mapAsync = () => new Promise(() => setTimeout(() => window.Module._lub_control(0xfffffff0, 64)));
                  const cut = settled(window.lubControl.send('{"cmd":"run","frames":1,"capture":"/cut.png"}'));
                  return [first, await cut, await settled(window.lubControl.send('{"cmd":"run","frames":1}'))];
                }
                """, module);
            run.Check(got[0] == "answered", "the first run was " + got[0]);
            run.Check(got[1] == "rejected: lub ended" && got[2] == "rejected: lub ended", "the sends after a trap outside of the frame loop: " + got[1] + ", " + got[2]);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>SDL_MAIN_CALLBACK_RATE, which setFiles' env can give, would move lub's frame loop off the browser's (a number: a timer of that rate;
    /// waitevent: iterations that run no frame until an event comes). Under --control lub keeps one iteration in each of the browser's frames,
    /// so every command is answered, as on native.</summary>
    private static async Task CallbackRate(Run run, IBrowserContext context, string module)
    {
        foreach (var rate in new[] { "30", "60", "waitevent" })
        {
            var page = await OpenPlayer(run, context);
            try
            {
                await GotoPlayer(run, page);
                var got = await page.EvaluateAsync<string[]>("""
                    async ([module, rate]) => {
                      window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game",
                        argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"], env: { SDL_MAIN_CALLBACK_RATE: rate } }, "*");
                      const answer = (sent) => Promise.race([
                        sent.then((lines) => lines[lines.length - 1], (e) => "rejected: " + e.message),
                        new Promise((r) => setTimeout(() => r("not settled"), 30000))]);
                      const sent = ['{"cmd":"run","frames":1}', '{"cmd":"run","frames":30}', '{"cmd":"run","frames":1}', '{"cmd":"quit"}']
                        .map((line) => answer(window.lubControl.send(line)));
                      const out = [];
                      for (const s of sent) out.push(await s);
                      return out;
                    }
                    """, new object[] { module, rate });
                run.Check(got.SequenceEqual(["""{"ok":true,"frame":1}""", """{"ok":true,"frame":31}""", """{"ok":true,"frame":32}""", """{"ok":true,"frame":33}"""]),
                    "SDL_MAIN_CALLBACK_RATE=" + rate + ": the answers were " + string.Join(", ", got));
            }
            finally
            {
                await page.CloseAsync();
            }
        }
    }

    private static async Task Control(Run run)
    {
        run.Check(run.Site.WebUrl != null, "give the address of the served site with --web-url (cd web && npm run preview)");
        var dir = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Game.cs"), Game);
        var module = Path.Combine(dir, "Game.tcsb");
        await run.MustTcs(["vm", module, .. Prepare.Sources(run.Site, dir)]);
        var bytes = Convert.ToBase64String(File.ReadAllBytes(module));
        var quitDir = Path.Combine(run.Temp, "quit");
        Directory.CreateDirectory(quitDir);
        File.WriteAllText(Path.Combine(quitDir, "Game.cs"), QuitGame);
        var quitModule = Path.Combine(quitDir, "Game.tcsb");
        await run.MustTcs(["vm", quitModule, .. Prepare.Sources(run.Site, quitDir)]);
        var context = await (await Web.Browser(run)).NewContextAsync();
        Transcript first, second;
        try
        {
            first = await Script(run, context, bytes);
            second = await Script(run, context, bytes);
            await Refused(run, context, bytes);
            await Stopped(run, context, bytes);
            await Trapped(run, context, bytes);
            await QuitInInit(run, context, Convert.ToBase64String(File.ReadAllBytes(quitModule)));
            await ControlThrows(run, context, bytes);
            await CallbackRate(run, context, bytes);
        }
        finally
        {
            await context.CloseAsync();
        }
        run.Check(first.Lines.SequenceEqual(second.Lines), "two runs of the same commands wrote different lines:\n"
            + string.Join("\n", first.Lines) + "\n---\n" + string.Join("\n", second.Lines));
        foreach (var (name, png) in first.Captures)
            run.Check(png.AsSpan().SequenceEqual(second.Captures[name]), "two runs of the same commands captured different " + name);
        run.Check(!first.Captures["/ten.png"].AsSpan().SequenceEqual(first.Captures["/held.png"]), "the held key did not change the frame");
    }

    private static async Task<Transcript> Script(Run run, IBrowserContext context, string module)
    {
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, m) => run.Log($"[{m.Type}] {m.Text}");
        page.PageError += (_, e) =>
        {
            lock (errors) errors.Add(e);
        };
        var lines = new List<string>();
        try
        {
            await page.GotoAsync(run.Site.WebUrl!.TrimEnd('/') + "/player.html?w=64&h=64", new() { WaitUntil = WaitUntilState.Load });

            // One command: its line, then the lines lub wrote up to its answer, which is the last.
            // The first is sent in the same task as setFiles, which starts the player: the page holds it until lub can take it
            var started = false;
            async Task<List<JsonObject>> Send(string line)
            {
                run.Log("> " + line);
                var got = await page.EvaluateAsync<string[]>("""
                    ([line, module]) => {
                      if (module) window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game",
                        argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"], env: {} }, "*");
                      return window.lubControl.send(line);
                    }
                    """, new[] { line, started ? null : module });
                started = true;
                foreach (var l in got) run.Log("< " + l);
                lines.AddRange(got);
                var parsed = got.Select(l => JsonNode.Parse(l) as JsonObject ?? throw new TestFailed("not a JSON object: " + l)).ToList();
                run.Check(parsed.Count > 0 && parsed[^1].ContainsKey("ok") && parsed.Take(parsed.Count - 1).All(p => p.ContainsKey("event")),
                    line + " was answered with: " + string.Join(" ", got));
                return parsed;
            }
            async Task<List<JsonObject>> Must(string line)
            {
                var got = await Send(line);
                run.Check(got[^1]["ok"]!.GetValue<bool>(), line + " failed: " + got[^1].ToJsonString());
                return got;
            }
            static long Frame(JsonObject o) => o["frame"]!.GetValue<long>();
            static string? Text(JsonObject o) => o["text"]?.GetValue<string>();

            var ten = await Must("""{"cmd":"run","frames":10,"capture":"/ten.png"}""");
            run.Check(Text(ten[0]) == "init" && Frame(ten[0]) == 0, "the first line is not what Init wrote: " + ten[0].ToJsonString());
            run.Check(ten.Count == 12 && ten.Skip(1).Take(10).Select(Frame).SequenceEqual(Enumerable.Range(1, 10).Select(f => (long)f)) && Frame(ten[^1]) == 10,
                "the lines of 10 frames: " + string.Join(" ", ten.Select(l => l.ToJsonString())));

            // A later setFiles does not start another player, and leaves the one that runs and its --control as they are
            await page.EvaluateAsync("""
                (module) => window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": module }, entry: "Game", argv: ["control/Game.tcsb"], env: {} }, "*")
                """, module);
            await Must("""{"cmd":"key","key":"space","down":true}""");
            run.Check(Frame((await Must("""{"cmd":"run","frames":1,"capture":"/held.png"}"""))[^1]) == 11, "run 1 after the key");
            await Must("""{"cmd":"key","key":"space","down":false}""");
            await Must("""{"cmd":"mouse","x":10,"y":20}""");
            var moved = await Must("""{"cmd":"run","frames":1}""");
            run.Check(moved.Any(l => Text(l) == "move 10,20" && Frame(l) == 12), "no line of the mouse move in frame 12");

            var waited = await Must("""{"cmd":"wait","for":"log","text":"t=","frames":5}""");
            run.Check(Frame(waited[^1]) == 13 && Text(waited[^1])?.StartsWith("t=", StringComparison.Ordinal) == true, "wait log: " + waited[^1].ToJsonString());
            var inspected = await Must("""{"cmd":"inspect","path":"game(Game)"}""");
            var inspectedLine = lines[^1];
            run.Check(inspected[^1]["nodes"]!.AsArray().Any(n => n!["name"]!.GetValue<string>() == "t"), "inspect has no t: " + inspected[^1].ToJsonString());

            // A failed command changes nothing. A module does not change while it runs, so waiting for that is answered at once
            var wrong = await Send("""{"cmd":"key","key":"space","down":false}""");
            run.Check(!wrong[^1]["ok"]!.GetValue<bool>() && Frame(wrong[^1]) == 13, "releasing a key not held: " + wrong[^1].ToJsonString());
            var noReload = await Send("""{"cmd":"wait","for":"reload"}""");
            run.Check(!noReload[^1]["ok"]!.GetValue<bool>() && Frame(noReload[^1]) == 13, "waiting for the reload of a module: " + noReload[^1].ToJsonString());
            // A U+0000 reaches lub as a byte of the line, as on stdin: the object ends before it, and the text after it fails the command
            var nul = await Send("{\"cmd\":\"run\",\"frames\":1}\u0000garbage");
            run.Check(nul[^1]["error"]?.GetValue<string>()?.Contains("text after the object", StringComparison.Ordinal) == true && Frame(nul[^1]) == 13,
                "a line with U+0000 after the object: " + nul[^1].ToJsonString());
            // A line longer than lub's stack on the web (1 MB) reaches lub whole, as on stdin: inspect with 1.5 MB of spaces before the closing brace
            // answers as the same command without them
            var longAnswer = await page.EvaluateAsync<string>("""
                async (line) => {
                """ + Settled + """
                  let got;
                  const how = await settled(window.lubControl.send(line).then((lines) => { got = lines; }));
                  return how === "answered" ? got.join("\n") : how;
                }
                """, "{\"cmd\":\"inspect\",\"path\":\"game(Game)\"" + new string(' ', 1_500_000) + "}");
            run.Check(longAnswer == inspectedLine, "a line of 1.5 MB was answered with: " + longAnswer + ", not " + inspectedLine);

            var captures = new Dictionary<string, byte[]>();
            foreach (var name in new[] { "/ten.png", "/held.png" })
                captures[name] = Convert.FromBase64String(await page.EvaluateAsync<string>("""
                    (name) => { const b = window.FS.readFile(name); let s = ""; for (const x of b) s += String.fromCharCode(x); return btoa(s); }
                    """, name));
            foreach (var (name, png) in captures)
                run.Check(png.Length > 8 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G', name + " is not a PNG");

            // The answer to quit is the last line, after what the last frame wrote. Then lub has ended: the line sent after quit and a later send reject
            var ended = await page.EvaluateAsync<string[]>("""
                async () => {
                """ + Settled + """
                  const quit = window.lubControl.send('{"cmd":"quit"}');
                  const after = settled(window.lubControl.send('{"cmd":"run","frames":1}'));
                  const lines = await quit;
                  return [...lines, await after, await settled(window.lubControl.send('{"cmd":"run","frames":1}'))];
                }
                """);
            foreach (var l in ended) run.Log("< " + l);
            lines.AddRange(ended.Take(ended.Length - 2));
            var quit = ended.Take(ended.Length - 2).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
            run.Check(quit.Count == 2 && Text(quit[0]) == "bye" && Frame(quit[0]) == 14 && quit[1]["ok"]!.GetValue<bool>(),
                "the lines of quit: " + string.Join(" ", ended));
            run.Check(ended[^2] == "rejected: lub ended" && ended[^1] == "rejected: lub ended", "the sends after quit: " + ended[^2] + ", " + ended[^1]);
            lock (errors) run.Check(errors.Count == 0, "page errors: " + string.Join("; ", errors));
            return new Transcript(lines, captures);
        }
        finally
        {
            await page.CloseAsync();
        }
    }
}
#endif
