namespace TinyCs.Tests;

// float.MaxValue, MinValue, Epsilon, NaN, PositiveInfinity and NegativeInfinity are constants, as in C#,
// so they are accepted where a constant is required (a const field, a case label, a constant pattern, a relational pattern)
public class FloatConstantMemberTests
{
    [Theory]
    [InlineData("MaxValue")]
    [InlineData("MinValue")]
    [InlineData("Epsilon")]
    [InlineData("NaN")]
    [InlineData("PositiveInfinity")]
    [InlineData("NegativeInfinity")]
    public void FloatConstantMember_IsAcceptedAsConstant(string member)
    {
        var result = Checker.Check([$$"""
            public class T
            {
                const float K = float.{{member}};
                static int Case(float x)
                {
                    switch (x)
                    {
                        case float.{{member}}: return 1;
                        default: return 0;
                    }
                }
                static int Arm(float x) => x switch { float.{{member}} => 1, _ => 0 };
                static bool Is(float x) => x is float.{{member}};
                public static void Main() { }
            }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // NaN is the one that a relational pattern rejects (CS8782; PatternMatchTests)
    [Theory]
    [InlineData("MaxValue")]
    [InlineData("MinValue")]
    [InlineData("Epsilon")]
    [InlineData("PositiveInfinity")]
    [InlineData("NegativeInfinity")]
    public void FloatConstantMember_IsAcceptedAsRelationalBound(string member)
    {
        var result = Checker.Check([$$"""
            public class T
            {
                static bool Below(float x) => x is < float.{{member}};
                static string Arm(float x) => x switch { <= float.{{member}} => "low", _ => "high" };
                public static void Main() { }
            }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
