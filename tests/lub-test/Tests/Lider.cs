using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>lider (lider/README.md), run by lub edit with the test's directory as lider (--mount lider=DIR, the app at its top):
/// the runtime tests (lider/tests/&lt;name&gt;/), which hold a lider and run it from their entry, and the tests of the editor core (lider/tests/editor/&lt;name&gt;/), which do not run lider.
/// Both take the sources of lider and what the tests share from lider/tests/common/.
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
            if (name is "editor" or "common") continue;
            yield return new Test("lider." + name, ["lider"], run => Runtime(run, dir));
        }
        foreach (var dir in Directory.GetDirectories(Path.Combine(lider, "tests", "editor")).Order(StringComparer.Ordinal))
            yield return new Test("lider.editor." + Path.GetFileName(dir), ["lider"], run => Editor(run, dir));
        yield return new Test("lider.rewind-memory", ["lider"], RewindMemory);
        // The C# compiler takes lider too, which is what an IDE goes by
        yield return new Test("lider.dotnet", ["lider"], run => Prepare.GameOnDotnet(run, "lider", Path.Combine(lider, "src", "Lider.csproj")));
    }

    /// <summary>lider's font, which lider reads as data/ of its project, so a project that runs lider's code has data/ next to its .csproj, as lider/src does.</summary>
    private static void LinkData(Run run, string dir) => Directory.CreateSymbolicLink(Path.Combine(dir, "data"), run.Site.Path_("lider", "src", "data"));

    /// <summary>The kana-kanji conversion dictionary, which is not in the repository (lider/scripts/build-dict.sh makes it).</summary>
    private static string Dict(Run run) => run.Site.Path_("lider", "data", "mozc.dict");

    /// <summary>lub edit with dir as lider, and as work/ (where lider finds the game and the test's files), a liderdata/ of the test's own, and the dictionary of the checkout, wherever lub is.</summary>
    private static string[] Edit(Run run, string dir)
    {
        var data = Path.Combine(dir, "liderdata");
        Directory.CreateDirectory(data);
        string[] dictionary = File.Exists(Dict(run)) ? ["--mount", "dict=" + Path.GetDirectoryName(Dict(run))] : [];
        return ["edit", "--mount", "lider=" + dir, "--mount", "work=" + dir, "--mount", "liderdata=" + data, .. dictionary];
    }

    /// <summary>The test in a directory of its own. The references of its projects (that of the test, and the csproj of the app that the test opens, one directory below) point to the checkout, and those projects get lider's data.</summary>
    private static string Copy(Run run, string source)
    {
        var dir = Path.Combine(run.Temp, "test");
        CopyTree(source, dir);
        foreach (var project in Directory.GetFiles(dir, "*.csproj", SearchOption.AllDirectories).Where(p => Path.GetRelativePath(dir, p).Split(Path.DirectorySeparatorChar).Length <= 2))
        {
            var text = File.ReadAllText(project);
            var moved = Regex.Replace(text, @"(\.\./)+(src/Lider\.csproj|common/Common\.csproj)",
                m => run.Site.Path_("lider", m.Groups[2].Value.StartsWith("src") ? "" : "tests", m.Groups[2].Value));
            if (moved == text) continue;
            File.WriteAllText(project, moved);
            LinkData(run, Path.GetDirectoryName(project)!);
        }
        return dir;
    }

    /// <summary>The class of the test, which has the name of its csproj.</summary>
    private static string Entry(string dir) => Path.GetFileNameWithoutExtension(Directory.GetFiles(dir, "Test*.csproj").Single());

    private static async Task Runtime(Run run, string source)
    {
        await Prepare.Lub(run);
        var dict = Dict(run);
        if (Path.GetFileName(source) == "ime") run.Check(File.Exists(dict), dict + " is missing (make it with lider/scripts/build-dict.sh lider/data)");
        var dir = Copy(run, source);
        // The game that lider opens (if any), and the file that the test opens in a window and rewrites (in game/ when it is part of the game),
        // as lider names them: under work/, the test's directory
        string[] game = File.Exists(Path.Combine(dir, "game", "Game.csproj")) ? [Path.Combine("game", "Game.csproj")] : [];
        var target = File.Exists(Path.Combine(dir, "game", "Target.cs")) ? "work/game/Target.cs" : "work/Target.cs";
        var output = await run.Headless(run.Site.Lub, [.. Edit(run, dir), .. game, "--entry", Entry(dir), "--", "--root", "work", "--active", "--test-file", target],
            run.DirBackend(dir), cwd: dir, timeout: TimeSpan.FromMinutes(3));
        run.Check(output.Ok, "lub edit exited with " + output.ExitCode);
    }

    /// <summary>lider says why and ends for a --rewind that is not a number of MB which it can keep to.</summary>
    private static async Task RewindMemory(Run run)
    {
        await Prepare.Lub(run);
        foreach (var bad in (string[])["-1", "2048", "256MB"])
        {
            var output = await run.Headless(run.Site.Lub, ["edit", "--", "--rewind", bad], cwd: run.Temp);
            run.Check(output.ExitCode == 1, $"--rewind {bad}: exited with {output.ExitCode}, not 1");
            run.Check(output.Text.Contains($"--rewind {bad}: give a number of MB, up to 2047"), $"--rewind {bad}: the reason is missing");
        }
    }

    private static async Task Editor(Run run, string source)
    {
        await Prepare.Lub(run);
        var dir = Copy(run, source);
        var output = await run.Headless(run.Site.Lub, [.. Edit(run, dir), "--entry", Entry(dir)], cwd: dir, timeout: TimeSpan.FromMinutes(2));
        run.Check(output.Ok, "lub edit exited with " + output.ExitCode);
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
