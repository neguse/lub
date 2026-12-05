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
}
