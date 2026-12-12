namespace TinyCs.Tests;

/// <summary>
/// Checks that the flow analysis decides what control reaches as Roslyn does: the end of a body that gives a value (CS0161), the end of the body of a function value
/// that gives one (CS1643), and the end of a switch section (CS0163; Roslyn names the last section CS8070).
/// Runs the same body through both and compares which of them is reported.
/// </summary>
public class SelfHostReachabilityTests
{
    private const string Template = """
        public static class P
        {
            static bool C() => true;
            static void Use(int v) { }
            static void Run(System.Func<int> f) { }
            public static int F(bool c, int k)
            {
                BODY
            }
        }
        """;

    private static string Codes(IEnumerable<string> ids)
    {
        var found = new List<string>();
        foreach (var id in new[] { "CS0161", "CS1643", "CS0163" })
        {
            if (ids.Any(x => x == id || id == "CS0163" && x == "CS8070")) found.Add(id);
        }
        return string.Join(" ", found);
    }

    [Theory]
    // The end of the body
    [InlineData("")]
    [InlineData("return 1;")]
    [InlineData("if (c) return 1;")]
    [InlineData("if (c) return 1; else return 2;")]
    [InlineData("if (true) return 1;")]
    [InlineData("if (false) return 1;")]
    [InlineData("if (true) { } else return 1;")]
    [InlineData("if (1 > 0) return 1;")]
    [InlineData("const bool yes = true; if (yes) return 1;")]
    [InlineData("if (!false && true) return 1;")]
    [InlineData("if (c || true) return 1;")]
    // Loops
    [InlineData("while (true) { }")]
    [InlineData("while (c) { return 1; }")]
    [InlineData("while (true) { if (c) break; }")]
    [InlineData("while (true) { return 1; break; }")]
    [InlineData("while (true) { if (c) return 1; }")]
    [InlineData("while (true) { while (c) { break; } }")]
    [InlineData("while (true) { switch (k) { case 1: break; } }")]
    [InlineData("while (true) { foreach (var q in new System.Collections.Generic.List<int>()) { break; } }")]
    [InlineData("while (true) { System.Action a = () => { while (true) { break; } }; }")]
    [InlineData("for (;;) { }")]
    [InlineData("for (;;) { if (c) break; }")]
    [InlineData("for (int i = 0; ; i++) { if (i > 3) return i; }")]
    [InlineData("for (int i = 0; i < k; i++) { return i; }")]
    [InlineData("for (; true; ) { continue; }")]
    [InlineData("do { return 1; } while (c);")]
    [InlineData("do { } while (true);")]
    [InlineData("do { if (c) break; } while (true);")]
    [InlineData("do { if (c) continue; return 1; } while (c);")]
    [InlineData("do { if (c) continue; return 1; } while (true);")]
    [InlineData("do { break; } while (true);")]
    [InlineData("foreach (var q in new System.Collections.Generic.List<int>()) { return q; }")]
    // Switch statements
    [InlineData("switch (k) { case 1: return 1; default: return 2; }")]
    [InlineData("switch (k) { case 1: return 1; }")]
    [InlineData("switch (k) { case 1: return 1; default: break; }")]
    [InlineData("switch (k) { case 1: if (c) break; return 1; default: return 2; }")]
    [InlineData("switch (k) { case 1: while (true) { break; } return 1; default: return 2; }")]
    [InlineData("switch (k) { case 1: return 1; default: return 2; } return 3;")]
    [InlineData("switch (k) { case 1: return 1; case var q: return 2; }")]
    [InlineData("switch (k) { case 1: return 1; case int q: return 2; }")]
    [InlineData("switch (k) { case 1: return 1; case var q when c: return 2; }")]
    [InlineData("switch (k) { case var q: break; }")]
    [InlineData("int? m = k; switch (m) { case 1: return 1; case int q: return 2; }")]
    [InlineData("switch (1) { case 1: return 1; }")]
    [InlineData("switch (2) { case 1: return 1; }")]
    [InlineData("switch (3) { case 1: break; default: return 1; }")]
    [InlineData("switch (1) { case 1: break; default: return 1; }")]
    [InlineData("const int one = 1; switch (one) { case 1: return 1; }")]
    [InlineData("switch (1) { case 1 when c: return 1; }")]
    // The end of a switch section
    [InlineData("switch (k) { case 1: Use(1); case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: Use(1); break; case 2: Use(2); } return 0;")]
    [InlineData("switch (k) { case 1: if (c) break; else return 1; case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: if (c) break; case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: while (true) { } case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: while (true) { break; } case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: for (;;) { } case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: { return 1; } case 2: { break; } } return 0;")]
    [InlineData("switch (k) { case 1: switch (c) { case true: return 1; default: return 2; } case 2: return 2; } return 0;")]
    [InlineData("switch (k) { case 1: return 1; ; case 2: return 2; } return 0;")]
    [InlineData("while (c) { switch (k) { case 1: continue; case 2: break; } } return 0;")]
    [InlineData("return 0; switch (k) { case 1: Use(1); case 2: break; }")]
    // The body of a function value
    [InlineData("System.Func<int> f = () => { }; return 0;")]
    [InlineData("System.Func<int> f = () => { return 1; }; return 0;")]
    [InlineData("System.Func<int> f = () => { if (c) return 1; }; return 0;")]
    [InlineData("System.Func<int> f = () => { while (true) { } }; return 0;")]
    [InlineData("System.Action a = () => { }; return 0;")]
    [InlineData("System.Func<int> f = () => 1; return 0;")]
    [InlineData("Run(() => { while (true) { } }); return 0;")]
    [InlineData("Run(() => { if (c) return 1; }); return 0;")]
    [InlineData("return 0; System.Func<int> f = () => { };")]
    [InlineData("System.Func<int> f = () => { System.Func<int> g = () => { }; return 1; }; return 0;")]
    public void MatchesReference(string body)
    {
        var source = Template.Replace("BODY", body);
        var roslyn = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("t",
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)], TcsLibrary.References,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        string reference = Codes(roslyn.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.Id));
        var self = Checker.Check([source]);
        string selfHost = Codes(self.Errors.Select(e => e.Split(' ').First(w => w.StartsWith("CS") && w.EndsWith(':')).TrimEnd(':')));
        Assert.True(reference == selfHost, $"Roslyn [{reference}], self-host [{selfHost}]\n{string.Join("\n", self.Errors)}");
    }
}
