namespace LubTest;

/// <summary>Preparations shared by tests. Each runs once per invocation (Site.Need), and a test awaits the ones it needs.</summary>
public static class Prepare
{
    /// <summary>Builds a target of the lub build (the build directory is already configured: scripts/build-release.sh, or cmake -S . -B).</summary>
    public static Task Target(Run run, string target) => run.Site.NoBuild ? Task.CompletedTask : run.Site.Need("target:" + target, async () =>
    {
        // The build of lub starts tcs. Were tcs not up to date by then, cmake would build it, and that build does not wait for the others (Site.WithDotnetBuild)
        await Tcs(run);
        await run.Site.WithCmake(() => run.Must("cmake", ["--build", run.Site.Build, "--target", target, "--parallel", run.Site.Jobs.ToString()], timeout: TimeSpan.FromHours(1)));
    });

    public static Task Lub(Run run) => Target(run, "lub");

    /// <summary>The tcs that runs on .NET, brought up to date once (scripts/build-tcs-dotnet.sh): its tcs.dll.</summary>
    public static async Task<string> Tcs(Run run)
    {
        await run.Site.Need("tcs", () => run.Script("scripts/build-tcs-dotnet.sh"));
        return run.Site.Path_("build-tcs", "tcs.dll").Replace('\\', '/');
    }

