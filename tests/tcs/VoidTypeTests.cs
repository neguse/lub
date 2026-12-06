namespace TinyCs.Tests;

// void is a type only as a return type.
// Anywhere else C# rejects the keyword: CS1536 for a parameter type, CS0670 for a field type, CS0547 for a property type, and CS1547 for the rest
public class VoidTypeTests
{
    private const string Head = "using System; using System.Collections.Generic; public class Box<T> { } ";
    private const string ClassHead = "public class P { static void G() { } static T Id<T>(T x) => x; ";

    // `§` marks where the diagnostic is reported; it is removed from the source
    private static void AssertOnlyError(string source, string code)
    {
        int at = source.IndexOf('§');
        var result = Checker.Check([source.Remove(at, 1)], ["A.cs"]);
        var error = Assert.Single(result.Errors);
        Assert.StartsWith("A.cs(1," + (at + 1) + "): error " + code + ":", error);
    }

    [Theory]
    [InlineData("§void v;")]
    [InlineData("§void v = G();")]
    [InlineData("List<§void> l = null;")]
    [InlineData("var l = new List<§void>();")]
    [InlineData("Dictionary<int, §void> d = null;")]
    [InlineData("Func<§void> f = null;")]
    [InlineData("Box<§void> b = null;")]
    [InlineData("Id<§void>(default);")]
    [InlineData("(§void, int) t;")]
    [InlineData("foreach (§void e in new int[0]) { }")]
    [InlineData("for (§void i = 0; ;) { }")]
    [InlineData("object o = 1; if (o is §void pv) { }")]
    [InlineData("if (int.TryParse(\"1\", out §void ov)) { }")]
    [InlineData("var x = default(§void);")]
    [InlineData("var x = (§void)1;")]
    public void VoidInBody_IsCS1547(string body)
    {
        AssertOnlyError(Head + ClassHead + "public static void Main() { " + body + " } }", "CS1547");
    }

    [Theory]
    [InlineData("static List<§void> M() => null;")]
    [InlineData("static void M(List<§void> a) { }")]
    [InlineData("static (§void, int) t;")]
    [InlineData("static List<§void> f;")]
    [InlineData("static List<§void> Q { get; set; }")]
    [InlineData("const §void k = 1;")]
    public void VoidInMemberType_IsCS1547(string member)
    {
        AssertOnlyError(Head + ClassHead + member + " }", "CS1547");
    }

    [Theory]
    [InlineData("static void F(§void x) { }")]
    [InlineData("P(§void x) { }")]
    [InlineData("static void F() { Func<int, int> f = (§void z) => 1; }")]
    public void VoidParameter_IsCS1536(string member)
    {
        AssertOnlyError(Head + ClassHead + member + " }", "CS1536");
    }

    [Fact]
    public void VoidRecordParameter_IsCS1536()
    {
        AssertOnlyError("public record R(§void A);", "CS1536");
    }

    [Theory]
    [InlineData("static §void f;")]
    [InlineData("§void f;")]
    [InlineData("static readonly §void f;")]
    public void VoidField_IsCS0670(string member)
    {
        AssertOnlyError(Head + ClassHead + member + " }", "CS0670");
    }

    // C# reports CS0547 at the property name; tcs reports a property's diagnostics at the start of its declaration
    [Theory]
    [InlineData("§static void Q { get; set; }")]
    [InlineData("§void Q { get; }")]
    [InlineData("§void Q => G();")]
    public void VoidProperty_IsCS0547(string member)
    {
        AssertOnlyError(Head + ClassHead + member + " }", "CS0547");
    }

    // void stays valid as the return type of a method, an expression-bodied method, and an interface method
    [Fact]
    public void VoidReturnType_Runs()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;
            public interface IAdd { void Add(int v); }
            public class Acc : IAdd
            {
                public int Sum;
                public void Add(int v) { Sum += v; }
                public void Twice(int v) => Add(v * 2);
            }
            public static class T
            {
                static int _n;
                static void Bump() { _n++; }
                public static int Test()
                {
                            Action a = Bump;
                    Bump();
                            a();
                    var acc = new Acc();
                    IAdd i = acc;
                    i.Add(100);
                    acc.Twice(500);
                    return _n + acc.Sum;
                }
            }
            """, "T.Test()");
        Assert.Equal("1102", result);
    }
}
