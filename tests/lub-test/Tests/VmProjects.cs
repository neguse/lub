namespace LubTest.Tests;

/// <summary>Games that lub builds from their .csproj and plays (tests/vm/&lt;name&gt;/): hot reload, apps opened with App.Use, what Sys tells about a running app, C of a game.
/// A game writes its own files, so each runs in a copy of its directory, which it sees as the mount `test`.
/// The lines (NAME=VALUE) of a file `env` go to the environment, and a file `backend` names the one to draw with (Run.DirBackend).
/// The run has to end with 0, or with expect-crash.txt it has to fail; and the output has to hold each line of expect.txt or expect-crash.txt.</summary>
public static class VmProjects
{
    public static IEnumerable<Test> All(Site site)
    {
        // The C of a game is built with the C compiler of the OS into a .so
        if (!site.Linux) yield break;
        foreach (var dir in Directory.GetDirectories(site.Path_("tests", "vm")).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);
            yield return new Test("vm." + name, ["vm", "tools"], run => One(run, dir));
        }
    }

    private static async Task One(Run run, string source)
    {
        var site = run.Site;
        await Prepare.Lub(run);
        var dir = Path.Combine(run.Temp, "project");
        CopyTree(source, dir);
        var game = Path.Combine(dir, "game");
        // The C behind <Name>.ref.cs is <name>.c, and lub looks for it in <Name>.so
        foreach (var reference in Directory.GetFiles(game, "*.ref.cs"))
        {
            var stem = reference[..^".ref.cs".Length];
            var c = Path.Combine(game, Path.GetFileName(stem).ToLowerInvariant() + ".c");
            await run.Must(Environment.GetEnvironmentVariable("CC") ?? "cc",
                ["-shared", "-fPIC", "-O2", "-I" + site.Path_("include"), "-I" + site.Path_("src", "tcs-runtime"), c, "-o", stem + ".so"]);
        }
        var env = new Dictionary<string, string?>();
        var envFile = Path.Combine(dir, "env");
        foreach (var line in File.Exists(envFile) ? File.ReadAllLines(envFile) : [])
        {
            int eq = line.IndexOf('=');
            if (eq > 0) env[line[..eq]] = line[(eq + 1)..];
        }
        var output = await run.Headless(site.Lub, [Path.Combine(game, "Game.csproj"), "--mount", "test=" + dir], run.DirBackend(dir), env, timeout: TimeSpan.FromMinutes(3));
        var crash = Path.Combine(dir, "expect-crash.txt");
        var expect = Path.Combine(dir, "expect.txt");
        string? wanted = File.Exists(crash) ? crash : File.Exists(expect) ? expect : null;
        if (File.Exists(crash)) run.Check(!output.Ok, "did not crash");
        else run.Check(output.Ok, "lub exited with " + output.ExitCode);
        var missing = (wanted == null ? [] : File.ReadAllLines(wanted)).Where(want => !output.Text.Contains(want, StringComparison.Ordinal)).ToList();
        run.Check(missing.Count == 0, "missing in the output: " + string.Join(" ", missing.Select(m => "[" + m + "]")));
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
