using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LubTest;

/// <summary>A lub started with --control (docs/manual/11-export-and-run.md, Run.Control): Send writes one command line and returns its answer,
/// and the events that came before the answer are kept in Events. Every line lub wrote to stdout is in Lines, in order.</summary>
public sealed class Controlled
{
    private readonly Process _process;
    private readonly Action<string> _log;
    private readonly Queue<string> _pending = new();
    private readonly SemaphoreSlim _arrived = new(0);
    private bool _closed;

    public List<string> Lines { get; } = [];
    public List<JsonObject> Events { get; } = [];

    public Controlled(Process process, Action<string> log)
    {
        _process = process;
        _log = log;
        process.OutputDataReceived += (_, e) =>
        {
            lock (_pending)
            {
                if (e.Data == null) _closed = true;
                else _pending.Enqueue(e.Data);
            }
            if (e.Data != null) log("< " + e.Data);
            _arrived.Release();
        };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) log(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    /// <summary>Sends a command and waits for its answer ({"ok":...}). The test fails if lub ends first, if a line is not a JSON object, or after the limit.</summary>
    public async Task<JsonObject> Send(string command, TimeSpan? limit = null)
    {
        await Write(command);
        using var cancel = new CancellationTokenSource(limit ?? TimeSpan.FromMinutes(3));
        for (; ; )
        {
            try { await _arrived.WaitAsync(cancel.Token); }
            catch (OperationCanceledException) { throw new TestFailed("no answer to " + command); }
            string? line;
            lock (_pending)
            {
                if (_pending.Count == 0)
                {
                    if (_closed) throw new TestFailed("lub ended before it answered " + command);
                    continue;
                }
                line = _pending.Dequeue();
            }
            Lines.Add(line);
            var json = JsonNode.Parse(line) as JsonObject ?? throw new TestFailed("not a JSON object on stdout: " + line);
            if (json.ContainsKey("ok")) return json;
            if (!json.ContainsKey("event")) throw new TestFailed("neither an answer nor an event: " + line);
            Events.Add(json);
        }
    }

    /// <summary>Sends a command, and the test fails unless it succeeds.</summary>
    public async Task<JsonObject> Must(string command, TimeSpan? limit = null)
    {
        var answer = await Send(command, limit);
        if (answer["ok"]?.GetValue<bool>() != true) throw new TestFailed(command + " failed: " + answer.ToJsonString());
        return answer;
    }

    /// <summary>Sends a command and does not wait for its answer: Exit collects it with the rest.</summary>
    public async Task Write(string command)
    {
        _log("> " + command);
        await _process.StandardInput.WriteLineAsync(command);
        await _process.StandardInput.FlushAsync();
    }

    /// <summary>Ends stdin, as a program that stops driving lub does.</summary>
    public void CloseInput() => _process.StandardInput.Close();

    /// <summary>Waits until lub ends (after quit), and returns its exit code. The lines it wrote after the last answer go to Lines.</summary>
    public async Task<int> Exit(TimeSpan limit)
    {
        using var cancel = new CancellationTokenSource(limit);
        try { await _process.WaitForExitAsync(cancel.Token); }
        catch (OperationCanceledException) { throw new TestFailed("lub did not end"); }
        _process.WaitForExit();
        lock (_pending)
            while (_pending.Count > 0) Lines.Add(_pending.Dequeue());
        return _process.ExitCode;
    }

    public void Kill()
    {
        try { _process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
    }
}
