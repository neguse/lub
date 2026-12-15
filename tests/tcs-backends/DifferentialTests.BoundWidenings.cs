namespace TinyCs.Backends.Tests;

// A char, a byte and an enum where an int is expected, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundWideningsDifferentialTests
{
    private static string Widenings(string body) => $$"""
        using System;
        public enum K { A, B, C }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static char Ch(char c) { Console.WriteLine("Ch" + c); return c; }
            static byte By(byte b) { Console.WriteLine("By" + b); return b; }
            static K Ke(K k) { Console.WriteLine("Ke" + k); return k; }
            static string Text(string s) { Console.WriteLine("Text"); return s; }
            static int Run(bool shift, int key, char c, byte b, K k, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                Console.WriteLine(Run(true, 5, 'x', 3, K.B, 1));
                Console.WriteLine(Run(false, 7, 'q', 200, K.C, 2));
            }
        }
        """;

    // The integer is the same number whatever gives it: a literal, a local, a call, a conditional, a conditional in a conditional, a switch expression
    [Theory]
    [InlineData("x = (shift ? 'A' : 'a') + key - 4;")]
    [InlineData("x = c + key; int w = c; x += w + Ch(c) + T(1); x += (shift ? c : Ch('z')) + (key > 6 ? Ch('a') : shift ? 'b' : c);")]
    [InlineData("int v = shift ? c : Ch(c); int u = key > 6 ? (shift ? 'p' : c) : 'r'; char d = shift ? c : 'z'; x = v + u + d + (d = Ch('m'));")]
    [InlineData("x = b + key + By(b) + (shift ? b : By(9)); int w = b; int v = shift ? By(4) : b; x += w + v;")]
    [InlineData("x = (int)k + (int)Ke(k) + (int)(shift ? k : K.C) + (int)(key > 6 ? Ke(K.A) : shift ? K.B : k); int w = (int)(shift ? Ke(k) : K.A); x += w;")]
    [InlineData("K e = (K)(shift ? T(1) : 2); char d = (char)(shift ? b : By(66)); x = (int)e + d + (key switch { 5 => c, 7 => Ch('y'), _ => 'n' });")]
    [InlineData("string s = Text(null); char n = 'n'; x = (shift ? c : n) + T(1) + (s == null ? Ch('e') : 'f');")]
    public void Widenings_AreTheSameNumberAsOnCoreClr(string body)
    {
        Backends.AssertParity(Widenings(body), "P");
    }
}
