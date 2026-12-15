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
            static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
            static int Run(Box b, Box none, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Next = new Box();
                Console.WriteLine(Run(b, null, 5));
                Console.WriteLine(b.F);
                Console.WriteLine(Box.Count);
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
    // An assignment in the position of a value: a local is read before and after the write in the same expression
    [InlineData("x = x + (x = 7);")]
    [InlineData("x = (x = 7) + x;")]
    [InlineData("x = G(x, x++) + x;")]
    [InlineData("x = G(x++, x) + x;")]
    [InlineData("x = G(++x, x--) + x;")]
    [InlineData("x = x++ + x++; x += x++; x -= --x;")]
    [InlineData("int y; int z; z = y = T(2) + x; x += y + z; x = (y = x) + (z = y) + y + z;")]
    [InlineData("x = b.Plus(x = T(2)) + x;")]
    [InlineData("x = b.F++ + ++b.F; x += b.F; x += b.Next.F-- + --B(b).Next.F;")]
    [InlineData("x = (b.F = T(4)) + b.F + (B(b).F += T(2)) * 2 + (b.Next.F = b.F);")]
    [InlineData("x = (Box.Count = T(3)) + Box.Count++ + ++Box.Count + (Box.Count -= T(1));")]
    [InlineData("while ((x -= 2) > 0) T(x); while (x++ < 3) T(x);")]
    [InlineData("if ((x = T(0)) > 0 && (x = T(9)) > 0) x = 1; else if ((x = T(3)) > 0 || (x = T(8)) > 0) x += 100;")]
    [InlineData("x = C(true) ? (x = T(1)) + x : (x = T(2)); x = x + (C(false) ? x++ : --x) + x;")]
    [InlineData("float f = 1.5f; float g = f++ + (f *= 2f); if (g == 6.5f && f == 5f) x = 1; string s = \"a\"; string t = (s += \"b\") + s; if (t == \"abab\") x += 2; bool on = false; if ((on = C(true)) && on) x += 4;")]
    // An operand a backend names twice (the left of `??`, the input of a type test) is evaluated once
    [InlineData("x = (B(none) ?? B(b)).F + (B(b) ?? B(none)).F; object o = B(b); if (B(b) is Box) x++; if (!(B(none) is Box)) x += 2;")]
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
    // The write of an assignment in the position of a value finds the null where the statement does
    [InlineData("x = (none.F = T(2)) + T(3);")]
    [InlineData("x = none.F++ + T(1);")]
    [InlineData("x = G(T(1), ++none.F);")]
    [InlineData("x = (none.F += T(1)) + T(2);")]
    [InlineData("x = (x = T(1)) / (x - 1) + T(2);")]
    public void Fault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Program(body), "P");
    }
}
