namespace TinyCs.Tests;

// The diagnostics of a compile are sorted by (file in the order the host gave them, start offset, code, message), and a diagnostic that is the same
// in all of these is reported once. A construct that fails to bind is an error type, a body with no node for it, or a statement with an error, and what
// follows from it reports nothing more: a diagnostic that only an earlier error caused does not exist
public class DiagnosticOrderTests
{
    // The C# error of the binder (CS0029) and the refusal of the subset checks (TCS1001) at one place are sorted by code, two refusals there by message.
    // The four `+` and `*` nodes that start at `3000000000u` refuse UIntArithmetic once. b.cs is given first, so its diagnostics come first
    [Fact]
    public void Diagnostics_AreSortedByFileStartCodeAndMessage_AndDeduplicated()
    {
        var result = Checker.Check(
            [
                """
                public static class B
                {
                    public static uint M(uint d) { string s = 3000000000u; return 3000000000u * d + d * 2u + d; }
                }
                """,
                "public static class A { public static int N() => Missing; }",
            ],
            ["b.cs", "a.cs"]);

        Assert.Equal(
            [
                "b.cs(3,47): error CS0029: Cannot implicitly convert type 'uint' to 'string'",
                "b.cs(3,47): error TCS1001: unsupported syntax: UIntRange",
                "b.cs(3,67): error TCS1001: unsupported syntax: UIntArithmetic",
                "b.cs(3,67): error TCS1001: unsupported syntax: UIntRange",
                "b.cs(3,85): error TCS1001: unsupported syntax: UIntArithmetic",
                "a.cs(1,50): error CS0103: The name 'Missing' does not exist in the current context",
            ],
            result.Errors);
    }

    public static TheoryData<string, string[]> Cascades => new()
    {
        // An expression whose type is an error: its member, its call and the conversion of its value report nothing more
        {
            """
            public static class P
            {
                public static int Run()
                {
                    var made = Missing.Make();
                    int n = made.Size;
                    return n + made.Count();
                }
            }
            """,
            ["(5,20): error CS0103: The name 'Missing' does not exist in the current context"]
        },
        // A member with a default implementation needs no implementation, and an explicit implementation implements its member (no CS0535)
        {
            """
            public interface IShape { int Area() => 0; }
            public interface ICount { int Count(); }
            public class Square : IShape, ICount { int ICount.Count() => 4; }
            """,
            [
                "(1,27): error TCS1001: unsupported syntax: InterfaceDefaultMember",
                "(3,44): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation",
            ]
        },
        // A refused local function is a local of an error type in its block: a call of it is not an unknown name
        {
            """
            public static class P
            {
                public static int Run(int n)
                {
                    int Twice(int v) => v * 2;
                    return Twice(n);
                }
            }
            """,
            ["(5,13): error TCS1001: unsupported syntax: LocalFunctionStatement"]
        },
        // A value that goes to a place of a refused type (the return of a host type) has no node and no refusal of its own
        {
            """
            using System.IO;
            public static class P
            {
                static Stream Open() => null;
            }
            """,
            ["(4,12): error TCS1002: unsupported API: System.IO.Stream"]
        },
        // A refused type is an error type: the initializer, the indexing and the default value of a multidimensional array or a wide tuple report nothing more
        {
            """
            public static class P
            {
                public static int Run()
                {
                    int[,] grid = new int[2, 2] { { 1, 2 }, { 3, 4 } };
                    grid[0, 1] = 5;
                    var more = new int[,] { { 6 } };
                    (int, int, int, int, int, int, int, int) wide = default;
                    return grid[1, 1] + more[0, 0] + wide.Item1;
                }
            }
            """,
            [
                "(5,9): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(5,32): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(7,24): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(8,9): error TCS1001: unsupported syntax: TupleArity",
            ]
        },
        // A member of a BCL type outside the subset is a member that type has, also where a property pattern names it: no C# error about a missing member
        {
            """
            using System.Collections.Generic;
            public static class P
            {
                public static bool Run(ICollection<int> c)
                {
                    return c is { Count: 3 };
                }
            }
            """,
            ["(6,23): error TCS1002: unsupported API: System.Collections.Generic.ICollection<T>.Count"]
        },
        // A statement the binder has no node for is reported once: by the layer that refused the form (no "conversion from int to long", no "pattern constant")
        {
            """
            public static class P
            {
                public static bool Run(object o)
                {
                    long x = 1;
                    return o is 5;
                }
            }
            """,
            [
                "(5,9): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
                "(6,21): error TCS1001: unsupported syntax: BoxedValuePattern(int)",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Cascades))]
    public void ADiagnosticOnlyAnEarlierErrorCaused_DoesNotExist(string source, string[] expected)
    {
        Assert.Equal(expected, Checker.Check([source]).Errors);
    }

    // A C# error does not hide a refusal elsewhere: `tcs check` reports the `as` the binder has no node for beside it
    [Fact]
    public void ACSharpError_DoesNotHideARefusalElsewhere()
    {
        var result = Checker.Check(["""
            public static class Q
            {
                public static int Bad() { string s = 1; return 0; }
                public static object Box() { object o = new Q2(); return o as Q2; }
            }
            public class Q2 { }
            """]);

        Assert.Equal(
            [
                "(3,42): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(4,62): error TCS1001: unsupported syntax: as Q2",
            ],
            result.Errors);
    }

    // A C# error does not hide what assemble refuses elsewhere: a call of a Main that collects is reported beside it
    [Fact]
    public void ACSharpError_DoesNotHideWhatAssembleRefuses()
    {
        var result = Checker.Check(["""
            using System;
            public static class P
            {
                public static void Main() { GC.Collect(); }
                public static void Again() { Main(); }
                public static int Bad() { string s = 1; return 0; }
            }
            """]);

        Assert.Equal(
            [
                "(5,34): error TCS1001: unsupported syntax: CallToCollectingMain",
                "(6,42): error CS0029: Cannot implicitly convert type 'int' to 'string'",
            ],
            result.Errors);
    }
}
