using System.Diagnostics;
using System.Text;

namespace LubTest;

/// <summary>What a process run gave back: Text is stdout and stderr together in the order they came, Stdout and Stderr are each alone.</summary>
public sealed record Output(int ExitCode, string Text, string Stdout, string Stderr)
{
    public bool Ok => ExitCode == 0;
}

/// <summary>One execution of a test: its log, its temporary directory, and the ways to start processes.</summary>
public sealed class Run(Site site, Test test, CancellationToken cancel)
{
    public Site Site { get; } = site;
    public Test Test { get; } = test;
    private readonly StringBuilder _log = new();
    private string? _temp;

    public string LogText { get { lock (_log) return _log.ToString(); } }

    public void Log(string line)
    {
        lock (_log) _log.Append(line).Append('\n');
    }

    public void Fail(string message) => throw new TestFailed(message);

    public void Check(bool ok, string message)
    {
        if (!ok) Fail(message);
    }

    /// <summary>A directory for this test's files. Removed when the test passes, kept (and named in the report) when it fails.</summary>
    public string Temp
    {
        get
        {
            if (_temp == null)
            {
                _temp = Path.Combine(Site.Logs, Sanitize(Test.Name));
                Directory.CreateDirectory(_temp);
            }
            return _temp;
        }
    }

    public string? TempIfMade => _temp;

