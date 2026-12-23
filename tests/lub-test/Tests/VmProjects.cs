namespace LubTest.Tests;

/// <summary>Games that lub builds from their .csproj and plays (tests/vm/&lt;name&gt;/): hot reload, apps opened with App.Use, what Sys tells about a running app, C of a game.
/// A game writes its own files, so each runs in a copy of its directory, which it sees as the mount `test`.
/// The lines (NAME=VALUE) of a file `env` go to the environment, and a file `backend` names the one to draw with (Run.DirBackend).
/// The run has to end with 0, or with expect-crash.txt it has to fail; and the output has to hold each line of expect.txt or expect-crash.txt.</summary>
public static class VmProjects
{
    public static IEnumerable<Test> All(Site site)
    {
        // The C and the C++ of a game are built with the compilers of the OS into a .so
        if (!site.Linux) yield break;
        foreach (var dir in Directory.GetDirectories(site.Path_("tests", "vm")).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);
            yield return new Test("vm." + name, ["vm", "tools"], async run =>
            {
                await Prepare.Lub(run);
                await Play(run, site.Lub, dir);
            });
        }
    }

    /// <summary>Plays the game of a directory of tests/vm with a player. linked are the C and C++ files of the game that are part of the player already, so that it gets no library of them.</summary>
    public static async Task Play(Run run, string player, string source, params string[] linked)
    {
        var site = run.Site;
        var dir = Path.Combine(run.Temp, Path.GetFileNameWithoutExtension(player));
        CopyTree(source, dir);
        var game = Path.Combine(dir, "game");
        // The C or C++ behind <Name>.ref.cs is <name>.c or <name>.cpp, and lub looks for it in <Name>.so
        foreach (var file in Directory.GetFiles(game).Where(f => Path.GetExtension(f) is ".c" or ".cpp" && !linked.Contains(Path.GetFileName(f))))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var library = Path.Combine(game, char.ToUpperInvariant(name[0]) + name[1..] + ".so");
            var compiler = Path.GetExtension(file) == ".c" ? Environment.GetEnvironmentVariable("CC") ?? "cc" : Environment.GetEnvironmentVariable("CXX") ?? "c++";
            await run.Must(compiler,
                ["-shared", "-fPIC", "-O2", "-Wall", "-Wextra", "-Werror", "-I" + site.Path_("include"), "-I" + site.Path_("src", "tcs-runtime"), file, "-o", library]);
        }
        var env = new Dictionary<string, string?>();
        var envFile = Path.Combine(dir, "env");
        foreach (var line in File.Exists(envFile) ? File.ReadAllLines(envFile) : [])
        {
            int eq = line.IndexOf('=');
            if (eq > 0) env[line[..eq]] = line[(eq + 1)..];
        }
        var output = await run.Headless(player, [Path.Combine(game, "Game.csproj"), "--mount", "test=" + dir], run.DirBackend(dir), env, timeout: TimeSpan.FromMinutes(3));
        var crash = Path.Combine(dir, "expect-crash.txt");
        var expect = Path.Combine(dir, "expect.txt");
        string? wanted = File.Exists(crash) ? crash : File.Exists(expect) ? expect : null;
        if (File.Exists(crash)) run.Check(!output.Ok, "did not crash");
        else run.Check(output.Ok, Path.GetFileName(player) + " exited with " + output.ExitCode);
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
