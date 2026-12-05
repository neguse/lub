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

    private const string ParenTypes = """
        public enum E { A, B }
        public class P { public int X; }
        public class C { public const int K = 3; }
        public class Dog { }
        public class Cat { }
        """;

    // A constant pattern in parentheses is a parenthesized expression, so the operators after `)` continue it,
    // and `(T)x` in a pattern is a cast that starts a constant expression
    [Theory]
    [InlineData("string s = \"ab\"; return s is (\"a\") + \"b\";", "True")]
    [InlineData("string s = \"a\"; return s is (\"a\") + \"b\";", "False")]
    [InlineData("int n = 9; return n is (1 + 2) * 3;", "True")]
    [InlineData("int n = 8; return n is (1) << 3;", "True")]
    [InlineData("int n = 3; return n is (K) + 1;", "True")]
    [InlineData("int n = 6; return n is (C.K) * 2;", "True")]
    [InlineData("int n = 3; return n is (1) + 2 or 5;", "True")]
    [InlineData("int n = 3; return n is not (1) + 1;", "True")]
    [InlineData("int n = 3; return n is (int)3;", "True")]
    [InlineData("int n = 3; return n is ((int)3);", "True")]
    [InlineData("int n = -1; return n is (int)-1;", "True")]
    [InlineData("E e = E.B; return e is (E)1;", "True")]
    [InlineData("P p = new P { X = 3 }; return p is { X: (int)3 };", "True")]
    public void ParenthesizedConstant_ContinuesAsExpression(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { const int K = 2; public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Parentheses around a whole pattern still end it before `or` / `and`, and hold relational, not and type patterns
    [Theory]
    [InlineData("int n = 2; return n is (1) or 2;", "True")]
    [InlineData("int n = 3; return n is (3);", "True")]
    [InlineData("int n = 3; return n is (> 0 and < 5);", "True")]
    [InlineData("int n = 3; return n is >= (int)3;", "True")]
    [InlineData("string s = \"x\"; return s is not (null);", "True")]
    [InlineData("object o = new Dog(); return o is (Dog);", "True")]
    [InlineData("object o = new Dog(); return o is (Cat) or (Dog);", "True")]
    [InlineData("object o = new Dog(); return o is (Cat) and not null;", "False")]
    public void ParenthesizedPattern_EndsAtCloseParen(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ParenthesizedConstant_InCaseLabelAndSwitchArm()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                static string Label(int n)
                {
                    switch (n)
                    {
                        case (int)3: return "cast";
                        case (1 + 2) * 3: return "mul";
                        default: return "other";
                    }
                }

                static string Arm(int n) => n switch
                {
                    (int)3 => "cast",
                    (1 + 2) * 3 => "mul",
                    _ => "other",
                };

                static string Text(string s) => s switch
                {
                    ("a") + "b" => "concat",
                    _ => "other",
                };

                public static string Test() => $"{Label(3)}|{Label(9)}|{Label(1)}|{Arm(3)}|{Arm(9)}|{Arm(1)}|{Text("ab")}|{Text("a")}";
            }
            """, "T.Test()");
        Assert.Equal("cast|mul|other|cast|mul|other|concat|other", result);
    }
}
