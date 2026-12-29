using System.Globalization;
using System.Text.RegularExpressions;
using LubTest.Tests;

namespace LubTest;

/// <summary>The table of docs/manual/13-performance.md: how many of each thing of tests/cs/TestCosts.cs go into 1 ms on this machine, in each mode.
/// One mode runs after the other, on the GPU of the machine. Nothing else should run, and only the numbers of a Release build mean something.
/// The nanoseconds of each go to the standard error.</summary>
public static partial class Costs
{
    private const string Entry = "TestCosts";
    private const string Word = "table";

    public static async Task<string> Table(Site site)
    {
        var modes = new List<(string Name, Dictionary<string, double> Costs)>();
        async Task Take(string mode, Func<Run, Task<string>> measure)
        {
            var run = new Run(site, new Test("costs", [], _ => Task.CompletedTask), CancellationToken.None);
            var costs = Line().Matches(await measure(run)).ToDictionary(m => m.Groups[2].Value, m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            run.Check(costs.Count > 0, $"{Entry} printed no cost in the mode {mode}");
            foreach (var (what, nanoseconds) in costs) Console.Error.WriteLine($"{mode}: {nanoseconds} ns: {what}");
            modes.Add((mode, costs));
        }
        await Take("`tcs VM`", async run => (await CsRuntime.OnVm(run, Entry, site.Backend, ["--", Word])).Text);
        await Take("`tcs C`", async run => (await CsRuntime.OnC(run, Entry, ["--", Word])).Text);
#if WEB
        if (site.WebUrl != null) await Take("Web", async run => { await Web.One(run, Entry, Word); return run.LogText; });
#endif
        var lines = new List<string>
        {
            "| すること | " + string.Join(" | ", modes.Select(m => m.Name)) + " |",
            "| --- |" + string.Concat(modes.Select(_ => " ---: |")),
        };
        foreach (var what in modes[0].Costs.Keys) lines.Add($"| {what} | " + string.Join(" | ", modes.Select(m => In1Ms(m.Costs[what]))) + " |");
        return string.Join('\n', lines);
    }

    /// <summary>How many go into 1 ms, to one digit: the rest changes with the machine and from run to run.</summary>
    private static string In1Ms(double nanoseconds)
    {
        double count = 1e6 / nanoseconds;
        double unit = Math.Pow(10, Math.Floor(Math.Log10(count)));
        return (Math.Round(count / unit) * unit).ToString("N0", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"cost ([0-9.]+) ns: ([^\r\n]+)")]
    private static partial Regex Line();
}
