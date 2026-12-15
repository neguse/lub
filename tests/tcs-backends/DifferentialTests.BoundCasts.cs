namespace TinyCs.Backends.Tests;

// Casts, as, object, ??, with, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundCastsDifferentialTests
{
    private static string Casts(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape
        {
            public int W;
            public Sq Next;
            public int Sides { get { Console.WriteLine("Sides"); return 4; } }
        }
        public class Tri : IShape { public int Sides { get { return 3; } } }
        public record Pt(int X, int Y, string Tag, Pt Next);
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static float Fl(float f) { Console.WriteLine("Fl" + f); return f; }
            static string N(string s) { Console.WriteLine("N" + s); return s; }
            static IShape S(IShape s) { Console.WriteLine("S"); return s; }
            static object O(object o) { Console.WriteLine("O"); return o; }
            static Pt Q(Pt p) { Console.WriteLine("Q"); return p; }
            static int Use(object o) { if (o is Sq q) return q.W; if (o is string) return 100; if (o == null) return -1; return 7; }
            static void Show(Pt p) { Console.WriteLine(p.X + " " + p.Y + " " + p.Tag + " " + (p.Next == null)); }
            static int Run(IShape sq, IShape tri, IShape none, object boxed, string name, string noName, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var sq = new Sq();
                sq.W = 3;
                Console.WriteLine(Run(sq, new Tri(), null, sq, "n", null, 5));
                Console.WriteLine(sq.W);
            }
        }
        """;

    [Theory]
    // A cast of a number: a float to an int goes toward zero, and an enum, a char and a byte are their int
    [InlineData("float f = Fl(2.7f); x = (int)f + (int)Fl(-2.7f) + (int)(x * 1.5f) + (int)K.C + (int)'a'; float g = (float)x / (float)T(2); if (g > 1f) x++; K k = (K)T(1); if (k == K.B) x += (int)k; char c = (char)T(65); x += c + (int)c; Console.WriteLine(g);")]
    // A cast of a reference is checked at run time, and null is of every type
    [InlineData("Sq q = (Sq)sq; x = q.W + ((Sq)S(sq)).W + ((IShape)q).Sides; object o = (object)tri; Tri t = (Tri)o; x += t.Sides + ((IShape)boxed).Sides; string s = (string)O(name); Console.WriteLine(s); Sq no = (Sq)none; if (no == null) x++; if ((string)O(noName) == null) x++;")]
    // as, to an interface
    [InlineData("IShape i = boxed as IShape; IShape j = O(name) as IShape; x = i.Sides + (j == null ? 10 : 0) + ((O(null) as IShape) == null ? 100 : 0) + (S(tri) as IShape).Sides;")]
    // An object: a reference is the same object, and a number and a bool go to a box
    [InlineData("object a = x; object b = name; object c = sq; object d = 2.5f; object e = x > 3; x = Use(a) + Use(b) + Use(c) + Use(O(null)) + Use(d) + Use(e) + Use(T(1)) + Use(N(\"s\")); if (a == b || c == boxed) x++; if (a != a) x += 1000; var l = new List<object>(); l.Add(sq); l.Add(name); l.Add(1); x += l.Count + Use(l[T(0)]);")]
    // The patterns of an object
    [InlineData("if (boxed is Sq q && q.W > T(1)) x = q.W; if (O(name) is string s) Console.WriteLine(s); if (boxed is not Tri and not null) x++; if (boxed is Sq { W: 3 } big) x += big.W; if (O(noName) is string) x = -9;")]
    [InlineData("switch (O(tri)) { case Sq q2: x = 0; break; case IShape i when i.Sides == T(3): x += 30; break; case string s2: x = -5; break; case null: x = -1; break; default: x = 99; break; } Console.WriteLine(O(x) switch { string t => t, null => \"null\", _ => \"other\" });")]
    // ?? evaluates its right operand only when the left one is null
    [InlineData("string s = noName ?? N(\"d\"); string t = name ?? N(\"never\"); x = (s + t).Trim().Split('d').Length; IShape sh = none ?? S(tri); x += sh.Sides + (none ?? sq ?? tri).Sides; List<int> li = null; x += (li ?? new List<int>()).Count; s = noName ?? (x++ > 0 ? \"p\" : \"q\"); Console.WriteLine(s + x + (name ?? (x++ > 0 ? \"p\" : \"q\")) + x);")]
    // with copies the record, then evaluates the values in order
    [InlineData("var p = new Pt(T(1), T(2), N(\"a\"), null); var q = p with { X = T(9) }; var r = Q(q) with { Y = q.X + T(1), Tag = N(\"r\"), Next = p with { } }; Show(p); Show(q); Show(r); Show(r.Next); x = r.Y; var s = p with { X = p.X + 1, Y = p.X + 2 }; Show(s); Show(s with { Next = s, X = x++, Y = x });")]
    [InlineData("Console.WriteLine(nameof(x) + nameof(Sq) + nameof(sq) + nameof(K.B));")]
    public void Casts_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Casts(body), "P");
    }

    [Theory]
    [InlineData("x = T(1); Sq q = (Sq)tri; x = T(2);")]
    [InlineData("x = T(1) + ((Sq)S(tri)).W + T(2);")]
    [InlineData("Tri t = (Tri)boxed; x = T(1);")]
    [InlineData("IShape i = (IShape)O(name); x = T(1);")]
    [InlineData("string s = (string)boxed; x = T(1);")]
    [InlineData("x = T(1) + ((Sq)none).W + T(2);")]
    [InlineData("Pt no = null; var r = no with { X = T(1) }; x = T(2);")]
    [InlineData("Pt no = null; var r = Q(no) with { X = T(1), Y = T(2) }; x = T(3);")]
    [InlineData("x = (none as IShape).Sides + T(1);")]
    [InlineData("x = T(1) + (none ?? S(none)).Sides;")]
    public void CastFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Casts(body), "P");
    }
}
