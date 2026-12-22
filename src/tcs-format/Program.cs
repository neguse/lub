// The page calls Formatter.Format (web/lib/format-worker.ts). Main only keeps the runtime alive.
using System.Runtime.InteropServices.JavaScript;
using CSharpier.Core;
using CSharpier.Core.CSharp;

await Task.Delay(Timeout.Infinite);

public static partial class Formatter
{
    /// <summary>C# in lines of at most width columns. Text with a syntax error comes back as it was.</summary>
    [JSExport]
    public static string Format(string text, int width)
    {
        var result = CSharpFormatter.Format(text, new CodeFormatterOptions { Width = width });
        return result.CompilationErrors.Any() ? text : result.Code;
    }
}
