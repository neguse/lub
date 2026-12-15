namespace TinyCs.Backends.Tests;

// An assignment to a local whose value reads that local: every kind of value reads all of what it reads before the local takes the value,
// whatever registers or variables a backend computes it in. The expected values are the stdout of running the same program on CoreCLR
public class SelfAssignDifferentialTests
{
    [CFact]
    public void ALocalAssignedAValueThatReadsIt_TakesTheValueOfItsOldValue()
    {
        var output = Backends.AssertParity("""
            using System;
            public struct Pair { public int A; public int B; public Pair(int a, int b) { A = a; B = b; } }
            public record struct Rp(int A, int B);
            public class P
            {
                static int F(int x) { return x * 2 + 1; }
                static Pair Swap(Pair p) { return new Pair(p.B, p.A); }
                public static void Main()
                {
                    int x = 3; x = F(x) + x; Console.WriteLine(x);
                    bool b = true; bool c = false; b = c && b || !b; Console.WriteLine(b);
                    b = !b && (b || c); Console.WriteLine(b);
                    int? n = 5; n = n + n * 2; Console.WriteLine(n);
                    n = -n; Console.WriteLine(n);
                    int? none = null; none = none ?? n; Console.WriteLine(none);
                    Pair p = new Pair(1, 2); p = new Pair(p.B, p.A); Console.WriteLine(p.A + "," + p.B);
                    p = Swap(p); Console.WriteLine(p.A + "," + p.B);
                    (int, int) t = (1, 2); t = (t.Item2, t.Item1); Console.WriteLine(t.Item1 + "," + t.Item2);
                    int y = 4; y = y > 3 ? y - 1 : y + 1; Console.WriteLine(y);
                    string s = "a"; s = s + s + "b"; Console.WriteLine(s);
                    float f = 1.5f; f = (int)f + f; Console.WriteLine(f);
                    Pair? np = new Pair(1, 2); np = np.HasValue ? new Pair(np.Value.B, np.Value.A) : np; Console.WriteLine(np.Value.A + "," + np.Value.B);
                    Rp r = new Rp(1, 2); r = r with { A = r.B, B = r.A }; Console.WriteLine(r.A + "," + r.B);
                    object o = "x"; o = o is string q ? (object)(q + "y") : o; Console.WriteLine(o);
                    bool? tri = true; tri = tri & !tri; Console.WriteLine(tri);
                }
            }
            """, "P");
        Assert.Equal("""
            10
            False
            False
            15
            -15
            -15
            2,1
            1,2
            2,1
            3
            aab
            2.5
            2,1
            2,1
            xy
            False
            """, output);
    }
}
