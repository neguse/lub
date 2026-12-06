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

    // C# has no constant of a nullable value type other than null, so a value cast to one is not a constant pattern
    [Theory]
    [InlineData("return o is (int?)5;")]
    [InlineData("return o is ((int?)5);")]
    [InlineData("return o is not (int?)5;")]
    [InlineData("switch (o) { case (int?)5: return true; } return false;")]
    [InlineData("return o switch { (int?)5 => true, _ => false };")]
    [InlineData("return o is (float?)5f;")]
    [InlineData("return o is (bool?)true;")]
    [InlineData("return o is (E?)E.B;")]
    [InlineData("int x = 5; return o is (int?)x;")]
    public void NullableCastOfValue_OnObjectInput_IsCS0150(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { object o = new Dog(); " + body + " } }"]);
        Assert.False(result.Success);
        var error = Assert.Single(result.Errors);
        Assert.Contains("error CS0150:", error);
    }

    // null cast to a nullable value type is the null constant, so on an object input it matches null only
    [Theory]
    [InlineData("object o = new Dog(); return o is (int?)null;", "False")]
    [InlineData("object o = null; return o is (int?)null;", "True")]
    [InlineData("object o = new Dog(); return o is not (int?)null;", "True")]
    [InlineData("object o = null; return o is ((int?)(null));", "True")]
    [InlineData("object o = null; return o is (E?)null;", "True")]
    [InlineData("object o = null; return o is (float?)null or (bool?)null;", "True")]
    [InlineData("object o = null; switch (o) { case (int?)null: return true; } return false;", "True")]
    [InlineData("object o = new Dog(); return o switch { (int?)null => true, _ => false };", "False")]
    [InlineData("object o = new Dog(); return o is (string)null;", "False")]
    [InlineData("object o = null; return o is (object)null;", "True")]
    public void NullCastToNullable_OnObjectInput_MatchesNull(string body, string expected)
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

    // In a case label, parentheses and a property pattern the constant is a whole constant expression,
    // so the relational operators and the ones that bind looser belong to it
    [Theory]
    [InlineData("bool", "true", "1 == 1")]
    [InlineData("bool", "true", "1 != 2")]
    [InlineData("bool", "true", "1 < 2")]
    [InlineData("bool", "true", "true && true")]
    [InlineData("bool", "true", "false || true")]
    [InlineData("bool", "true", "false ? false : true")]
    [InlineData("bool", "true", "KB && true")]
    [InlineData("bool", "true", "(false) || true")]
    [InlineData("bool", "true", "(true) ? true : false")]
    [InlineData("int", "3", "7 & 3")]
    [InlineData("int", "3", "1 ^ 2")]
    [InlineData("int", "3", "1 | 2")]
    [InlineData("int", "3", "KI | 2")]
    [InlineData("int", "3", "(1) | 2")]
    public void Constant_WithLooseOperators_InCaseLabelParenthesesAndProperty(string type, string value, string constant)
    {
        var result = TestHelper.CompileAndRunVm($$"""
            public class Box { public {{type}} P; }
            public class T
            {
                const bool KB = true;
                const int KI = 1;

                static string Label({{type}} v)
                {
                    switch (v)
                    {
                        case {{constant}}: return "yes";
                        default: return "no";
                    }
                }

                static string ParenLabel({{type}} v)
                {
                    switch (v)
                    {
                        case ({{constant}}): return "yes";
                        default: return "no";
                    }
                }

                static string NotLabel({{type}} v)
                {
                    switch (v)
                    {
                        case not {{constant}}: return "no";
                        default: return "yes";
                    }
                }

                public static string Test()
                {
                    {{type}} v = {{value}};
                    var box = new Box { P = v };
                    bool paren = v is ({{constant}});
                    bool property = box is { P: {{constant}} };
                    return $"{Label(v)}|{ParenLabel(v)}|{NotLabel(v)}|{paren}|{property}";
                }
            }
            """, "T.Test()");
        Assert.Equal("yes|yes|yes|True|True", result);
    }

    // A switch expression arm reads the same constant, without the conditional operator
    [Theory]
    [InlineData("bool", "true", "1 == 1")]
    [InlineData("bool", "true", "1 != 2")]
    [InlineData("bool", "true", "1 < 2")]
    [InlineData("bool", "true", "true && true")]
    [InlineData("bool", "true", "false || true")]
    [InlineData("bool", "true", "KB && true")]
    [InlineData("int", "3", "7 & 3")]
    [InlineData("int", "3", "1 ^ 2")]
    [InlineData("int", "3", "1 | 2")]
    [InlineData("int", "3", "(1) | 2")]
    public void Constant_WithLooseOperators_InSwitchArm(string type, string value, string constant)
    {
        var result = TestHelper.CompileAndRunVm($$"""
            public class T
            {
                const bool KB = true;

                public static string Test()
                {
                    {{type}} v = {{value}};
                    return v switch
                    {
                        {{constant}} => "yes",
                        _ => "no",
                    };
                }
            }
            """, "T.Test()");
        Assert.Equal("yes", result);
    }

    [Fact]
    public void ConditionalConstant_InSwitchArm_IsSyntaxError()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static string Test(bool v) => v switch
                {
                    false ? false : true => "yes",
                    _ => "no",
                };
            }
            """]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1003:") && error.Contains("'=>' expected"));
    }

    // After `is` without parentheses the pattern ends before a relational or looser operator
    [Theory]
    [InlineData("bool v = false; return v is false && false;", "False")]
    [InlineData("bool v = false; return v is true || true;", "True")]
    [InlineData("bool v = false; return v is true == false;", "True")]
    [InlineData("bool v = false; return v is (true) || true;", "True")]
    [InlineData("bool v = false; return v is not false || true;", "True")]
    [InlineData("bool v = false; return v is true ? false : true;", "True")]
    [InlineData("object o = new Dog(); bool f = false; return o is Dog && f;", "False")]
    [InlineData("object o = new Dog(); bool f = true; return o is Cat || f;", "True")]
    public void Constant_AfterIs_EndsBeforeRelationalOperator(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // C# reads a cast to the nullable input's own type as a conversion to its underlying type, so (int?)5 on an int? input matches like 5
    [Theory]
    [InlineData("int? n = 5; return n is (int?)5;", "True")]
    [InlineData("int? n = 6; return n is (int?)5;", "False")]
    [InlineData("int? n = null; return n is (int?)5;", "False")]
    [InlineData("int? n = 5; return n is ((int?)5) && n is (int?)(5);", "True")]
    [InlineData("int? n = 5; return n is not (int?)5;", "False")]
    [InlineData("int? n = 5; return n is (int?)4 or (int?)5;", "True")]
    [InlineData("int? n = 5; switch (n) { case (int?)5: return true; } return false;", "True")]
    [InlineData("int? n = 6; switch (n) { case (int?)5: return true; } return false;", "False")]
    [InlineData("int? n = 5; return n switch { (int?)5 => true, _ => false };", "True")]
    [InlineData("int? n = 5; return n is (int?)C.K;", "False")]
    [InlineData("int? n = 3; return n is (int?)C.K;", "True")]
    [InlineData("int? n = 5; return n is (int?)(2 + 3);", "True")]
    [InlineData("int? n = 5; return n is (int?)(int)5;", "True")]
    [InlineData("int? n = 1; return n is (int?)E.B;", "True")]
    [InlineData("int? n = 97; return n is (int?)'a';", "True")]
    [InlineData("E? e = E.B; return e is (E?)E.B;", "True")]
    [InlineData("E? e = E.A; return e is (E?)E.B;", "False")]
    [InlineData("E? e = E.B; return e is (E?)1;", "True")]
    [InlineData("bool? b = true; return b is (bool?)true;", "True")]
    [InlineData("float? f = 5f; return f is (float?)5;", "True")]
    public void CastToNullableInputType_MatchesUnderlyingConstant(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // The bound of a relational pattern is read the same way
    [Theory]
    [InlineData("int? n = 5; return n is > (int?)4;")]
    [InlineData("int? n = 5; return n is >= (int?)5 and < 6;")]
    [InlineData("int? n = 5; return n is < ((int?)C.K) or > (int?)(4);")]
    [InlineData("E? e = E.B; return e is >= (E?)E.A;")]
    [InlineData("float? f = 5f; return f is <= (float?)5;")]
    public void CastToNullableInputType_AsRelationalBound_IsAccepted(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // A null constant cast to the nullable input's own type stays null, and matches an input with no value
    [Theory]
    [InlineData("int? n = 5; return n is (int?)null;", "False")]
    [InlineData("int? n = null; return n is (int?)null;", "True")]
    [InlineData("int? n = null; return n is ((int?)null);", "True")]
    [InlineData("int? n = null; return n is (int?)(int?)null;", "True")]
    [InlineData("int? n = 5; return n is not (int?)null;", "True")]
    [InlineData("int? n = null; switch (n) { case (int?)null: return true; } return false;", "True")]
    [InlineData("int? n = 5; return n switch { (int?)null => true, _ => false };", "False")]
    [InlineData("E? e = null; return e is (E?)null;", "True")]
    public void NullCastToNullableInputType_MatchesNoValue(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Only one cast is read as a conversion to the underlying type, and what it converts must be a constant
    [Theory]
    [InlineData("int? n = 5; return n is (int?)(int?)5;")]
    [InlineData("int? n = 5; int x = 5; return n is (int?)x;")]
    [InlineData("int? n = 5; return n is (int?)5 + 0;")]
    [InlineData("int? n = 5; return n is > (int?)(int?)4;")]
    [InlineData("int? n = 5; int x = 4; return n is > (int?)x;")]
    [InlineData("int? n = 5; switch (n) { case (int?)(int?)5: return true; } return false;")]
    public void CastToNullableInputType_OfNonConstant_IsCS0150(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.False(result.Success);
        var error = Assert.Single(result.Errors);
        Assert.Contains("error CS0150:", error);
    }

    // A cast to a nullable type other than the input's own type is not a constant of the input
    [Theory]
    [InlineData("int m = 5; return m is (int?)5;")]
    [InlineData("float? f = 5f; return f is (int?)5;")]
    [InlineData("object o = 5; return o is (int?)5;")]
    public void CastToOtherNullableType_IsRejected(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.False(result.Success);
    }

    // default of a nullable value type is not a constant in C#, so it is not a null pattern
    [Theory]
    [InlineData("int? n = 5; return n is default(int?);")]
    [InlineData("int? n = 5; return n is (int?)default;")]
    [InlineData("int? n = 5; return n is ((int?)default);")]
    [InlineData("int? n = 5; return n is (int?)(default);")]
    [InlineData("int? n = 5; return n is (int?)default(int?);")]
    public void DefaultOfNullableInputType_IsRejected(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.False(result.Success);
    }

    // After a pattern of an `and` that proves the input has a value, C# narrows the input to the underlying type, so a cast to the nullable type is no longer a cast to the input type
    [Theory]
    [InlineData("int? n = 5; return n is > 4 and < (int?)6;")]
    [InlineData("int? n = 5; return n is 5 and (int?)5;")]
    [InlineData("int? n = 5; return n is > 4 and (int?)null;")]
    [InlineData("int? n = 5; return n is > 4 and not (int?)6;")]
    [InlineData("int? n = 5; return n is > 4 and ((int?)5 or (int?)6);")]
    [InlineData("int? n = 5; return n is (> 4 or < 0) and (int?)5;")]
    [InlineData("int? n = 5; return n is {} and (int?)5;")]
    [InlineData("int? n = 5; return n is int and (int?)5;")]
    [InlineData("int? n = 5; return n is > 0 and < 9 and (int?)5;")]
    public void CastToNullableType_AfterNarrowingPattern_IsRejected(string body)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.False(result.Success);
    }

    // `not`, a null constant and `or` with a side that does not narrow leave the input nullable
    [Theory]
    [InlineData("int? n = 5; return n is not null and (int?)5;", "True")]
    [InlineData("int? n = 5; return n is not 3 and (int?)5;", "True")]
    [InlineData("int? n = 5; return n is (5 or null) and (int?)5;", "True")]
    [InlineData("int? n = 5; return n is null or (int?)5;", "True")]
    [InlineData("int? n = 5; return n is not (null or 3) and (int?)5;", "True")]
    [InlineData("int? n = 5; return n is not not 5 and (int?)5;", "True")]
    [InlineData("int? n = 6; return n is not null and (int?)5;", "False")]
    public void CastToNullableInputType_AfterPatternThatDoesNotNarrow_Matches(string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm(ParenTypes + "public class T { public static bool Test() { " + body + " } }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // A null constant must still convert to the input type
    [Theory]
    [InlineData("int? n = 5; return n is (string)null;", "CS0029")]
    [InlineData("int? n = 5; return n is (bool?)null;", "CS0029")]
    [InlineData("int m = 5; return m is (int?)null;", "CS0266")]
    public void NullCastToOtherType_OnValueInput_IsRejected(string body, string code)
    {
        var result = Checker.Check([ParenTypes + "public class T { public static bool Test() { " + body + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
    }
}
