using System.Text.RegularExpressions;

namespace TinyCs.Backends.Tests;

internal sealed record FuzzOutcome(string Backend, string Output, string? Error);

internal sealed record FuzzObservation(FuzzOutcome[] Outcomes)
{
    public bool Failed => Outcomes.Any(o => o.Error != null)
        || Outcomes.Select(o => o.Output).Distinct().Count() != 1;

    // Preserve the successful oracle, error categories and output equivalence classes.
    // A compile error introduced by deleting a declaration must not replace an output mismatch.
    public bool CanReduceTo(FuzzObservation candidate) =>
        Failed && Outcomes[0].Error == null && candidate.Outcomes[0].Error == null
        && Signature() == candidate.Signature();

    private string Signature() => string.Join("\n", Outcomes.Select(o =>
        o.Backend + ":" + (o.Error is { } error ? ErrorSignature(error)
            : "output:" + Array.FindIndex(Outcomes, other => other.Error == null && other.Output == o.Output))));

    private static string ErrorSignature(string error)
    {
        var lines = error.Split('\n');
        var diagnostic = lines.FirstOrDefault(line => line.Contains("error:") || line.Contains("error TCS")
            || line.Contains("error CS") || line.Contains("fault:"));
        if (diagnostic == null) return lines[0];
        var detail = diagnostic[(diagnostic.Contains("fault:") ? diagnostic.IndexOf("fault:", StringComparison.Ordinal)
            : diagnostic.IndexOf("error", StringComparison.Ordinal))..];
        // Generated names can stay significant, but source positions cannot survive deletion.
        return lines[0] + "\n" + Regex.Replace(detail, @"\(\d+,\d+\)", "(position)");
    }

    public static FuzzObservation Run(string source)
    {
        var outcomes = new List<FuzzOutcome>();
        Capture(".NET", () => Backends.RunDotnet(source, "Program"));
        Capture("C", () => Backends.RunC([source], "Program"));
        Capture("C GC stress", () => Backends.RunC([source], "Program", stress: true));
        if (Backends.VmEnabled)
        {
            Capture("VM", () => Backends.RunVm([source], "Program", stress: false));
            Capture("VM GC stress", () => Backends.RunVm([source], "Program", stress: true));
        }
        return new([.. outcomes]);

        void Capture(string name, Func<string> run)
        {
            try { outcomes.Add(new(name, run(), null)); }
            catch (Exception e)
            {
                outcomes.Add(new(name, e.Data["stdout"] as string ?? "", e.GetType().Name + ": " + e.Message));
            }
        }
    }
}