    /// <summary>What tcs is given for the program in a directory: the standard library, the engine and cs-lib as libraries, then every .cs under the directory
    /// (not in bin, obj or hidden directories). Paths are relative to the repo root, in a fixed order.</summary>
    public static List<string> Sources(Site site, string directory)
    {
        static bool Skipped(string root, string file) =>
            Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)[..^1].Any(p => p is "bin" or "obj" || p.StartsWith('.'));
        string Name(string file) => Path.GetRelativePath(site.Root, file).Replace('\\', '/');
        var inputs = new List<string>();
        foreach (var library in new[] { site.Path_("src", "tcs-system"), site.Path_("src", "tcs-system", "tcs"), site.Path_("cs-lib"), site.Path_("cs-lib", "lub"), site.Path_("cs-lib", "lubx") })
            foreach (var file in Directory.GetFiles(library, "*.cs").Order(StringComparer.Ordinal)) inputs.AddRange(["--lib", Name(file)]);
        inputs.AddRange(Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories).Where(f => !Skipped(directory, f)).Order(StringComparer.Ordinal).Select(Name));
        return inputs;
    }

    /// <summary>Configures and builds a lub build directory in Release (what scripts/build-release.sh does), with extra -D options.
    /// The third-party libraries start from those of the lub build of the run (its deps/), which lub's configure keeps when their key matches (cmake/LubDeps.cmake):
    /// building them again would need the system headers that only building SDL needs.</summary>
    public static async Task BuildLub(Run run, string build, params string[] defines)
    {
        await Tcs(run); // As in Target
        var deps = Path.Combine(run.Site.Build, "deps");
        if (Directory.Exists(deps) && !Directory.Exists(Path.Combine(build, "deps")))
        {
            foreach (var dir in Directory.GetDirectories(deps, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(build, "deps", Path.GetRelativePath(deps, dir)));
            foreach (var file in Directory.GetFiles(deps, "*", SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(build, "deps", Path.GetRelativePath(deps, file)));
        }
        string[] generator = Site.Which("ninja") != null ? ["-G", "Ninja"] : [];
        await run.Must("cmake", ["-S", run.Site.Root, "-B", build, "-DCMAKE_BUILD_TYPE=Release", .. defines, .. generator], timeout: TimeSpan.FromHours(1));
        await run.Must("cmake", ["--build", build, "--target", "lub", "--parallel", run.Site.Jobs.ToString()], timeout: TimeSpan.FromHours(1));
    }

    /// <summary>The project of a test of tests/cs: what lub is given to run it.</summary>
    public static string CsProject(Site site, string entry) => site.Path_("tests", "cs", entry + ".csproj");

    /// <summary>All of tests/cs as one tcs VM module: what the tests of App.Use open, and what runs where no compiler is.
    /// It stands where the tests do, because a path of a game is from the directory of its module. A test is selected with --entry.
    /// It is the same module on every machine and in the page, so what it does on the GPU is in it in every form.</summary>
    public static string AllTcsb(Site site) => site.Path_("tests", "cs", "all.tcsb");

    public static Task CsTests(Run run) => run.Site.Need("all.tcsb", async () =>
    {
        var site = run.Site;
        await run.MustTcs(["vm", "tests/cs/all.tcsb", "--gpu", "spirv", "--gpu", "wgsl", "--gpu", "msl", "--gpu", "hlsl", .. Sources(site, site.Path_("tests", "cs"))]);
    });

    /// <summary>The forms in which the lub of this machine takes what a game does on the GPU, as the options of tcs: one for each kind of backend that it has (shader_targets in src/api_gfx.c).</summary>
    private static string[] GpuForms(Site site) => site.Mac ? ["--gpu", "msl", "--gpu", "spirv"] : site.Windows ? ["--gpu", "hlsl", "--gpu", "spirv"] : ["--gpu", "spirv"];

    /// <summary>The program in a directory as the C of `tcs c`: an executable of its own, build-tcs-c/&lt;name&gt;, which starts the game.
    /// All of them come out of one build directory, one after the other, so the engine is compiled once.
    /// apps are the games that it opens with App.Use: the module as the game names it, and the directory of the program. That can be the directory of the game itself.</summary>
    public static async Task<string> GameInC(Run run, string name, string directory, params (string Module, string Directory)[] apps)
    {
        var site = run.Site;
        var build = site.Path_("build-tcs-c");
        var exe = Path.Combine(build, site.Windows ? name + ".exe" : name);
        await site.Need("c:" + name, async () =>
        {
            // Until its turn to become game.c, the C of a game stands apart: the template is named game itself.
            var written = Path.Combine(build, "written", name + ".c");
            Directory.CreateDirectory(Path.GetDirectoryName(written)!);
            await run.MustTcs(["c", written, .. GpuForms(site), .. Sources(site, directory)]);
            var game = Path.Combine(build, "game.c");
            var linked = new List<string>();
            foreach (var (module, program) in apps)
            {
                var c = program == directory ? game : Path.Combine(build, "written", $"{name}-{linked.Count}.c");
                if (c != game) await run.MustTcs(["c", c, .. GpuForms(site), .. Sources(site, program)]);
                linked.Add(module + "=" + c);
            }
            await site.WithCmake(async () =>
            {
                File.Move(written, game, overwrite: true);
                // Another game may have been compiled since this one was written
                File.SetLastWriteTimeUtc(game, DateTime.UtcNow);
                await BuildLub(run, build, "-DLUB_GAME_C=" + game, "-DLUB_GAME_APPS=" + string.Join(';', linked));
                await run.CopyProgram(Path.Combine(build, site.Windows ? "lub.exe" : "lub"), exe);
                return 0;
            });
        });
        return exe;
    }

    /// <summary>The program of a .csproj on .NET, built into build-dotnet/&lt;name&gt;/: an executable, which starts the game. It calls the shared library of the lub build of the run.</summary>
    public static async Task<string> GameOnDotnet(Run run, string name, string project)
    {
        var site = run.Site;
        var build = site.Path_("build-dotnet", name);
        await Target(run, "lub_shared");
        // A sample takes no warnings here either: its .csproj leaves them to the IDE
        await site.Need("dotnet:" + name, () => run.Must("dotnet", ["build", project, "-warnaserror", "-p:LubRoot=" + site.Root.Replace('\\', '/'), "-p:LubNativeDir=" + site.Build.Replace('\\', '/'), "-nologo", "-v", "q", "-o", build], timeout: TimeSpan.FromMinutes(20)));
        var program = Path.GetFileNameWithoutExtension(project);
        return Path.Combine(build, site.Windows ? program + ".exe" : program);
    }

    /// <summary>All of tests/cs in one program, in C and on .NET. A test is selected with --entry.</summary>
    public static Task<string> CsTestsInC(Run run)
    {
        var directory = run.Site.Path_("tests", "cs");
        return GameInC(run, "tests", directory, (Path.GetFileName(AllTcsb(run.Site)), directory));
    }

    public static Task<string> CsTestsOnDotnet(Run run) => GameOnDotnet(run, "tests", CsProject(run.Site, "TestFixedDt"));
}
