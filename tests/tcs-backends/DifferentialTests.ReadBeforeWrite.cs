namespace TinyCs.Backends.Tests;

// A read of a variable that an operation later in the same expression writes: the read takes the value from before the operation,
// whether the variable is a local, a field of a struct local, or a field of a struct inside one, and whether the operation writes it
// as the receiver of a struct method, through out, or as a capture of a lambda. The expected values are the stdout of running the same program on CoreCLR
public class ReadBeforeWriteDifferentialTests
{
    [CFact]
    public void AVariableReadBeforeAnOperationThatWritesIt_GivesItsValueFromBeforeTheOperation()
    {
        var output = Backends.AssertParity("""
            using System;
            public struct S
            {
                public int F;
                public int Bump() { F++; return F; }
                public int Twice() { return F + Bump(); }
            }
            public struct O { public S In; public int G; public int BumpIn() { G += 3; return In.Bump(); } }
            public class P
            {
                static int Set(out int x) { x = 7; return 1; }
                static int Reset(out S s) { s = new S(); s.F = 100; return 1; }
                static int Pick(S s, int b) { return s.F * 100 + b; }
                public static void Main()
                {
                    S s = default; int y = s.F + s.Bump(); Console.WriteLine(y + " " + s.F);
                    s = default; Console.WriteLine(s.F == s.Bump());
                    s = default; Console.WriteLine(s.F < s.Bump() ? "lt" : "ge");
                    s = default; Console.WriteLine(s.F * 10 + s.Bump());
                    s = default; Console.WriteLine(s.F + "," + s.Bump());
                    s = default; Console.WriteLine(s.Twice());
                    s = default; y = Pick(s, s.Bump()); Console.WriteLine(y);
                    s = default; y = s.F + Reset(out s); Console.WriteLine(y + " " + s.F);
                    int x = 1; y = x + Set(out x); Console.WriteLine(y + " " + x);
                    x = 1; y = x * 3 + Set(out x); Console.WriteLine(y + " " + x);
                    int[] a = new int[3]; int i = 0; a[i] = Set(out i) + 1; Console.WriteLine(a[0] + "," + a[1] + " " + i);
                    O o = default; y = o.In.F + o.In.Bump(); Console.WriteLine(y);
                    o = default; y = o.In.F + o.BumpIn(); Console.WriteLine(y);
                    o = default; y = o.G + o.In.F + o.BumpIn() + o.G; Console.WriteLine(y);
                    int c = 1; Func<int> f = () => { c += 5; return c; }; y = c + f(); Console.WriteLine(y + " " + c);
                    S cs = default; Func<int> g = () => cs.Bump(); y = cs.F + g(); Console.WriteLine(y + " " + cs.F);
                }
            }
            """, "P");
        Assert.Equal("""
            1 1
            False
            lt
            1
            0,1
            1
            1
            1 100
            2 7
            4 7
            2,0 7
            1
            1
            4
            7 6
            1 1
            """, output);
    }
}
