namespace TinyCs.Tests;

public class NullableValueTypeTests
{
    [Fact]
    public void NullableInt_AssignNull()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    int? x = null;
                    return x == null ? "nil" : "not nil";
                }
            }
            """,
            "T.Test()");
        Assert.Equal("nil", result);
    }

    [Fact]
    public void NullableInt_AssignValue()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test()
                {
                    int? x = 42;
                    return x ?? 0;
                }
            }
            """,
            "T.Test()");
        Assert.Equal("42", result);
    }

    [Fact]
    public void NullableInt_HasValue_True()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int? x = 42;
                    return x.HasValue;
                }
            }
            """,
            "T.Test()");
        Assert.Equal("True", result);
    }

    [Fact]
    public void NullableInt_HasValue_False()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    int? x = null;
                    return x.HasValue;
                }
            }
            """,
            "T.Test()");
        Assert.Equal("False", result);
    }

    [Fact]
    public void NullableInt_Value()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test()
                {
                    int? x = 42;
                    return x.Value;
                }
            }
            """,
            "T.Test()");
        Assert.Equal("42", result);
    }

    [Fact]
    public void NullableInt_GetValueOrDefault()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test()
                {
                    int? x = null;
                    return x.GetValueOrDefault();
                }
            }
            """,
            "T.Test()");
        Assert.Equal("0", result);
    }

    [Fact]
    public void NullableInt_GetValueOrDefault_WithValue()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Test()
                {
                    int? x = 99;
                    return x.GetValueOrDefault();
                }
            }
            """,
            "T.Test()");
        Assert.Equal("99", result);
    }

    [Fact]
    public void NullableBool_GetValueOrDefault()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static bool Test()
                {
                    bool? b = null;
                    return b.GetValueOrDefault();
                }
            }
            """,
            "T.Test()");
        Assert.Equal("False", result);
    }

    // ?? on bool? falls back only on null, not on false.
    // The right-hand side of ?? is evaluated only when the value is null.
    [Fact]
    public void NullableBool_Coalesce_FalseIsNotFallback()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    bool? f = false;
                    bool? n = null;
                    var a = f ?? true;
                    var b = n ?? true;
                    return $"{a}|{b}";
                }
            }
            """,
            "T.Test()");
        Assert.Equal("False|True", result);
    }

    [Fact]
    public void Coalesce_RightHandSide_EvaluatedOnlyWhenNull()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Calls;

                public static int Fb()
                {
                    Calls = Calls + 1;
                    return 9;
                }

                public static string Test()
                {
                    int? has = 5;
                    int? none = null;
                    var a = has ?? Fb();
                    var b = none ?? Fb();
                    return $"{Calls}|{a}|{b}";
                }
            }
            """,
            "T.Test()");
        Assert.Equal("1|5|9", result);
    }

    [Fact]
    public void GetValueOrDefault_ExplicitFallback_UsedOnlyWhenNull()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    bool? f = false;
                    int? none = null;
                    int? has = 3;
                    var a = f.GetValueOrDefault(true);
                    var b = none.GetValueOrDefault(5);
                    var c = has.GetValueOrDefault(7);
                    return $"{a}|{b}|{c}";
                }
            }
            """,
            "T.Test()");
        Assert.Equal("False|5|3", result);
    }

    [Fact]
    public void GetValueOrDefault_FallbackArgument_AlwaysEvaluatedOnce()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static int Calls;

                public static int Fb()
                {
                    Calls = Calls + 1;
                    return 9;
                }

                public static string Test()
                {
                    int? has = 3;
                    var a = has.GetValueOrDefault(Fb());
                    return $"{Calls}|{a}";
                }
            }
            """,
            "T.Test()");
        Assert.Equal("1|3", result);
    }

    // Lifted operators (C# §12.4.8): null if either operand is null, comparisons are false,
    // ==/!= treat two nulls as equal, & | on bool? use three-valued logic. The dotnet differential
    // checks this against real .NET.
    [Fact]
    public void Lifted_ArithmeticAndComparison()
    {
        var result = TestHelper.CompileAndRunVm("""
            public static class T
            {
                public static string Show(int? v) => v.HasValue ? "v=" + v.Value.ToString() : "none";
                public static string Test()
                {
                    int? a = 10;
                    int? n = null;
                    int b = 3;
                    int? s1 = a + b;
                    int? s2 = n + b;
                    int? s3 = a * a - b;
                    int? s4 = a / 3;
                    int? s5 = a % 3;
                    int? s6 = -a;
                    int? s7 = n * 2;
                    int? c = 1;
                    c++;
                    c += 5;
                    c = c << 2;
                    c--;
                    n++;
                    return Show(s1) + "|" + Show(s2) + "|" + Show(s3) + "|" + Show(s4) + "|" + Show(s5)
                        + "|" + Show(s6) + "|" + Show(s7) + "|" + Show(c) + "|" + Show(n) + "|" + Show(c & 6)
                        + "|" + Show(~c) + "|"
                        + (a == 10) + ":" + (n == 10) + ":" + (a != n) + ":" + (n == n) + ":" + (a < 20)
                        + ":" + (n < 20) + ":" + (a >= 10) + ":" + (n >= 0) + ":" + (a > n);
                }
            }
            """, "T.Test()");
        Assert.Equal("v=13|none|v=97|v=3|v=1|v=-10|none|v=27|none|v=2|v=-28|" +
            "True:False:True:True:True:False:True:False:False", result);
    }

    [Fact]
    public void Lifted_BoolThreeValuedAndFloat()
    {
        var result = TestHelper.CompileAndRunVm("""
            public static class T
            {
                public static string Test()
                {
                    bool? t = true;
                    bool? u = false;
                    bool? v = null;
                    float? f = 1.5f;
                    float? g = null;
                    return (t & v) + "|" + (u & v) + "|" + (t | v) + "|" + (u | v) + "|" + (v & v) + "|" + (!v)
                        + "|" + (!t) + "|" + (t ^ u) + "|" + (t ^ v) + "|" + (f * 2f) + "|" + (g * 2f)
                        + "|" + (f / 4f) + "|" + (f == 1.5f) + "|" + (g == null) + "|" + $"[{f}][{g}][{v}]";
                }
            }
            """, "T.Test()");
        Assert.Equal("|False|True||||False|True||3||0.375|True|True|[1.5][][]", result);
    }

    [Fact]
    public void Value_OnNull_Faults()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TestHelper.CompileAndRunVm("""
            public static class T
            {
                public static int Test()
                {
                    int? n = null;
                    return n.Value;
                }
            }
            """, "T.Test()"));
        Assert.Contains("Nullable object must have a value", ex.Message);
    }

    // When the receiver of `?.` is `S?`, the member access is on .Value (a copy);
    // a value-type member of a reference-type receiver is wrapped in T?. `??=` and bool? stringification also
    // use an explicit node path that does not use nil comparison. Matches real .NET (dotnet differential).
    [Fact]
    public void ConditionalAccess_OnNullableStruct_AndCoalesceAssign()
    {
        var result = TestHelper.CompileAndRunVm("""
            using TinySystem.Text;
            using System;
            using System.Collections.Generic;
            public struct Vec { public int X; public int Y; public int Sum() => X + Y; public void Bump() { X = X + 100; } public int Twice => X * 2; }
            public readonly record struct Ro(int A) { public int Dbl() => A * 2; }
            public class Node { public int Hp; public int? Mana; public Node Next; public string Name = "n"; public Vec Pos; public int Len() => Name.RuneCount(); public Node Self() => this; }
            public class T
            {
                public static string Show(int? v) => v.HasValue ? "v=" + v.Value.ToString() : "none";
                public static string Test()
                {
                    var s = "";
                    Vec? v = new Vec { X = 1, Y = 2 };
                    Vec? nv = null;
                    int? a = v?.X;
                    int? b = nv?.X;
                    int? c = v?.Sum();
                    int? d = nv?.Sum();
                    int? t = v?.Twice;
                    v?.Bump();
                    s += (Show(a) + "|" + Show(b) + "|" + Show(c) + "|" + Show(d) + "|" + Show(t) + "|" + Show(v?.X)) + "/";
                    Node n = new Node { Hp = 3 };
                    n.Pos.X = 9;
                    Node nn = null;
                    int? e = n?.Hp;
                    int? f = nn?.Hp;
                    int? g = n?.Len();
                    string h = nn?.Name;
                    string h2 = n?.Name;
                    int? m = n?.Mana;
                    int? k = n?.Next?.Hp;
                    int? k2 = n?.Self()?.Hp;
                    int? px = n?.Pos.X;
                    Vec? pv = nn?.Pos;
                    s += (Show(e) + "|" + Show(f) + "|" + Show(g) + "|" + (h == null) + "|" + h2 + "|" + Show(m) + "|" + Show(k) + "|" + Show(k2) + "|" + Show(px) + "|" + pv.HasValue) + "/";
                    int? q = null; q ??= 4;
                    int? r = 9; r ??= 1;
                    bool? bq = null;
                    bool? bt = true;
                    Ro? ro = new Ro(5);
                    s += (Show(q) + "|" + Show(r) + "|" + bq + "|" + bt + "|" + Show(ro?.Dbl()) + "|" + (nv?.Sum() == null) + "|" + (v?.Sum() > 2)) + "/";
                    var list = new List<int?> { 1, 2 };
                    s += (Show(list?.Count)) + "/";
                    return s;
                }
            }
            """, "T.Test()");
        Assert.Equal("v=1|none|v=3|none|v=2|v=1/v=3|none|v=1|True|n|none|none|v=3|v=9|False/" +
            "v=4|v=9||True|v=10|True|True/v=2/", result);
    }

    // As in C#, void and a nullable type take no suffix (`void?`, `void[]`, `int? ?`), so the declaration is a syntax error at that suffix.
    // C# reports CS1519 at the suffix of a member type; tcs reports there that the member name is missing
    [Theory]
    [InlineData("public static void? Main() { }", "A.cs(1,36): error CS1001")]
    [InlineData("static void? F;", "A.cs(1,29): error CS1001")]
    [InlineData("static void[] F() { return null; }", "A.cs(1,29): error CS1001")]
    [InlineData("static int? ? V = 7;", "A.cs(1,30): error CS1001")]
    [InlineData("static string? ? V = \"ok\";", "A.cs(1,33): error CS1001")]
    [InlineData("static int?[]? ? A;", "A.cs(1,33): error CS1001")]
    [InlineData("static (int, int)? ? P;", "A.cs(1,37): error CS1001")]
    [InlineData("static int? ? F() => 1;", "A.cs(1,30): error CS1001")]
    [InlineData("static void F(int? ? v) { }", "A.cs(1,37): error CS1001")]
    public void InvalidTypeSuffix_IsSyntaxError(string member, string error)
    {
        var result = Checker.Check(["public class P { " + member + " }"], ["A.cs"]);
        Assert.Contains(result.Errors, e => e.StartsWith(error, StringComparison.Ordinal));
    }

    // The ? suffix on a value type, an array, a tuple, a type argument, a type parameter, and string, and `? :`, `??`, and `?.` after expressions are valid
    [Fact]
    public void ValidNullableSuffixes_Run()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            public class T
            {
                static int?[] A = new int?[] { 1, 2 };
                static int?[]? B = null;
                static int[]? C = new int[] { 3 };
                static (int, int)? P = (4, 5);
                static List<int?> L = new List<int?> { 6 };
                static string? S = "s";
                static U? Id<U>(U? x) where U : struct => x;
                static int? Pick(bool c, int? v) => c ? v : null;
                public static string Test()
                {
                    int? n = Id<int>(7);
                    return A[1] + "|" + (B == null) + "|" + C[0] + "|" + P.Value.Item2 + "|" + L[0] + "|" + S + "|" + n + "|" + (Pick(false, 8) ?? 9) + "|" + L?.Count;
                }
            }
            """, "T.Test()");
        Assert.Equal("2|True|3|5|6|s|7|9|1", result);
    }

    // Nullable<T> has one constructor, which takes a T, and no members to initialize. A nullable reference type cannot be created
    [Theory]
    [InlineData("static void M() { var v = new int?(1, 2); }", "CS1729")]
    [InlineData("static void M() { int? n = 3; var v = new int?(n); }", "CS1503")]
    [InlineData("static void M() { var v = new int?(1.5f); }", "CS1503")]
    [InlineData("static void M() { var v = new int?(null); }", "CS1503")]
    [InlineData("static void M() { int n = 3; var v = new int?(ref n); }", "CS1615")]
    [InlineData("static void M() { var v = new int?(out var n); }", "CS1615")]
    [InlineData("static void M() { var v = new S? { X = 1 }; }", "CS0117")]
    [InlineData("static void M() { var v = new int? { 1 }; }", "CS1922")]
    [InlineData("static void M() { var v = new C?(); }", "CS8628")]
    [InlineData("static void M() { var v = new List<int>?(); }", "CS8628")]
    [InlineData("static object M<U>() where U : new() => new U?();", "CS8628")]
    [InlineData("static void M() { var v = new int??(); }", "CS1526")]
    public void NewNullable_Invalid_IsRejected(string member, string id)
    {
        var result = Checker.Check(["using System.Collections.Generic; public struct S { public int X; } public class C { } public static class T { " + member + " }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + id + ":"));
    }
}
