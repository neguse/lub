using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>lider (lider/README.md), run by lub edit with the test's directory as lider (--mount lider=DIR, the app at its top):
/// the runtime tests (lider/tests/&lt;name&gt;/), whose project pulls in the lider sources and runs lider itself from its entry, and the tests of the editor core (lider/tests/editor/&lt;name&gt;/), which do not run lider.
/// What lider is told comes as its arguments (lider/src/Core/Options.cs).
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

    /// <summary>lider's font, which lider reads as data/ of its project, so a project that runs lider's code has data/ next to its .csproj, as lider/src does.</summary>
    private static void LinkData(Run run, string dir) => Directory.CreateSymbolicLink(Path.Combine(dir, "data"), run.Site.Path_("lider", "src", "data"));

    /// <summary>The kana-kanji conversion dictionary, which is not in the repository (lider/scripts/build-dict.sh makes it).
    /// lub edit mounts lider/data next to the directory of lub as dict/, which is lider/data of the checkout for a build at its top.</summary>
    private static string Dict(Run run) => run.Site.Path_("lider", "data", "mozc.dict");

    /// <summary>lub edit with dir as lider, and as work/ (where lider finds the game and the test's files), and a liderdata/ of the test's own.</summary>
    private static string[] Edit(string dir)
    {
        var data = Path.Combine(dir, "liderdata");
        Directory.CreateDirectory(data);
        return ["edit", "--mount", "lider=" + dir, "--mount", "work=" + dir, "--mount", "liderdata=" + data];
    }

    private static async Task Runtime(Run run, string source)
    {
        await Prepare.Lub(run);
        var lider = run.Site.Path_("lider");
        var dict = Dict(run);
        if (Path.GetFileName(source) == "ime") run.Check(File.Exists(dict), dict + " is missing (make it with lider/scripts/build-dict.sh lider/data)");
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
        // The game that lider opens (if any), and the file that the test opens in a window and rewrites (in game/ when it is part of the game),
        // as lider names them: under work/, the test's directory
        string[] game = File.Exists(Path.Combine(dir, "game", "Game.csproj")) ? [Path.Combine("game", "Game.csproj")] : [];
        var target = File.Exists(Path.Combine(dir, "game", "Target.cs")) ? "work/game/Target.cs" : "work/Target.cs";
        var output = await run.Headless(run.Site.Lub, [.. Edit(dir), .. game, "--", "--root", "work", "--active", "--test-file", target],
            run.DirBackend(dir), cwd: dir, timeout: TimeSpan.FromMinutes(3));
        run.Check(output.Ok, "lub edit exited with " + output.ExitCode);
    }

    private static async Task Editor(Run run, string source)
    {
        await Prepare.Lub(run);
        var site = run.Site;
        var lider = site.Path_("lider");
        var entry = Path.GetFileNameWithoutExtension(Directory.GetFiles(source, "Test*.cs").Order(StringComparer.Ordinal).First());
        // The module is the app at the top of its directory, and the test's files go next to it (its project), where the editor core reads lider's data/
        var dir = Path.Combine(run.Temp, "app");
        Directory.CreateDirectory(dir);
        var module = Path.Combine(dir, "test.tcsb");
        // The test, the shared test code, the editor core and what it uses of lider, and the implementation sources of cs-lib
        string[] sources =
        [
            .. Directory.GetFiles(source, "*.cs").Order(StringComparer.Ordinal),
            Path.Combine(lider, "tests", "editor", "EditorTest.cs"),
            .. Directory.GetFiles(Path.Combine(lider, "src", "Editor"), "*.cs").Order(StringComparer.Ordinal),
            Path.Combine(lider, "src", "Core", "Utf8.cs"), Path.Combine(lider, "src", "Core", "Keys.cs"), Path.Combine(lider, "src", "Core", "Options.cs"),
            Path.Combine(lider, "src", "Disk.cs"),
            .. Directory.GetFiles(site.Path_("cs-lib"), "*.cs", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "lub_stub.cs").Order(StringComparer.Ordinal),
        ];
        await run.MustTcs(["vm", .. sources, "--ref", site.Path_("cs-lib", "lub_stub.cs"), "--ref", Path.Combine(lider, "src", "Jamo.ref.cs"),
            "--export", entry + ".*", "-o", module]);
        LinkData(run, dir);
        var output = await run.Headless(site.Lub, [.. Edit(dir), "--entry", entry], cwd: dir, timeout: TimeSpan.FromMinutes(2));
        run.Check(output.Ok, "lub edit exited with " + output.ExitCode);
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
