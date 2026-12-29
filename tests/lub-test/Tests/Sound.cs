namespace LubTest.Tests;

/// <summary>Nobody waits for the sound device: lub runs in a window on a sound service (tests/c/sound_service.c) that answers when the test says so, or not at all.
/// Only on Linux is the sound service behind a library that another one can stand in for. The window is one of SDL's offscreen driver, so no display is needed.
/// On Windows and macOS, whose CI machines have a desktop, lub opens and closes the device of the machine, or the one that miniaudio has for a machine without any.
/// Without a window lub opens no sound device.</summary>
public static class Sound
{
    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux)
        {
            yield return new Test("sound.soon.vm", ["cs", "cs-steps"], run => CsRuntime.On(run, "vm", "TestAudioDevice", ["--", "opens=soon"], window: true));
            yield break;
        }
        yield return new Test("smoke.audio_device", ["smoke", "c"], async run =>
        {
            await Prepare.Lub(run);
            await Prepare.Target(run, "lub_audio_device_smoke");
            var env = await Service(run, Path.Combine(run.Temp, "answer.txt"));
            env["SDL_ASSERT"] = "abort";
            var output = await run.Exec(site.Exe("lub_audio_device_smoke"), [], env);
            run.Check(output.Ok, "lub_audio_device_smoke exited with " + output.ExitCode);
        });
        foreach (var runner in new[] { "vm", "dotnet", "c" })
        {
            // The whole life of the sounds of a game, and its end, on a service that never answers.
            // A frame that waits is ended by the watchdog, or on .NET, which has none, by the time limit of the test, and so is an end that waits
            yield return new Test($"sound.no-answer.{runner}", ["cs", "cs-steps"], async run =>
            {
                var output = await On(run, runner, "TestAudio", answer: null, []);
                run.Check(!output.Text.Contains("audio: device OK", StringComparison.Ordinal), "a device opened without an answer of the sound service");
            });
            // The game itself says when the service answers
            yield return new Test($"sound.late.{runner}", ["cs", "cs-steps"], async run =>
            {
                var state = Path.Combine(run.Temp, "state");
                var output = await On(run, runner, "TestAudioDevice", answer: Path.Combine(state, "save", "sound", "answer.txt"), ["--state-dir", state, "--", "opens=late"]);
                run.Check(output.Text.Contains("audio: device OK (", StringComparison.Ordinal), "lub does not say that the device opened");
            });
            // The same run every time, whatever the service does, and the same as without a window
            yield return new Test($"sound.fixed-dt.{runner}", ["cs", "cs-steps"], async run =>
            {
                string[] args = ["--fixed-dt", CsRuntime.FixedDt, "--", "opens=never"];
                var there = Path.Combine(run.Temp, "answer.txt");
                File.WriteAllText(there, "");
                var headless = await CsRuntime.On(run, runner, "TestAudioDevice", args);
                foreach (var answer in new[] { there, null })
                {
                    var output = await On(run, runner, "TestAudioDevice", answer, args);
                    run.Check(output.Stdout == headless.Stdout, "a run in a window, on a sound service that " + (answer == null ? "does not answer" : "answers at once") + ", is not the run without a window");
                }
            });
        }
    }

    /// <summary>Runs an entry of tests/cs in a window, on the sound service of Service.</summary>
    private static async Task<Output> On(Run run, string runner, string entry, string? answer, string[] args)
    {
        var env = await Service(run, answer);
        env["SDL_VIDEO_DRIVER"] = "offscreen";
        return await CsRuntime.On(run, runner, entry, args, env, window: true);
    }

    /// <summary>The environment in which the sound service is the one of the tests. It answers when the file answer is there, and never when answer is null.</summary>
    private static async Task<Dictionary<string, string?>> Service(Run run, string? answer)
    {
        await Prepare.Target(run, "lub_sound_service");
        var libraries = Directory.CreateDirectory(Path.Combine(run.Temp, "lib")).FullName;
        // The first name that miniaudio tries of each of its sound libraries
        foreach (var name in new[] { "libpulse.so", "libasound.so.2", "libjack.so" })
            if (!File.Exists(Path.Combine(libraries, name))) File.CreateSymbolicLink(Path.Combine(libraries, name), Path.Combine(run.Site.Build, "liblub_sound_service.so"));
        return new Dictionary<string, string?> { ["LD_LIBRARY_PATH"] = libraries, ["LUB_TEST_SOUND_ANSWER"] = answer };
    }
}
