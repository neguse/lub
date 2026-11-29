namespace TinyCs.Backends.Tests;

// An expression-bodied constructor (`C(int x) => X = x;`) runs its body as an expression in statement position (class and struct)
public class ExpressionBodiedConstructorDifferentialTests
{
    [CFact]
    public void ExpressionBodiedConstructor_MatchDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            public class C
            {
                public int X;
                public static int Made;
                public C(int x) => X = x;
                public C(string s) => Count(s);
                void Count(string s) { X = s == "abc" ? 3 : 0; Made++; }
            }
            public struct V
            {
                public int X;
                public V(int x) => X = x * 2;
            }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(new C(7).X + " " + new C("abc").X + " " + C.Made + " " + new V(4).X);
                }
            }
            """, "P");
        Assert.Equal("7 3 1 8", output);
    }
}
