namespace TinyCs.Backends.Tests;

// float.MaxValue, MinValue, Epsilon, NaN, PositiveInfinity and NegativeInfinity are constants with the .NET values.
// They fold in const expressions and match in case labels, constant patterns (NaN matches NaN) and relational patterns
public class FloatConstantMembersDifferentialTests
{
    [CFact]
    public void FloatConstantMembers_MatchDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            public static class P
            {
                const float Max = float.MaxValue;
                const float Min = float.MinValue;
                const float Eps = float.Epsilon;
                const float Nan = float.NaN;
                const float Pos = float.PositiveInfinity;
                const float Neg = float.NegativeInfinity;
                const float Twice = float.MaxValue * 2;
                const float Half = float.Epsilon / 2;
                const bool NanEq = float.NaN == float.NaN;
                const bool MinIsNegMax = float.MinValue == -float.MaxValue;
                const float Sum = float.PositiveInfinity + float.NegativeInfinity;

                static string Stat(float x)
                {
                    switch (x)
                    {
                        case float.NaN: return "nan";
                        case float.MaxValue: return "max";
                        case float.MinValue: return "min";
                        case float.Epsilon: return "eps";
                        case float.PositiveInfinity: return "pos";
                        case float.NegativeInfinity: return "neg";
                        default: return "other";
                    }
                }

                static string Arm(float x) => x switch
                {
                    float.NaN => "nan",
                    float.MaxValue => "max",
                    float.MinValue => "min",
                    float.Epsilon => "eps",
                    float.PositiveInfinity => "pos",
                    float.NegativeInfinity => "neg",
                    _ => "other",
                };

                static string Rel(float x) => x switch
                {
                    < float.MinValue => "below",
                    <= float.Epsilon => "low",
                    < float.MaxValue => "mid",
                    < float.PositiveInfinity => "max",
                    _ => "inf-or-nan",
                };

                public static void Main()
                {
                    Console.WriteLine(Max + " " + Min + " " + Eps + " " + Nan + " " + Pos + " " + Neg);
                    Console.WriteLine(Twice + " " + Half + " " + NanEq + " " + MinIsNegMax + " " + Sum);
                    float[] xs = new float[] { float.NaN, float.MaxValue, float.MinValue, float.Epsilon, float.PositiveInfinity, float.NegativeInfinity, 1f, 0f };
                    foreach (var x in xs)
                    {
                        Console.WriteLine(Stat(x) + " " + Arm(x) + " " + Rel(x) + " " + (x is float.NaN) + " " + (x is not float.NaN) + " " + (x is > float.MinValue and < float.MaxValue));
                    }
                }
            }
            """, "P");
        Assert.Equal("""
            3.4028235E+38 -3.4028235E+38 1E-45 NaN Infinity -Infinity
            Infinity 0 False True NaN
            nan nan inf-or-nan True False False
            max max max False True False
            min min low False True False
            eps eps low False True True
            pos pos inf-or-nan False True False
            neg neg below False True False
            other other mid False True True
            other other low False True True
            """.ReplaceLineEndings("\n"), output);
    }
}
