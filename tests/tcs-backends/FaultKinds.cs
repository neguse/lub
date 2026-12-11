using System.Text.RegularExpressions;

namespace TinyCs.Backends.Tests;

/// <summary>The kind of a fault (the names of src/tcs-runtime/fault/tcs_fault.h), read from what C and the VM print,
/// and the kinds that each exception of .NET stands for.</summary>
internal static partial class FaultKinds
{
    /// <summary>The C program prints `TinyC# fault: NAME`. null if it exited without a fault.</summary>
    public static string? OfC(string stderr) => CFault().Match(stderr) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The VM prints `fault: NAME: MESSAGE`. null for a fault that a host function raised with a message of its own.</summary>
    public static string? OfVm(string stderr) => VmFault().Match(stderr) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The kinds that C and the VM may fault with where .NET throws this exception. Empty for an exception that is not listed.</summary>
    public static IReadOnlySet<string> OfDotnet(Exception thrown) =>
        Dotnet.TryGetValue(thrown.GetType(), out var kinds) ? kinds : new HashSet<string>();

    // Only the pairs that a test runs
    private static readonly Dictionary<Type, HashSet<string>> Dotnet = new()
    {
        [typeof(NullReferenceException)] = ["null"],
        [typeof(ArgumentNullException)] = ["null"],
        [typeof(IndexOutOfRangeException)] = ["bounds"],
        [typeof(ArgumentOutOfRangeException)] = ["bounds", "list-range", "rune-substring", "utf8-bytes-slice", "rounding-digits", "unicode-scalar", "empty-interval"],
        [typeof(ArgumentException)] = ["clamp-min-greater-than-max", "list-range", "sort-comparer", "duplicate-key"],
        [typeof(InvalidCastException)] = ["invalid-cast"],
        [typeof(KeyNotFoundException)] = ["key-not-found"],
        [typeof(InvalidOperationException)] = ["nullable-value", "collection-modified", "queue-empty"],
        [typeof(System.Runtime.CompilerServices.SwitchExpressionException)] = ["switch-no-match"],
        [typeof(DivideByZeroException)] = ["divide-by-zero"],
        [typeof(OverflowException)] = ["arithmetic-overflow", "divide-overflow", "number-format", "negative-array-length"],
        [typeof(ArithmeticException)] = ["sign-of-nan"],
        [typeof(FormatException)] = ["number-format"],
        [typeof(OutOfMemoryException)] = ["string-length-overflow"],
    };

    [GeneratedRegex(@"^TinyC# fault: (.+?)\r?$", RegexOptions.Multiline)]
    private static partial Regex CFault();

    [GeneratedRegex(@"fault: ([a-z0-9-]+): ")]
    private static partial Regex VmFault();
}
