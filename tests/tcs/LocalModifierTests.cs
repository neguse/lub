namespace TinyCs.Tests;

// C# has no static local variable: static and async belong to local functions only, so a local variable written with them is CS0106
public class LocalModifierTests
{
    [Theory]
    [InlineData("static int x = 7; return x;")]
    [InlineData("static int x = 7, y = 8; return x + y;")]
    [InlineData("static System.Func<int> f = () => 7; return f();")]
    [InlineData("static static int x = 7; return x;")]
    [InlineData("async int x = 7; return x;")]
    public void LocalVariable_WithStatic_IsCS0106(string body)
    {
        var result = Checker.Check(["public class T { public static int Test() { " + body + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0106:"));
    }

    [Theory]
    [InlineData("int x = 7; return x;", "7")]
    [InlineData("const int x = 7; return x;", "7")]
    public void LocalVariable_WithoutModifier_IsAccepted(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public static class T { public static int Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }
}
