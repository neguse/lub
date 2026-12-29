using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace LubTest;

/// <summary>A lub started with --control (docs/manual/11-export-and-run.md, Run.Control): Send writes one command line and returns its answer,
/// and the events that came before the answer are kept in Events. Every line lub wrote to stdout is in Lines, in order.
/// stdout is read only while Send or Exit waits for a line, so a test that does neither leaves lub's lines in the pipe.</summary>
public sealed class Controlled
{
    private static readonly UTF8Encoding Strict = new(false, true);

    private readonly Process _process;
    private readonly Action<string> _log;
    private readonly Stream _in, _out;
    private byte[] _buf = new byte[1 << 16];
    private int _start, _end;
    private bool _closed;

    public List<string> Lines { get; } = [];
    public List<JsonObject> Events { get; } = [];
    private readonly StringBuilder _stderr = new();

    /// <summary>What lub wrote to stderr so far (its log).</summary>
    public string Stderr { get { lock (_stderr) return _stderr.ToString(); } }

    public int Id => _process.Id;

    public Controlled(Process process, Action<string> log)
    {
        _process = process;
        _log = log;
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (_stderr) _stderr.Append(e.Data).Append('\n');
            log(e.Data);
        };
        process.Start();
        process.BeginErrorReadLine();
        _in = process.StandardInput.BaseStream;
        _out = process.StandardOutput.BaseStream;
    }

    /// <summary>Sends a command and waits for its answer ({"ok":...}). The test fails if lub ends first, if a line is not a JSON object, or after the limit.</summary>
    public Task<JsonObject> Send(string command, TimeSpan? limit = null) => Send(Encoding.UTF8.GetBytes(command), limit);

    /// <summary>Sends a command given as the bytes of the line (which need not be UTF-8), and waits for its answer as Send does.</summary>
    public async Task<JsonObject> Send(byte[] command, TimeSpan? limit = null)
    {
        await Write(command);
        var shown = Encoding.UTF8.GetString(command);
        using var cancel = new CancellationTokenSource(limit ?? TimeSpan.FromMinutes(3));
        for (; ; )
        {
            var line = await ReadLine(cancel.Token, "no answer to " + shown) ?? throw new TestFailed("lub ended before it answered " + shown);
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
    public Task Write(string command) => Write(Encoding.UTF8.GetBytes(command));

    private async Task Write(byte[] command)
    {
        _log("> " + Encoding.UTF8.GetString(command));
        await _in.WriteAsync(command);
        await _in.WriteAsync("\n"u8.ToArray());
        await _in.FlushAsync();
    }

    /// <summary>Ends stdin, as a program that stops driving lub does.</summary>
    public void CloseInput() => _process.StandardInput.Close();

    /// <summary>Closes stdout, as a program that stops reading the answers does: lub cannot write its lines.</summary>
    public void CloseOutput() => _out.Dispose();

    /// <summary>Closes stdin and stdout, as a program that has gone does: lub reads no more commands and cannot write its lines.</summary>
    public void Abandon()
    {
        CloseInput();
        CloseOutput();
    }

    /// <summary>Waits until lub ends, without reading its stdout, and returns its exit code, or null if it still runs after the limit.</summary>
    public async Task<int?> Ended(TimeSpan limit)
    {
        using var cancel = new CancellationTokenSource(limit);
        try { await _process.WaitForExitAsync(cancel.Token); }
        catch (OperationCanceledException) { return null; }
        return _process.ExitCode;
    }

    /// <summary>Waits until lub uses no CPU for a while: with nothing read from stdout, it is blocked writing a line into the full pipe.</summary>
    public async Task Blocked(TimeSpan limit)
    {
        var until = DateTime.UtcNow + limit;
        var used = _process.TotalProcessorTime;
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(500);
            _process.Refresh();
            var now = _process.TotalProcessorTime;
            if (now - used < TimeSpan.FromMilliseconds(20)) return;
            used = now;
        }
        throw new TestFailed("lub did not block on its stdout");
    }

    /// <summary>Sends lub a signal (INT, TERM) as kill does. Not on Windows.</summary>
    public void Signal(string name)
    {
        using var kill = Process.Start("kill", ["-s", name, _process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        kill.WaitForExit();
        if (kill.ExitCode != 0) throw new TestFailed("kill -s " + name + " exited with " + kill.ExitCode);
    }

    /// <summary>Waits until lub ends (after quit), and returns its exit code. The lines it wrote after the last answer go to Lines.</summary>
    public async Task<int> Exit(TimeSpan limit)
    {
        using var cancel = new CancellationTokenSource(limit);
        while (await ReadLine(cancel.Token, "lub did not close its stdout") != null) { }
        try { await _process.WaitForExitAsync(cancel.Token); }
        catch (OperationCanceledException) { throw new TestFailed("lub did not end"); }
        return _process.ExitCode;
    }

    /// <summary>The next line of stdout (into Lines), or null at its end. The test fails if the line is not UTF-8, or with timeout once cancel fires.</summary>
    private async Task<string?> ReadLine(CancellationToken cancel, string timeout)
    {
        for (; ; )
        {
            var newline = Array.IndexOf(_buf, (byte)'\n', _start, _end - _start);
            if (newline >= 0 || (_closed && _end > _start))
            {
                var end = newline >= 0 ? newline : _end;
                var bytes = _buf.AsSpan(_start, end - _start);
                _start = newline >= 0 ? newline + 1 : _end;
                string line;
                try { line = Strict.GetString(bytes); }
                catch (DecoderFallbackException) { throw new TestFailed("not UTF-8 on stdout: " + Encoding.UTF8.GetString(bytes)); }
                _log("< " + line);
                Lines.Add(line);
                return line;
            }
            if (_closed) return null;
            if (_start > 0)
            {
                Array.Copy(_buf, _start, _buf, 0, _end - _start);
                _end -= _start;
                _start = 0;
            }
            if (_end == _buf.Length) Array.Resize(ref _buf, _buf.Length * 2);
            // A read on a pipe does not stop when cancelled: the test fails, and the caller's Kill ends the read
            var read = _out.ReadAsync(_buf, _end, _buf.Length - _end);
            if (await Task.WhenAny(read, Task.Delay(Timeout.Infinite, cancel)) != read) throw new TestFailed(timeout);
            var n = await read;
            if (n == 0) _closed = true;
            _end += n;
        }
    }

    public void Kill()
    {
        try { _process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
    }
}
