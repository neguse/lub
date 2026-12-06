namespace TinyCs.Tests;

public class LiteralTests
{
    // T74: Hex literals
    [Fact]
    public void HexLiteral_0xFF()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 0xFF;
            }
            """, "T.Test()");
        Assert.Equal("255", result);
    }

    [Fact]
    public void HexLiteral_0x1A()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 0x1A;
            }
            """, "T.Test()");
        Assert.Equal("26", result);
    }

    // T75: Digit separators
    [Fact]
    public void DigitSeparator_Int()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 1_000_000;
            }
            """, "T.Test()");
        Assert.Equal("1000000", result);
    }

    [Fact]
    public void DigitSeparator_Hex()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 0xFF_FF;
            }
            """, "T.Test()");
        Assert.Equal("65535", result);
    }

    // A digit separator `_` goes only between two digits, or right after the 0x / 0b prefix and before a digit
    [Theory]
    [InlineData("1_")]
    [InlineData("0_x1")]
    [InlineData("0x1_")]
    [InlineData("0b1_")]
    [InlineData("1_f")]
    [InlineData("1f_")]
    [InlineData("1e_2f")]
    [InlineData("1_.25f")]
    [InlineData("1_u")]
    public void NumericLiteral_WithSeparatorOutOfPlace_IsCS1013(string literal)
    {
        var result = Checker.Check(["public class Program { public static void Main() { System.Console.WriteLine(" + literal + "); } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1013:"));
    }

    [Theory]
    [InlineData("1__2")]
    [InlineData("0x_1")]
    [InlineData("0b_1")]
    [InlineData("1e1_2f")]
    [InlineData("1_0.2_5f")]
    [InlineData("0xF_Fu")]
    public void NumericLiteral_WithSeparatorBetweenDigits_IsAccepted(string literal)
    {
        var result = Checker.Check(["public class Program { public static void Main() { System.Console.WriteLine(" + literal + "); } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // T76: Character literals
    [Fact]
    public void CharLiteral_Basic()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    char c = 'A';
                    return c.ToString();
                }
            }
            """, "T.Test()");
        Assert.Equal("A", result);
    }

    // T77: Verbatim string literals
    [Fact]
    public void VerbatimString_Backslash()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test() => @"C:\Users\test";
            }
            """, "T.Test()");
        Assert.Equal(@"C:\Users\test", result);
    }

    // T78: Raw string literals
    [Fact]
    public void RawString_Simple()
    {
        var result = TestHelper.CompileAndRunVm(""""
            public class T
            {
                public static string Test() => """hello world""";
            }
            """", "T.Test()");
        Assert.Equal("hello world", result);
    }

    // A float literal too large for float is CS0594, with or without a minus in front and as a const or field initializer.
    // One too small to tell from zero is 0, as in C#
    [Theory]
    [InlineData("float x = 1e39f;")]
    [InlineData("float x = -1e39f;")]
    [InlineData("const float x = 3.4028236e38f;")]
    public void FloatLiteral_OutOfRange_IsCS0594(string statement)
    {
        var result = Checker.Check(["public class T { public static float Test() { " + statement + " return x; } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0594:"));
    }

    [Fact]
    public void FloatLiteral_OutOfRange_AsFieldInitializer_IsCS0594()
    {
        var result = Checker.Check(["public class T { static float x = 1e39f; public static float Test() => x; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0594:"));
    }

    [Theory]
    [InlineData("3.4028235e38f", "3.4028235E+38")]
    [InlineData("1e-100f", "0")]
    public void FloatLiteral_InRangeOrUnderflow_IsAccepted(string literal, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public static class T { public static string Test() => (" + literal + ").ToString(); }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // T79: Binary literals
    [Fact]
    public void BinaryLiteral_0b1010()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 0b1010;
            }
            """, "T.Test()");
        Assert.Equal("10", result);
    }

    [Fact]
    public void BinaryLiteral_WithSeparator()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test() => 0b1111_0000;
            }
            """, "T.Test()");
        Assert.Equal("240", result);
    }

    // T80: default / default(T)
    [Fact]
    public void Default_Int()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test()
                {
                    int x = default;
                    return x;
                }
            }
            """, "T.Test()");
        Assert.Equal("0", result);
    }

    [Fact]
    public void Default_Bool()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    bool b = default;
                    return b;
                }
            }
            """, "T.Test()");
        Assert.Equal("False", result);
    }

    [Fact]
    public void DefaultT_String()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    string s = default(string);
                    return s == null ? "nil" : s;
                }
            }
            """, "T.Test()");
        Assert.Equal("nil", result);
    }

    // The default literal in == / != takes the type of the other operand, with or without parentheses around it
    [Theory]
    [InlineData("int", "0", "x == default", "True")]
    [InlineData("int", "0", "x == (default)", "True")]
    [InlineData("int", "0", "(default) == x", "True")]
    [InlineData("int", "0", "x == ((default))", "True")]
    [InlineData("int", "0", "x != (default)", "False")]
    [InlineData("float", "1f", "(default) == x", "False")]
    [InlineData("bool", "true", "x != (default)", "True")]
    [InlineData("int?", "null", "x == (default)", "True")]
    [InlineData("string", "\"a\"", "x == (default)", "False")]
    [InlineData("C", "null", "(default) == x", "True")]
    [InlineData("E", "E.B", "x == (default)", "False")]
    public void Default_InEquality_TakesOtherOperandType(string type, string value, string expr, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class C { } public enum E { A, B } public class T { public static bool Test() { " + type + " x = " + value + "; return " + expr + "; } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Two default literals give each other no type (C# reports CS8315), and the parentheses do not change that
    [Theory]
    [InlineData("default == default")]
    [InlineData("(default) == (default)")]
    public void Default_InEqualityWithDefault_IsRejected(string expr)
    {
        var result = Checker.Check(["public class Program { public static void Main() { System.Console.WriteLine(" + expr + "); } }"]);
        Assert.False(result.Success);
    }

    // A default literal arm of a conditional takes the type of the other arm (the natural type of the conditional), and only the result converts to the target type, with or without parentheses around the literal
    [Theory]
    [InlineData("object o = b ? default : 1; return o == null;", "False")]
    [InlineData("object o = b ? (default) : 1; return o == null;", "False")]
    [InlineData("object o = b ? ((default)) : 1; return o == null;", "False")]
    [InlineData("object o = b ? 1 : default; return o == null;", "False")]
    [InlineData("object o = !b ? 1 : (default); return o == null;", "False")]
    [InlineData("object o = b ? default : 1; return (int)o == 0;", "True")]
    [InlineData("int? n = b ? default : 1; return n == null;", "False")]
    [InlineData("int? n = b ? (default) : 1; return n == null;", "False")]
    [InlineData("int? n = b ? (default) : 1; return n == 0;", "True")]
    [InlineData("float f = b ? (default) : 1; return f == 0;", "True")]
    [InlineData("object o = b ? default : \"s\"; return o == null;", "True")]
    [InlineData("object o = b ? (default) : \"s\"; return o == null;", "True")]
    [InlineData("return G(b) == null;", "False")]
    [InlineData("object o = b ? default(int) : 1; return o == null;", "False")]
    [InlineData("int x = b ? default : 1; return x == 0;", "True")]
    [InlineData("var x = b ? (default) : 1; return x == 0;", "True")]
    [InlineData("object o = b ? null : 1; return o == null;", "True")]
    [InlineData("int? n = b ? null : 1; return n == null;", "True")]
    [InlineData("int? n = b ? default : null; return n == null;", "True")]
    [InlineData("int x = b ? default : default; return x == 0;", "True")]
    [InlineData("return IsNull(b ? (default) : 1);", "False")]
    public void Default_InConditionalArm_TakesOtherArmType(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class T { static object G(bool b) => b ? (default) : 1; static bool IsNull(object o) { return o == null; } public static bool Test() { bool b = true; " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Parentheses around a target-typed argument leave it the same argument, however many there are
    [Theory]
    [InlineData("F(default)", "1")]
    [InlineData("F((default))", "1")]
    [InlineData("F(((default)))", "1")]
    [InlineData("F((((default))))", "1")]
    [InlineData("G((null))", "True")]
    [InlineData("G(((null)))", "True")]
    [InlineData("H((new()))", "5")]
    [InlineData("H(((new())))", "5")]
    [InlineData("new D(((default))).V", "1")]
    [InlineData("P(((null)))", "string")]
    public void TargetTypedArgument_InParentheses_IsTheSameArgument(string expr, string expected)
    {
        var result = TestHelper.CompileAndRunVm("""
            public class C { public int V = 5; }
            public class D { public int V; public D(int v) { V = v + 1; } }
            public class T
            {
                static int F(int x) => x + 1;
                static bool G(string s) => s == null;
                static int H(C c) => c.V;
                static string P(int x) => "int";
                static string P(string s) => "string";
                public static object Test() => EXPR;
            }
            """.Replace("EXPR", expr), "T.Test()");
        Assert.Equal(expected, result);
    }

    // Parentheses do not make a target-typed argument fit a parameter it does not fit without them
    [Theory]
    [InlineData("F(null)")]
    [InlineData("F(((null)))")]
    [InlineData("F(((new())))")]
    public void TargetTypedArgument_InParentheses_StillNeedsAFittingParameter(string expr)
    {
        var result = Checker.Check(["public class Program { static int F(int x) => x + 1; public static void Main() { System.Console.WriteLine(" + expr + "); } }"]);
        Assert.False(result.Success);
    }

    // An integer literal takes at most one U and one L suffix; a repeated suffix letter is not part of the number
    [Theory]
    [InlineData("1uu")]
    [InlineData("1UU")]
    [InlineData("1uU")]
    [InlineData("1uuu")]
    [InlineData("0xffuu")]
    [InlineData("0b1uu")]
    public void IntegerLiteral_WithRepeatedSuffix_IsRejected(string literal)
    {
        var result = Checker.Check(["public class Program { public static void Main() { System.Console.WriteLine(" + literal + "); } }"]);
        Assert.False(result.Success);
    }

    [Theory]
    [InlineData("1u")]
    [InlineData("1U")]
    [InlineData("0xffU")]
    [InlineData("0b1u")]
    public void IntegerLiteral_WithOneUnsignedSuffix_IsAccepted(string literal)
    {
        var result = Checker.Check(["public class Program { public static void Main() { System.Console.WriteLine(" + literal + "); } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // A `\` as the last byte of the file escapes nothing: the literal ends at the end of the file, unclosed, and what follows is reported there.
    // In a string or char literal the lone `\` is CS1009, as in C#
    [Theory]
    [InlineData("string S = \"\\")]
    [InlineData("char C = '\\")]
    public void Literal_EndingFileWithBackslash_IsUnclosed(string member)
    {
        var source = "public class P { public static " + member;
        var result = Checker.Check([source], ["A.cs"]);
        int literal = source.Length - 1;
        Assert.Contains(result.Errors, e => e.StartsWith("A.cs(1," + literal + "): error CS1010", StringComparison.Ordinal));
        Assert.Contains(result.Errors, e => e.StartsWith("A.cs(1," + (literal + 1) + "): error CS1009", StringComparison.Ordinal));
        Assert.Contains(result.Errors, e => e.StartsWith("A.cs(1," + (literal + 2) + "): error CS1003", StringComparison.Ordinal));
    }

    // In an interpolated string C# reports only the unclosed literal (or the unclosed hole), not the lone `\`
    [Theory]
    [InlineData("$\"\\", "CS1010")]
    [InlineData("$\"a\\", "CS1010")]
    [InlineData("$\"{1:\\", "CS8076")]
    public void InterpolatedString_EndingFileWithBackslash_IsUnclosed(string literal, string code)
    {
        var source = "public class P { public static string S = " + literal;
        var result = Checker.Check([source], ["A.cs"]);
        Assert.Contains(result.Errors, e => e.Contains("error " + code, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Errors, e => e.Contains("error CS1009", StringComparison.Ordinal));
        Assert.Contains(result.Errors, e => e.StartsWith("A.cs(1," + (source.Length + 1) + "): error CS1003", StringComparison.Ordinal));
    }

    // An escape that ends a literal or its text is still read whole
    [Fact]
    public void Literal_EndingWithEscape_IsAccepted()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test() => "a\\" + '\\' + $"b\\" + $"{1}\\";
            }
            """, "T.Test()");
        Assert.Equal("""a\\b\1\""", result);
    }
}
