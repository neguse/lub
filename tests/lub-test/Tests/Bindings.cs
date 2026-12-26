using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>What ties a program to the engine, written by tools/lub-gen: the .NET half and the C glue.</summary>
public static class Bindings
{
    public static IEnumerable<Test> All(Site site)
    {
        // Every struct lies in memory on .NET as it does in C
        yield return new Test("bindings.dotnet.layout", ["bindings"], async run =>
        {
            var c = Path.Combine(run.Temp, "layout.c");
            File.WriteAllText(c, (await run.Must("dotnet", ["run", "--project", "tests/dotnet/Layout"], timeout: TimeSpan.FromMinutes(20))).Stdout);
            await run.Must(Environment.GetEnvironmentVariable("CC") ?? "cc", ["-std=gnu11", "-fsyntax-only", "-Iinclude", c]);
        });
        // A program that was carried to another machine has the directory of the build in it, which is not there. It finds the library beside itself, as .NET does
        if (site.Linux)
        {
            yield return new Test("bindings.dotnet.carried", ["bindings"], async run =>
            {
                var directory = site.Path_("tests", "dotnet", "Small");
                var built = Path.GetDirectoryName(await Prepare.GameOnDotnet(run, "Small", Directory.GetFiles(directory, "*.csproj").Single()))!;
                var carried = Path.Combine(run.Temp, "carried");
                await run.Must("cp", ["-r", built, carried]);
                var settings = Path.Combine(carried, "Small.runtimeconfig.json");
                var json = JsonNode.Parse(File.ReadAllText(settings))!;
                run.Check(json["runtimeOptions"]!["configProperties"]!["Lub.NativeDir"]!.GetValue<string>().TrimEnd('/') == site.Build, "the program does not say where the library of the build is");
                json["runtimeOptions"]!["configProperties"]!["Lub.NativeDir"] = "/nowhere/";
                File.WriteAllText(settings, json.ToJsonString());
                Task<Output> Play() => run.Headless(Path.Combine(carried, "Small"),
                    ["--fixed-dt", "0.016", "--capture", Path.Combine(run.Temp, "small.png"), "--capture-frame", "20", "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts")], cwd: directory);
                var without = await Play();
                run.Check(!without.Ok && without.Text.Contains("Unable to load shared library 'lub'", StringComparison.Ordinal), $"without the library, exited with {without.ExitCode}");
                File.Copy(Path.Combine(site.Build, "liblub.so"), Path.Combine(carried, "liblub.so"));
                var output = await Play();
                run.Check(output.Ok && output.Stdout.Contains("last frame 21, played 1, sounds 1", StringComparison.Ordinal), "with the library beside it, the game did not run to its last frame");
            });
        }
        // The programs do the same whatever ties them to the engine. The C is built on one OS: the glue is that of the VM
        foreach (var way in site.Linux ? new[] { "vm", "c", "dotnet" } : ["vm", "dotnet"])
        {
            // Values of every kind go to the engine and come back the same
            yield return new Test($"bindings.{way}.values", ["bindings"], async run =>
            {
                var output = await Program(run, way, "Values", "--fixed-dt", "0.016", "--state-dir", Path.Combine(run.Temp, "state"), "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts"),
                    "--mount", "sounds=" + site.Path_("tests", "cs", "data"), "--mount", "models=" + site.Path_("samples", "08_gltf", "data"), "--", "one", "two 二");
                run.Check(output.ExitCode == 7, "the program did not run to its end");
                run.Check(output.Stdout.Replace("\r", "") == File.ReadAllText(site.Path_("tests", "dotnet", "Values", "expected.txt")).Replace("\r", ""), "the output differs from tests/dotnet/Values/expected.txt");
            });
            // A small game with a triangle, a sprite, text, sound and input
            yield return new Test($"bindings.{way}.game", ["bindings"], async run =>
            {
                var png = Path.Combine(run.Temp, "small.png");
                var output = await Program(run, way, "Small", "--fixed-dt", "0.016", "--capture", png, "--capture-frame", "20", "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts"));
                run.Check(output.ExitCode == 0 && output.Stdout.Contains("last frame 21, played 1, sounds 1", StringComparison.Ordinal), "the game did not run to its last frame");
                run.Check(File.Exists(png), "no picture was written");
            });
            // Every part of cs-lib/lubx, each used once
            yield return new Test($"bindings.{way}.lubx", ["bindings"], async run =>
            {
                var output = await Program(run, way, "Lubx", "--fixed-dt", "0.016", "--state-dir", Path.Combine(run.Temp, "state"), "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts"),
                    "--mount", "sounds=" + site.Path_("tests", "cs", "data"), "--mount", "small=" + site.Path_("tests", "dotnet", "Small", "data"));
                run.Check(output.ExitCode == 0 && output.Stdout.Contains("lubx: all of it was used", StringComparison.Ordinal), "the program did not run to its end");
            });
        }
    }

    /// <summary>Runs the program in tests/dotnet/&lt;folder&gt; on the tcs VM, as the C of `tcs c` or on .NET.</summary>
    private static async Task<Output> Program(Run run, string way, string folder, params string[] args)
    {
        var site = run.Site;
        var directory = site.Path_("tests", "dotnet", folder);
        var project = Directory.GetFiles(directory, "*.csproj").Single();
        switch (way)
        {
            case "vm":
                await Prepare.Lub(run);
                return await run.Headless(site.Lub, [project, .. args]);
            case "c":
                return await run.Headless(await Prepare.GameInC(run, folder, directory), args, cwd: directory);
            default:
                return await run.Headless(await Prepare.GameOnDotnet(run, folder, project), args, cwd: directory);
        }
    }
}
