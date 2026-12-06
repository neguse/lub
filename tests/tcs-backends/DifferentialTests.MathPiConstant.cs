namespace TinyCs.Backends.Tests;

// (float)Math.PI is a constant with the .NET value.
// It folds in const expressions and matches in case labels, constant patterns and relational patterns, and is a default parameter value
public class MathPiConstantDifferentialTests
{
    [CFact]
    public void MathPiConstant_MatchesDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            public static class P
            {
                const float Pi = (float)Math.PI;
                const float TwoPi = 2 * (float)Math.PI;
                const bool IsPi = Pi == (float)Math.PI;

                static string Stat(float x)
                {
                    switch (x)
                    {
                        case (float)Math.PI: return "pi";
                        default: return "other";
                    }
                }

                static string Arm(float x) => x switch
                {
                    (float)Math.PI => "pi",
                    < (float)Math.PI => "below",
                    _ => "above",
                };

                static float Half(float a = (float)Math.PI) => a / 2;

                public static void Main()
                {
                    const float local = (float)Math.PI / 4;
                    Console.WriteLine(Pi + " " + TwoPi + " " + IsPi + " " + local + " " + Half() + " " + Half(1f));
                    float[] xs = new float[] { 3.1415927f, 3.1415925f, 3.141593f, 0f };
                    foreach (var x in xs)
                    {
                        Console.WriteLine(Stat(x) + " " + Arm(x) + " " + (x is (float)Math.PI) + " " + (x is not (float)Math.PI));
                    }
                }
            }
            """, "P");
        Assert.Equal("""
            3.1415927 6.2831855 True 0.7853982 1.5707964 0.5
            pi pi True False
            other below False True
            other above False True
            other below False True
            """.ReplaceLineEndings("\n"), output);
    }
}
