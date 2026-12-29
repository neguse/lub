using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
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
        yield return new Test("files.arrive", ["tools", "files", "process"], Arrive);
        yield return new Test("files.export-mounts", ["tools", "files", "export"], ExportMounts);
        yield return new Test("files.export-renderer3d", ["tools", "files", "export"], ExportRenderer3d);
        // The snapshot runs a copy of the lub executable, which finds its shared libraries only on Linux
        if (site.Linux) yield return new Test("files.bundle", ["tools", "files"], Bundle);
        // The user's data directory can be put into the test's own ($XDG_DATA_HOME) only there
        if (site.Linux) yield return new Test("files.export-saves", ["tools", "files", "export"], ExportSaves);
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

    /// <summary>velocityY of the game after the frames run so far. The template returns from Frame before moving the cube until its shaders load (data/*.slang).</summary>
    private static async Task<float> Velocity(Run run, Controlled lub)
    {
        var inspect = await lub.Must("""{"cmd":"inspect","path":"game(Game)"}""");
        var node = inspect["nodes"]!.AsArray().FirstOrDefault(n => n!["name"]!.GetValue<string>() == "velocityY");
        if (node == null) run.Fail("inspect has no velocityY in game(Game): " + inspect.ToJsonString());
        return float.Parse(node!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture);
    }

    private static async Task Quit(Run run, Controlled lub)
    {
        await lub.Must("""{"cmd":"quit"}""");
        var code = await lub.Exit(TimeSpan.FromMinutes(1));
        run.Check(code == 0, "lub exited with " + code + " after quit");
    }

    /// <summary>What a game makes at its start from files (Text, Atlas, Assets) while they are not there, when they come, when they change, and when they are none of their kind.
    /// The game tells what is ready each time it changes, and lub says each file that can not be used once.</summary>
    private static async Task Arrive(Run run)
    {
        await Prepare.Lub(run);
        var game = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(Path.Combine(game, "data"));
        File.WriteAllText(Path.Combine(game, "Arrive.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        File.WriteAllText(Path.Combine(game, "Arrive.cs"), """
            using Lub;
            using Lubx;

            class Arrive : IGame
            {
                SpriteBatch batch = new SpriteBatch { Key = "batch", LogicalW = 64, LogicalH = 64 };
                Text font = new Text { Key = "font", Path = "data/font.ttf", Px = 16 };
                Atlas picture = new Atlas { Key = "picture", Path = "data/picture.png" };
                string told = "";

                public void Init() => App.Config(new ConfigOptions { Width = 64, Height = 64 });

                public void Frame(float dt)
                {
                    var shader = Assets.Shader("shader", "data/none.vs.slang", "data/none.fs.slang");
                    var now = $"font {font.Ready()} {Math.Round(font.LineHeight())} {Math.Round(font.Width("AA"))}, picture {picture.Ready()} {picture.W}, shader {shader != null}";
                    if (now != told) Console.WriteLine(now);
                    told = now;
                    batch.Begin();
                    font.Draw(batch, "AA", 0, 20);
                    batch.Quad(picture, new Rect(0, 0, 8, 8), 32, 32, 32, 32);
                    Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
                    batch.Flush();
                    Gfx.EndPass();
                }
            }
            """);
        var font = Path.Combine(game, "data", "font.ttf");
        var picture = Path.Combine(game, "data", "picture.png");
        var lub = run.Control(run.Site.Lub, [Path.Combine(game, "Arrive.csproj")]);
        try
        {
            // The lines that some frames write, and whether the letters (above) and the picture (below) are drawn
            var capture = Path.Combine(run.Temp, "seen.png");
            async Task<(string Lines, bool Letters, bool Picture)> Frames()
            {
                var first = lub.Events.Count;
                await lub.Must($$"""{"cmd":"run","frames":4,"capture":{{JsonSerializer.Serialize(capture)}}}""", TimeSpan.FromMinutes(5));
                var lines = lub.Events.Skip(first).Where(e => e["event"]?.GetValue<string>() == "log").Select(e => e["text"]!.GetValue<string>());
                var seen = PngDiff.Load(capture);
                bool Any(int left, int top, int right, int bottom) => Enumerable.Range(top, bottom - top)
                    .Any(y => Enumerable.Range(left, right - left).Any(x => seen.Rgb(x, y) != (0, 0, 0)));
                return (string.Join("\n", lines), Any(0, 0, 32, 32), Any(32, 32, 64, 64));
            }
            async Task Expect(string what, bool letters, bool isPicture, params string[] lines)
            {
                var seen = await Frames();
                run.Check(seen == (string.Join("\n", lines), letters, isPicture), $"{what}: letters {seen.Letters}, picture {seen.Picture}, lines:\n{seen.Lines}");
            }

            await Expect("no file is there", false, false,
                "lubx: data/none.vs.slang: missing", "lubx: data/none.fs.slang: missing", "lubx: data/font.ttf: missing", "lubx: data/picture.png: missing",
                "font False 0 0, picture False 0, shader False");
            await Expect("still none", false, false);
            File.Copy(run.Site.Path_("tests", "cs", "data", "fonts", "MPLUS1p-subset.ttf"), font);
            await Expect("the font comes", true, false, "font True 24 22, picture False 0, shader False");
            File.Copy(run.Site.Path_("tests", "dotnet", "Small", "data", "picture.png"), picture);
            await Expect("the picture comes", true, true, "font True 24 22, picture True 32, shader False");
            // Files out of one archive have one time
            var time = File.GetLastWriteTimeUtc(font);
            File.Copy(run.Site.Path_("lider", "src", "data", "UDEVGothic-Regular.ttf"), font, true);
            File.SetLastWriteTimeUtc(font, time);
            await Expect("the font changes", true, true, "font True 19 16, picture True 32, shader False");
            File.WriteAllBytes(font, File.ReadAllBytes(font)[..100_000]);
            await Expect("half of a font", false, true, "lubx: data/font.ttf: it is no TrueType font", "font False 0 0, picture True 32, shader False");
            File.Copy(run.Site.Path_("lider", "src", "data", "UDEVGothic-Regular.ttf"), font, true);
            await Expect("all of it", true, true, "font True 19 16, picture True 32, shader False");
            File.WriteAllText(picture, "no picture");
            await Expect("the picture is broken, and the one before stays", true, true, "lubx: data/picture.png: png_load failed: unknown image type");
            File.Copy(run.Site.Path_("lider", "tests", "asset", "pic.png"), picture, true);
            await Expect("another picture comes", true, true, "font True 19 16, picture True 8, shader False");
            await Quit(run, lub);
        }
        finally
        {
            lub.Kill();
        }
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

    /// <summary>A save made of two writes (the file is emptied or put aside, then its text is written, as most editors and File.WriteAllText do)
    /// reloads as the saved text every time: lub says nothing of the empty file, or of none, that it could find between the two.
    /// Only when nothing changes for 100 ms (SETTLED_MS in src/live.c) it says what is wrong, and a busy machine can take that long between the two writes.
    /// The saves come at random moments, so that they do not line up with the moments lub looks at the file.
    /// The last ones are of a game so big that lub compiles the empty file for longer than those 100 ms: the text is there when it is done.</summary>
    private static async Task TwoWrites(Run run)
    {
        await Prepare.Lub(run);
        var (game, _) = Template(run);
        var source = Path.Combine(game, "Game.cs");
        var original = File.ReadAllText(source);
        var random = new Random(1);
        string[] ways = ["emptied", "emptied and closed", "put aside"];
        const int Small = 30;
        var lub = run.Control(run.Site.Lub, [Path.Combine(game, "Game.csproj")]);
        try
        {
            await lub.Must("""{"cmd":"run","frames":2}""", TimeSpan.FromMinutes(5));
            for (var save = 0; save < Small + ways.Length; save++)
            {
                if (save == Small)
                {
                    // Every method takes a type of Game.cs, so all of them are compiled again when it is empty
                    var big = new System.Text.StringBuilder("static class Big\n{\n");
                    for (var i = 0; i < 20000; i++) big.Append($"    public static float Step{i}(Vertex v, float dt) => dt * {i}f + v.Pad;\n");
                    File.WriteAllText(Path.Combine(game, "Big.cs"), big.Append("}\n").ToString());
                    await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
                }
                var text = original + "\n// save " + save + "\n";
                var way = ways[save % ways.Length];
                // It looks at the files only while it does a command
                var waiting = lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
                await Task.Delay(random.Next(120));
                var began = Stopwatch.StartNew();
                if (way == "emptied")
                {
                    using var file = new FileStream(source, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                    file.Flush();
                    await Task.Delay(30);
                    file.Write(System.Text.Encoding.UTF8.GetBytes(text));
                }
                else
                {
                    if (way == "emptied and closed") File.WriteAllText(source, "");
                    else File.Move(source, source + "~", overwrite: true);
                    await Task.Delay(30);
                    File.WriteAllText(source, text);
                }
                var took = began.ElapsedMilliseconds;
                var reload = await waiting;
                if (took >= 100 && reload["reload"]?.GetValue<string>() != "applied")
                    reload = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
                run.Check(reload["reload"]?.GetValue<string>() == "applied", $"save {save} ({way}, in {took} ms) did not reload as its text: " + reload.ToJsonString());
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
    /// and the diagnostics of a broken edit name the file by its path from the project.</summary>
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

            File.WriteAllText(source, original.Replace("Gravity * dt", "1.0f * dt"));
            var applied = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            run.Check(applied["reload"]?.GetValue<string>() == "applied", "the edit: " + applied.ToJsonString());
            await lub.Must("""{"cmd":"run","frames":30}""");
            var slower = await Velocity(run, lub);
            run.Check(slower < falling && slower > falling - 1, $"the edited gravity did not apply: velocityY {falling} then {slower}");

            File.WriteAllText(source, original.Replace("Gravity * dt", "undefinedName * dt"));
            var broken = await lub.Must("""{"cmd":"wait","for":"reload","timeout":120}""", TimeSpan.FromMinutes(3));
            var errors = broken["errors"]?.GetValue<string>() ?? "";
            run.Check(broken["reload"]?.GetValue<string>() == "build_failed" && errors.StartsWith("Game.cs(", StringComparison.Ordinal),
                "the diagnostics do not name Game.cs: " + broken.ToJsonString());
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
        var shapes = Path.Combine(work, "cs-lib", "lubx", "Shapes.cs");
        var original = File.ReadAllText(shapes);
        var csproj = Path.Combine(work, "game", "Game.csproj");

        async Task<JsonObject> EditLubx(string[] mount)
        {
            File.WriteAllText(shapes, original);
            var lub = run.Control(run.Site.Lub, [csproj, .. mount], cwd: work);
            try
            {
                await lub.Must("""{"cmd":"run","frames":2}""", TimeSpan.FromMinutes(5));
                File.WriteAllText(shapes, original + "\nstatic class EditedInLubx\n{\n}\n");
                var answer = await lub.Send("""{"cmd":"wait","for":"reload","timeout":5}""", TimeSpan.FromMinutes(3));
                await Quit(run, lub);
                return answer;
            }
            finally
            {
                lub.Kill();
                File.WriteAllText(shapes, original);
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
    /// a .tcsb reads the mounts from the .csproj of the same name beside it; a Kind lub does not know ends lub before it starts.</summary>
    /// <summary>A game that declares an AppData mount (keep/) and a WorkDir one (work/), in run.Temp/game, that writes keep/note.txt and prints work/marker.txt;
    /// the directory to start lub in, which has marker.txt; and an environment that keeps the user's data directories in run.Temp.</summary>
    private static (string Csproj, string Start, Dictionary<string, string?> Env) KindsGame(Run run)
    {
        var game = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(game);
        const string Mounts = """
            <ItemGroup>
                <LubMount Include="keep" Kind="AppData" />
                <LubMount Include="work" Kind="WorkDir" />
              </ItemGroup>
            """;
        var csproj = Path.Combine(game, "Kinds.csproj");
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  " + Mounts + "\n</Project>\n");
        File.WriteAllText(Path.Combine(game, "Kinds.cs"), """
            using Lub;

            class Kinds : IGame
            {
                public void Init()
                {
                    _ = Io.SaveText("keep/note.txt", "kept");
                    var marker = Io.LoadText("work/marker.txt");
                    Console.WriteLine($"marker: {marker.Text ?? $"{marker.Status}"}");
                }

                public void Frame(float dt)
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
            await run.CopyProgram(run.Site.Lub, exe);
            var exported = Path.Combine(run.Temp, "exported");
            await Start(exe, "--state-dir", exported);
            run.Check(File.ReadAllText(Path.Combine(exported, "appdata", "kinds", "note.txt")) == "kept", "the snapshot did not keep the mounts of the project");
        }

        // Started as a .tcsb: the mounts come from the .csproj of the same name beside it
        var built = Path.ChangeExtension(csproj, ".tcsb");
        await run.MustTcs(["vm", built, .. Prepare.Sources(run.Site, Path.GetDirectoryName(csproj)!)]);
        var again = Path.Combine(run.Temp, "again");
        await Start(run.Site.Lub, built, "--state-dir", again);
        run.Check(File.ReadAllText(Path.Combine(again, "appdata", "kinds", "note.txt")) == "kept", "a .tcsb did not read the mounts of its .csproj");

        File.WriteAllText(csproj, "<Project>\n  <ItemGroup>\n    <LubMount Include=\"keep\" Kind=\"Home\" />\n  </ItemGroup>\n</Project>\n");
        var unknown = await run.Exec(run.Site.Lub, [csproj, "--headless"], env, start);
        run.Check(!unknown.Ok && unknown.Text.Contains("Kind=\"Home\"", StringComparison.Ordinal), "a Kind lub does not know was taken: " + unknown.Text);
    }

    /// <summary>`lub export` runs a frame of the game as for someone who plays it for the first time: the saves and the AppData mounts of the developer are neither read nor written,
    /// what the frame writes there it can read back, and nothing of it is left.
    /// With --state-dir they are in that directory, so a save that was put there decides what the game reads.</summary>
    private static async Task ExportSaves(Run run)
    {
        await Prepare.Lub(run);
        var game = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(Path.Combine(game, "data"));
        foreach (var name in new[] { "a", "b" }) File.WriteAllText(Path.Combine(game, "data", name + ".txt"), name);
        File.WriteAllText(Path.Combine(game, "Saves.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <LubMount Include="settings" Kind="AppData" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(game, "Saves.cs"), """
            using Lub;

            class Saves : IGame
            {
                public void Init() { }

                public void Frame(float dt)
                {
                    var place = Io.LoadText("save/saves/place.txt").Text ?? "a";
                    var key = Io.LoadText("settings/key.txt").Text ?? "none";
                    _ = Io.LoadText($"data/{place}.txt");
                    _ = Io.SaveText("save/saves/score.txt", "0");
                    _ = Io.SaveText("settings/key.txt", "new");
                    Console.WriteLine($"place {place}, key {key}, score {Io.LoadText("save/saves/score.txt").Text ?? "none"}");
                }
            }
            """);
        // Of the developer: saves/ has both the save and the AppData mount, since the project and the save have one name
        var data = Path.Combine(run.Temp, "data", "saves");
        var temporary = Path.Combine(run.Temp, "tmp");
        foreach (var made in new[] { data, temporary }) Directory.CreateDirectory(made);
        var own = new Dictionary<string, string> { ["score.txt"] = "100", ["place.txt"] = "b", ["key.txt"] = "old" };
        foreach (var (name, text) in own) File.WriteAllText(Path.Combine(data, name), text);
        var env = new Dictionary<string, string?> { ["XDG_DATA_HOME"] = Path.GetDirectoryName(data), ["TMPDIR"] = temporary, ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null };

        async Task Export(string name, string says, string reads, params string[] args)
        {
            var snapshot = Path.Combine(run.Temp, name);
            var output = await run.Must(run.Site.Lub, ["export", run.Site.Os, Path.Combine(game, "Saves.csproj"), "-o", snapshot, .. args], env);
            run.Check(output.Stdout.Contains(says + "\n", StringComparison.Ordinal), $"{name}: the game did not say `{says}`");
            var packed = Directory.GetFileSystemEntries(snapshot, "*", SearchOption.AllDirectories).Where(File.Exists).Select(file => Path.GetRelativePath(snapshot, file)).Order(StringComparer.Ordinal);
            run.Check(packed.SequenceEqual(["Saves.csproj", "Saves.tcsb", reads]), $"{name}: wrote {string.Join(", ", packed)}");
            foreach (var (file, text) in own) run.Check(File.ReadAllText(Path.Combine(data, file)) == text, $"{name}: the {file} of the developer became {File.ReadAllText(Path.Combine(data, file))}");
            run.Check(Directory.GetFiles(data).Length == own.Count, $"{name}: wrote into the user's data directory");
            run.Check(Directory.GetFileSystemEntries(temporary).Length == 0, $"{name}: left {string.Join(", ", Directory.GetFileSystemEntries(temporary))}");
        }
        await Export("first", "place a, key none, score 0", Path.Combine("data", "a.txt"));

        var state = Path.Combine(run.Temp, "state");
        Directory.CreateDirectory(Path.Combine(state, "save", "saves"));
        File.WriteAllText(Path.Combine(state, "save", "saves", "place.txt"), "b");
        await Export("later", "place b, key none, score 0", Path.Combine("data", "b.txt"), "--state-dir", state);
        run.Check(File.ReadAllText(Path.Combine(state, "save", "saves", "score.txt")) == "0", "--state-dir: the save is not in the directory");
    }

    /// <summary>What `lub export` does with the files that a game reads under a mount. Those of a mount that the project declares are the user's, and are left out.
    /// Those of cs-lib are put in as the game's own are, since the player of the target may carry none.
    /// A prefix that only --mount gives is not there when the exported game runs, so the export fails and names each file that the game read under it,
    /// also where the prefix hides a directory of the game.</summary>
    private static async Task ExportMounts(Run run)
    {
        await Prepare.Lub(run);
        var game = Path.Combine(run.Temp, "game");
        foreach (var (file, text) in new[] { ("game/data/near.txt", "near"), ("game/levels/1.txt", "one"), ("shared/hello.txt", "hello"), ("shared/1.txt", "another"), ("user/key.txt", "key") })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(run.Temp, file))!);
            File.WriteAllText(Path.Combine(run.Temp, file), text);
        }
        File.WriteAllText(Path.Combine(game, "Mounts.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <LubMount Include="settings" Kind="AppData" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(game, "Mounts.cs"), """
            using Lub;

            class Mounts : IGame
            {
                public void Init() { }

                public void Frame(float dt)
                {
                    foreach (var path in App.Args()) Console.WriteLine($"{path}: {Io.LoadText(path).Text ?? "none"}");
                }
            }
            """);
        var env = new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null };

        async Task<Output> Export(string name, string[] mounts, string[] reads)
        {
            var args = mounts.SelectMany(mount => new[] { "--mount", mount });
            return await run.Exec(run.Site.Lub, ["export", run.Site.Os, Path.Combine(game, "Mounts.csproj"), "-o", Path.Combine(run.Temp, name), .. args, "--", .. reads], env, run.Temp);
        }
        var declared = await Export("declared", ["settings=user"], ["data/near.txt", "settings/key.txt", "levels/1.txt", "cs-lib/Lub.ref.cs"]);
        run.Check(declared.Ok && declared.Text.Contains("settings/key.txt: key", StringComparison.Ordinal), $"a declared mount: exited with {declared.ExitCode}");
        var packed = Directory.GetFiles(Path.Combine(run.Temp, "declared"), "*.*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Path.Combine(run.Temp, "declared"), file).Replace('\\', '/'));
        run.Check(packed.Order(StringComparer.Ordinal).SequenceEqual(["Mounts.csproj", "Mounts.tcsb", "cs-lib/Lub.ref.cs", "data/near.txt", "levels/1.txt"]), "a declared mount: packed " + string.Join(", ", packed));

        var given = await Export("given", ["extra=shared", "levels=shared"], ["data/near.txt", "extra/hello.txt", "extra/none.txt", "levels/1.txt"]);
        run.Check(given.ExitCode == 1 && given.Text.Contains("export: failed", StringComparison.Ordinal), $"--mount extra=: the export exited with {given.ExitCode}");
        run.Check(given.Text.Contains("levels/1.txt: another", StringComparison.Ordinal), "--mount levels= did not give the game its files");
        var named = given.Text.Split('\n').Where(line => line.StartsWith("export: ", StringComparison.Ordinal) && line.Contains("--mount", StringComparison.Ordinal)).Select(line => line.Split(' ')[1]);
        run.Check(named.SequenceEqual(["extra/hello.txt", "levels/1.txt"]), "--mount: the errors name " + string.Join(", ", named));

        // What the game does not read under it is no matter
        var unread = await Export("unread", ["extra=shared"], ["data/near.txt"]);
        run.Check(unread.Ok, $"a mount that the game does not read: exited with {unread.ExitCode}");
    }

    /// <summary>A game can change the settings of its Renderer3d while it runs, and the player on a phone has no shader compiler.
    /// So `lub export` puts the same shaders in, whatever the settings are in the one frame that it runs.</summary>
    private static async Task ExportRenderer3d(Run run)
    {
        await Prepare.Lub(run);
        var game = Path.Combine(run.Temp, "game");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, "Scene.csproj"), """<Project Sdk="Microsoft.NET.Sdk"></Project>""");
        File.WriteAllText(Path.Combine(game, "Scene.cs"), """
            using Lub;
            using Lubx;

            class Scene : IGame
            {
                Renderer3d renderer = new Renderer3d { Key = "scene" };
                Mesh3d box = new Mesh3d { Key = "box" };

                public void Init() { }

                public void Frame(float dt)
                {
                    box.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
                    var on = App.Args().Contains("on");
                    renderer.Ssao.Enabled = on;
                    renderer.Bloom.Enabled = on;
                    renderer.Aa.Enabled = on;
                    renderer.RenderScale = App.Args().Contains("small") ? 0.5f : 1;
                    renderer.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = Vec3.Zero, Fov = 1 });
                    renderer.Draw(box, Mat4.Identity);
                    renderer.End();
                }
            }
            """);
        var env = new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null };

        async Task<string[]> Shaders(string name, params string[] settings)
        {
            var snapshot = Path.Combine(run.Temp, name);
            await run.Must(run.Site.Lub, ["export", run.Site.Os, Path.Combine(game, "Scene.csproj"), "-o", snapshot, "--", .. settings], env);
            return [.. Directory.GetFiles(Path.Combine(snapshot, "cache", "shader")).Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];
        }
        var off = await Shaders("off");
        foreach (var (name, settings) in new[] { ("on", new[] { "on" }), ("small", ["on", "small"]) })
        {
            var other = await Shaders(name, settings);
            run.Check(off.SequenceEqual(other), $"with everything off there are {off.Length} shaders, and with {string.Join(" and ", settings)} {other.Length}");
        }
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
        await run.CopyProgram(run.Site.Lub, exe);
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
