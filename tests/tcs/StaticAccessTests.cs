namespace TinyCs.Tests;

// A const field and an enum member are static, so reading one through a value is CS0176, like any static member.
// When a variable has the same name as its type, the name stands for the type, so `C C; C.X` is a static access
public class StaticAccessTests
{
    private const string Decls = "public class C { public const int X = 7; public static readonly int Y = 7; } public struct S { public int Dummy; public const int X = 7; } public enum E { X = 7 } ";

    [Theory]
    [InlineData("C c = new C(); return c.X;")]
    [InlineData("C c = null; return c.X;")]
    [InlineData("S s = new S(); return s.X;")]
    [InlineData("E e = E.X; return (int)e.X;")]
    [InlineData("C c = new C(); return c.Y;")]
    public void StaticMember_ThroughValue_IsCS0176(string body)
    {
        var result = Checker.Check([Decls + "public class T { public static int Test() { " + body + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0176:"));
    }

    [Theory]
    [InlineData("return C.X + S.X + (int)E.X;")]
    [InlineData("C C = new C(); return C.X + C.Y;")]
    [InlineData("E E = E.X; return (int)E.X;")]
    public void StaticMember_ThroughTypeName_IsAccepted(string body)
    {
        var result = Checker.Check([Decls + "public class T { public static int Test() { " + body + " } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
