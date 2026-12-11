namespace TinyCs.Tests;

// tcs check (Session.CheckOnly) does not return IL; it builds IL and reports what cannot be built as TCS1001, where it is written.
// An expression whose `as` target is a class passes the compliance check but cannot become IL
public class CheckTests
{
    [Fact]
    public void WhatCannotBeBuilt_IsUnsupportedSyntaxInFileAndPositionOrder()
    {
        var result = Checker.Check(["""
            public class Foo { }
            public class P
            {
                public static bool G(object x) { return x as Foo != null; }
                static object o = new Foo();
                static Foo? f = o as Foo;
                public bool H(object x) => x as Foo != null;
            }
            """], ["A.cs"]);

        Assert.Equal(
        [
            "A.cs(4,45): error TCS1001: unsupported syntax: as Foo",
            "A.cs(6,21): error TCS1001: unsupported syntax: as Foo",
            "A.cs(7,32): error TCS1001: unsupported syntax: as Foo",
        ], result.Errors);
    }

    // Each statement of a body that cannot become IL is reported
    [Fact]
    public void UnbuildableStatements_AreReportedOneByOne()
    {
        var result = Checker.Check(["""
            public class Foo { }
            """, """
            object o = new Foo();
            var a = o as Foo;
            System.Console.WriteLine(a == null);
            var b = o as Foo;
            """], ["Foo.cs", "Main.cs"]);

        Assert.Equal(["Main.cs(2,9): error TCS1001: unsupported syntax: as Foo", "Main.cs(4,9): error TCS1001: unsupported syntax: as Foo"], result.Errors);
    }

    // Expression-bodied constructors are turned into IL too (reported if they cannot be built)
    [Fact]
    public void ExpressionBodiedConstructor_IsBuilt()
    {
        var ok = Checker.Check(["""
            public class P { int x; public P(int a) => x = a; public int X() => x; }
            """]);
        var bad = Checker.Check(["""
            public class Foo { }
            public class P { Foo? f; public P(object o) => f = o as Foo; }
            """], ["A.cs"]);

        Assert.True(ok.Success, string.Join("\n", ok.Errors));
        Assert.Equal(["A.cs(2,52): error TCS1001: unsupported syntax: as Foo"], bad.Errors);
    }

    [Theory]
    [InlineData("Missing", "entry class not found: Missing")]
    [InlineData("IApp", "entry class must be a class or record class: IApp")]
    public void EntryClass_IsValidated(string entry, string error)
    {
        var result = Checker.Check(["""
            public interface IApp { }
            public class App : IApp { }
            """], entryClass: entry);

        Assert.Equal([error], result.Errors);
    }
}
