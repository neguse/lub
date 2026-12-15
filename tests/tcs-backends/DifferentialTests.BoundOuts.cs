namespace TinyCs.Backends.Tests;

// out arguments, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundOutsDifferentialTests
{
    private static string Outs(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Box
        {
            public int F;
            public Dictionary<string, int> Map = new Dictionary<string, int>();
            public bool Get(int k, out int v) { Console.WriteLine("Get " + k); v = F + k; return v > 3; }
            public void Two(out int a, out string b) { Console.WriteLine("Two"); a = F; b = "two"; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static string K(string v) { Console.WriteLine("K" + v); return v; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static Dictionary<string, int> D(Dictionary<string, int> d) { Console.WriteLine("D"); return d; }
            static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
            static void Text(string s) { Console.WriteLine(s); }
            static void Say(float f) { Console.WriteLine(f); }
            static bool Div(int a, int b, out int q, out int r)
            {
                Console.WriteLine("Div " + a + " " + b);
                q = 0;
                r = 0;
                if (b == 0) return false;
                q = a / b;
                r = a % b;
                if (q > r) q += r - r;
                return true;
            }
            static void Fill(int n, out int sum, out string text)
            {
                sum = 0;
                text = "";
                for (int i = 0; i < n; i++) { sum += i; text += i; }
                if (sum > 3) sum--;
            }
            static int Run(Box b, Box none, Dictionary<string, int> noMap, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Map["a"] = 1;
                b.Map["b"] = 20;
                Console.WriteLine(Run(b, null, null, 5));
                Console.WriteLine(b.F + " " + b.Map.Count);
            }
        }
        """;

    [Theory]
    // Dictionary.TryGetValue: the receiver, the key, then the call writes found and the value (the default value when the key is not there)
    [InlineData("if (b.Map.TryGetValue(K(\"a\"), out var v)) x = v; if (!b.Map.TryGetValue(K(\"z\"), out v)) x += v + 100;")]
    [InlineData("int v = 9; bool f = D(b.Map).TryGetValue(K(\"b\"), out v) && v > T(5); if (f) x = v; b.Map.TryGetValue(\"zz\", out _); if (b.Map.TryGetValue(\"zz\", out v) || v == 0) x++;")]
    [InlineData("var names = new Dictionary<int, string>(); names[T(1)] = K(\"one\"); if (names.TryGetValue(T(1), out string s) && !names.TryGetValue(2, out var none2)) Text(s + (none2 == null));")]
    // int.TryParse and float.TryParse
    [InlineData("int n; if (int.TryParse(K(\"42\"), out n)) x = n; if (!int.TryParse(\"4x\", out n)) x += n + 1; if (float.TryParse(K(\"1.5\"), out float f) && f > 1f) x += 10; Say(f); if (!float.TryParse(\"\", out f)) Say(f);")]
    // A method of the program: the arguments, the check of the receiver, then the call writes its value and the out values
    [InlineData("if (b.Get(T(1), out int v)) x = v; if (B(b).Get(T(-5), out v)) x = 0; else x += v;")]
    [InlineData("int a; string s; b.Two(out a, out s); x = a; Text(s); b.Two(out _, out var t); Text(t); B(b).Two(out a, out _); x += a;")]
    [InlineData("Fill(T(4), out var sum, out var text); x = sum; Text(text); Fill(0, out sum, out _); x += sum;")]
    // A local an out argument writes is read before and after the call in the same expression
    [InlineData("int y = x; x = y + (Div(y, T(2), out y, out var r) ? y : r) + r + y;")]
    [InlineData("int q = 1; x = G(q, Div(7, 2, out q, out _) ? q : 0) + q;")]
    [InlineData("int q = 9; int r = 8; x = G(q + r, G(r, Div(T(17), x, out q, out r) ? q : 0)) + r;")]
    [InlineData("int y = x; while (Div(y, 2, out y, out var r) && y > 0) T(r); x = y;")]
    [InlineData("int q; if (Div(x, T(0), out q, out _) || Div(x, T(2), out q, out _)) x = q + 1;")]
    [InlineData("int q = 0; x = Div(T(9), T(4), out q, out var r) ? q + r : (Div(1, 1, out q, out r) ? 1 : 2); x += q;")]
    public void Outs_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Outs(body), "P");
    }

    [Theory]
    [InlineData("if (noMap.TryGetValue(K(\"a\"), out var v)) x = v;")]
    [InlineData("x = T(1) + (noMap.TryGetValue(K(\"a\"), out var v) ? v : 0) + T(2);")]
    [InlineData("if (none.Get(T(1), out var v)) x = v;")]
    [InlineData("none.Two(out var a, out _); x = a;")]
    [InlineData("x = T(1) + (Div(T(4), T(0), out var q, out _) ? 1 : 2) / q + T(3);")]
    [InlineData("x = int.TryParse(K(\"0\"), out var n) ? T(1) / n : T(2);")]
    public void OutFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Outs(body), "P");
    }
}
