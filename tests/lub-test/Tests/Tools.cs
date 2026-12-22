namespace LubTest.Tests;

/// <summary>Checks of the bindings, the generated files, the samples and the developer tools.</summary>
public static class Tools
{
    public static IEnumerable<Test> All(Site site)
    {
        // ---- tools
        // The declarations of the engine (cs-lib/Lub.ref.cs) and the files generated from them agree. If they differ, regenerate with scripts/gen-api.sh
        yield return new Test("tools.gen-api", ["tools"], run => run.Must("bash", ["scripts/gen-api.sh", "--check"], timeout: TimeSpan.FromMinutes(20)));
        // The files generated from the IL records (src/tcs/Compiler/Il.cs) are what the generator gives now. If they differ, regenerate with python3 -I src/tcs/Compiler/gen-ilnodes.py
        yield return new Test("tools.gen-ilnodes", ["tools"], run => run.Must("python3", ["-I", "src/tcs/Compiler/gen-ilnodes.py", "--check"]));
        // The same for the file generated from the bound tree records (src/tcs/Compiler/Bound.cs). Regenerate with python3 -I src/tcs/Compiler/gen-boundnodes.py
        yield return new Test("tools.gen-boundnodes", ["tools"], run => run.Must("python3", ["-I", "src/tcs/Compiler/gen-boundnodes.py", "--check"]));
        // The same for the file generated from the syntax records (src/tcs/Compiler/Syntax.cs). Regenerate with python3 -I src/tcs/Compiler/gen-syntaxnodes.py
        yield return new Test("tools.gen-syntaxnodes", ["tools"], run => run.Must("python3", ["-I", "src/tcs/Compiler/gen-syntaxnodes.py", "--check"]));
        // The same for the table of built-in runtime operations: src/tcs/Compiler/BuiltinTable.cs and src/tcs-vm/tcsvm_builtins.h. Regenerate with python3 -I src/tcs/Compiler/gen-builtins.py
        yield return new Test("tools.gen-builtins", ["tools"], run => run.Must("python3", ["-I", "src/tcs/Compiler/gen-builtins.py", "--check"]));
        // The shape of the compiler (src/tcs/shape.py): every predicate marked enforced holds, and every one that holds is marked enforced
        yield return new Test("tools.tcs-shape", ["tools", "tcs"], run => run.Must("python3", ["-I", "src/tcs/shape.py", "--check"]));
        // Every struct lies in memory on .NET as it does in C
        yield return new Test("tools.dotnet-layout", ["tools"], async run =>
        {
            var c = Path.Combine(run.Temp, "layout.c");
            File.WriteAllText(c, (await run.Must("dotnet", ["run", "--project", "tests/dotnet/Layout"], timeout: TimeSpan.FromMinutes(20))).Stdout);
            await run.Must(Environment.GetEnvironmentVariable("CC") ?? "cc", ["-std=gnu11", "-fsyntax-only", "-Iinclude", c]);
        });
        // A small game that uses each part of the engine once runs on .NET
        yield return new Test("tools.dotnet-game", ["tools"], async run =>
        {
            await Prepare.Target(run, "lub_shared");
            var png = Path.Combine(run.Temp, "small.png");
            var output = await run.Headless("dotnet", ["run", "--project", "tests/dotnet/Small", "--", "--fixed-dt", "0.016", "--capture", png, "--capture-frame", "20",
                "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts")], env: Prepare.NativeLib(site), timeout: TimeSpan.FromMinutes(20));
            run.Check(output.ExitCode == 0 && output.Stdout.Contains("last frame 21, played 1, sounds 1", StringComparison.Ordinal), "the game did not run to its last frame");
            run.Check(File.Exists(png), "no picture was written");
        });
        // tcs vm does not stop on warnings, so the warnings of tests/cs are checked with tcs check
        yield return new Test("tools.cs-tests-check", ["tools"], run =>
            run.MustTcs(["check", .. Prepare.Sources(site, site.Path_("tests", "cs")), "--ref", "cs-lib/lub_stub.cs"]));
        // tests/cs and lider put the stubs of the host API in Compile for the IDE and mark them TinyCsRef, so the analyzer reads them
        // as --ref declarations (the input of tcs check). A real build shows that MSBuild hands the mark to the analyzer:
        // read as game code, the stubs and their callers get TCS diagnostics.
        // lider is TinyC# that the C# compiler does not accept everywhere, so its build fails after the analyzer has run
        foreach (var (name, project, builds) in new[] { ("cs-tests", "tests/cs/TestBitMask.csproj", true), ("lider", "lider/src/Lider.csproj", false) })
        {
            yield return new Test("tools.analyzer-refs." + name, ["tools"], async run =>
            {
                var output = await run.Exec("dotnet", ["build", project, "-nologo", "--artifacts-path", Path.Combine(run.Temp, "artifacts")],
                    timeout: TimeSpan.FromMinutes(20));
                run.Check(output.Ok || (!builds && output.Text.Contains("error CS")), project + ": the build did not get through the compiler");
                run.Check(!output.Text.Contains("warning TCS") && !output.Text.Contains("error TCS"), project + ": the build reports TCS diagnostics");
            });
        }
        // The samples are examples: they are checked (tcs check fails on warnings too) and converted, not built with .NET
        foreach (var dir in Directory.GetDirectories(site.Path_("samples")).Order(StringComparer.Ordinal))
        {
            if (Directory.GetFiles(dir, "*.cs").Length == 0) continue;
            var sample = Path.GetFileName(dir);
            yield return new Test("samples." + sample, ["tools", "samples"], async run =>
            {
                await run.MustTcs(["check", .. Prepare.Sources(site, dir), "--ref", "cs-lib/lub_stub.cs"]);
                await Prepare.SampleModule(run, sample);
            });
        }
        // The template is used by copying it, so it must build with real .NET
        yield return new Test("tools.template", ["tools"], run => run.Must("dotnet", ["build", "templates/game/Game.csproj", "-nologo"], timeout: TimeSpan.FromMinutes(20)));
        // An outside project builds its own player with find_package(lub)
        yield return new Test("tools.cmake-player", ["tools"], async run =>
        {
            await Prepare.Target(run, "all");
            var build = Path.Combine(run.Temp, "player");
            await run.Must("cmake", ["-S", "tests/cmake/player", "-B", build, "-G", "Ninja", "-Dlub_DIR=" + site.Build], timeout: TimeSpan.FromMinutes(20));
            await run.Must("cmake", ["--build", build], timeout: TimeSpan.FromMinutes(30));
        });
    }
}
