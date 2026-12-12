namespace TinyCs.Tests;

/// <summary>
/// Checks that self-host definite assignment (CS0165) decides the same as Roslyn.
/// Runs the same body through both and compares whether CS0165 is reported (state per true/false of a condition, loop, switch, lambda, unreachable code).
/// </summary>
public class SelfHostDefiniteAssignmentTests
{
    private const string Template = """
        public static class P
        {
            static bool C() => true;
            static void Use(int v) { }
            static void Take(string s) { }
            static int Count(System.Func<object, bool> f) => 0;
            static int CountOf<T>(T first, System.Func<T, bool> f) => 0;
            static bool TryGet(out int v) { v = 1; return true; }
            public static void F(bool c, int k, object o)
            {
                BODY
            }
        }
        """;

    [Theory]
    [InlineData("int x; Use(x);")]
    [InlineData("int x; if (c) x = 1; Use(x);")]
    [InlineData("int x; if (c) x = 1; else x = 2; Use(x);")]
    [InlineData("int x; if (c && TryGet(out x)) Use(x);")]
    [InlineData("int x; if (c || TryGet(out x)) Use(x);")]
    [InlineData("int x; if (!c || TryGet(out x)) { } else Use(x);")]
    [InlineData("int x; if (c && TryGet(out x)) { } else Use(x);")]
    [InlineData("int x; while (c) { x = 1; } Use(x);")]
    [InlineData("int x; while (true) { x = 1; break; } Use(x);")]
    [InlineData("int x; do { x = 1; } while (c); Use(x);")]
    [InlineData("int x; for (int i = 0; i < k; i++) { x = i; } Use(x);")]
    [InlineData("int x; for (;;) { x = 1; break; } Use(x);")]
    [InlineData("int x; switch (k) { case 1: x = 1; break; default: x = 2; break; } Use(x);")]
    [InlineData("int x; switch (k) { case 1: x = 1; break; } Use(x);")]
    [InlineData("int x; switch (k) { case 1: x = 1; break; case 2: return; default: x = 3; break; } Use(x);")]
    [InlineData("int x; if (c) return; else x = 1; Use(x);")]
    [InlineData("int x; x = c ? 1 : 2; Use(x);")]
    [InlineData("int x; int y = c ? (x = 1) : (x = 2); Use(x);")]
    [InlineData("int x; int y = c ? (x = 1) : 2; Use(x);")]
    [InlineData("int x; System.Action a = () => Use(x); x = 1;")]
    [InlineData("int x; x = 1; System.Action a = () => Use(x);")]
    [InlineData("int x; System.Action a = () => { x = 1; }; Use(x);")]
    [InlineData("int x; while (c) { if (k > 1) { x = 2; break; } } Use(x);")]
    [InlineData("int x; while (c) { if (k > 1) continue; x = 2; } Use(x);")]
    [InlineData("int x; foreach (var q in new System.Collections.Generic.List<int>()) { x = q; } Use(x);")]
    [InlineData("int x; if (TryGet(out x) && x > 0) Use(x);")]
    [InlineData("int x; bool b = c && TryGet(out x); Use(x);")]
    [InlineData("int x; if (true) x = 1; Use(x);")]
    [InlineData("int x; if (false) Use(x);")]
    [InlineData("int x; while (false) { Use(x); }")]
    [InlineData("int x; x = x + 1;")]
    [InlineData("int x; x += 1;")]
    [InlineData("int x; x++;")]
    [InlineData("int x; TryGet(out x); Use(x);")]
    [InlineData("int x, y; x = y = 3; Use(x); Use(y);")]
    [InlineData("string s; if (c) s = \"a\"; else return; Use(s.Length);")]
    [InlineData("int x; do { if (c) break; x = 1; } while (c); Use(x);")]
    [InlineData("int x; do { x = 1; if (c) continue; } while (c); Use(x);")]
    [InlineData("int x; for (int i = 0; ; i++) { if (i > 3) { x = i; break; } } Use(x);")]
    [InlineData("int x; switch (k) { case 1: return; default: return; } Use(x);")]
    [InlineData("int x; int y = k switch { 1 => x = 1, _ => x = 2 }; Use(x);")]
    [InlineData("int x; int y = k switch { 1 => x = 1, _ => 2 }; Use(x);")]
    [InlineData("int x; int[]? a = null; int n = a?.Length ?? (x = 1); Use(x);")]
    [InlineData("int x; if (c is true) x = 1; else x = 2; Use(x);")]
    [InlineData("int x; switch (1) { case 1: x = 1; break; } Use(x);")]
    [InlineData("int x; switch (2) { case 1: x = 1; break; } Use(x);")]
    [InlineData("bool b; switch (1) { case 2 when b: break; }")]
    [InlineData("int a; int b; (a, b) = (1, 2); Use(a + b);")]
    [InlineData("int a; int b; (a, b) = (b, 2); Use(a);")]
    [InlineData("int x; int[] a = new int[2]; (x, a[x]) = (1, 2);")]
    [InlineData("int x; int[] a = new int[2]; (a[0], x) = (1, 2); Use(x);")]
    [InlineData("int x; int[] a = new int[2]; (a[0], x) = (x, 2);")]
    [InlineData("int x; int[] a = new int[2]; (a[x = 1], a[x]) = (1, 2); Use(x);")]
    [InlineData("int x; if (!(true)) Use(x); else x = 1; Use(x);")]
    [InlineData("int x; bool t = true && !false; if (t) x = 1; Use(x);")]
    [InlineData("int x; string s = nameof(x); x = 1; Use(x);")]
    [InlineData("int x; System.Func<string> f = () => nameof(x); x = 1; Use(x);")]
    // The variable of a pattern is assigned where the pattern matched
    [InlineData("if (o is string q) Take(q);")]
    [InlineData("bool b = o is string q; if (b) Take(q);")]
    [InlineData("if (!(o is string q)) return; Take(q);")]
    [InlineData("if (!(o is string q)) Take(q);")]
    [InlineData("if (o is string q && q != \"\") Take(q);")]
    [InlineData("if (o is string q || c) Take(q);")]
    [InlineData("if (c && o is string q) { } else Take(q);")]
    [InlineData("int n = o is string q ? 1 : 0; Take(q);")]
    [InlineData("Take(o is string q ? q : \"\");")]
    [InlineData("while (!(o is string q)) { o = \"\"; } Take(q);")]
    [InlineData("bool b = k is var q; Use(q);")]
    [InlineData("if (k is var q) { } Use(q);")]
    [InlineData("if (o is string q) { } Take(q);")]
    [InlineData("if (k is int q) { } Use(q);")]
    [InlineData("bool b = k is int q; Use(q);")]
    [InlineData("if (k is { } q) { } Use(q);")]
    [InlineData("int? m = k; if (m is int q) { } Use(q);")]
    [InlineData("int? m = k; if (m is { } q) { } Use(q);")]
    [InlineData("if (o is var q) { } Use(q == null ? 0 : 1);")]
    [InlineData("if (o is { } q) { } Use(q == null ? 0 : 1);")]
    [InlineData("System.Action a = () => { if (o is string q) Take(q); };")]
    [InlineData("Use(Count(z => z is string q && q != \"\"));")]
    [InlineData("Use(CountOf(o, z => z is string q && q != \"\"));")]
    [InlineData("Use(CountOf(o, z => { if (z is string q) return q != \"\"; return false; }));")]
    [InlineData("Use(CountOf(o, z => { bool b = z is string q; return b && q != \"\"; }));")]
    [InlineData("Use(CountOf(k, z => TryGet(out var v) && v > z));")]
    [InlineData("Use(CountOf(k, z => { int v; v = z; return v > 0; }));")]
    [InlineData("switch (o) { case string q: Take(q); break; }")]
    [InlineData("switch (o) { case string q when q != \"\": Take(q); break; }")]
    [InlineData("int n = o switch { string q => 1, _ => 0 }; Use(n);")]
    [InlineData("Take(o switch { string q when q != \"\" => q, _ => \"\" });")]
    // A section starts where the ways into it meet: each case with its `when` true
    [InlineData("int x; switch (k) { case 1 when TryGet(out x): Use(x); break; }")]
    [InlineData("int x; switch (k) { case 1 when c && TryGet(out x): Use(x); break; }")]
    [InlineData("int x; switch (k) { case 1 when c || TryGet(out x): Use(x); break; }")]
    [InlineData("int x; switch (k) { case 1 when TryGet(out x): case 2: Use(x); break; }")]
    [InlineData("int x; switch (k) { case 1 when TryGet(out x): case 2 when TryGet(out x): Use(x); break; }")]
    [InlineData("int x; switch (k) { case 1 when TryGet(out x): break; default: break; } Use(x);")]
    [InlineData("int x; int n = k switch { 1 when TryGet(out x) => x, _ => 0 }; Use(n);")]
    // `out var` is assigned after the call
    [InlineData("if (TryGet(out var x)) Use(x);")]
    [InlineData("if (TryGet(out var x)) { } Use(x);")]
    [InlineData("if (c && TryGet(out var x)) { } Use(x);")]
    [InlineData("if (c && TryGet(out var x)) Use(x);")]
    [InlineData("if (c || TryGet(out var x)) Use(x);")]
    [InlineData("bool b = c && TryGet(out var x); Use(x);")]
    [InlineData("int n = c ? (TryGet(out var x) ? x : 0) : 1; Use(x);")]
    [InlineData("TryGet(out var x); Use(x);")]
    public void MatchesReference(string body)
    {
        var source = Template.Replace("BODY", body);
        var roslyn = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("t",
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)], TcsLibrary.References,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        bool referenceReports = roslyn.GetDiagnostics().Any(d => d.Id == "CS0165");
        var self = Checker.Check([source]);
        bool selfReports = self.Errors.Any(e => e.Contains("CS0165"));
        Assert.True(referenceReports == selfReports,
            $"Roslyn CS0165={referenceReports}, self-host CS0165={selfReports}\n{string.Join("\n", self.Errors)}");
    }
}
