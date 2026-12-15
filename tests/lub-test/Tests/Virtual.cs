using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>`lub Game.csproj --virtual` (docs/manual/11-export-and-run.md): a run that a program drives by commands, that shows nothing, draws with the CPU device of the OS
/// and keeps nothing. Each switch it names also works alone and wins over it. Runs of the same source directory at once share nothing and write nothing into it:
/// the build, the saves and the temporary files of tcs go into the state directory (--state-dir, or a temporary one that goes when lub ends).
/// A hook of the game that does not return ends lub with a failed answer, unless --debug, and --headless connects to no D-Bus.
/// The platform's user data directory and the temporary directory point into the test's own, so a failure cannot write into the real ones.</summary>
public static class Virtual
{
    private static readonly string[] Labels = ["tools", "control", "process", "virtual"];

    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("virtual.alone", Labels, Alone);
        yield return new Test("virtual.switches", Labels, Switches);
        yield return new Test("virtual.parallel", Labels, Parallel);
        yield return new Test("virtual.state-dir", Labels, StateDirs);
        yield return new Test("virtual.hang", Labels, Hang);
        yield return new Test("virtual.hang-debug", Labels, HangDebug);
        yield return new Test("virtual.hang-abandoned", Labels, HangAbandoned);
        // The slow tcs is a shell script
        if (!site.Windows) yield return new Test("virtual.slow-first-build", Labels, SlowFirstBuild);
        if (site.Linux) yield return new Test("virtual.headless-bus", Labels, HeadlessBus);
    }

    /// <summary>The scratch directories of a test and the environment that points lub at them: the temporary directory (where --virtual makes its state directory)
    /// and the platform's user data directory (where save/ goes without a state directory). macOS takes its data directory from the home directory, which is left alone.</summary>
    private sealed record Scratch(Dictionary<string, string?> Env, string Tmp, string Data);

    private static async Task<Scratch> Prepare_(Run run)
    {
        await Prepare.Lub(run);
        var env = await Prepare.TcsEnv(run);
        env["LUB_CS_LIB"] = run.Site.Path_("cs-lib");
        var tmp = Path.Combine(run.Temp, "tmp");
        var data = Path.Combine(run.Temp, "data");
        Directory.CreateDirectory(tmp);
        Directory.CreateDirectory(data);
        if (run.Site.Windows)
        {
            env["TMP"] = env["TEMP"] = tmp;
            env["APPDATA"] = data;
        }
        else
        {
            env["TMPDIR"] = tmp;
            env["XDG_DATA_HOME"] = data;
        }
        return new Scratch(env, tmp, data);
    }

    /// <summary>A copy of the template game, and what is in it.</summary>
    private static (string Dir, string Files) Template(Run run, string name)
    {
        var dir = Path.Combine(run.Temp, name);
        Control.CopyTree(run.Site.Path_("templates", "game"), dir);
        return (dir, Files(dir));
    }

    /// <summary>Every file and directory under dir with its size and time, one per line: equal listings mean nothing was written there.</summary>
    private static string Files(string dir) => string.Join("\n", Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(p => Path.GetRelativePath(dir, p) + (File.Exists(p) ? $" {new FileInfo(p).Length} {File.GetLastWriteTimeUtc(p).Ticks}" : "/")));

    private static void Unchanged(Run run, string dir, string before, string what) =>
        run.Check(Files(dir) == before, $"{what} changed:\n{before}\n---\n{Files(dir)}");

    private static void Empty(Run run, string dir, string what) =>
        run.Check(Directory.GetFileSystemEntries(dir).Length == 0, $"{what} has {string.Join(", ", Directory.GetFileSystemEntries(dir).Select(Path.GetFileName))}");

    /// <summary>A game that saves the key pressed (a or b) and reads it back (r), and whose frame never ends while H is down.</summary>
    private static string Probe(Run run, string name)
    {
        var dir = Path.Combine(run.Temp, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Probe.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        File.WriteAllText(Path.Combine(dir, "Probe.cs"), """
            using System;
            using Lub;

            public static class Probe
            {
                public static void OnFrame(float dt)
                {
                    if (Input.KeyPressed("a"))
                        Io.SaveText("save/lub-virtual/key.txt", "a");
                    if (Input.KeyPressed("b"))
                        Io.SaveText("save/lub-virtual/key.txt", "b");
                    if (Input.KeyPressed("r"))
                    {
                        Io.LoadText("save/lub-virtual/key.txt", out var text, out _, out _, out _);
                        Console.WriteLine("read " + text);
                    }
                    if (Input.KeyDown("h"))
                        while (true) { }
                }
            }

            """);
        return dir;
    }

    /// <summary>`lub Game.csproj --virtual` and nothing else answers commands, and the same commands give the same lines and captures.
    /// The temporary state directory is there while lub runs and gone after, and nothing is written into the project or the user's data directory.</summary>
    private static async Task Alone(Run run)
    {
        var scratch = await Prepare_(run);
        var (dir, before) = Template(run, "game");
        var transcripts = new List<(List<string> Lines, byte[] Ten, byte[] Flap)>();
        for (var i = 0; i < 2; i++)
        {
            var output = Path.Combine(run.Temp, "out" + i);
            Directory.CreateDirectory(output);
            var lub = run.Drive(run.Site.Lub, ["Game.csproj", "--virtual"], scratch.Env, dir);
            try
            {
                await lub.Must($$"""{"cmd":"run","frames":10,"capture":{{JsonValue.Create(Path.Combine(output, "ten.png")).ToJsonString()}}}""", TimeSpan.FromMinutes(5));
                var states = Directory.GetFileSystemEntries(scratch.Tmp);
                run.Check(states.Length == 1 && Path.GetFileName(states[0]).StartsWith("lub-", StringComparison.Ordinal),
                    "the temporary directory while lub runs: " + string.Join(", ", states.Select(Path.GetFileName)));
                await lub.Must("""{"cmd":"key","key":"space","down":true}""");
                await lub.Must($$"""{"cmd":"run","frames":1,"capture":{{JsonValue.Create(Path.Combine(output, "flap.png")).ToJsonString()}}}""");
                await lub.Must("""{"cmd":"quit"}""");
                var code = await lub.Exit(TimeSpan.FromMinutes(1));
                run.Check(code == 0, "lub exited with " + code);
                Empty(run, scratch.Tmp, "the temporary directory after lub ended");
                transcripts.Add(([.. lub.Lines], File.ReadAllBytes(Path.Combine(output, "ten.png")), File.ReadAllBytes(Path.Combine(output, "flap.png"))));
            }
            finally
            {
                lub.Kill();
            }
        }
        run.Check(transcripts[0].Lines.SequenceEqual(transcripts[1].Lines), "two runs wrote different lines");
        run.Check(transcripts[0].Ten.AsSpan().SequenceEqual(transcripts[1].Ten) && transcripts[0].Flap.AsSpan().SequenceEqual(transcripts[1].Flap), "two runs captured different frames");
        run.Check(!transcripts[0].Ten.AsSpan().SequenceEqual(transcripts[0].Flap), "the key did not change the frame");
        Unchanged(run, dir, before, "the project");
        Empty(run, scratch.Data, "the user's data directory");
    }

    /// <summary>A switch written with --virtual wins over the value --virtual gives it, and --window is the opposite of --headless.</summary>
    private static async Task Switches(Run run)
    {
        var site = run.Site;
        var scratch = await Prepare_(run);
        var (dir, before) = Template(run, "game");

        // One frame and quit; what lub logged
        async Task<string> Once(string[] args, IDictionary<string, string?>? extra = null, Func<Task>? running = null)
        {
            var env = new Dictionary<string, string?>(scratch.Env);
            foreach (var (key, value) in extra ?? new Dictionary<string, string?>()) env[key] = value;
            var lub = run.Drive(site.Lub, ["Game.csproj", "--virtual", .. args], env, dir);
            try
            {
                await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                if (running != null) await running();
                await lub.Must("""{"cmd":"quit"}""");
                var code = await lub.Exit(TimeSpan.FromMinutes(1));
                run.Check(code == 0, string.Join(" ", args) + ": lub exited with " + code);
                return lub.Stderr;
            }
            finally
            {
                lub.Kill();
            }
        }

        var plain = await Once([]);
        run.Check(plain.Contains("fixed frame dt enabled: 0.01666666753590107 seconds", StringComparison.Ordinal), "--virtual does not fix the frame time to 1/60");
        var cpu = site.Windows ? "d3d12" : site.Mac ? "metal" : "sdlgpu";
        run.Check(plain.Contains("backend selected: " + cpu, StringComparison.Ordinal), "--virtual does not draw with " + cpu);
        var dt = await Once(["--fixed-dt", "0.02"]);
        run.Check(dt.Contains("fixed frame dt enabled: 0.019999999552965164 seconds", StringComparison.Ordinal), "--fixed-dt 0.02 did not win over --virtual");
        if (site.Linux)
        {
            var vulkan = await Once(["--backend", "vulkan:lavapipe"]);
            run.Check(vulkan.Contains("backend selected: vulkan", StringComparison.Ordinal), "--backend vulkan:lavapipe did not win over --virtual");
        }

        // A state directory that is named is kept, with the build in it, and no temporary one is made
        var state = Path.Combine(run.Temp, "state");
        await Once(["--state-dir", state], running: () =>
        {
            Empty(run, scratch.Tmp, "the temporary directory while lub runs with --state-dir");
            return Task.CompletedTask;
        });
        run.Check(Directory.GetFiles(Path.Combine(state, "build"), "Game.tcsb", SearchOption.AllDirectories).Length == 1, "the build is not in the state directory that was named");

        // Both --headless and --window are refused, in either order
        foreach (var both in new[] { new[] { "--headless", "--window" }, ["--window", "--headless"] })
        {
            var output = await run.Exec(site.Lub, ["Game.csproj", .. both], scratch.Env, dir, TimeSpan.FromMinutes(1));
            run.Check(output.ExitCode == 1 && output.Text.Contains("lub: --window and --headless are opposites; give one", StringComparison.Ordinal),
                string.Join(" ", both) + $": exited with {output.ExitCode}");
        }

        // --window shows the run that --virtual would hide, on a display of the test's own
        if (site.Linux && Site.Which("Xvfb") != null && Site.Which("xwininfo") != null)
        {
            using var display = PrivateDisplay.Start(run);
            async Task<bool> HasWindow(string[] args)
            {
                var shown = false;
                await Once(args, display.Env, async () =>
                {
                    var tree = await run.Must("xwininfo", ["-display", display.Name, "-root", "-tree"], timeout: TimeSpan.FromMinutes(1));
                    shown = tree.Text.Contains("\"lub\"", StringComparison.Ordinal);
                });
                return shown;
            }
            run.Check(!await HasWindow([]), "--virtual showed a window");
            run.Check(await HasWindow(["--window"]), "--virtual --window showed no window");
        }
        else
            run.Log("no Xvfb and xwininfo here: --virtual --window is not run");
        Unchanged(run, dir, before, "the project");
        Empty(run, scratch.Data, "the user's data directory");
    }

    /// <summary>Eight runs of the same source directory at once all pass and capture the same frame, and write nothing into the directory.</summary>
    private static async Task Parallel(Run run)
    {
        var scratch = await Prepare_(run);
        var (dir, before) = Template(run, "game");
        var output = Path.Combine(run.Temp, "out");
        Directory.CreateDirectory(output);
        var captures = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            var png = Path.Combine(output, i + ".png");
            var lub = run.Drive(run.Site.Lub, ["Game.csproj", "--virtual"], scratch.Env, dir);
            try
            {
                await lub.Must($$"""{"cmd":"run","frames":10,"capture":{{JsonValue.Create(png).ToJsonString()}}}""", TimeSpan.FromMinutes(5));
                await lub.Must("""{"cmd":"quit"}""");
                var code = await lub.Exit(TimeSpan.FromMinutes(1));
                run.Check(code == 0, $"run {i}: lub exited with {code}");
                return File.ReadAllBytes(png);
            }
            finally
            {
                lub.Kill();
            }
        }));
        for (var i = 1; i < captures.Length; i++)
            run.Check(captures[i].AsSpan().SequenceEqual(captures[0]), $"run {i} captured another frame than run 0");
        Unchanged(run, dir, before, "the project");
        Empty(run, scratch.Tmp, "the temporary directory after the runs");
        Empty(run, scratch.Data, "the user's data directory");
    }

    /// <summary>Two runs of the same game at once, each with a state directory of its own: each saves and reads back its own key, keeps the file and its build there,
    /// and neither writes into the project or the user's data directory.</summary>
    private static async Task StateDirs(Run run)
    {
        var scratch = await Prepare_(run);
        var dir = Probe(run, "probe");
        var before = Files(dir);
        await Task.WhenAll(new[] { "a", "b" }.Select(async key =>
        {
            var state = Path.Combine(run.Temp, "state-" + key);
            var lub = run.Control(run.Site.Lub, ["Probe.csproj", "--state-dir", state], scratch.Env, dir);
            try
            {
                await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
                await lub.Must($$"""{"cmd":"key","key":"{{key}}","down":true}""");
                await lub.Must("""{"cmd":"run","frames":1}""");
                await lub.Must($$"""{"cmd":"key","key":"{{key}}","down":false}""");
                await lub.Must("""{"cmd":"key","key":"r","down":true}""");
                var read = await lub.Must("""{"cmd":"wait","for":"log","text":"read ","frames":2}""");
                run.Check(read["text"]?.GetValue<string>() == "read " + key, $"run {key} read back: " + read.ToJsonString());
                await lub.Must("""{"cmd":"quit"}""");
                var code = await lub.Exit(TimeSpan.FromMinutes(1));
                run.Check(code == 0, $"run {key}: lub exited with {code}");
            }
            finally
            {
                lub.Kill();
            }
            var saved = Path.Combine(state, "save", "lub-virtual", "key.txt");
            run.Check(File.Exists(saved) && File.ReadAllText(saved) == key, $"run {key}: {saved} does not hold {key}");
            run.Check(Directory.GetFiles(Path.Combine(state, "build"), "Probe.tcsb", SearchOption.AllDirectories).Length == 1, $"run {key}: no build in {state}");
        }));
        Unchanged(run, dir, before, "the project");
        Empty(run, scratch.Data, "the user's data directory");
        Empty(run, scratch.Tmp, "the temporary directory");
    }

    /// <summary>A frame that never ends: lub answers the run with a failure that names the hook, ends with 1 within the 10 seconds and a little,
    /// removes its temporary state directory, and its tcs child does not outlive it.</summary>
    private static async Task Hang(Run run)
    {
        var scratch = await Prepare_(run);
        var dir = Probe(run, "probe");
        var lub = run.Drive(run.Site.Lub, ["Probe.csproj", "--virtual"], scratch.Env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            await lub.Must("""{"cmd":"key","key":"h","down":true}""");
            var took = Stopwatch.StartNew();
            var answer = await lub.Send("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(1));
            var answered = took.Elapsed;
            var code = await lub.Exit(TimeSpan.FromSeconds(30));
            run.Log($"answered after {answered.TotalSeconds:F3} s, ended after {took.Elapsed.TotalSeconds:F3} s");
            run.Check(answer["ok"]!.GetValue<bool>() == false && Control.Frame(answer) == 2
                && answer["error"]!.GetValue<string>() == "OnFrame has not returned in 10 seconds, so lub ends (exit code 1)", "the answer: " + answer.ToJsonString());
            run.Check(answered >= TimeSpan.FromSeconds(10) && took.Elapsed < TimeSpan.FromSeconds(15), $"answered after {answered}, ended after {took.Elapsed}");
            run.Check(code == 1, "lub exited with " + code);
            run.Check(lub.Stderr.Contains("lub: OnFrame has not returned in 10 seconds", StringComparison.Ordinal), "no line on stderr names the hook");
            Empty(run, scratch.Tmp, "the temporary directory after lub ended");
            // The tcs child builds into the state directory, which was under scratch.Tmp
            if (OperatingSystem.IsLinux())
            {
                var until = DateTime.UtcNow + TimeSpan.FromSeconds(5);
                while (Children(scratch.Tmp).Count > 0 && DateTime.UtcNow < until) await Task.Delay(100);
                run.Check(Children(scratch.Tmp).Count == 0, "the tcs child outlived lub: " + string.Join(", ", Children(scratch.Tmp)));
            }
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>The processes whose command line names a path under dir (Linux).</summary>
    private static List<string> Children(string dir)
    {
        var found = new List<string>();
        foreach (var proc in Directory.GetDirectories("/proc"))
        {
            try
            {
                var cmdline = File.ReadAllText(Path.Combine(proc, "cmdline")).Replace('\0', ' ');
                if (cmdline.Contains(dir, StringComparison.Ordinal)) found.Add(Path.GetFileName(proc) + ": " + cmdline);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    /// <summary>With --debug a hook may take as long as it takes: the frame that never ends is not answered, and lub still runs, past the 10 seconds.</summary>
    private static async Task HangDebug(Run run)
    {
        var scratch = await Prepare_(run);
        var dir = Probe(run, "probe");
        var lub = run.Control(run.Site.Lub, ["Probe.csproj", "--debug"], scratch.Env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            await lub.Must("""{"cmd":"key","key":"h","down":true}""");
            try
            {
                var answer = await lub.Send("""{"cmd":"run","frames":1}""", TimeSpan.FromSeconds(15));
                run.Fail("the hung frame was answered under --debug: " + answer.ToJsonString());
            }
            catch (TestFailed e) when (e.Message.StartsWith("no answer", StringComparison.Ordinal)) { }
            run.Check(await lub.Ended(TimeSpan.Zero) == null, "lub ended under --debug");
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>A frame that never ends, and the program that drove lub has gone (stdin and stdout closed): lub still ends with 1 within the 10 seconds and a little.</summary>
    private static async Task HangAbandoned(Run run)
    {
        var scratch = await Prepare_(run);
        var dir = Probe(run, "probe");
        var lub = run.Control(run.Site.Lub, ["Probe.csproj"], scratch.Env, dir);
        try
        {
            await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            await lub.Must("""{"cmd":"key","key":"h","down":true}""");
            await lub.Write("""{"cmd":"run","frames":1}""");
            var took = Stopwatch.StartNew();
            lub.Abandon();
            var code = await lub.Ended(TimeSpan.FromSeconds(30));
            run.Log($"ended after {took.Elapsed.TotalSeconds:F3} s");
            run.Check(code == 1 && took.Elapsed < TimeSpan.FromSeconds(15), $"lub ended with {code} after {took.Elapsed}");
            Empty(run, scratch.Tmp, "the temporary directory after lub ended");
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>A first build that takes longer than the 10 seconds is not a hook: the game starts after it and answers.</summary>
    private static async Task SlowFirstBuild(Run run)
    {
        var scratch = await Prepare_(run);
        var dir = Probe(run, "probe");
        var slow = Path.Combine(run.Temp, "slow-tcs.sh");
        File.WriteAllText(slow, "#!/bin/sh\nsleep 12\nexec " + scratch.Env["LUB_TCS"] + " \"$@\"\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(slow, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var env = new Dictionary<string, string?>(scratch.Env) { ["LUB_TCS"] = slow };
        var lub = run.Control(run.Site.Lub, ["Probe.csproj"], env, dir);
        try
        {
            var took = Stopwatch.StartNew();
            var answer = await lub.Must("""{"cmd":"run","frames":1}""", TimeSpan.FromMinutes(5));
            run.Log($"the first run was answered after {took.Elapsed.TotalSeconds:F3} s");
            run.Check(took.Elapsed >= TimeSpan.FromSeconds(12) && Control.Frame(answer) == 1, $"the first run: {answer.ToJsonString()} after {took.Elapsed}");
            await lub.Must("""{"cmd":"quit"}""");
            run.Check(await lub.Exit(TimeSpan.FromMinutes(1)) == 0, "lub did not exit with 0");
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>--headless connects to no D-Bus: with both bus addresses at sockets the test listens on, nothing connects.
    /// Where a display of the test's own can be made, the same run with a window does connect, which shows that the sockets would see it.</summary>
    private static async Task HeadlessBus(Run run)
    {
        var scratch = await Prepare_(run);
        var (dir, _) = Template(run, "game");
        // A short directory: the path of a socket has a limit of about 100 bytes
        var bus = Directory.CreateTempSubdirectory("lub-bus-").FullName;
        try
        {
            async Task<int> Connections(bool window, IDictionary<string, string?> extra)
            {
                var connected = 0;
                using var cancel = new CancellationTokenSource();
                var listeners = new List<Task>();
                var env = new Dictionary<string, string?>(scratch.Env);
                foreach (var (key, value) in extra) env[key] = value;
                foreach (var name in new[] { "session", "system" })
                {
                    var path = Path.Combine(bus, name);
                    File.Delete(path);
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    socket.Bind(new UnixDomainSocketEndPoint(path));
                    socket.Listen();
                    env[name == "session" ? "DBUS_SESSION_BUS_ADDRESS" : "DBUS_SYSTEM_BUS_ADDRESS"] = "unix:path=" + path;
                    listeners.Add(Task.Run(async () =>
                    {
                        using (socket)
                        {
                            try
                            {
                                for (; ; )
                                {
                                    using var client = await socket.AcceptAsync(cancel.Token);
                                    Interlocked.Increment(ref connected);
                                }
                            }
                            catch (OperationCanceledException) { }
                        }
                    }));
                }
                string[] args = ["Game.csproj", "--capture", Path.Combine(run.Temp, "bus.png"), "--capture-frame", "3", "--state-dir", Path.Combine(run.Temp, "bus-state")];
                var output = window ? await run.Windowed(run.Site.Lub, args, env: env, cwd: dir) : await run.Headless(run.Site.Lub, args, env: env, cwd: dir);
                run.Check(output.Ok, $"lub (window: {window}) exited with {output.ExitCode}");
                cancel.Cancel();
                await Task.WhenAll(listeners);
                return connected;
            }
            var headless = await Connections(false, new Dictionary<string, string?>());
            run.Check(headless == 0, $"lub --headless connected to the bus {headless} times");
            if (Site.Which("Xvfb") != null)
            {
                using var display = PrivateDisplay.Start(run);
                var windowed = await Connections(true, display.Env);
                run.Check(windowed > 0, "lub with a window did not connect to the bus: the sockets do not see a connection");
            }
            else
                run.Log("no Xvfb here: the windowed run that shows the sockets work is not run");
        }
        finally
        {
            Directory.Delete(bus, true);
        }
    }

    /// <summary>An X server of the test's own (Xvfb), with the display number it chose itself: no window reaches the desktop of the machine.</summary>
    private sealed class PrivateDisplay : IDisposable
    {
        private readonly Process _process;
        private readonly string _runtime;
        public string Name { get; }

        /// <summary>The environment of a lub that shows its window there and reaches nothing else of the desktop: SDL takes X11, the runtime directory is an empty one
        /// of the test (libwayland finds a compositor's wayland-0 there even without WAYLAND_DISPLAY), the audio device is SDL's dummy, and both D-Bus addresses lead nowhere.</summary>
        public Dictionary<string, string?> Env => new()
        {
            ["DISPLAY"] = Name,
            ["SDL_VIDEO_DRIVER"] = "x11",
            ["XDG_RUNTIME_DIR"] = _runtime,
            ["WAYLAND_DISPLAY"] = null,
            ["WAYLAND_SOCKET"] = null,
            ["XAUTHORITY"] = null,
            ["SDL_AUDIO_DRIVER"] = "dummy",
            ["DBUS_SESSION_BUS_ADDRESS"] = "unix:path=/dev/null",
            ["DBUS_SYSTEM_BUS_ADDRESS"] = "unix:path=/dev/null",
        };

        private PrivateDisplay(Process process, string name, string runtime)
        {
            _process = process;
            Name = name;
            _runtime = runtime;
        }

        public static PrivateDisplay Start(Run run)
        {
            var info = new ProcessStartInfo("Xvfb") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "-displayfd", "1", "-nolisten", "tcp", "-screen", "0", "1280x720x24" }) info.ArgumentList.Add(a);
            var process = Process.Start(info) ?? throw new TestFailed("cannot start Xvfb");
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) run.Log("Xvfb: " + e.Data); };
            process.BeginErrorReadLine();
            var line = process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (line == null || !int.TryParse(line.Trim(), out var number))
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                throw new TestFailed("Xvfb did not say its display: " + line);
            }
            run.Log("Xvfb on :" + number);
            var runtime = Path.Combine(run.Temp, "runtime");
            Directory.CreateDirectory(runtime);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(runtime, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return new PrivateDisplay(process, ":" + number, runtime);
        }

        public void Dispose()
        {
            try { _process.Kill(); } catch (InvalidOperationException) { }
            _process.WaitForExit();
            _process.Dispose();
        }
    }
}
