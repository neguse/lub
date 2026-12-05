namespace TinyCs.Tests;

public class PatternMatchTests
{
    // T71: Declaration pattern (is Type name)
    [Fact]
    public void DeclarationPattern_InIf()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Animal { public int Legs = 4; }
            public class Dog { public int Legs = 4; }
            public class T
            {
                public static int Test()
                {
                    object a = new Dog();
                    if (a is Dog d)
                    {
                        return d.Legs;
                    }
                    return 0;
                }
            }
            """, "T.Test()");
        Assert.Equal("4", result);
    }

    [Fact]
    public void DeclarationPattern_NoMatch()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Animal { }
            public class Dog { }
            public class Cat { }
            public class T
            {
                public static int Test()
                {
                    object a = new Cat();
                    if (a is Dog d)
                    {
                        return 1;
                    }
                    return 0;
                }
            }
            """, "T.Test()");
        Assert.Equal("0", result);
    }

    // T72: Relational pattern (is > 0)
    [Fact]
    public void RelationalPattern_GreaterThan()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int x = 5;
                    return x is > 0;
                }
            }
            """, "T.Test()");
        Assert.Equal("True", result);
    }

    [Fact]
    public void RelationalPattern_LessThanOrEqual()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int x = 10;
                    return x is <= 10;
                }
            }
            """, "T.Test()");
        Assert.Equal("True", result);
    }

    // NaN compares false with every value, so a relational pattern with a NaN bound is CS8782, also under not and in a switch
    [Theory]
    [InlineData("return n is > Nan;")]
    [InlineData("return n is >= Nan;")]
    [InlineData("return n is < Nan;")]
    [InlineData("return n is <= Nan;")]
    [InlineData("return n is not > Nan;")]
    [InlineData("return n switch { > Nan => true, _ => false };")]
    [InlineData("switch (n) { case > Nan: return true; default: return false; }")]
    [InlineData("return n is < float.NaN;")]
    public void RelationalPattern_NaNBound_IsCS8782(string body)
    {
        var result = Checker.Check(["public class T { public static bool Test() { const float Nan = 0f / 0f; float n = 2f; " + body + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS8782:"));
    }

    // A constant pattern of NaN and an ordinary comparison with NaN stay valid
    [Theory]
    [InlineData("return n is Nan;", "False")]
    [InlineData("return n > Nan;", "False")]
    [InlineData("return n is > 1f;", "True")]
    public void NaN_InConstantPatternOrComparison_IsAccepted(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class T { public static bool Test() { const float Nan = 0f / 0f; float n = 2f; " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // T73: and/or pattern
    [Fact]
    public void AndPattern_Range()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int x = 50;
                    return x is > 0 and < 100;
                }
            }
            """, "T.Test()");
        Assert.Equal("True", result);
    }

    [Fact]
    public void OrPattern_Values()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int x = 2;
                    return x is 1 or 2 or 3;
                }
            }
            """, "T.Test()");
        Assert.Equal("True", result);
    }

    [Fact]
    public void OrPattern_NoMatch()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int x = 5;
                    return x is 1 or 2 or 3;
                }
            }
            """, "T.Test()");
        Assert.Equal("False", result);
    }
}
