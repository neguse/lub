namespace TinyCs.Tests;

// A type pattern for a value type / string on an input of the same type only checks that there is a value:
// null never matches.
public class TypePatternTests
{
    [Fact]
    public void IsInt_OnNullable_MatchesOnlyValues()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    int? none = null;
                    int? some = 7;
                    var a = none is int;
                    int b;
                    if (some is int x) b = x; else b = -1;
                    return $"{a}|{b}";
                }
            }
            """, "T.Test()");
        Assert.Equal("False|7", result);
    }

    [Fact]
    public void IsBoolAndString_MatchByRuntimeType()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    bool? flag = false;
                    string? name = null;
                    string? given = "ok";
                    string a;
                    if (flag is bool b) a = b ? "t" : "f"; else a = "none";
                    var c = name is string ? "str" : "nil";
                    string d;
                    if (given is string s) d = s; else d = "nil";
                    return $"{a}|{c}|{d}";
                }
            }
            """, "T.Test()");
        Assert.Equal("f|nil|ok", result);
    }

    [Fact]
    public void SwitchExpression_ValueTypeArm_DoesNotMatchNull()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Classify(int? n) => n switch
                {
                    int v => v,
                    _ => -1,
                };

                public static string Test() =>
                    $"{Classify(5)}|{Classify(null)}";
            }
            """, "T.Test()");
        Assert.Equal("5|-1", result);
    }

    // is-pattern designation bindings in expression contexts (ternary / compound condition / lambda)
    [Fact]
    public void IsPattern_InTernary_BindsDesignation()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    int? some = 7;
                    int? none = null;
                    var a = some is int x ? x : -1;
                    var b = none is int y ? y : -1;
                    return $"{a}|{b}";
                }
            }
            """, "T.Test()");
        Assert.Equal("7|-1", result);
    }

    [Fact]
    public void IsPattern_InCompoundCondition_BindsDesignation()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Shape { }
            public class Circle
            {
                public int R;
            }
            public class T
            {
                public static string Classify(object s)
                {
                    if (s is Circle c && c.R > 5) return $"big:{c.R}";
                    return "other";
                }

                public static string Test() =>
                    Classify(new Circle { R = 9 }) + "|" + Classify(new Shape());
            }
            """, "T.Test()");
        Assert.Equal("big:9|other", result);
    }

    [Fact]
    public void IsPattern_InLambda_BindsDesignation()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            using TinySystem.Linq;

            public class Shape { }
            public class Circle
            {
                public int R;
            }
            public class T
            {
                public static int Test()
                {
                    var shapes = new List<object>
                    {
                        new Circle { R = 1 },
                        new Shape(),
                        new Circle { R = 9 },
                    };
                    return shapes.Count(o => o is Circle c && c.R > 2);
                }
            }
            """, "T.Test()");
        Assert.Equal("1", result);
    }

    [Fact]
    public void ClassPattern_StillUsesMetatable()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Shape { }
            public class Circle { }
            public class T
            {
                public static string Test()
                {
                    object s = new Circle();
                    object? n = null;
                    var a = s is Circle ? "circle" : "other";
                    var b = n is Circle ? "circle" : "none";
                    return $"{a}|{b}";
                }
            }
            """, "T.Test()");
        Assert.Equal("circle|none", result);
    }

    [Fact]
    public void IsUnrelatedOrNull_False()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Animal { }
            public class Rock { }
            public class T
            {
                public static string Test()
                {
                    object r = new Rock();
                    object? n = null;
                    return $"{r is Animal}|{n is Animal}";
                }
            }
            """, "T.Test()");
        Assert.Equal("False|False", result);
    }

    [Fact]
    public void ParenthesizedPattern_BindsDesignation()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;
            public class Sq { public int W = 2; }
            public class T
            {
                static int Arm(object v) => v switch { (Sq s) => s.W, _ => 0 };
                static int Label(object v)
                {
                    switch (v)
                    {
                        case (Sq s): return s.W;
                        default: return 0;
                    }
                }
                public static string Test()
                {
                    object o = new Sq();
                    var a = o is (Sq s) ? s.W : 0;
                    Func<object, int> f = v => v is (Sq q) ? q.W : 0;
                    return Arm(o) + "|" + Label(o) + "|" + a + "|" + f(o);
                }
            }
            """, "T.Test()");
        Assert.Equal("2|2|2|2", result);
    }

    // After `is T`, C# reads `?` as the nullable suffix exactly when the token after it cannot start an expression.
    // Otherwise the `?` is the conditional operator.
    [Fact]
    public void IsNullableType_BeforeTokenThatStartsNoExpression_IsTypeTest()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                static string F(bool b, int k) => b ? "a" : "b";
                public static string Test()
                {
                    int? n = 1;
                    var a = n is int? ? 1 : 2;
                    bool b = n is int?;
                    var c = n is int? && true;
                    var d = n is int? || false;
                    var e = n is int? == true;
                    var f = n is int? != false;
                    var h = n is int? is bool;
                    var i = b ? n is int? : false;
                    var j = new bool[] { n is int?, n is int? };
                    var k = F(n is int?, 0) + ((n is int?) ? "a" : "b");
                    return $"{a}|{b}|{c}|{d}|{e}|{f}|{h}|{i}|{j[1]}|{k}|{n is int?}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|True|True|True|True|True|True|True|True|aa|True", result);
    }

    [Fact]
    public void IsType_BeforeConditionalOperand_IsConditional()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    int? n = 1;
                    bool t = true;
                    var a = n is int ? 1 : 2;
                    var b = n is int? -1 : 2;
                    var c = n is int ? (1) : 2;
                    var d = n is int ? "s" : "n";
                    var e = n is int ? 'c' : 'n';
                    var f = n is int ? 1.5f : 2.5f;
                    var g = n is int ? $"{n}" : "n";
                    var h = n is int ? true : false;
                    var i = n is int ? !t : t;
                    var j = n is int ? new int[3].Length : 2;
                    var k = n is int ? int.MaxValue : 2;
                    var l = n is int ? default(int) : 2;
                    var m = n is int ? null : "n";
                    var o = n is int ? ~0 : 2;
                    var p = n is int ? +1 : 2;
                    return $"{a}|{b}|{c}|{d}|{e}|{f}|{g}|{h}|{i}|{j}|{k}|{l}|{m}|{o}|{p}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|-1|1|s|c|1.5|1|True|False|3|2147483647|0||-1|1", result);
    }

    // `^` and `&` start a unary expression in C#, so the `?` before them is the conditional operator and the `:` is missing
    [Theory]
    [InlineData("bool b = n is int? ^ false;")]
    [InlineData("bool b = n is int? & true;")]
    public void IsType_QuestionBeforeUnaryOperator_IsSyntaxError(string statement)
    {
        var result = Checker.Check(["public static class T { public static void Test() { int? n = 1; " + statement + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1003:"));
    }
}
