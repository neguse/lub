namespace TinyCs.Backends.Tests;

// What the IL writes as statements: a loop that tests after its body, a call that also writes places, the elements of a new collection,
// the initial value of a field, a switch a break leaves in the middle, and a condition whose operands run code or can fault.
// What each evaluates, in what order, and where it faults, compared with the same program on CoreCLR
public class IlShapeDifferentialTests
{
    private static string Program(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Box
        {
            public int F;
            public Box Next;
            public List<int> Items = new List<int>();
            public int[] Arr = new int[2];
            public bool On;
            public HashSet<int>? Maybe;
            public bool Flag(int n) { Console.WriteLine("Flag" + n); return On; }
        }
        public class Made
        {
            public List<int> Xs = new List<int> { P.T(20), P.T(21) };
            public Dictionary<int, int> Map = new Dictionary<int, int> { { P.T(30), P.T(31) } };
            public HashSet<int> Set = new HashSet<int> { P.T(40), P.T(41), P.T(40) };
            public Func<int, int> Twice = v => P.T(v) * 2;
            public Func<int, int> Thrice = v => P.T(v) * 3;
            public int Sum = P.T(50) + P.Parse("7");
        }
        public static class P
        {
            public static int T(int n) { Console.WriteLine("T" + n); return n; }
            public static bool Yes(int n) { Console.WriteLine("Yes" + n); return true; }
            public static bool No(int n) { Console.WriteLine("No" + n); return false; }
            public static int Parse(string s) { int v; if (!int.TryParse(s, out v)) v = -1; return v; }
            public static bool Split(int n, out int half, out int rest) { half = n / 2; rest = n - half; Console.WriteLine("Split" + n); return n > 1; }
            static int Run(Box b, Box none)
            {
                int x = 0;
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box { F = 3, Next = new Box { F = 4, On = true } };
                Console.WriteLine(Run(b, null));
            }
        }
        """;

    [Theory]
    // A loop that tests after its body: the test runs after every turn, also one that continues
    [InlineData("do { x++; if (x == 2) continue; T(x); } while (x < b.F + T(0));")]
    [InlineData("do { x++; if (x > 1) break; } while (Yes(x) && b.Next.Flag(x));")]
    [InlineData("int n = 0; do { n++; do { x += n; } while (x < T(3)); } while (n < T(2));")]
    // A call that also writes places
    [InlineData("int h; int r; bool ok = Split(T(5), out h, out r); x = h * 10 + r + (ok ? 100 : 0);")]
    [InlineData("int h; if (Split(b.F + T(1), out h, out var r) && Split(h, out var h2, out _)) x = h2 + r;")]
    [InlineData("if (int.TryParse(\"1\" + T(2), out var v) && b.Items.Count == 0) x = v; var d = new Dictionary<string, int> { { \"k\", T(3) } }; if (d.TryGetValue(\"k\", out var w)) x += w;")]
    // The elements of a new collection, in order
    [InlineData("var l = new List<int> { T(1), b.F, T(2) }; var a = new int[] { T(3), b.Next.F, T(4) }; x = l[1] + a[1];")]
    [InlineData("var d = new Dictionary<int, string> { { T(1), \"a\" + T(2) }, { T(3), \"b\" } }; x = d.Count; Console.WriteLine(d[1] + d[3]);")]
    [InlineData("var s = new HashSet<int> { T(1), b.F, T(1), T(2) }; x = s.Count; foreach (var v in s) Console.WriteLine(v);")]
    // A function a built-in method calls is its last argument: it is checked by the call, after the arguments before it
    [InlineData("var l = new List<int> { T(3), T(1), T(2) }; Func<int, Comparison<int>> by = k => (p, q) => (p - q) * k; l.Sort(by(T(-1))); x = l[0] * 100 + l.FindIndex(v => v == T(1)) * 10 + l.RemoveAll(v => v > T(1));")]
    // A loop over a set that a field of an annotated type has
    [InlineData("b.Maybe = new HashSet<int> { T(1), T(2) }; foreach (var v in b.Maybe) x += T(v) * 10; foreach (var v in b.Next.Maybe ?? b.Maybe) x += v;")]
    // The initial value of a field runs when the object is made, in the order of the fields
    [InlineData("T(1); var m = new Made(); T(2); x = m.Xs[0] + m.Map[30] + m.Set.Count + m.Twice(3) + m.Thrice(1) + m.Sum;")]
    // A switch that a break leaves in the middle
    [InlineData("for (int i = 0; i < 4; i++) { switch (i) { case 0: x += T(1); break; case 1: if (b.F > T(2)) break; x += 100; break; default: if (i == 3) { x += T(9); break; } x += 10; break; } T(i); }")]
    [InlineData("while (x < 3) { switch (x) { case 1: x += 5; continue; default: x++; break; } T(x); }")]
    // A condition whose operands run code: each one runs only when the ones before it do not decide
    [InlineData("if (Yes(1) && b.Next.Flag(2) || No(3)) x = 1; else x = 2;")]
    [InlineData("if (No(1) && b.Next.Flag(2) || No(3)) x = 1; else x = 2;")]
    [InlineData("if (!(No(1) || b.Flag(2)) && Yes(3)) x = 1; else x = 2;")]
    [InlineData("if ((Yes(1) || Yes(2)) && (No(3) || b.Next.Flag(4))) x = 1;")]
    [InlineData("while (x < 5 && (b.Next.Flag(x) || No(x))) x += 2;")]
    [InlineData("for (int i = 0; i < 3 && Yes(i) && !(i == 1 && b.Flag(i)); i++) x += i;")]
    [InlineData("bool r = No(1) || b.Next.Flag(2) && Yes(3); x = r ? T(4) : T(5);")]
    [InlineData("x = (b.Next != null && b.Next.F > T(1)) ? b.Next.F + T(2) : T(3);")]
    [InlineData("var q = b.Next.Next; x = q != null && q.Flag(1) ? 1 : q == null || q.Flag(2) ? 2 : 3;")]
    public void Statements_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    [Theory]
    [InlineData("do { x++; } while (x < none.F + T(0));")]
    [InlineData("do { T(x); x++; } while (Yes(x) && none.Flag(x));")]
    [InlineData("int h; int r; Split(none.F, out h, out r);")]
    [InlineData("int h; int r; Split(T(1) / x, out h, out r);")]
    [InlineData("var l = new List<int> { T(1), none.F, T(2) };")]
    [InlineData("var a = new int[] { T(1), b.Arr[T(5)], T(2) };")]
    [InlineData("var d = new Dictionary<int, int> { { T(1), T(2) }, { T(1), T(3) } };")]
    [InlineData("var s = new HashSet<int> { T(1), none.F, T(2) };")]
    [InlineData("T(1); foreach (var v in b.Maybe) x += T(v);")]
    [InlineData("switch (T(1)) { case 1: if (none.F > 0) break; x = 1; break; default: break; }")]
    [InlineData("if (Yes(1) && none.Flag(2) || No(3)) x = 1;")]
    [InlineData("if (No(1) || (Yes(2) && none.F > T(3))) x = 1;")]
    [InlineData("while (Yes(x) && none.Next.Flag(1)) x++;")]
    [InlineData("x = Yes(1) ? none.F + T(2) : T(3);")]
    [InlineData("object o = 1.5f; x = T(1) + (int)o + T(2);")]
    [InlineData("object o = \"s\"; var l = new List<int> { T(1), (int)o, T(2) };")]
    public void TheirFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Program(body), "P");
    }
}
