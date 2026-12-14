namespace TinyCs.Tests;

public class LambdaTests
{
    [Fact]
    public void SimpleLambda_Expression()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;

            public class Fn
            {
                public static int Apply(Func<int, int> f, int x)
                {
                    return f(x);
                }

                public static int Test()
                {
                    return Apply(x => x * 2, 21);
                }
            }
            """,
            "Fn.Test()");
        Assert.Equal("42", result);
    }

    [Fact]
    public void ParenthesizedLambda()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;

            public class Fn
            {
                public static int Apply(Func<int, int, int> f, int a, int b)
                {
                    return f(a, b);
                }

                public static int Test()
                {
                    return Apply((a, b) => a + b, 10, 32);
                }
            }
            """,
            "Fn.Test()");
        Assert.Equal("42", result);
    }

    [Fact]
    public void Lambda_AsVariable()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;

            public class Fn
            {
                public static int Test()
                {
                    Func<int, int> doubler = x => x * 2;
                    return doubler(21);
                }
            }
            """,
            "Fn.Test()");
        Assert.Equal("42", result);
    }

    // An out parameter is the caller's variable, which a lambda may outlive, so a lambda cannot use it (CS1628)
    [Theory]
    [InlineData("static System.Func<int> Make(out int x) { x = 7; return () => x; }")]
    [InlineData("static System.Action Make(out int x) { x = 7; return () => { x++; }; }")]
    [InlineData("static System.Func<System.Func<int>> Make(out int x) { x = 7; return () => () => x; }")]
    public void Lambda_UsingOutParameter_IsCS1628(string method)
    {
        var result = Checker.Check(["public class T { " + method + " public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1628:"));
    }

    // nameof reads only the name, so in a lambda it neither uses an out parameter nor the this of a struct, nor captures a local; an explicit this is still CS1673
    [Theory]
    [InlineData("static System.Func<string> Make(out int x) { x = 1; return () => nameof(x); }")]
    [InlineData("public struct S { public int X; public System.Func<string> Make() => () => nameof(X); }")]
    [InlineData("static void Set(out int v) { v = 1; } static int Make() { int x = 0; System.Func<string> f = () => nameof(x); Set(out x); return x; }")]
    public void Lambda_Nameof_CapturesNothing(string declaration)
    {
        var result = Checker.Check(["public class T { " + declaration + " public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void Lambda_InStruct_NameofOfExplicitThis_IsCS1673()
    {
        var result = Checker.Check(["public struct S { public int X; public System.Func<string> Make() => () => nameof(this.X); } public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1673:"));
    }

    [Fact]
    public void Lambda_UsingCopyOfOutParameter_IsAccepted()
    {
        var result = TestHelper.CompileAndRunVm("""
            public static class T
            {
                static System.Func<int> Make(out int x) { x = 7; int copy = x; return () => copy; }
                public static int Test() { System.Func<int> f = Make(out int n); return f() + n; }
            }
            """, "T.Test()");
        Assert.Equal("14", result);
    }

    [Fact]
    public void DelegateField_DirectInvocation_InstanceStaticAndUnqualified()
    {
        // Calls delegate-typed fields / auto properties directly as `obj.F()` / `Cls.F()` / unqualified
        // `F()` (IL path: IlDynCall(IlField))
        var result = TestHelper.CompileAndRunVm("""
            using System;
            public class Btn
            {
                public Action OnClick;
                public Func<int, int> Map { get; set; }
                public static Func<string> Describe;
                public void Fire() { OnClick(); }
                public string Name() { return Describe(); }
            }
            public static class T
            {
                public static string Test()
                {
                    var b = new Btn();
                    var n = 0;
                    b.OnClick = () => { n++; };
                    b.Map = x => x * 2;
                    Btn.Describe = () => "btn";
                    b.Fire();
                    b.OnClick();
                    return n + ":" + b.Map(21) + ":" + Btn.Describe() + ":" + b.Name();
                }
            }
            """, "T.Test()");
        Assert.Equal("2:42:btn:btn", result);
    }

    // A lambda inside a struct cannot use the instance members of this, which is a copy the lambda may outlive (CS1673)
    [Theory]
    [InlineData("public struct S { public int X; public System.Func<int> Make() => () => X; }")]
    [InlineData("public struct S { public int X; public System.Func<int> Make() => () => this.X; }")]
    [InlineData("public struct S { public int X; public System.Action Make() => () => { X++; }; }")]
    [InlineData("public struct S { public int X; int Get() => X; public System.Func<int> Make() => () => Get(); }")]
    [InlineData("public struct S { public int X { get; set; } public System.Func<int> Make() => () => X; }")]
    [InlineData("public readonly struct S { public readonly int X; public System.Func<int> Make() => () => X; }")]
    [InlineData("public record struct S(int X) { public System.Func<int> Make() => () => X; }")]
    public void Lambda_InStruct_UsingThis_IsCS1673(string declaration)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1673:"));
    }

    // A copy of this, a static member, and a lambda in a class stay valid
    [Theory]
    [InlineData("public struct S { public int X; public System.Func<int> Make() { S copy = this; return () => copy.X; } }")]
    [InlineData("public struct S { public static int Y = 7; public System.Func<int> Make() => () => Y; }")]
    [InlineData("public class S { public int X = 7; public System.Func<int> Make() => () => X; }")]
    public void Lambda_InStruct_NotUsingThis_IsAccepted(string declaration)
    {
        var result = TestHelper.CompileAndRunVm(declaration + " public static class T { public static int Test() { var s = new S(); return s.Make()() >= 0 ? 1 : 0; } }", "T.Test()");
        Assert.Equal("1", result);
    }

    // A static lambda captures nothing: an outer local or parameter is CS8820, also from a lambda nested in it or around it
    [Theory]
    [InlineData("static System.Func<int> Make() { int x = 7; return static () => x; }")]
    [InlineData("static System.Func<int> Make(int p) => static () => p;")]
    [InlineData("static System.Func<int> Make() { int x = 7; return static () => { System.Func<int> g = () => x; return g(); }; }")]
    [InlineData("static System.Func<System.Func<int>> Make() { int x = 7; return () => static () => x; }")]
    public void StaticLambda_UsingOuterVariable_IsCS8820(string declaration)
    {
        var result = Checker.Check(["public class T { " + declaration + " public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS8820:"));
    }

    // A static lambda has no this: an explicit this, an instance member, and an instance method call are CS8821
    [Theory]
    [InlineData("int y = 1; System.Func<int> Make() => static () => this.y;")]
    [InlineData("int y = 1; System.Func<int> Make() => static () => y;")]
    [InlineData("int M() => 1; System.Func<int> Make() => static () => M();")]
    [InlineData("int y = 1; System.Func<System.Func<int>> Make() => static () => () => y;")]
    public void StaticLambda_UsingThis_IsCS8821(string declaration)
    {
        var result = Checker.Check(["public class T { " + declaration + " public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS8821:"));
    }

    // A constant, the static lambda's own locals and parameters, static members, and nameof stay valid
    [Theory]
    [InlineData("static System.Func<int> Make() { const int k = 3; return static () => k; }")]
    [InlineData("static System.Func<int, System.Func<int>> Make() => static (int a) => () => a;")]
    [InlineData("static System.Func<int> Make() => static () => { int z = 1; System.Func<int> g = () => z; return g(); };")]
    [InlineData("static int S() => 2; static System.Func<int> Make() => static () => S();")]
    [InlineData("static int f = 1; static System.Func<int> Make() => static () => f;")]
    [InlineData("static System.Func<int, int> Make() => static x => x + 1;")]
    [InlineData("static System.Func<string> Make() { int x = 1; return static () => nameof(x); }")]
    [InlineData("int y = 1; System.Func<string> Make() => static () => nameof(this.y);")]
    public void StaticLambda_NotCapturing_IsAccepted(string declaration)
    {
        var result = Checker.Check(["public class T { " + declaration + " public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // In a struct and for an out parameter, the error is the one a normal lambda gets (CS1673, CS1628), as in .NET
    [Theory]
    [InlineData("public struct S { public int X; public System.Func<int> Make() => static () => X; }", "CS1673", "CS8821")]
    [InlineData("public struct S { public int X; public System.Func<string> Make() => static () => nameof(this.X); }", "CS1673", "CS8821")]
    [InlineData("public class S { static System.Func<int> Make(out int x) { x = 1; return static () => x; } }", "CS1628", "CS8820")]
    public void StaticLambda_InStructOrWithOutParameter_ReportsTheNormalLambdaError(string declaration, string expected, string absent)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => 0; }"]);
        Assert.Contains(result.Errors, error => error.Contains("error " + expected + ":"));
        Assert.DoesNotContain(result.Errors, error => error.Contains("error " + absent + ":"));
    }

    // A static lambda that captures nothing runs as a normal lambda
    [Fact]
    public void StaticLambda_NotCapturing_Runs()
    {
        var result = TestHelper.CompileAndRunVm("public static class T { const int K = 3; public static int Test() { System.Func<int, int> f = static x => x + K; return f(4); } }", "T.Test()");
        Assert.Equal("7", result);
    }

    // A block body with no return statement and an unreachable end converts to a delegate of any return type, and overload resolution prefers the delegate that returns a value
    [Theory]
    [InlineData("static int F(System.Func<bool> f) => 1;", "F(() => { while (true) { } })", "1")]
    [InlineData("static int F(System.Func<bool> f) => 1;", "F(() => { for (; ; ) { } })", "1")]
    [InlineData("static int F(System.Func<int, string> f) => 1;", "F(x => { while (true) { x++; } })", "1")]
    [InlineData("static int F<U>(System.Func<U> f) => 1;", "F<bool>(() => { while (true) { } })", "1")]
    [InlineData("static int F(System.Action f) => 1;", "F(() => { while (true) { } })", "1")]
    [InlineData("static int F(System.Action f) => 1; static int F(System.Func<bool> f) => 2;", "F(() => { while (true) { } })", "2")]
    [InlineData("static int F(System.Func<bool> f) => 2; static int F(System.Action f) => 1;", "F(() => { while (true) { } })", "2")]
    [InlineData("class C { public int V; public C(System.Func<int> f) { V = 1; } }", "new C(() => { while (true) { } }).V", "1")]
    public void BlockLambda_NeverReturning_ConvertsToValueReturningDelegate(string declaration, string call, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class T { " + declaration + " public static int Test() => " + call + "; }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Between a delegate that returns a value and one that returns nothing, the one that returns a value is the better conversion of a lambda that fits both
    [Theory]
    [InlineData("static int F(System.Action f) => 1; static int F(System.Func<float> f) => 2;")]
    [InlineData("static int F(System.Func<float> f) => 2; static int F(System.Action f) => 1;")]
    public void Lambda_FittingVoidAndValueDelegates_PrefersValueDelegate(string declaration)
    {
        var result = TestHelper.CompileAndRunVm("public class T { static int V() => 1; " + declaration + " public static int Test() => F(() => V()); }", "T.Test()");
        Assert.Equal("2", result);
    }

    // A block body that can end, or that has a return without a value, still does not convert to a delegate that returns a value
    [Theory]
    [InlineData("F(() => { })", "1")]
    [InlineData("F(() => { while (true) { break; } })", "1")]
    [InlineData("F(() => { while (true) { return; } })", "1")]
    [InlineData("F(() => { while (true) { return true; } })", "2")]
    public void BlockLambda_OverloadOfVoidAndValueDelegates_FollowsTheBody(string call, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class T { static int F(System.Action f) => 1; static int F(System.Func<bool> f) => 2; public static int Test() => " + call + "; }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // Whether control reaches the end of a body with no return statement is decided as C# decides it: from the statements, breaks and continues, and conditions that are constants.
    // Expected values are those of .NET: 1 when the end is reached (only the delegate that returns nothing fits), 2 when it is not
    [Theory]
    [InlineData("F(() => { while (true) { if (c) break; } })", "1")]
    [InlineData("F(() => { for (; ; ) { if (c) continue; } })", "2")]
    [InlineData("F(() => { switch (n) { default: while (true) { } } })", "2")]
    [InlineData("F(() => { switch (n) { case 1: while (true) { } } })", "1")]
    [InlineData("F(() => { if (K) { while (true) { } } })", "2")]
    [InlineData("F(() => { if (c) { while (true) { } } })", "1")]
    [InlineData("F(() => { if (c) { while (true) { } } else { while (true) { } } })", "2")]
    [InlineData("F(() => { do { if (c) continue; } while (true); })", "2")]
    [InlineData("F(() => { do { if (c) break; } while (true); })", "1")]
    [InlineData("F(() => { do { } while (false); })", "1")]
    [InlineData("F(() => { while (K) { } })", "2")]
    [InlineData("F(() => { while (true) { while (true) { break; } } })", "2")]
    [InlineData("F(() => { while (true) { switch (n) { default: break; } } })", "2")]
    [InlineData("F(() => { foreach (var x in new int[0]) { while (true) { } } })", "1")]
    [InlineData("F(() => { { while (true) { } } })", "2")]
    public void BlockLambda_WithoutReturn_EndReachableAsCSharpDecides(string call, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public class T { static bool c; static int n; const bool K = true; static int F(System.Action f) => 1; static int F(System.Func<bool> f) => 2; public static int Test() => " + call + "; }", "T.Test()");
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("F(() => { })")]
    [InlineData("F(() => { while (true) { break; } })")]
    [InlineData("F(() => { while (true) { return; } })")]
    public void BlockLambda_EndingOrReturningNothing_DoesNotConvertToValueReturningDelegate(string call)
    {
        var result = Checker.Check(["public class T { static int F(System.Func<bool> f) => 1; public static int Test() => " + call + "; }"]);
        Assert.False(result.Success);
    }

    // No return type can be inferred from a block body with no return statement, so a type argument that only the return type gives stays unknown
    [Fact]
    public void BlockLambda_NeverReturning_GivesNoTypeArgument()
    {
        var result = Checker.Check(["public class T { static int F<U>(System.Func<U> f) => 1; public static int Test() => F(() => { while (true) { } }); }"]);
        Assert.False(result.Success);
    }
}
