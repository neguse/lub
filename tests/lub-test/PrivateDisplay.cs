using System.Diagnostics;

namespace LubTest;

/// <summary>An X server of the test's own (Xvfb), with the display number it chose itself: no window reaches the desktop of the machine.</summary>
public sealed class PrivateDisplay : IDisposable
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
