namespace TinyCs.Backends.Tests;

// `x is T?` on a `T?` input tests the same thing as `x is T`: true only when the input has a value.
// The expected values are the stdout of running the same program on CoreCLR
public class NullableTypeTestDifferentialTests
{
    [CFact]
    public void IsNullableType_NullableInput_ChecksValue()
    {
        var output = Backends.AssertParity("""
            using System;
            public struct S { public int X; }
            public enum E { A, B }
            public class P
            {
                static int calls;
                static int? Next(int? v) { calls++; return v; }
                static string F(bool b, int k) => b ? "a" : "b";
                public static void Main()
                {
                    int? n = null;
                    int? m = 1;
                    float? f = null;
                    float? g = 1.5f;
                    bool? t = null;
                    bool? u = false;
                    E? e = null;
                    E? d = E.B;
                    S? s = null;
                    S? r = new S { X = 2 };
                    bool b = (n is int?);
                    Console.WriteLine(b);
                    b = (m is int?);
                    Console.WriteLine(b);
                    Console.WriteLine(((n is int?) ? "a" : "b") + ((m is int?) ? "a" : "b"));
                    Console.WriteLine(F(n is int?, 0) + F(m is int?, 0));
                    Console.WriteLine(((f is float?) ? "a" : "b") + ((g is float?) ? "a" : "b"));
                    Console.WriteLine(((t is bool?) ? "a" : "b") + ((u is bool?) ? "a" : "b"));
                    Console.WriteLine(((e is E?) ? "a" : "b") + ((d is E?) ? "a" : "b"));
                    Console.WriteLine(((s is S?) ? "a" : "b") + ((r is S?) ? "a" : "b"));
                    Console.WriteLine(((n is int) ? "a" : "b") + ((m is int) ? "a" : "b"));
                    Console.WriteLine(((Next(null) is int?) ? "a" : "b") + ((Next(3) is int?) ? "a" : "b") + calls);
                    if (!(n is int?)) Console.WriteLine("none");
                    if (m is int?) Console.WriteLine("some");
                }
            }
            """, "P");
        Assert.Equal("False\nTrue\nba\nba\nba\nba\nba\nba\nba\nba2\nnone\nsome", output);
    }
}
