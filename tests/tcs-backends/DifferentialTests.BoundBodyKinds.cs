namespace TinyCs.Backends.Tests;

// Every kind of body: expression bodies, initial values, default values, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundBodyKindsDifferentialTests
{
    private const string Kinds = """
        using System;
        using System.Collections.Generic;
        public class C
        {
            public static int Seq;
            // An initial value of a static does not print: when it runs is not the same on .NET
            public static int First = Next() * 10 + Next();
            public static List<int> Made = new List<int> { Next(), Next() * Next() };
            public int A = P.T(5);
            public List<int> Items = new List<int> { P.T(1), P.T(2) + P.T(3) };
            public Func<int, int> Inc = v => v + P.T(6);
            public string Name { get; set; } = "n" + P.T(7);
            public C Other = null;
            public static int Next() => ++Seq;
            public int Twice => A * 2 + P.T(8);
            public int Prop { get => A + P.T(9); set => A = value + P.T(10); }
            public C(int x) => A = A + x + P.T(11);
            public int Sum(int k = 5, string s = null) => A + k + P.T(12) + (s == null ? 1 : 0);
            public void Bump() => A++;
            public void Twist() => Prop = Twice + P.T(13);
            public bool Try(string s, out int n) => int.TryParse(s, out n) && n > P.T(A);
            public void Give(out int n) => n = A + P.T(14);
            public static C operator +(C a, C b) => new C(a.A + b.A + P.T(15));
        }
        public static class P
        {
            public static int T(int v) { Console.WriteLine("T" + v); return v; }
            static C Add(C a, C b) { return a + b; }
            public static void Main()
            {
                var c = new C(100);
                Console.WriteLine(c.A + " " + c.Items.Count + " " + c.Items[1] + " " + c.Name + " " + (c.Other == null));
                Console.WriteLine(c.Inc(1) + c.Twice + c.Prop);
                c.Prop = 3;
                c.Bump();
                c.Twist();
                Console.WriteLine(c.Sum() + c.Sum(1, "s"));
                if (c.Try("999", out var n)) Console.WriteLine(n);
                c.Give(out int g);
                Console.WriteLine(g + Add(c, c).A);
                Console.WriteLine(C.First + " " + C.Made[0] + " " + C.Made[1] + " " + C.Seq);
                C none = null;
                Console.WriteLine(none.Twice);
            }
        }
        """;

    [Fact]
    public void EveryKindOfBody_IsInTheOrderOfCoreClr()
    {
        Backends.AssertFaultParity(Kinds, "P");
    }
}
