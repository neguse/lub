namespace TinyCs.Tests;

// A method, operator or constructor of a class or struct declares a body unless it is abstract, extern or partial (CS0501).
// An interface method and a --ref host declaration have no body
public class MemberBodyTests
{
    [Theory]
    [InlineData("public class T { static int Read(); public static int Test() => Read(); }")]
    [InlineData("public class T { public void Run(); public static int Test() => 0; }")]
    [InlineData("public struct S { public int Get(); } public class T { public static int Test() => 0; }")]
    [InlineData("public class Box<U> { public U Get(); } public class T { public static int Test() => 0; }")]
    [InlineData("public class T { static U Id<U>(U u); public static int Test() => 0; }")]
    [InlineData("public class C { public int Value; public C(int value); } public class T { public static int Test() => new C(7).Value; }")]
    [InlineData("public struct S { public static S operator +(S a, S b); } public class T { public static int Test() => 0; }")]
    public void Member_WithoutBody_IsCS0501(string source)
    {
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0501:"));
    }

    [Fact]
    public void InterfaceMethod_WithoutBody_IsAccepted()
    {
        var result = Checker.Check(["""
            public interface IShape { int Area(); }
            public class Sq : IShape { public int Area() => 4; }
            public class T { public static int Test() { IShape s = new Sq(); return s.Area(); } }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void HostDeclaration_WithoutBody_IsAccepted()
    {
        var refSource = "public class Host { public Host(int value); public int Read(); public static int Make(); }";
        var result = Checker.Check(["public class T { public static int Test() { int x = Host.Make(); return x; } static int Read(Host h) => h.Read(); }"], referenceSources: [refSource]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
