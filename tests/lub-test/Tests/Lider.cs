using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>lider (lider/README.md) on its own player (lider/build/player/lider_player, built by lider/scripts/build-player.sh before the tests):
/// the runtime tests (lider/tests/&lt;name&gt;/), whose entry pulls in the lider sources and runs lider itself, and the tests of the editor core (lider/tests/editor/&lt;name&gt;/), which do not run lider.
/// A test rewrites and writes files, so it runs in a directory of its own. With a `backend` file, a runtime test draws with that backend (Run.DirBackend).</summary>
public static class Lider
{
    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        var lider = site.Path_("lider");
        foreach (var dir in Directory.GetDirectories(Path.Combine(lider, "tests")).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);
            if (name == "editor") continue;
            yield return new Test("lider." + name, ["lider"], run => Runtime(run, dir));
        }
        foreach (var dir in Directory.GetDirectories(Path.Combine(lider, "tests", "editor")).Order(StringComparer.Ordinal))
            yield return new Test("lider.editor." + Path.GetFileName(dir), ["lider"], run => Editor(run, dir));
    }

    private static string Player(Run run)
    {
        var player = run.Site.Path_("lider", "build", "player", "lider_player");
        run.Check(File.Exists(player), player + " is missing (build it with lider/scripts/build-player.sh)");
        return player;
    }

    /// <summary>lider's data (the font, and the kana-kanji conversion dictionary, which is not in the repository: lider/scripts/build-dict.sh makes it).
    /// lider reads them as data/ of its project, so a project that runs lider's code has data/ next to its .csproj, as lider/src does.</summary>
    private static string Data(Run run) => run.Site.Path_("lider", "src", "data");

    private static void LinkData(Run run, string dir) => Directory.CreateSymbolicLink(Path.Combine(dir, "data"), Data(run));

    /// <summary>The mounts that lider (lider/src/Lider.csproj) declares, which a test entry that runs lider's code does not:
    /// work is the test's directory, where the player starts, and liderdata a directory of the test's own.</summary>
    private static string[] Mounts(string dir)
    {
        var data = Path.Combine(dir, "liderdata");
        Directory.CreateDirectory(data);
        return ["--mount", "work=" + dir, "--mount", "liderdata=" + data];
    }

    private static async Task Runtime(Run run, string source)
    {
        var lider = run.Site.Path_("lider");
        var player = Player(run);
        var dict = Path.Combine(Data(run), "mozc.dict");
        if (Path.GetFileName(source) == "ime") run.Check(File.Exists(dict), dict + " is missing (make it with lider/scripts/build-dict.sh lider/src/data)");
        var dir = Path.Combine(run.Temp, "test");
        CopyTree(source, dir);
        // The references point to the lider directory (the csproj of the app that the test opens is one directory below), and those projects get lider's data
        foreach (var project in Directory.GetFiles(dir, "*.csproj", SearchOption.AllDirectories).Where(p => Path.GetRelativePath(dir, p).Split(Path.DirectorySeparatorChar).Length <= 2))
        {
            var text = File.ReadAllText(project);
            if (!Regex.IsMatch(text, @"(\.\./)+src/Lider\.csproj")) continue;
            File.WriteAllText(project, Regex.Replace(text, @"(\.\./)+src/Lider\.csproj", Path.Combine(lider, "src", "Lider.csproj")));
            LinkData(run, Path.GetDirectoryName(project)!);
        }
        var entry = Path.GetFileName(Directory.GetFiles(dir, "*.csproj").Order(StringComparer.Ordinal).First());
        // The game that lider opens (if any), and the file that the test opens in a window and rewrites (in game/ when it is part of the game),
        // as lider names them: under work/, the test's directory
        var game = File.Exists(Path.Combine(dir, "game", "Game.csproj")) ? "work/game/Game.csproj" : "";
        var target = File.Exists(Path.Combine(dir, "game", "Target.cs")) ? "work/game/Target.cs" : "work/Target.cs";
        var env = new Dictionary<string, string?>();
        env["LIDER_ROOT"] = "work";
        env["LIDER_GAME"] = game;
        env["LIDER_ACTIVE"] = "1";
        env["LIDER_TEST_FILE"] = target;
        var output = await run.Headless(player, [entry, .. Mounts(dir)], run.DirBackend(dir), env, dir, TimeSpan.FromMinutes(3));
        run.Check(output.Ok, "the player exited with " + output.ExitCode);
    }

    private static async Task Editor(Run run, string source)
    {
        var site = run.Site;
        var lider = site.Path_("lider");
        var player = Player(run);
        var entry = Path.GetFileNameWithoutExtension(Directory.GetFiles(source, "Test*.cs").Order(StringComparer.Ordinal).First());
        var dir = run.Temp;
        var module = Path.Combine(dir, "test.tcsb");
        // The test, the shared test code, the editor core and what it uses of lider, and the implementation sources of cs-lib
        string[] sources =
        [
            .. Directory.GetFiles(source, "*.cs").Order(StringComparer.Ordinal),
            Path.Combine(lider, "tests", "editor", "EditorTest.cs"),
            .. Directory.GetFiles(Path.Combine(lider, "src", "Editor"), "*.cs").Order(StringComparer.Ordinal),
            Path.Combine(lider, "src", "Core", "Utf8.cs"), Path.Combine(lider, "src", "Core", "Keys.cs"), Path.Combine(lider, "src", "Disk.cs"),
            .. Directory.GetFiles(site.Path_("cs-lib"), "*.cs", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "lub_stub.cs").Order(StringComparer.Ordinal),
        ];
        await run.MustTcs(["vm", .. sources, "--ref", site.Path_("cs-lib", "lub_stub.cs"), "--ref", Path.Combine(lider, "src", "Jamo.ref.cs"),
            "--export", entry + ".*", "-o", module]);
        // The test's files go next to the module (its project), and the editor core reads lider's data/ there
        LinkData(run, dir);
        var output = await run.Headless(player, [module, "--entry", entry, .. Mounts(dir)], cwd: dir, timeout: TimeSpan.FromMinutes(2));
        run.Check(output.Ok, "the player exited with " + output.ExitCode);
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
