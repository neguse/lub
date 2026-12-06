using System.Text.RegularExpressions;

namespace TinyCs.Tests;

// A local's scope is its whole block, so a local of a nested scope clashes with a local of the same name in an enclosing scope
// whichever is declared first (CS0136, reported at the nested one). Scopes that do not contain each other may reuse a name,
// and the names inside a lambda may hide the locals outside it (C# 8).
public partial class LocalScopeTests
{
    private const string Header = """
        using System;
        public static class T
        {
            static int? n = 1;
            static int m = 1;
            static bool Read(out int v) { v = 1; return true; }
            public static void Test()
            {

        """;

    private const int HeaderLines = 8;

    // The errors of the statements as "line:code", the line counted from the first line of the statements
    private static string[] Errors(string statements)
    {
        var result = Checker.Check([Header + statements + "\n    }\n}\n"]);
        return [.. result.Errors.Select(e =>
        {
            var match = Location().Match(e);
            Assert.True(match.Success, e);
            return int.Parse(match.Groups[1].Value) - HeaderLines + ":" + match.Groups[2].Value;
        }).Order()];
    }

    [GeneratedRegex(@"^\((\d+),\d+\): error (\w+):")]
    private static partial Regex Location();

    [Theory]
    [InlineData("{ int x = 1; }\nint x = 2;", "1:CS0136")]
    [InlineData("for (int x = 0; x < 1; x++) { }\nint x = 2;", "1:CS0136")]
    [InlineData("foreach (int x in new int[] { 1 }) { }\nint x = 2;", "1:CS0136")]
    [InlineData("if (m > 0) { int x = 1; }\nint x = 2;", "1:CS0136")]
    [InlineData("while (n is int x) { break; }\nint x = 2;", "1:CS0136")]
    [InlineData("do { } while (n is int x && x < 0);\nint x = 2;", "1:CS0136")]
    [InlineData("switch (m) { case 1: int x = 1; break; }\nint x = 2;", "1:CS0136")]
    [InlineData("switch (n) { case int x: break; }\nint x = 2;", "1:CS0136")]
    [InlineData("int r = n switch { int x => x, _ => 0 };\nint x = 2;", "1:CS0136")]
    [InlineData("{ Read(out var x); }\nint x = 2;", "1:CS0136")]
    [InlineData("{ if (n is int x) { } }\nint x = 2;", "1:CS0136")]
    [InlineData("{ var (x, y) = (1, 2); }\nint x = 3;", "1:CS0136")]
    [InlineData("for (int i = 0; i < 1; i += Read(out var x) ? 1 : 0) { }\nint x = 2;", "1:CS0136")]
    [InlineData("{ int x = 1; }\nif (n is int x) { }", "1:CS0136")]
    [InlineData("Action a = () =>\n{\n{ int x = 1; }\nint x = 2;\n};", "3:CS0136")]
    [InlineData("int x = 1;\n{ int x = 2; }", "2:CS0136")]
    public void NestedLocal_SameNameAsEnclosingLocal_IsCS0136(string statements, string expected)
    {
        Assert.Equal([expected], Errors(statements));
    }

    // The body of a do statement is nested in the scope of the variables of its condition
    [Fact]
    public void DoBodyLocal_SameNameAsConditionVariable_IsCS0136()
    {
        Assert.Equal(["1:CS0136"], Errors("do { int x = 1; }\nwhile (n is int x && x < 0);"));
    }