    private static string Sanitize(string name) => string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));

    /// <summary>Starts a process, waits for it, and returns its exit code and its output (stdout and stderr together, also added to the log).
    /// A dotnet command that builds projects (build, run) waits for the other one to finish (Site.WithDotnetBuild); the timeout counts from when it starts.</summary>
    public Task<Output> Exec(string exe, IEnumerable<string> args, IDictionary<string, string?>? env = null, string? cwd = null,
        TimeSpan? timeout = null)
    {
        string[] list = [.. args];
        var builds = Path.GetFileNameWithoutExtension(exe) == "dotnet" && list.Length > 0 && list[0] is "build" or "run";
        return builds ? Site.WithDotnetBuild(() => ExecNow(exe, list, env, cwd, timeout)) : ExecNow(exe, list, env, cwd, timeout);
    }

    private async Task<Output> ExecNow(string exe, string[] args, IDictionary<string, string?>? env, string? cwd, TimeSpan? timeout)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = cwd ?? Site.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var (key, value) in env ?? new Dictionary<string, string?>())
        {
            if (value == null) info.Environment.Remove(key);
            else info.Environment[key] = value;
        }
        Log("$ " + string.Join(" ", (env ?? new Dictionary<string, string?>()).Select(kv => kv.Key + "=" + kv.Value))
            + (env is { Count: > 0 } ? " " : "") + exe + " " + string.Join(" ", info.ArgumentList));
        var text = new StringBuilder();
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        using var process = new Process { StartInfo = info };
        void Take(string? line, bool isStdout)
        {
            if (line == null) return;
            lock (text)
            {
                text.Append(line).Append('\n');
                (isStdout ? stdout : stderr).Append(line).Append('\n');
            }
            Log(line);
        }
        process.OutputDataReceived += (_, e) => Take(e.Data, true);
        process.ErrorDataReceived += (_, e) => Take(e.Data, false);
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            throw new TestFailed("cannot start " + exe + ": " + e.Message);
        }
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        if (timeout is { } t) limit.CancelAfter(t);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None);
            throw new TestFailed((cancel.IsCancellationRequested ? "the test timed out during: " : "timed out: ") + exe + " " + string.Join(" ", info.ArgumentList));
        }
        // The readers finish after the exit
        process.WaitForExit();
        lock (text) return new Output(process.ExitCode, text.ToString(), stdout.ToString(), stderr.ToString());
    }

    /// <summary>Copies a program that the test then starts. On Unix another process writes the copy: what is open for writing here is also open in every process that the tests beside this one are just starting,
    /// and Linux does not start a program that is open for writing ("Text file busy").</summary>
    public async Task CopyProgram(string from, string to)
    {
        if (Site.Windows) File.Copy(from, to, overwrite: true);
        else await Must("cp", [from, to]);
    }

    /// <summary>Starts a process and returns at once. The caller waits for it or kills it. Its output goes to the log and to Started.Text.</summary>
    public Started Start(string exe, IEnumerable<string> args, IDictionary<string, string?>? env = null, string? cwd = null)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = cwd ?? Site.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var (key, value) in env ?? new Dictionary<string, string?>())
        {
            if (value == null) info.Environment.Remove(key);
            else info.Environment[key] = value;
        }
        Log("$ (started) " + exe + " " + string.Join(" ", info.ArgumentList));
        var started = new Started(new Process { StartInfo = info }, Log);
        cancel.Register(started.Kill);
        return started;
    }

    /// <summary>Starts a lub game with --virtual and the --backend of Headless added to args (a run driven by commands that shows nothing and keeps nothing),
    /// and returns the program's end of the protocol. Lines both ways go to the log.</summary>
    public Controlled Control(string exe, IEnumerable<string> args, IDictionary<string, string?>? env = null, string? cwd = null) =>
        Drive(exe, GameArgs(Options(args, ["--virtual"]), null), env, cwd);

    /// <summary>Starts a lub game with exactly args, which make it take commands (--control or --virtual), and returns the program's end of the protocol.</summary>
    public Controlled Drive(string exe, IEnumerable<string> args, IDictionary<string, string?>? env = null, string? cwd = null)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = cwd ?? Site.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var (key, value) in GameEnv(env))
        {
            if (value == null) info.Environment.Remove(key);
            else info.Environment[key] = value;
        }
        Log("$ (controlled) " + exe + " " + string.Join(" ", info.ArgumentList));
        var controlled = new Controlled(new Process { StartInfo = info }, Log);
        cancel.Register(controlled.Kill);
        return controlled;
    }

    /// <summary>Exec, and the test fails unless the process exits with 0.</summary>
    public async Task<Output> Must(string exe, IEnumerable<string> args, IDictionary<string, string?>? env = null, string? cwd = null,
        TimeSpan? timeout = null)
    {
        var output = await Exec(exe, args, env, cwd, timeout);
        if (!output.Ok) Fail(Path.GetFileName(exe) + " exited with " + output.ExitCode);
        return output;
    }

    /// <summary>Runs a script of the repo, and the test fails unless it exits with 0. Scripts build .NET projects, so no other build of one runs beside it.</summary>
    public Task<Output> Script(string script, IEnumerable<string>? args = null, IDictionary<string, string?>? env = null, TimeSpan? timeout = null) =>
        Site.WithDotnetBuild(() => Must(Site.Bash, [script, .. args ?? []], env, timeout: timeout ?? TimeSpan.FromMinutes(20)));

    /// <summary>Runs tcs (the .NET tcs, built once) with the given arguments.</summary>
    public async Task<Output> Tcs(IEnumerable<string> args, string? cwd = null)
    {
        return await Exec("dotnet", [await Prepare.Tcs(this), .. args], cwd: cwd, timeout: TimeSpan.FromMinutes(20));
    }

    /// <summary>Tcs, and the test fails unless tcs exits with 0.</summary>
    public async Task<Output> MustTcs(IEnumerable<string> args, string? cwd = null)
    {
        var output = await Tcs(args, cwd);
        if (!output.Ok) Fail("tcs exited with " + output.ExitCode);
        return output;
    }

    /// <summary>Runs a lub game with --headless (no window, no audio device, no OS input) and --backend with the backend and device pair given,
    /// else with the first pair of Site.Backends, so that what it draws does not depend on the machine, and the logged command line says what drew.
    /// exe is anything that takes the arguments of lub: lub, a .NET or tcs C game.</summary>
    public Task<Output> Headless(string exe, IEnumerable<string> args, string? backend = null, IDictionary<string, string?>? env = null,
        string? cwd = null, TimeSpan? timeout = null) =>
        Game(exe, Options(args, ["--headless"]), backend, env, cwd, timeout);

    /// <summary>Runs a lub game as Headless does, but in a window, which needs a display.</summary>
    public Task<Output> Windowed(string exe, IEnumerable<string> args, string? backend = null, IDictionary<string, string?>? env = null,
        string? cwd = null, TimeSpan? timeout = null) =>
        Game(exe, args, backend, env, cwd, timeout);

    private Task<Output> Game(string exe, IEnumerable<string> args, string? backend, IDictionary<string, string?>? env, string? cwd, TimeSpan? timeout) =>
        Exec(exe, GameArgs(args, backend), GameEnv(env), cwd, timeout ?? TimeSpan.FromMinutes(10));

    /// <summary>The pair of Site.Backends for the backend that a test directory names in its file `backend` (a test that needs what only that backend does,
    /// such as GPU pass times), else null for the first pair. The test fails if no pair has that backend.</summary>
    public string? DirBackend(string dir)
    {
        var file = Path.Combine(dir, "backend");
        if (!File.Exists(file)) return null;
        var backend = File.ReadAllText(file).Trim();
        var pair = Site.Pair(backend);
        Check(pair != null, $"{file} asks for {backend}, and no --backend pair draws with it");
        return pair;
    }

    /// <summary>The arguments of a lub game with --backend added: the pair given, else the first of Site.Backends.</summary>
    public string[] GameArgs(IEnumerable<string> args, string? backend) => Options(args, ["--backend", backend ?? Site.Backend]);

    /// <summary>args with options of lub added before the "--" that starts the game's own arguments (App.Args), or at the end when there is none.</summary>
    public static string[] Options(IEnumerable<string> args, string[] options)
    {
        var all = args.ToList();
        var app = all.IndexOf("--");
        all.InsertRange(app < 0 ? all.Count : app, options);
        return [.. all];
    }

    private static Dictionary<string, string?> GameEnv(IDictionary<string, string?>? env)
    {
        var all = new Dictionary<string, string?>(env ?? new Dictionary<string, string?>());
        // A failed SDL assertion would otherwise sit in a message box nobody clicks
        if (!all.ContainsKey("SDL_ASSERT") && Environment.GetEnvironmentVariable("SDL_ASSERT") == null) all["SDL_ASSERT"] = "abort";
        return all;
    }
}
