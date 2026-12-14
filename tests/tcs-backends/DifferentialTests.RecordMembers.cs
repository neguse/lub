namespace TinyCs.Backends.Tests;

// Members declared in the body of a record class: instance fields and auto properties (with and without initializers, which may read the
// positional parameters, also from a lambda), computed properties, and properties with accessor bodies. Their fields take part in == and are copied
// by `with`, as the members C# synthesizes for a record. The expected values are the stdout of running the same program on CoreCLR
public class RecordMembersDifferentialTests
{
    [CFact]
    public void RecordClassBody_FieldsAndPropertiesTakePartInEqualityAndWith()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public record R(int X)
            {
                public int Y = X * 2;
                public string Tag { get; init; } = "t" + X;
                public int Z { get; set; }
                private int _hidden = 1;
                public int Sum => X + Y + Z;
                public int Hidden { get { return _hidden; } set { _hidden = value * 10; } }
                public void Bump() { Y = Y + 1; }
            }
            public record H(int X)
            {
                public List<int> Items = new List<int>();
                public Func<int> Get = () => X + 100;
            }
            public record G<T>(T First) { public T Second; public int Count { get; set; } public T Copy = First; }
            public record struct S(int X) { public int Y = X * 3; public string Z { get; set; } = "s" + X; }
            public static class P
            {
                static int Calls;
                static int Next() { Calls = Calls + 1; return Calls; }
                public static void Main()
                {
                    var a = new R(3);
                    var b = new R(3);
                    Console.WriteLine(a.Y + " " + a.Tag + " " + a.Sum + " " + a.Hidden);
                    Console.WriteLine((a == b) + " " + (a != b));
                    b.Z = 1;
                    Console.WriteLine((a == b) + " " + b.Sum);
                    b.Z = 0;
                    b.Bump();
                    Console.WriteLine(a == b);
                    b.Y = 6;
                    b.Hidden = 1;
                    Console.WriteLine((a == b) + " " + b.Hidden);
                    b.Hidden = 0;
                    Console.WriteLine(a == b);
                    var c = a with { Z = 5, Tag = "w" };
                    Console.WriteLine(c.X + " " + c.Y + " " + c.Tag + " " + c.Z + " " + c.Sum + " " + (c == a));
                    var d = new R(4) { Z = Next(), Tag = "i" + Next() };
                    Console.WriteLine(d.Z + d.Tag + " " + d.Y);
                    Console.WriteLine((a with { }) == a);
                    var h = new H(1);
                    var h2 = h with { };
                    Console.WriteLine((h2 == h) + " " + (h2.Items == h.Items) + " " + (new H(1) == h) + " " + h.Get() + " " + h2.Get());
                    h2.Items.Add(1);
                    Console.WriteLine(h.Items.Count);
                    var g1 = new G<string>("a") { Second = "b", Count = 2 };
                    var g2 = new G<string>("a") { Second = "b", Count = 2 };
                    Console.WriteLine((g1 == g2) + " " + g1.Second + g1.Count);
                    g2.Second = "c";
                    Console.WriteLine(g1 == g2);
                    var g3 = g1 with { Count = 7 };
                    Console.WriteLine(g3.First + g3.Second + g3.Count + g3.Copy);
                    var s = new S(4);
                    var s2 = s with { X = 1 };
                    Console.WriteLine(s.Y + s.Z + " " + s2.X + s2.Y + s2.Z + " " + (s == s2));
                }
            }
            """, "P");
        Assert.Equal("""
            6 t3 9 1
            True False
            False 10
            False
            False 10
            False
            3 6 w 5 14 False
            1i2 8
            True
            True True False 101 101
            1
            True b2
            False
            ab7a
            12s4 112s4 False
            """.ReplaceLineEndings("\n"), output);
    }
}
