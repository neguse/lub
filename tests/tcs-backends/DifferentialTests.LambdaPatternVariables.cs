namespace TinyCs.Backends.Tests;

// A variable that an `is` pattern or an `out var` declares in the body of an expression-bodied lambda is a local of the lambda,
// as it is in a statement-bodied lambda. The expected value is the stdout of the same program run on CoreCLR
public class LambdaPatternVariablesDifferentialTests
{
    [CTheory]
    [InlineData("Func<object, int> f = x => x is Rect r ? r.H : 0; Console.WriteLine(f(new Rect { H = 5 }) + \" \" + f(null));", "5 0")]
    [InlineData("Func<object, bool> f = x => x is Rect r && r.H > 3; Console.WriteLine(f(new Rect { H = 5 }) + \" \" + f(new Rect()) + \" \" + f(null));", "True False False")]
    [InlineData("Action<object> f = x => Sum += x is Rect r ? r.H : 1; f(new Rect { H = 5 }); f(null); Console.WriteLine(Sum);", "6")]
    [InlineData("Func<S?, int> f = x => x is S s ? s.H : 0; Console.WriteLine(f(new S { H = 7 }) + \" \" + f(null));", "7 0")]
    [InlineData("Func<int?, int> f = x => x is int n ? n : -1; Console.WriteLine(f(4) + \" \" + f(null));", "4 -1")]
    [InlineData("Func<string, int> f = t => int.TryParse(t, out var n) ? n : -1; Console.WriteLine(f(\"12\") + \" \" + f(\"x\"));", "12 -1")]
    public void VariableDeclaredInAnExpressionBody(string statements, string expected)
    {
        var output = Backends.AssertParity("""
            using System;
            public class Rect { public int W; public int H; }
            public struct S { public int H; }
            public static class P
            {
                static int Sum;
                public static void Main()
                {
                    STATEMENTS
                }
            }
            """.Replace("STATEMENTS", statements), "P");
        Assert.Equal(expected, output);
    }

    // Each call of the lambda has its own variable, also when another lambda captures it
    [CFact]
    public void VariableIsPerCallAndCanBeCaptured()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class Rect { public int H; }
            public static class P
            {
                public static void Main()
                {
                    var later = new List<Func<int>>();
                    Func<object, bool> keep = x => x is Rect r && Add(later, () => r.H);
                    keep(new Rect { H = 1 });
                    keep(new Rect { H = 2 });
                    Console.WriteLine(later[0]() + " " + later[1]());
                }
                static bool Add(List<Func<int>> list, Func<int> f) { list.Add(f); return true; }
            }
            """, "P");
        Assert.Equal("1 2", output);
    }
}
