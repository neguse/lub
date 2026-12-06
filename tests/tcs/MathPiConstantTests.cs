namespace TinyCs.Tests;

// Math.PI is a constant, as in C# (System.Math.PI is a const double, TinySystem.Math.PI a const float),
// so it is accepted where a constant is required (a const, a case label, a constant pattern, a default parameter value)
public class MathPiConstantTests
{
    [Theory]
    [InlineData("using System;", "(float)Math.PI")]
    [InlineData("using System;", "2 * (float)Math.PI")]
    [InlineData("", "(float)System.Math.PI")]
    [InlineData("using TinySystem;", "Math.PI")]
    [InlineData("", "TinySystem.Math.PI")]
    [InlineData("", "2 * TinySystem.Math.PI")]
    public void MathPi_IsAcceptedAsConstant(string usings, string pi)
    {
        var result = Checker.Check([$$"""
            {{usings}}
            public class T
            {
                const float K = {{pi}};
                static int Case(float x)
                {
                    switch (x)
                    {
                        case {{pi}}: return 1;
                        default: return 0;
                    }
                }
                static int Arm(float x) => x switch { {{pi}} => 1, _ => 0 };
                static bool Is(float x) => x is {{pi}};
                static bool Below(float x) => x is < {{pi}};
                static float Half(float a = {{pi}}) => a / 2;
                public static void Main()
                {
                    const float local = {{pi}};
                }
            }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // System.Math.PI is a double, so it still needs a cast to become a float constant
    [Theory]
    [InlineData("const float K = Math.PI;")]
    [InlineData("static float Half(float a = Math.PI) => a / 2;")]
    [InlineData("static float Get() { float f = Math.PI; return f; }")]
    public void SystemMathPi_WithoutCast_IsCS0266(string member)
    {
        var result = Checker.Check([$$"""
            using System;
            public class T
            {
                {{member}}
                public static void Main() { }
            }
            """]);
        Assert.False(result.Success);
        var error = Assert.Single(result.Errors);
        Assert.Contains("error CS0266:", error);
    }
}
