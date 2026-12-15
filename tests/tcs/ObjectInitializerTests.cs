namespace TinyCs.Tests;

public class ObjectInitializerTests
{
    [Fact]
    public void ObjectInitializer_OnEmittedClass_AssignsFields()
    {
        var source = """
            public class Point
            {
                public int X;
                public int Y;
            }

            public static class Test
            {
                public static int Run()
                {
                    var p = new Point { X = 3, Y = 4 };
                    return p.X + p.Y;
                }
            }
            """;

        var result = TestHelper.CompileAndRunVm(source, "Test.Run()");

        Assert.Equal("7", result);
    }

    [Fact]
    public void ObjectInitializer_OnEmittedClass_RunsConstructorFirst()
    {
        var source = """
            public class Counter
            {
                public int Value;

                public Counter(int start)
                {
                    Value = start;
                }
            }

            public static class Test
            {
                public static int Run()
                {
                    var c = new Counter(10) { Value = 42 };
                    return c.Value;
                }
            }
            """;

        var result = TestHelper.CompileAndRunVm(source, "Test.Run()");

        Assert.Equal("42", result);
    }

    [Fact]
    public void ObjectInitializer_OnRefType_IsHostData()
    {
        var refSource = """
            public class Opts
            {
                public int x;
                public float[]? color;
            }

            public static class Host
            {
                public static void send(Opts opts) { }
            }
            """;
        var source = """
            public static class Game
            {
                public static void Run()
                {
                    Host.send(new Opts { x = 5, color = new float[] { 0.5f, 1.0f } });
                }
            }
            """;

        var result = Checker.Check([source], null, [refSource]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
        // A --ref class is a host type and is not emitted as an IL class.
        var export = IlExport.Export([source], referenceSources: [refSource]);
        Assert.Empty(export.Diagnostics);
        Assert.All(export.Classes.Where(c => export.Labels.Name(c.Id) == "Opts"), c => Assert.True(c.IsExternal));
    }

    [Fact]
    public void ObjectInitializer_OnRefType_WithoutInitializer_IsHostData()
    {
        var refSource = """
            public class Opts
            {
                public int x;
            }

            public static class Host
            {
                public static void send(Opts opts) { }
            }
            """;
        var source = """
            public static class Game
            {
                public static void Run()
                {
                    Host.send(new Opts());
                }
            }
            """;

        var result = Checker.Check([source], null, [refSource]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
        // A --ref class is a host type and is not emitted as an IL class.
        var export = IlExport.Export([source], referenceSources: [refSource]);
        Assert.Empty(export.Diagnostics);
        Assert.All(export.Classes.Where(c => export.Labels.Name(c.Id) == "Opts"), c => Assert.True(c.IsExternal));
    }

    // A nested initializer, as in C#, assigns to / calls Add on the existing member (it does not
    // call new). A struct member is written in place.
    [Fact]
    public void ObjectInitializer_NestedInitializer_AssignsIntoExistingMembers()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            public struct Pos { public int X; public int Y; }
            public class Inner
            {
                public int A;
                public List<int> Items = new List<int>();
            }
            public class Outer
            {
                public Inner Child = new Inner();
                public Pos P;
            }
            public static class Test
            {
                public static string Run()
                {
                    var o = new Outer { Child = { A = 1, Items = { 7, 8 } }, P = { X = 3, Y = 4 } };
                    return o.Child.A + "|" + o.Child.Items.Count + "|" + o.Child.Items[1] + "|" + o.P.X + "|" + o.P.Y;
                }
            }
            """, "Test.Run()");
        Assert.Equal("1|2|8|3|4", result);
    }

    // The braces of one element hold the arguments of one Add call: List and HashSet have no Add of two arguments (CS1501), and the braces are never empty (CS1920).
    // One argument converts to the element type as the element without braces does
    [Theory]
    [InlineData("new List<int> { { 1, 2 } }", "error CS1501: No overload for method 'Add' takes 2 arguments")]
    [InlineData("new List<int> { 1, { 2, 3, 4 } }", "error CS1501: No overload for method 'Add' takes 3 arguments")]
    [InlineData("new HashSet<int> { { 1, 2 } }", "error CS1501: No overload for method 'Add' takes 2 arguments")]
    [InlineData("new Holder { Items = { { 1, 2 } } }", "error CS1501: No overload for method 'Add' takes 2 arguments")]
    [InlineData("new List<int> { { } }", "error CS1920: Element initializer cannot be empty")]
    [InlineData("new HashSet<int> { 1, { } }", "error CS1920: Element initializer cannot be empty")]
    [InlineData("new List<int> { { \"a\" } }", "error CS0029:")]
    public void CollectionInitializer_BracedElement_ThatAddDoesNotTake_IsRejected(string creation, string expected)
    {
        var source = """
            using System.Collections.Generic;
            public class Holder { public List<int> Items = new List<int>(); }
            public class T { public static object Test() => CREATION; }
            """.Replace("CREATION", creation);
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains(expected));
        Assert.DoesNotContain(result.Errors, error => error.Contains("error CS1061:"));
    }

    // One object initializer sets each member at most once, also inside a nested initializer (CS1912)
    [Theory]
    [InlineData("new Box { X = 1, X = 7 }")]
    [InlineData("new Box { P = 1, X = 2, P = 7 }")]
    [InlineData("new Pair { A = 1, A = 7 }")]
    [InlineData("new Outer { In = { X = 1, X = 7 } }")]
    public void ObjectInitializer_SameMemberTwice_IsCS1912(string creation)
    {
        var source = """
            public class Box { public int X; public int P { get; set; } }
            public struct Pair { public int A; }
            public class Outer { public Box In = new Box(); }
            public class T { public static object Test() => CREATION; }
            """.Replace("CREATION", creation);
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1912:"));
    }

    [Fact]
    public void ObjectInitializer_SameNameInOuterAndNestedInitializer_IsAccepted()
    {
        var source = """
            public class Box { public int X; public Box In; }
            public class T { public static object Test() => new Box { X = 1, In = new Box { X = 7 } }; }
            """;
        var result = Checker.Check([source]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
