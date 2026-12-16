namespace LubTest.Tests;

/// <summary>The release kit (the output of scripts/package-release.sh), given with --kit: the path of writing and running the template game in a place where only the kit is extracted.
/// The tcs and cs-lib of the repo are not used.
/// The tests run only when chosen (--label kit), because they need the kit; the .NET execution needs the .NET SDK, and the two that render need a display or the CPU rasterizer of the OS.</summary>
public static class Kit
{
    public static IEnumerable<Test> All(Site site)
    {
        Test Make(string name, Func<Run, string, Task> body) => new("kit." + name, ["kit"], async run => await body(run, await Extracted(run))) { OnRequest = true };

        // What the kit carries besides the programs
        yield return Make("contents", (run, kit) =>
        {
            foreach (var file in new[] { "manual/tcs-support-matrix.md", "bin/wasm/xr.mjs", "COMMIT", "lider/Lider.tcsb", "lider/Lider.csproj", "lider/data/mozc.dict" })
                NotEmpty(run, Path.Combine(kit, file));
            return Task.CompletedTask;
        });
        // lub export web makes a page of the template, and the WGSL of its shaders is in the page's cache
        yield return Make("export-web", async (run, kit) =>
        {
            var game = Template(run, kit);
            await run.Must(Program(site, kit, "bin/lub"), ["export", "web", "Game.csproj", "-o", "out"], cwd: game);
            NotEmpty(run, Path.Combine(game, "out", "index.html"));
            var shaders = Directory.GetFiles(Path.Combine(game, "out", "cache", "shader"), "*.lubshader");
            run.Check(shaders.Any(f => File.ReadAllText(f).Contains("@fragment", StringComparison.Ordinal)), "no WGSL in the shader cache of the page");
        });
        // With no dotnet in PATH, the lub of the kit checks the template with the tcs inside it
        yield return Make("check", async (run, kit) =>
        {
            var game = Template(run, kit);
            await run.Must(Program(site, kit, "bin/lub"), ["check", "Game.csproj"], WithoutDotnet(), game);
        });
        // With no dotnet in PATH, the lub-gen of the kit reads the stub and makes the glue code of the template (as with tcs c, the inputs are the game and then the cs-lib implementation)
        yield return Make("lub-gen", async (run, kit) =>
        {
            var game = Template(run, kit);
            var sources = new List<string> { Path.Combine(game, "Game.cs") };
            foreach (var dir in new[] { "lub", "lubx" })
                sources.AddRange(Directory.GetFiles(Path.Combine(kit, "cs-lib", dir), "*.cs").Order(StringComparer.Ordinal));
            await run.Must(Program(site, kit, "bin/tcs/lub-gen"),
                ["tcs", "--stub", Path.Combine(kit, "cs-lib", "lub_stub.cs"), .. sources.SelectMany(s => new[] { "--source", s }), "-o", "binding.c"], WithoutDotnet(), game);
            NotEmpty(run, Path.Combine(game, "binding.c"));
        });
        // .NET execution: dotnet run builds the template with the .NET assemblies of the kit and runs it on the liblub of the kit; it ends after capturing a picture.
        // The template was copied out of the kit, so LubRoot points at the kit. The variable Platform that Windows sets would change the output directory of the build
        yield return Make("dotnet", async (run, kit) =>
        {
            var game = Template(run, kit);
            var output = await run.Headless("dotnet", ["run", "--property:LubRoot=" + kit.Replace('\\', '/'), "--", "--capture", "dotnet.png", "--capture-frame", "30"],
                env: new Dictionary<string, string?> { ["Platform"] = null }, cwd: game, timeout: TimeSpan.FromMinutes(15));
            run.Check(output.ExitCode == 0, $"dotnet run exited with {output.ExitCode}");
            NotEmpty(run, Path.Combine(game, "dotnet.png"));
        });
        // lider opens the template, converts it with the tcs inside its player, and runs it; the converted module is written to .lub/Game.tcsb.
        // lider's data directory (the mount liderdata) goes into a state directory of the test's own, not the user's
        yield return Make("lider", async (run, kit) =>
        {
            var game = Template(run, kit);
            string[] args = ["Game.csproj", "--capture", "lider.png", "--capture-frame", "120", "--state-dir", Path.Combine(run.Temp, "state")];
            var output = site.Windows
                ? await run.Headless("cmd.exe", ["/c", Path.Combine(kit, "bin", "lider.cmd"), .. args], cwd: game)
                : await run.Headless(Path.Combine(kit, "bin", "lider"), args, cwd: game);
            run.Check(output.ExitCode == 0, $"lider exited with {output.ExitCode}");
            NotEmpty(run, Path.Combine(game, "lider.png"));
            NotEmpty(run, Path.Combine(game, ".lub", "Game.tcsb"));
        });
    }

    private static string? _kit;

    /// <summary>Extracts the kit once (with the tar of the OS, which also reads zip on Windows) and returns its directory.</summary>
    private static async Task<string> Extracted(Run run)
    {
        var site = run.Site;
        run.Check(site.Kit != null, "give the release kit (lub-<target>.tar.gz or .zip) with --kit");
        await site.Need("kit", async () =>
        {
            var archive = Path.GetFullPath(site.Kit!);
            run.Check(File.Exists(archive), archive + " does not exist");
            var dir = Path.Combine(site.Logs, "kit");
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            var tar = site.Windows ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe") : "tar";
            await run.Must(tar, ["-xf", archive, "-C", dir]);
            _kit = Path.Combine(dir, "lub");
        });
        return _kit!;
    }

    /// <summary>A copy of the template game of the kit, in the test's own directory.</summary>
    private static string Template(Run run, string kit)
    {
        var game = Path.Combine(run.Temp, "mygame");
        Copy(Path.Combine(kit, "templates", "game"), game);
        return game;
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) Copy(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    private static string Program(Site site, string kit, string relative) => Path.Combine(kit, site.Windows ? relative + ".exe" : relative);

    /// <summary>PATH without the directories that have dotnet in them.</summary>
    private static Dictionary<string, string?> WithoutDotnet()
    {
        var dotnet = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(dir => dir != "" && !File.Exists(Path.Combine(dir, dotnet)));
        return new() { ["PATH"] = string.Join(Path.PathSeparator, path) };
    }

    private static void NotEmpty(Run run, string file) =>
        run.Check(File.Exists(file) && new FileInfo(file).Length > 0, file + " is missing or empty");
}
