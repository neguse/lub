using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>The options that make a run tell more of itself: --profile, --gpu-stats, --digest-trace and --exit-file.
/// Every host takes them alike: the tcs VM player, and on one OS a game on .NET and one of tcs C, which share the C runtime with it.</summary>
public static class Options
{
    private static readonly string[] Labels = ["cs", "cs-steps"];
    private const int Captured = 5;

    public static IEnumerable<Test> All(Site site)
    {
        foreach (var host in Hosts(site))
        {
            // The frame after the captured one is the last. What is left at the end is told too, and nothing is when no frame is left
            yield return new Test($"options.profile.{host.Name}", Labels, async run =>
            {
                foreach (var (every, want) in new[] { ("4", new[] { "every 4 4", "exit 6 2" }), ("3", ["every 3 3", "every 6 3"]) })
                {
                    var output = await Draws(run, host, "--profile", every);
                    Same(run, "--profile " + every, want, Found(output, @"LUB_PROFILE label=(\w+) frame=(\d+) frames=(\d+) "));
                    Same(run, $"--profile {every}, the scope game.frame", [.. want.Select(w => w.Split(' ')).Select(w => w[0] + " " + w[2])],
                        Found(output, @"LUB_PROFILE_SCOPE label=(\w+) name=game\.frame calls=(\d+) "));
                }
            })
            { Timeout = TimeSpan.FromHours(1) };
            yield return new Test($"options.gpu-stats.{host.Name}", Labels, async run =>
            {
                var output = await Draws(run, host, "--gpu-stats", "4");
                Same(run, "--gpu-stats 4", ["frame 4", "shutdown 6"], Found(output, @"LUB_GPU_STATS label=(\w+) frame=(\d+) "));
            })
            { Timeout = TimeSpan.FromHours(1) };
            // A code that is not 0 comes from a game that ends in Init, before anything is drawn (no mode= is given to it)
            yield return new Test($"options.exit-file.{host.Name}", Labels, async run =>
            {
                foreach (var (code, words) in new[] { (0, new[] { "--", "mode=new" }), (1, []) })
                {
                    var file = Path.Combine(run.Temp, "code" + code);
                    var output = await host.Play(run, "TestBindingsDigest", ["--exit-file", file, .. words]);
                    run.Check(output.ExitCode == code, $"exited with {output.ExitCode}, not {code}");
                    run.Check(File.Exists(file) && File.ReadAllText(file) == code + "\n", $"{file} does not hold {code}");
                }
            })
            { Timeout = TimeSpan.FromHours(1) };
        }
        // --digest-trace writes what --digest does, and behind it each value that goes into it, which is the same however the program runs
        yield return new Test("options.digest-trace", Labels, async run =>
        {
            string[]? first = null;
            foreach (var host in Hosts(site))
            {
                async Task<string[]> Lines(string option)
                {
                    var output = await host.Play(run, "TestBindingsDigest", ["--fixed-dt", CsRuntime.FixedDt, option, "--", "mode=new"]);
                    run.Check(output.Ok, $"{host.Name} exited with {output.ExitCode}");
                    return Found(output, @"(?m)^((?:digest|trace) .*)$");
                }
                var digests = await Lines("--digest");
                var traced = await Lines("--digest-trace");
                run.Check(digests.Length > 0 && digests.All(IsDigest), $"{host.Name}: --digest wrote {digests.Length} lines, not only digests");
                Same(run, host.Name + ": the digests of --digest-trace", digests, [.. traced.Where(IsDigest)]);
                foreach (var tag in new[] { "begin_pass", "draw", "end_pass" })
                    run.Check(traced.Any(line => Regex.IsMatch(line, $@"^trace {tag}\b")), $"{host.Name}: no value of {tag} was written");
                first ??= traced;
                Same(run, host.Name + ": the values", first, traced);
            }
        })
        { Timeout = TimeSpan.FromHours(1) };
    }

    private static bool IsDigest(string line) => line.StartsWith("digest ", StringComparison.Ordinal);

    /// <summary>A way to run a test of tests/cs: the program, and what it is given before the options.</summary>
    public sealed record Host(string Name, Func<Run, Task<(string Exe, string[] Program)>> Of)
    {
        /// <summary>Runs an entry with --headless in tests/cs, where the files of the tests are. backend: as Run.Headless.</summary>
        public async Task<Output> Play(Run run, string entry, IEnumerable<string> args, string? backend = null, IDictionary<string, string?>? env = null)
        {
            var (exe, program) = await Of(run);
            return await run.Headless(exe, [.. program, "--entry", entry, .. args], backend, env, run.Site.Path_("tests", "cs"));
        }

        /// <summary>Play, without the --backend that Run.Headless adds.</summary>
        public async Task<Output> WithoutBackend(Run run, string entry, IDictionary<string, string?>? env = null)
        {
            var (exe, program) = await Of(run);
            return await run.Exec(exe, [.. program, "--entry", entry, "--headless"], env, run.Site.Path_("tests", "cs"), TimeSpan.FromMinutes(10));
        }
    }

    public static IEnumerable<Host> Hosts(Site site)
    {
        yield return new("vm", async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            return (run.Site.Lub, [Prepare.AllTcsb(run.Site)]);
        });
        if (!site.Linux) yield break;
        yield return new("dotnet", async run => (await Prepare.CsTestsOnDotnet(run), []));
        yield return new("c", async run => (await Prepare.CsTestsInC(run), []));
    }

    /// <summary>Draws the frames up to the captured one and the last, with the options.</summary>
    private static async Task<Output> Draws(Run run, Host host, params string[] options)
    {
        var png = Path.Combine(run.Temp, "capture.png");
        var output = await host.Play(run, "TestIndexedDraw", ["--fixed-dt", CsRuntime.FixedDt, "--capture", png, "--capture-frame", $"{Captured}", .. options]);
        run.Check(output.Ok, $"exited with {output.ExitCode}");
        return output;
    }

    /// <summary>The groups of each match in the output, with spaces between them.</summary>
    private static string[] Found(Output output, string pattern) =>
        [.. Regex.Matches(output.Text.Replace("\r", ""), pattern).Select(match => string.Join(' ', match.Groups.Values.Skip(1)))];

    private static void Same(Run run, string what, string[] want, string[] got) =>
        run.Check(got.SequenceEqual(want), $"{what}:\n{string.Join("\n", got)}\n--- not\n{string.Join("\n", want)}");
}
