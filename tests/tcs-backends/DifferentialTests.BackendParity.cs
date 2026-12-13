namespace TinyCs.Backends.Tests;

// Forms one backend used to refuse while the other ran them: both run them now, and give what .NET gives.
// The expected values are the stdout of running the same program on CoreCLR
public class BackendParityDifferentialTests
{
    [CFact]
    public void PropertyPattern_ReadsTheCountOfACollection()
    {
        var output = Backends.AssertParity("""
            using System; using System.Collections.Generic;
            public static class P {
              static string F(List<int> l) { return l is { Count: 0 } ? "empty" : l is { Count: > 1 } ? "many" : "one"; }
              static bool A(int[] a) { return a is { Length: 2 }; }
              static bool D(Dictionary<string, int>? d) { return d is { Count: 1 }; }
              static bool H(HashSet<int> h) { return h is { Count: 0 }; }
              static bool Q(Queue<int> q) { return q is { Count: 0 }; }
              public static void Main() {
                List<int>? none = null;
                Console.WriteLine(F(new List<int>()) + F(new List<int> { 1 }) + F(new List<int> { 1, 2 }) + (none is { Count: 0 }));
                Console.WriteLine(A(new int[2]) + " " + A(new int[3]) + " " + D(null) + " " + D(new Dictionary<string, int> { { "a", 1 } }) + " " + H(new HashSet<int>()) + " " + Q(new Queue<int>()));
              }
            }
            """, "P");
        Assert.Equal("emptyonemanyFalse\nTrue False False True True True", output);
    }

    [CFact]
    public void NullableValue_AsAnObject_IsTheBoxOfItsValueOrNull()
    {
        var output = Backends.AssertParity("""
            using System;
            public static class P {
              static object? Box(int? n) { object? o = n; return o; }
              static string Show(object? o) { return o == null ? "null" : "int " + (int)o; }
              public static void Main() {
                int? none = null; float? f = 1.5f; bool? t = true; float? nf = null;
                object? of = f; object? ot = t; object? on = nf;
                Console.WriteLine(Show(Box(5)) + ", " + Show(Box(none)) + ", " + (float)of! + ", " + (bool)ot! + ", " + (on == null));
                object?[] all = new object?[] { none, 3 };
                Console.WriteLine(Show(all[0]) + " " + Show(all[1]) + " " + (Box(7) == null) + " " + ((int)Box(7)! == 7));
              }
            }
            """, "P");
        Assert.Equal("int 5, null, 1.5, True, True\nnull int 3 False True", output);
    }

    [CFact]
    public void FacadeCall_IsTheSameRuntimeFunction()
    {
        // The facade of the .NET library takes its own Dictionary, so .NET is not run: the two backends give the same
        var output = Backends.AssertBackendParity(["""
            public static class P
            {
                public static void Main()
                {
                    var dict = new System.Collections.Generic.Dictionary<string, int> { { "a", 1 } };
                    System.Console.WriteLine(TinySystem.Dict.ContainsKey(dict, "a"));
                }
            }
            """], "P");
        Assert.Equal("True", output);
    }

    [CTheory]
    [InlineData("uint")]
    [InlineData("ushort")]
    [InlineData("short")]
    [InlineData("sbyte")]
    public void IntegerTypes_RunAsOneInteger(string type)
    {
        var output = Backends.AssertParity("""
            using System; using System.Collections.Generic;
            public enum E : TT { A = 1, B = 2 }
            public class Holder { public TT F; public TT[] A = new TT[2]; public List<TT> L = new List<TT>(); public TT? N; }
            public static class P {
              static int G(TT u) { return (int)u + 1; }
              static TT Id(TT u) { return u; }
              public static void Main() { var h = new Holder(); TT x = 3; h.F = x; h.A[1] = x; h.L.Add(Id(x)); h.N = x; E e = E.B;
                Console.WriteLine(G(h.F) + " " + (int)h.F + " " + (int)h.A[0] + (int)h.A[1] + (int)h.L[0] + " " + (h.N == x) + " " + (x < h.F) + " " + (x == 3) + " " + (int)e + " " + h.F + " " + h.N + " " + e); }
            }
            """.Replace("TT", type), "P");
        Assert.Equal("4 3 033 True False True 2 3 3 B", output);
    }
}
