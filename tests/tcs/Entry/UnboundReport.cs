using System.Runtime.CompilerServices;

namespace TinyCs.Tests;

/// <summary>What the programs of a test run still send to IlBuild. When TCS_UNBOUND_REPORT names a file, every export made in this process is counted,
/// and at the end of the process one line for each reason is appended to the file: the reason, a tab, and how many bodies gave it,
/// with the line `bound tree` for the bodies built through the bound tree. The shares of a test run are separate processes that append to the same file:
/// the histogram of the run is the sum of the lines of each reason. A program a test compiles more than once is counted each time.</summary>
internal static class UnboundReport
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> Counts = [];

    [ModuleInitializer]
    internal static void Start()
    {
        var file = Environment.GetEnvironmentVariable("TCS_UNBOUND_REPORT");
        if (string.IsNullOrEmpty(file)) return;
        Tcs.IlExporter.OnExport = Count;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            lock (Gate) File.AppendAllLines(file, Counts.OrderByDescending(c => c.Value).Select(c => c.Key + "\t" + c.Value));
        };
    }

    private static void Count(Tcs.ExportResult export)
    {
        lock (Gate)
        {
            Counts["bound tree"] = Counts.GetValueOrDefault("bound tree") + export.BoundBodies;
            foreach (var why in export.UnboundBodies) Counts[why] = Counts.GetValueOrDefault(why) + 1;
        }
    }
}
