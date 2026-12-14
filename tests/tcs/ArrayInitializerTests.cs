namespace TinyCs.Tests;

// An array initializer without `new` is the initial value of an array variable, field or auto property. Written anywhere else, it is the C# error Roslyn reports there
public class ArrayInitializerTests
{
    [Theory]
    [InlineData("public static class P { public static int F() { int[] a = { 1, 2 }; int[][] j = { new[] { 3 }, null }; return a[1] + j[0][0]; } }")]
    [InlineData("public class C { public int[] A = { 1 }; public static string[] S = { \"a\", null }; public float[] P { get; } = { 1f }; }")]
    [InlineData("public static class P { public static int F() { int[] a = { }; return a.Length; } }")]
    [InlineData("public static class P { public static int F() { var a = { 1 }; return 0; } }")]
    [InlineData("public static class P { public static int F() { int x = { 1 }; return x; } }")]
    [InlineData("public static class P { public static int F() { int[][] j = { { 1 } }; return 0; } }")]
    [InlineData("public static class P { public static int F() { object o = { 1 }; return 0; } }")]
    [InlineData("public class C { public int P { get; } = { 1 }; }")]
    [InlineData("public static class P { public static int F() { int[] a = { 1, \"s\" }; return 0; } }")]
    public void ArrayInitializer_IsAcceptedAndRejectedLikeRoslyn(string source)
    {
        Assert.Equal(InterfaceTests.RoslynErrorLines(source), InterfaceTests.TcsErrorLines(source));
    }
}
