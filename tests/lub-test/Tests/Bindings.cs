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
        // Values of every kind go to the engine and come back the same
        yield return new Test("bindings.dotnet.values", ["bindings"], async run =>
        {
            await Prepare.Target(run, "lub_shared");
            var output = await run.Headless("dotnet", ["run", "--project", "tests/dotnet/Values", "--", .. ValuesOptions(run)], env: Prepare.NativeLib(site), timeout: TimeSpan.FromMinutes(20));
            run.Check(output.ExitCode == 7, "the program did not run to its end");
            run.Check(output.Stdout.Replace("\r", "") == File.ReadAllText(site.Path_("tests", "dotnet", "Values", "expected.txt")).Replace("\r", ""), "the output differs from tests/dotnet/Values/expected.txt");
        });
        // A small game with a triangle, a sprite, text, sound and input
        yield return new Test("bindings.dotnet.game", ["bindings"], async run =>
        {
            await Prepare.Target(run, "lub_shared");
            var png = Path.Combine(run.Temp, "small.png");
            var output = await run.Headless("dotnet", ["run", "--project", "tests/dotnet/Small", "--", "--fixed-dt", "0.016", "--capture", png, "--capture-frame", "20",
                "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts")], env: Prepare.NativeLib(site), timeout: TimeSpan.FromMinutes(20));
            run.Check(output.ExitCode == 0 && output.Stdout.Contains("last frame 21, played 1, sounds 1", StringComparison.Ordinal), "the game did not run to its last frame");
            run.Check(File.Exists(png), "no picture was written");
        });
        // Every part of cs-lib/lubx, each used once
        yield return new Test("bindings.dotnet.lubx", ["bindings"], async run =>
        {
            await Prepare.Target(run, "lub_shared");
            var output = await run.Headless("dotnet", ["run", "--project", "tests/dotnet/Lubx", "--", "--fixed-dt", "0.016", "--state-dir", Path.Combine(run.Temp, "state"),
                "--mount", "fonts=" + site.Path_("tests", "cs", "data", "fonts"), "--mount", "sounds=" + site.Path_("tests", "cs", "data"),
                "--mount", "small=" + site.Path_("tests", "dotnet", "Small", "data")], env: Prepare.NativeLib(site), timeout: TimeSpan.FromMinutes(20));
            run.Check(output.ExitCode == 0 && output.Stdout.Contains("lubx: all of it was used", StringComparison.Ordinal), "the program did not run to its end");
        });
    }

    /// <summary>The options of a run of tests/dotnet/Values, which prints expected.txt whatever ties it to the engine.</summary>
    internal static string[] ValuesOptions(Run run) =>
    [
        "--fixed-dt", "0.016", "--state-dir", Path.Combine(run.Temp, "state"), "--mount", "fonts=" + run.Site.Path_("tests", "cs", "data", "fonts"),
        "--mount", "sounds=" + run.Site.Path_("tests", "cs", "data"), "--mount", "models=" + run.Site.Path_("samples", "08_gltf", "data"), "--", "one", "two 二",
    ];
}
