using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>The tests of tcs itself: the dotnet test projects (compiler, backends, analyzer), the C-only checks, the tcs VM tests, and the analyzer on a project with violations.
/// The dotnet test projects are split into shares by the first letter of the class name, so that CI can run the shares as separate jobs; every class is in exactly one share.
/// The expected results are what .NET does (TCS_DIFFERENTIAL, TCS_FUZZ) and what Roslyn accepts (the spec conformance sweep, whose per-chapter report goes to build-tcs-tests/).</summary>
public static class Tcs
{
    private static readonly string[] Tests1 = [.. "ABCDEFGHIJKL".Select(c => c.ToString())];
    private static readonly string[] Backends1 = [.. "ABCDEFG".Select(c => c.ToString())];
    private static readonly string[] Backends2 = [.. "HIJKLMN".Select(c => c.ToString())];

    public static IEnumerable<Test> All(Site site)
    {
        yield return Dotnet("tcs.tests.1", "tests/tcs", In("TinyCs.Tests", Tests1));
        yield return Dotnet("tcs.tests.2", "tests/tcs", Out("TinyCs.Tests", Tests1));
        yield return Dotnet("tcs.analyzers", "tests/tcs-analyzers", null);
        yield return Dotnet("tcs.backends.1", "tests/tcs-backends", In("TinyCs.Backends.Tests", Backends1));
        yield return Dotnet("tcs.backends.2", "tests/tcs-backends", In("TinyCs.Backends.Tests", Backends2));
        yield return Dotnet("tcs.backends.3", "tests/tcs-backends", Out("TinyCs.Backends.Tests", [.. Backends1, .. Backends2]));

        // The long fuzz sweeps, started by a person (--label fuzz, with --fuzz-count and --fuzz-seed): generated programs on C, the tcs VM and real .NET,
        // and generated pairs of versions for hot reload. The shares above run the same sweeps with a small count
        yield return Sweep("tcs.fuzz.programs", "tests/tcs-backends", "GeneratedPrograms_AgreeAcrossBackends");
        yield return Sweep("tcs.fuzz.reload", "tests/tcs-backends", "FuzzReloadSweep");

        yield return new Test("tcs.samples-check", ["tcs", "tcs-scripts"], async run =>
        {
            foreach (var sample in new[] { "hello", "game", "inventory", "entity", "statemachine", "collision" })
                await run.MustTcs(["check", $"tests/tcs/samples/{sample}.cs"]);
            await run.MustTcs(["check", "tests/tcs/samples/host_api_game.cs", "--ref", "tests/tcs/samples/host_api_stub.cs"]);
        });
        // The analyzer reports each kind of violation in a project written to contain them
        yield return new Test("tcs.analyzer-demo", ["tcs", "tcs-scripts"], async run =>
        {
            var built = await run.Must("dotnet", ["build", "tests/tcs-analyzers-demo/tcs-analyzers-demo.csproj", "--no-incremental"], timeout: TimeSpan.FromMinutes(20));
            var lines = built.Text.Split('\n').Distinct().ToList();
            int Count(string id) => lines.Count(l => l.Contains("warning " + id + ":", StringComparison.Ordinal));
            run.Check(Count("TCS1001") == 5 && Count("TCS1002") == 1 && Count("TCS1003") == 0,
                $"expected TCS1001 x5, TCS1002 x1, TCS1003 x0; got x{Count("TCS1001")}, x{Count("TCS1002")}, x{Count("TCS1003")}");
            foreach (var text in new[] { "StructMember", "LocalFunctionStatement", "TryStatement", "ThrowStatement", "ListPattern", "System.IO.File.ReadAllText" })
                run.Check(built.Text.Contains(text, StringComparison.Ordinal), "the analyzer output has no " + text);
        });

        Test Sweep(string name, string project, string filter) => new(name, ["fuzz"], async run =>
        {
            await run.Site.Need("dotnet-build:" + project, () => run.Must("dotnet", ["build", project, "--verbosity", "minimal"], timeout: TimeSpan.FromMinutes(30)));
            var env = new Dictionary<string, string?>
            {
                ["TCS_FUZZ"] = "1",
                ["TCS_FUZZ_COUNT"] = (site.FuzzCount ?? 500).ToString(),
                ["TCS_FUZZ_SEED"] = (site.FuzzSeed ?? 1000).ToString(),
                ["TCS_FUZZ_ARTIFACTS"] = run.Temp,
            };
            var output = await run.Exec("dotnet", ["test", project, "--no-build", "--verbosity", "minimal", "--filter", filter], env, timeout: TimeSpan.FromHours(6));
            run.Check(output.Ok, "dotnet test failed");
        })
        { Alone = true, OnRequest = true, Timeout = TimeSpan.FromHours(6) };

        Test Dotnet(string name, string project, string? filter) => new(name, ["tcs", "tcs-dotnet"], async run =>
        {
            // Built once, so that the shares of one project do not build it at the same time
            await run.Site.Need("dotnet-build:" + project, () => run.Must("dotnet", ["build", project, "--verbosity", "minimal"], timeout: TimeSpan.FromMinutes(30)));
            var env = new Dictionary<string, string?>
            {
                ["TCS_SPEC_CONFORMANCE"] = "1",
                ["TCS_SPEC_REPORT"] = site.Path_("build-tcs-tests", "spec-conformance-report.md"),
                ["TCS_DIFFERENTIAL"] = "1",
                ["TCS_FUZZ"] = "1",
                ["TCS_FUZZ_ARTIFACTS"] = run.Temp,
                // Every compile of the tests checks the tree of each lowering pass (Session.VerifyStages)
                ["TCS_VERIFY"] = "1",
            };
            string[] select = filter == null ? [] : ["--filter", filter];
            var output = await run.Exec("dotnet", ["test", project, "--no-build", "--verbosity", "minimal", .. select], env, timeout: TimeSpan.FromHours(1));
            run.Check(output.Ok, "dotnet test failed");
            run.Check(Regex.IsMatch(output.Text, @"Passed!\s+- Failed:\s+0, Passed:\s+[1-9]"), "dotnet test ran no test");
        })
        { Alone = true, Timeout = TimeSpan.FromHours(1) };
    }

    // Classes directly under the namespace whose name starts with one of the letters
    private static string In(string ns, string[] letters) => string.Join("|", letters.Select(l => $"FullyQualifiedName~{ns}.{l}"));

    // Classes directly under the namespace whose name starts with none of the letters
    private static string Out(string ns, string[] letters) => string.Join("&", letters.Select(l => $"FullyQualifiedName!~{ns}.{l}"));
}
