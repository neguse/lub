namespace TinyCs.Backends.Tests;

// A struct with more leaves than an 8-bit operand counts, as a field of a class, a static and a captured variable: leaves past the 256th are read and
// written one at a time and with the whole struct, the same as on .NET (a field or static instruction names its leaf through its import,
// docs/tcs/vm-design.md §7.1)
public class FieldLeavesDifferentialTests
{
    [CFact]
    public void LeavesPastThe256th_OfAFieldAStaticAndACell_MatchDotnet()
    {
        var fields = string.Join(" ", Enumerable.Range(0, 300).Select(i => $"public int F{i};"));
        var output = Backends.AssertParity($$"""
            using System;
            public struct Big { {{fields}} }
            public sealed class Holder { public int Before; public Big B; public int After; }
            public static class P
            {
                static Big S;
                public static void Main()
                {
                    var h = new Holder();
                    h.B.F0 = 1; h.B.F255 = 2; h.B.F256 = 3; h.B.F299 = 4; h.After = 5;
                    Big b = h.B; b.F299 += 10; h.B = b;
                    Console.WriteLine(h.B.F0 + " " + h.B.F255 + " " + h.B.F256 + " " + h.B.F299 + " " + h.After);
                    S = h.B; S.F256 = 30;
                    Console.WriteLine(S.F0 + " " + S.F256 + " " + S.F299);
                    Big c = S; c.F298 = 7;
                    Func<int> read = () => c.F298 + c.F299;
                    c.F299 = 100;
                    Console.WriteLine(read());
                }
            }
            """, "P");
        Assert.Equal("1 2 3 14 5\n1 30 14\n107", output);
    }
}
