namespace TinyCs.Tests;

// Static fields and static auto properties of struct / record struct are the same as for classes
// (pre-zeroed in the type's table, initializers after all type definitions). Execution results are
// covered by DifferentialTests.StructOperators. This file checks whether it builds
public class StructStaticFieldTests
{
    [Fact]
    public void StructStaticField_IsNotDiagnosed()
    {
        var result = Checker.Check(["""
            public struct S { public int V; public static int X = 1; public const int K = 5; }
            public record struct RS(int a) { public static readonly int Y = 2; }
            public struct T { public int V; public static int Count { get; set; } = 3; }
            public static class P
            {
                public static int Test() => S.X + S.K + RS.Y + T.Count;
            }
            """]);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    // C# has a separate value per closed type, and so has tcs
    [Fact]
    public void GenericStructStaticField_IsOnePerClosedType()
    {
        Assert.Equal("23", TestHelper.CompileAndRunVm("""
            public struct S<T> { public T V; public static int X = 1; }
            public static class P
            {
                public static int Test()
                {
                    S<int>.X += 1;
                    S<string>.X += 2;
                    return S<int>.X * 10 + S<string>.X;
                }
            }
            """, "P.Test()"));
    }
}
