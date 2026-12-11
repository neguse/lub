namespace TinyCs.Backends.Tests;

// Bodies that go through the bound tree (tests/tcs/BoundTreeTests.cs): what they evaluate, in what order, and where a null receiver is found,
// compared with the same program on CoreCLR
public class BoundOrderDifferentialTests
{
    private static string Program(string body) => $$"""
        using System;
        public class Box
        {
            public int F;
            public bool On;
            public Box Next;
            public static int Count;
            public int Plus(int v) { Console.WriteLine("Plus " + v); return F + v; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static bool C(bool v) { Console.WriteLine("C"); return v; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static void Run(Box b, Box none, int x)
            {
                {{body}}
                Console.WriteLine(x);
                Console.WriteLine(b.F);
                Console.WriteLine(Box.Count);
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Next = new Box();
                Run(b, null, 5);
            }
        }
        """;

    [Theory]
    [InlineData("x = b.F + T(1);")]
    [InlineData("x = T(1) + b.F;")]
    [InlineData("x = T(6) / T(2) - T(1) * b.F;")]
    [InlineData("b.F = T(2);")]
    [InlineData("b.F += T(2);")]
    [InlineData("b.Next.F -= T(2) + b.F; x = b.Next.F;")]
    [InlineData("B(b).F += T(2);")]
    [InlineData("B(b).F = T(2);")]
    [InlineData("Box.Count += T(2); Box.Count++; Box.Count -= b.Plus(T(1));")]
    [InlineData("x = b.Plus(T(1)) + b.Plus(b.F);")]
    [InlineData("x = B(b).Plus(T(1));")]
    [InlineData("if (C(false) && b.F + T(1) > 0) x = 1; else if (C(true) || T(2) > 0) x = 2;")]
    [InlineData("while (b.F + T(1) > x) x++;")]
    [InlineData("while (x > 0) { x--; if (x == 2) continue; if (x == 1) break; b.F += x; }")]
    public void Order_IsTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    // Where the null is found: after the value and the arguments, and before the value of a compound assignment
    [Theory]
    [InlineData("none.F = T(2);")]
    [InlineData("none.F += T(2);")]
    [InlineData("x = none.Plus(T(1));")]
    [InlineData("x = none.F + T(1);")]
    [InlineData("x = T(1) + none.F;")]
    [InlineData("x = T(1) / (x - 5) + T(2);")]
    [InlineData("b.Next.Next.F = T(1);")]
    public void Fault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Program(body), "P");
    }
}
