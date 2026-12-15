namespace TinyCs.Tests;

// Overload resolution chooses a candidate only when it is better than every other applicable one. When none is, the call or the operator is reported
// (CS0121, CS0034) and its value is an error type: nothing chosen goes on to report about its parameters or its result, as Roslyn reports it
public class OverloadUniquenessTests
{
    [Theory]
    // Each candidate is better for one argument: the result of either would not convert to string
    [InlineData("public static class P { static int F(int a, float b) => 1; static bool F(float a, int b) => true; public static string G() { string s = F(1, 1); return s; } }")]
    // Each operand type declares the operator: the result of either would not convert to int
    [InlineData("public struct A { public static A operator +(A x, B y) => x; } public struct B { public static B operator +(A x, B y) => y; } public static class P { public static int G(A a, B b) { int n = a + b; return n; } }")]
    // The same for a compound assignment
    [InlineData("public struct A { public static A operator +(A x, B y) => x; } public struct B { public static A operator +(A x, B y) => x; } public static class P { public static A G(A a, B b) { a += b; return a; } }")]
    // One candidate is better than every other: it is chosen
    [InlineData("public static class P { static int F(int a, int b) => 1; static int F(float a, int b) => 2; static int F(int a, float b) => 3; public static int G() => F(1, 1); }")]
    public void OverloadResolution_ChoosesOnlyAUniqueBest_AsRoslynDoes(string source)
    {
        Assert.Equal(InterfaceTests.RoslynErrorLines(source), InterfaceTests.TcsErrorLines(source));
    }
}
