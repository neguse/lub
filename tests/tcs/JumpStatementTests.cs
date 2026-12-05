namespace TinyCs.Tests;

// break jumps to the innermost enclosing loop or switch, and continue to the innermost enclosing loop, of the same function body
public class JumpStatementTests
{
    // With no such statement to jump to, the jump is CS0139, also in unreachable code.
    // A local function body does not see the statements around it, and the expression of a switch and the collection of a foreach are outside the statement
    [Theory]
    [InlineData("static void M() { break; }")]
    [InlineData("static void M() { continue; }")]
    [InlineData("static void M() { if (false) { break; } }")]
    [InlineData("static void M() { for (int i = 0; i < 1; i++) { } break; }")]
    [InlineData("static void M(int x) { switch (x) { case 0: continue; } }")]
    [InlineData("static void M() { System.Action f = () => { break; }; }")]
    [InlineData("static void M(int x) { switch (x) { case 0: System.Action f = () => { continue; }; break; } }")]
    [InlineData("static void M() { for (int i = 0; i < 1; i++) { void L() { break; } } }")]
    [InlineData("static void M(int x) { switch (x) { case 0: void L() { break; } break; } }")]
    [InlineData("static int G(System.Action a) => 0; static void M() { switch (G(() => { break; })) { default: break; } }")]
    [InlineData("static int G(System.Action a) => 0; static void M() { foreach (var v in new int[] { G(() => { break; }) }) { } }")]
    public void Jump_WithNoTarget_IsCS0139(string method)
    {
        var result = Checker.Check(["public class T { " + method + " public static int Test() => 0; }"]);
        Assert.Contains(result.Errors, error => error.Contains("error CS0139:"));
    }

    [Theory]
    [InlineData("break;")]
    [InlineData("System.Console.WriteLine(1);\ncontinue;")]
    public void TopLevelJump_WithNoTarget_IsCS0139(string statements)
    {
        var result = Checker.Check([statements]);
        Assert.Contains(result.Errors, error => error.Contains("error CS0139:"));
    }

    // A jump from a lambda body to a statement around the lambda is CS1632, also from the parts of a loop around its body and from a case guard
    [Theory]
    [InlineData("static void M() { for (int i = 0; i < 1; i++) { System.Action f = () => { break; }; } }")]
    [InlineData("static void M() { while (true) { System.Action f = () => { continue; }; } }")]
    [InlineData("static void M(int x) { switch (x) { case 0: System.Action f = () => { break; }; break; } }")]
    [InlineData("static void M(int x) { for (;;) { System.Action f = () => { switch (x) { case 0: continue; } }; } }")]
    [InlineData("static void M() { foreach (var v in new int[1]) { System.Action f = () => { System.Action g = () => { break; }; }; } }")]
    [InlineData("static void M() { do { System.Action f = () => { if (false) continue; }; } while (false); }")]
    [InlineData("static bool F(System.Action a) => false; static void M() { while (F(() => { break; })) { } }")]
    [InlineData("static int G(System.Action a) => 0; static void M() { for (int i = G(() => { continue; }); i < 1; i += G(() => { break; })) { } }")]
    [InlineData("static bool F(System.Action a) => false; static void M(int x) { switch (x) { case 0 when F(() => { break; }): break; } }")]
    public void Jump_OutOfLambda_IsCS1632(string method)
    {
        var result = Checker.Check(["public class T { " + method + " public static int Test() => 0; }"]);
        Assert.Contains(result.Errors, error => error.Contains("error CS1632:"));
        Assert.DoesNotContain(result.Errors, error => error.Contains("error CS0139:"));
    }

    // A jump to a statement of the same function body, including one inside a lambda nested in a loop or a switch
    [Theory]
    [InlineData("static void M(int x) { for (int i = 0; i < 1; i++) { switch (x) { case 0: continue; } } }")]
    [InlineData("static void M(int x) { switch (x) { case 0: break; default: break; } }")]
    [InlineData("static void M() { foreach (var v in new int[1]) { if (v > 0) continue; break; } }")]
    [InlineData("static void M() { do { break; } while (true); }")]
    [InlineData("static void M() { while (true) { if (false) continue; break; } }")]
    [InlineData("static void M() { for (int i = 0; i < 1; i++) { System.Action f = () => { while (true) { break; } }; } }")]
    [InlineData("static void M(int x) { for (int i = 0; i < 1; i++) { System.Action f = () => { switch (x) { case 0: break; } }; } }")]
    [InlineData("static void M(int x) { switch (x) { case 0: System.Action f = () => { for (int i = 0; i < 2; i++) { continue; } }; break; } }")]
    public void Jump_ToEnclosingStatement_IsAccepted(string method)
    {
        var result = Checker.Check(["public class T { " + method + " public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
