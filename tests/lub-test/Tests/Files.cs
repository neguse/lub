using System.Globalization;
using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>Where a game's paths go (src/files.h, docs/manual/09-io.md), as a user sees it on the template game (templates/game):
/// a game started from another working directory reads its files from its project and reloads,
/// a snapshot run without arguments reads its files next to the executable,
/// cs-lib is the copy embedded in lub unless --mount gives it a directory, which then reloads like the game's own code,
/// and a mount the project declares goes where lub chooses for its kind unless --mount gives its prefix a directory.</summary>
public static class Files
{
    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("files.elsewhere", ["tools", "files", "process"], Elsewhere);
        yield return new Test("files.mount", ["tools", "files", "process"], Mount);
        yield return new Test("files.kinds", ["tools", "files", "process"], Kinds);
        yield return new Test("files.edit", ["tools", "files", "process", "lider"], Edit);
        yield return new Test("files.two-writes", ["tools", "files", "process"], TwoWrites);
        // The snapshot runs a copy of the lub executable, which finds its shared libraries only on Linux
        if (site.Linux) yield return new Test("files.bundle", ["tools", "files"], Bundle);
    }

    /// <summary>The template copied to run.Temp/game, and an empty directory to start lub in.</summary>
    private static (string Game, string Elsewhere) Template(Run run)
    {
        var game = Path.Combine(run.Temp, "game");
        Control.CopyTree(run.Site.Path_("templates", "game"), game);
        var elsewhere = Path.Combine(run.Temp, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        return (game, elsewhere);
    }

    /// <summary>Game.velocityY after the frames run so far. The template returns from OnFrame before moving the cube until its shaders load (data/*.slang).</summary>
    private static async Task<float> Velocity(Run run, Controlled lub)
    {
        var inspect = await lub.Must("""{"cmd":"inspect","path":"Game"}""");
        var node = inspect["nodes"]!.AsArray().FirstOrDefault(n => n!["name"]!.GetValue<string>() == "velocityY");
        if (node == null) run.Fail("inspect has no Game.velocityY: " + inspect.ToJsonString());
        return float.Parse(node!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture);
    }

    private static async Task Quit(Run run, Controlled lub)
    {
        await lub.Must("""{"cmd":"quit"}""");
        var code = await lub.Exit(TimeSpan.FromMinutes(1));
        run.Check(code == 0, "lub exited with " + code + " after quit");
    }

    /// <summary>The game lub edit opens in lider has the mounts its .csproj declares, at the targets lub chooses for their kinds, as under `lub Game.csproj`:
    /// its work/ is where lub started and its keep/ is its AppData in the state directory, while lider's own work/ is the game's directory (lider finds the game there).
    /// A --mount of a prefix the game declares reaches the game too.</summary>
    private static async Task Edit(Run run)
    {
        await Prepare.Lub(run);
        var (csproj, start, env) = KindsGame(run);
        var state = Path.Combine(run.Temp, "state");
        var given = Path.Combine(run.Temp, "given");
        Directory.CreateDirectory(given);
        foreach (var (args, note) in new[] { (new[] { "--state-dir", state }, Path.Combine(state, "appdata", "kinds", "note.txt")), (["--mount", "keep=" + given], Path.Combine(given, "note.txt")) })
        {
            var lub = run.Control(run.Site.Lub, ["edit", csproj, .. args], env, start);
            try
            {
                var marker = await lub.Must("""{"cmd":"wait","for":"log","text":"marker: ","frames":600}""", TimeSpan.FromMinutes(3));
                run.Check(marker["text"]?.GetValue<string>() == "marker: from the start directory", "the game's work/ is not where lub started: " + marker.ToJsonString());
                run.Check(File.Exists(note) && File.ReadAllText(note) == "kept", "the game's keep/ is not " + Path.GetDirectoryName(note));
                await Quit(run, lub);
            }
            finally
            {
                lub.Kill();
            }
        }
    }

    /// <summary>A save made of two writes (the file is emptied, then its text is written, as most editors and File.WriteAllText do)
    /// reloads as the saved text every time: lub never builds the empty file it could read between the two.
    /// The saves come at random moments, so that they do not line up with the moments lub looks at the file.</summary>
    private static async Task TwoWrites(Run run)
    {
        await Prepare.Lub(run);
        var (game, _) = Template(run);
        var source = Path.Combine(game, "Game.cs");
        var original = File.ReadAllText(source);
        var random = new Random(1);
        var lub = run.Control(run.Site.Lub, [Path.Combine(game, "Game.csproj")]);
        try
        {
            await lub.Must("""{"cmd":"run","frames":2}""", TimeSpan.FromMinutes(5));
            for (var save = 0; save < 20; save++)
            {
                await Task.Delay(random.Next(120));
                using (var file = new FileStream(source, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    file.Flush();
                    await Task.Delay(30);
                    file.Write(System.Text.Encoding.UTF8.GetBytes(original + "\n// save " + save + "\n"));
                }
                var reload = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
                run.Check(reload["reload"]?.GetValue<string>() == "applied", $"save {save} did not reload as its text: " + reload.ToJsonString());
                await lub.Must("""{"cmd":"run","frames":1}""");
            }
            await Quit(run, lub);
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>`lub /abs/game/Game.csproj` started in another directory: the game reads data/ of its project, an edit reloads,
    /// and the diagnostics of a broken edit name the file by its absolute path.</summary>
    private static async Task Elsewhere(Run run)
    {
        await Prepare.Lub(run);
        var (game, elsewhere) = Template(run);
        var source = Path.Combine(game, "Game.cs");
        var original = File.ReadAllText(source);
        var lub = run.Control(run.Site.Lub, [Path.Combine(game, "Game.csproj")], cwd: elsewhere);
        try
        {
            await lub.Must("""{"cmd":"run","frames":30}""", TimeSpan.FromMinutes(5));
            var falling = await Velocity(run, lub);
            run.Check(falling < 0, $"the cube does not fall (velocityY {falling}): the game did not read its shaders");

            File.WriteAllText(source, original.Replace("velocityY - 8.0f * dt", "velocityY - 1.0f * dt"));
            var applied = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(applied["reload"]?.GetValue<string>() == "applied", "the edit: " + applied.ToJsonString());
            await lub.Must("""{"cmd":"run","frames":30}""");
            var slower = await Velocity(run, lub);
            run.Check(slower < falling && slower > falling - 1, $"the edited gravity did not apply: velocityY {falling} then {slower}");

            File.WriteAllText(source, original.Replace("velocityY - 8.0f * dt", "velocityY - undefinedName * dt"));
            var broken = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            // lub names a file with '/' on every OS
            var errors = broken["errors"]?.GetValue<string>() ?? "";
            run.Check(broken["reload"]?.GetValue<string>() == "build_failed" && errors.StartsWith(source.Replace('\\', '/') + "(", StringComparison.Ordinal),
                "the diagnostics do not name " + source + ": " + broken.ToJsonString());
            await Quit(run, lub);
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>cs-lib: with --mount cs-lib=cs-lib (a directory relative to where lub starts), an edit of cs-lib/lubx reloads;
    /// without it, lub builds from the copy it embeds and the same edit changes nothing.
    /// A prefix given twice, or a directory that is not there, ends lub before it starts.</summary>
    private static async Task Mount(Run run)
    {
        await Prepare.Lub(run);
        var work = Path.Combine(run.Temp, "work");
        Control.CopyTree(run.Site.Path_("cs-lib"), Path.Combine(work, "cs-lib"));
        Control.CopyTree(run.Site.Path_("templates", "game"), Path.Combine(work, "game"));
        var color = Path.Combine(work, "cs-lib", "lubx", "Color.cs");
        var original = File.ReadAllText(color);
        var csproj = Path.Combine(work, "game", "Game.csproj");

        async Task<JsonObject> EditLubx(string[] mount)
        {
            File.WriteAllText(color, original);
            var lub = run.Control(run.Site.Lub, [csproj, .. mount], cwd: work);
            try
            {
                await lub.Must("""{"cmd":"run","frames":2}""", TimeSpan.FromMinutes(5));
                File.WriteAllText(color, original + "\npublic static class EditedInLubx\n{\n}\n");
                var answer = await lub.Send("""{"cmd":"wait","for":"reload","timeout":5}""", TimeSpan.FromMinutes(3));
                await Quit(run, lub);
                return answer;
            }
            finally
            {
                lub.Kill();
                File.WriteAllText(color, original);
            }
        }
        var mounted = await EditLubx(["--mount", "cs-lib=cs-lib"]);
        run.Check(mounted["reload"]?.GetValue<string>() == "applied", "with --mount, the edit of cs-lib/lubx: " + mounted.ToJsonString());
        var embedded = await EditLubx([]);
        run.Check(embedded["ok"]?.GetValue<bool>() == false && !embedded.ContainsKey("reload"), "without --mount, the edit of cs-lib/lubx: " + embedded.ToJsonString());

        var twice = await run.Exec(run.Site.Lub, [csproj, "--mount", "cs-lib=cs-lib", "--mount", "cs-lib=game", "--headless"], cwd: work);
        run.Check(!twice.Ok && twice.Text.Contains("--mount gives cs-lib twice", StringComparison.Ordinal), "a prefix given twice was taken");
        var missing = await run.Exec(run.Site.Lub, [csproj, "--mount", "cs-lib=missing", "--headless"], cwd: work);
        run.Check(!missing.Ok && missing.Text.Contains("is not a directory", StringComparison.Ordinal), "a missing directory was taken");
    }

    /// <summary>A game whose csproj declares keep (AppData) and work (WorkDir): it writes keep/note.txt and reads work/marker.txt.
    /// AppData is appdata/kinds in the state directory with --state-dir, else the user's data directory ($XDG_DATA_HOME/kinds, Linux);
    /// --mount gives keep a directory, and then lub makes nothing in the user's data directory; WorkDir is where lub starts;
    /// a .tcsb reads the mounts from the .csproj of its name in its project; a Kind lub does not know ends lub before it starts.</summary>
    /// <summary>A game that declares an AppData mount (keep/) and a WorkDir one (work/), in run.Temp/game, that writes keep/note.txt and prints work/marker.txt;
    /// the directory to start lub in, which has marker.txt; and an environment that keeps the user's data directories in run.Temp.</summary>
    private static (string Csproj, string Start, Dictionary<string, string?> Env) KindsGame(Run run)
    {
        var game = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(game);
        const string mounts = """
            <ItemGroup>
                <LubMount Include="keep" Kind="AppData" />
                <LubMount Include="work" Kind="WorkDir" />
              </ItemGroup>
            """;
        var csproj = Path.Combine(game, "Kinds.csproj");
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  " + mounts + "\n</Project>\n");
        File.WriteAllText(Path.Combine(game, "Kinds.cs"), """
            using Lub;

            public static class Kinds
            {
                public static void OnInit()
                {
                    Io.SaveText("keep/note.txt", "kept");
                    Io.LoadText("work/marker.txt", out var text, out _, out var status, out _);
                    System.Console.WriteLine("marker: " + (text ?? status.ToString()));
                }

                public static void OnFrame(float dt)
                {
                    App.Quit(0);
                }
            }
            """);
        var start = Path.Combine(run.Temp, "start");
        Directory.CreateDirectory(start);
        File.WriteAllText(Path.Combine(start, "marker.txt"), "from the start directory");
        var home = Path.Combine(run.Temp, "home");
        var data = Path.Combine(run.Temp, "data");
        var env = new Dictionary<string, string?> { ["HOME"] = home, ["XDG_DATA_HOME"] = data, ["LOCALAPPDATA"] = data };
        return (csproj, start, env);
    }

    private static async Task Kinds(Run run)
    {
        await Prepare.Lub(run);
        var (csproj, start, env) = KindsGame(run);
        var data = Path.Combine(run.Temp, "data");

        async Task<Output> Start(string exe, params string[] args)
        {
            var output = await run.Headless(exe, args, env: env, cwd: start);
            run.Check(output.Ok, exe + " " + string.Join(" ", args) + " exited with " + output.ExitCode);
            run.Check(output.Text.Contains("marker: from the start directory", StringComparison.Ordinal), "work/ is not where lub started: " + output.Text);
            return output;
        }

        var state = Path.Combine(run.Temp, "state");
        await Start(run.Site.Lub, csproj, "--state-dir", state);
        run.Check(File.ReadAllText(Path.Combine(state, "appdata", "kinds", "note.txt")) == "kept", "AppData is not appdata/kinds in the state directory");
        run.Check(!Directory.Exists(Path.Combine(data, "kinds")), "with a state directory, AppData went to the user's data directory");

        var given = Path.Combine(run.Temp, "given");
        Directory.CreateDirectory(given);
        await Start(run.Site.Lub, csproj, "--mount", "keep=" + given);
        run.Check(File.ReadAllText(Path.Combine(given, "note.txt")) == "kept", "--mount keep= did not give keep its directory");
        run.Check(!Directory.Exists(Path.Combine(data, "kinds")), "--mount keep= still made the user's data directory of the game");

        // The snapshot runs a copy of the lub executable, which finds its shared libraries only on Linux
        if (run.Site.Linux)
        {
            await Start(run.Site.Lub, csproj);
            run.Check(File.ReadAllText(Path.Combine(data, "kinds", "note.txt")) == "kept", "AppData is not $XDG_DATA_HOME/kinds");

            var snapshot = Path.Combine(run.Temp, "snapshot");
            await run.Must(run.Site.Lub, ["export", run.Site.Os, csproj, "-o", snapshot],
                new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null }, start);
            var exe = Path.Combine(snapshot, "lub");
            File.Copy(run.Site.Lub, exe);
            var exported = Path.Combine(run.Temp, "exported");
            await Start(exe, "--state-dir", exported);
            run.Check(File.ReadAllText(Path.Combine(exported, "appdata", "kinds", "note.txt")) == "kept", "the snapshot did not keep the mounts of the project");
        }

        // The build in .lub/, started as a .tcsb: the mounts come from Kinds.csproj next to .lub/
        var built = Path.Combine(Path.GetDirectoryName(csproj)!, ".lub", "Kinds.tcsb");
        run.Check(File.Exists(built), built + " was not built");
        var again = Path.Combine(run.Temp, "again");
        await Start(run.Site.Lub, built, "--state-dir", again);
        run.Check(File.ReadAllText(Path.Combine(again, "appdata", "kinds", "note.txt")) == "kept", "a .tcsb did not read the mounts of its .csproj");

        File.WriteAllText(csproj, "<Project>\n  <ItemGroup>\n    <LubMount Include=\"keep\" Kind=\"Home\" />\n  </ItemGroup>\n</Project>\n");
        var unknown = await run.Exec(run.Site.Lub, [csproj, "--headless"], env, start);
        run.Check(!unknown.Ok && unknown.Text.Contains("Kind=\"Home\"", StringComparison.Ordinal), "a Kind lub does not know was taken: " + unknown.Text);
    }

    /// <summary>`lub export` of the template, with the lub executable next to the snapshot and started without arguments in another directory:
    /// the game reads its files next to the executable.</summary>
    private static async Task Bundle(Run run)
    {
        await Prepare.Lub(run);
        var (game, elsewhere) = Template(run);
        var snapshot = Path.Combine(run.Temp, "snapshot");
        await run.Must(run.Site.Lub, ["export", run.Site.Os, Path.Combine(game, "Game.csproj"), "-o", snapshot],
            new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null }, elsewhere);
        var exe = Path.Combine(snapshot, "lub");
        File.Copy(run.Site.Lub, exe);
        var lub = run.Control(exe, [], cwd: elsewhere);
        try
        {
            await lub.Must("""{"cmd":"run","frames":30}""", TimeSpan.FromMinutes(5));
            var velocity = await Velocity(run, lub);
            run.Check(velocity < 0, $"the cube does not fall (velocityY {velocity}): the snapshot did not read its shaders");
            await Quit(run, lub);
        }
        finally
        {
            lub.Kill();
        }
    }
}
