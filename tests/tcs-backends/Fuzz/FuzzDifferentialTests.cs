using System.Diagnostics;
using System.Text.Json;

namespace TinyCs.Backends.Tests;

/// <summary>
/// The fuzz sweep over every path: runs the programs of FuzzGenerator on C (normal and GC stress) / VM (normal and GC stress) /
/// real .NET and compares stdout. Failed sources and observations are kept for replay and reduction.
/// </summary>
public class FuzzDifferentialTests
{
    [CFact]
    public void GeneratedPrograms_AgreeAcrossBackends()
    {
        var baseSeed = int.TryParse(Environment.GetEnvironmentVariable("TCS_FUZZ_SEED"), out var s) ? s : 0;
        var count = int.TryParse(Environment.GetEnvironmentVariable("TCS_FUZZ_COUNT"), out var n) ? n : 12;
        var replay = Environment.GetEnvironmentVariable("TCS_FUZZ_REPLAY");
        var budget = int.TryParse(Environment.GetEnvironmentVariable("TCS_FUZZ_REDUCE"), out var b) ? b : 0;
        Assert.True(count > 0 && budget >= 0, "fuzz count must be positive and reduction budget nonnegative");
        var failures = new List<string>();
        for (var offset = 0; offset < (replay == null ? count : 1); offset++)
        {
            var seed = checked(baseSeed + offset);
            var source = replay == null ? new FuzzGenerator(seed).Generate() : File.ReadAllText(replay);
            var observed = FuzzObservation.Run(source);
            if (!observed.Failed) continue;

            var root = Environment.GetEnvironmentVariable("TCS_FUZZ_ARTIFACTS") ?? Path.GetTempPath();
            var dir = Path.Combine(root, $"tcs-fuzz-{(replay == null ? seed.ToString() : "replay")}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "original.cs"), source);
            Save("original", observed);
            failures.Add($"{(replay == null ? "seed " + seed : replay)}: {dir}");
            if (budget > 0 && observed.Outcomes[0].Error == null)
            {
                var reduced = FuzzReducer.Reduce(source, candidate => observed.CanReduceTo(FuzzObservation.Run(candidate)), budget);
                File.WriteAllText(Path.Combine(dir, "reduced.cs"), reduced);
                Save("reduced", FuzzObservation.Run(reduced));
            }

            void Save(string name, FuzzObservation observation) => File.WriteAllText(Path.Combine(dir, name + ".json"),
                JsonSerializer.Serialize(new
                {
                    Seed = replay == null ? (int?)seed : null,
                    Replay = replay,
                    Revision = Git("rev-parse", "HEAD"),
                    Worktree = Git("status", "--porcelain"),
                    OS = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                    Dotnet = Environment.Version.ToString(),
                    Backends.CCompiler,
                    Backends.StrictFlags,
                    Backends.VmEnabled,
                    ReductionBudget = budget,
                    observation.Outcomes,
                }, new JsonSerializerOptions { WriteIndented = true }));
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static string Git(params string[] args)
    {
        var start = new ProcessStartInfo("git", args)
        {
            WorkingDirectory = Backends.ProjectRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output.TrimEnd() : error.TrimEnd();
    }
}