    // The body of a lambda is nested in the scope of the lambda's own parameters, and so are the variables an expression body declares
    [Theory]
    [InlineData("Func<int, int> f = x => { int x = 1; return x; };")]
    [InlineData("Func<int, int> f = (int x) => { int x = 1; return x; };")]
    [InlineData("Action<int> a = x => { int x = 1; Console.WriteLine(x); };")]
    [InlineData("Func<int, int> f = x => { { int x = 1; } return x; };")]
    [InlineData("Func<int, int> f = x => { int s = 0; foreach (int x in new int[] { 1, 2 }) s += x; return s; };")]
    [InlineData("Func<int, bool> f = x => Read(out int x);")]
    [InlineData("Func<int, bool> f = x => Read(out var y) && n is int x;")]
    [InlineData("Action<int> a = x => Read(out int x);")]
    [InlineData("int x = 0;\nFunc<int, int> f = x => { int x = 1; return x; };", 2)]
    public void LambdaBodyLocal_SameNameAsItsParameter_IsCS0136(string statements, int line = 1)
    {
        Assert.Equal([line + ":CS0136"], Errors(statements));
    }

    [Theory]
    [InlineData("int x = 0;\nFunc<int, int> f = x => x + 1;")]
    [InlineData("int x = 0;\nFunc<int> f = () => { int x = 1; return x; };")]
    [InlineData("int x = 0;\nFunc<bool> f = () => Read(out int x);")]
    [InlineData("Func<int, Func<int, int>> f = x => x => x + 1;")]
    [InlineData("Func<int, Func<int>> f = x => () => { int x = 1; return x; };")]
    [InlineData("Func<int, Func<bool>> f = x => () => Read(out int x);")]
    [InlineData("Func<int, Func<int, int>> f = x => y => { int x = 1; return x + y; };")]
    [InlineData("Func<int, bool> f = x => Read(out int y) && y > x;\nFunc<int, bool> g = x => Read(out int y) && y > x;")]
    public void LambdaNames_SameNameAsLocalOutsideTheLambda_AreAccepted(string statements)
    {
        Assert.Empty(Errors(statements));
    }

    // Each declaration is checked against the nearest enclosing declaration of the name, and is reported once
    [Theory]
    [InlineData("{\n{ int x = 1; }\nint x = 2;\n}\nint x = 3;", "2:CS0136", "3:CS0136")]
    [InlineData("{ int x = 1; }\n{ int x = 2; }\nint x = 3;", "1:CS0136", "2:CS0136")]
    [InlineData("{\nint x = 1;\nint x = 2;\n}\nint x = 3;", "2:CS0136", "3:CS0128")]
    [InlineData("int x = 1;\n{\n{ int x = 2; }\nint x = 3;\n}", "3:CS0136", "4:CS0136")]
    [InlineData("int x = 1;\n{ int x = 2; }\nint x = 3;", "2:CS0136", "3:CS0128")]
    public void NestedLocals_SameName_AreEachReportedOnce(string statements, string first, string second)
    {
        Assert.Equal([first, second], Errors(statements));
    }

    [Theory]
    [InlineData("{ int x = 1; }\n{ int x = 2; }")]
    [InlineData("Func<int, int> f = x => x;\nint x = 2;")]
    [InlineData("Action a = () => { int x = 1; };\nint x = 2;")]
    [InlineData("Func<bool> f = () => n is int x;\nint x = 2;")]
    [InlineData("{ int x = 1; }\nFunc<int, int> f = x => x;")]
    [InlineData("Func<int, int> f = x => { Func<int, int> g = y => y; int y = 1; return x + y; };")]
    [InlineData("for (int i = 0; i < 1; i += Read(out var x) ? x : 0) { int x = 2; }")]
    public void LocalsOfScopesNotContainingEachOther_AreAccepted(string statements)
    {
        Assert.Empty(Errors(statements));
    }

    // The variables of the iterators of a for statement are in a scope that the body is not in
    [Fact]
    public void ForIteratorVariable_SameNameAsBodyLocal_Runs()
    {
        var output = TestHelper.CompileAndRunVmMain("""
            public static class T
            {
                public static bool Read(out int v) { v = 2; return true; }
            }
            """, """
            int s = 0;
            for (int i = 0; i < 6; i += T.Read(out var x) ? x : 1)
            {
                int x = 10;
                s += x + i;
            }
            System.Console.WriteLine(s);
            """);
        Assert.Equal("36", output);
    }
}
