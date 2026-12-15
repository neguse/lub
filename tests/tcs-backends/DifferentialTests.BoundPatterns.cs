namespace TinyCs.Backends.Tests;

// is, switch statements, switch expressions, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundPatternsDifferentialTests
{
    // Run is called twice, with a Sq and then a Tri as the first shape
    private static string Patterns(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape
        {
            public int W;
            public string Name;
            public Sq Next;
            public K Kind;
            public int Sides { get { Console.WriteLine("Sides"); return 4; } }
            public int Area { get { Console.WriteLine("Area " + W); return W * W; } }
        }
        public class Tri : IShape
        {
            public K Kind;
            public int Sides { get { return 3; } }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static bool C(bool v) { Console.WriteLine("C" + v); return v; }
            static IShape S(IShape s) { Console.WriteLine("S"); return s; }
            static string N(string s) { Console.WriteLine("N" + s); return s; }
            static void Text(string s) { Console.WriteLine(s); }
            static int Run(IShape sq, IShape tri, IShape none, K k, string name, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var sq = new Sq();
                sq.W = 3;
                sq.Name = "a";
                sq.Next = new Sq();
                sq.Next.W = 7;
                var tri = new Tri();
                tri.Kind = K.B;
                Console.WriteLine(Run(sq, tri, null, K.B, "n", 5));
                Console.WriteLine(Run(tri, sq, null, K.C, null, 0));
                Console.WriteLine(sq.W + " " + sq.Next.W);
            }
        }
        """;

    [Theory]
    // A type pattern, and its variable
    [InlineData("if (sq is Sq q) x = q.W; if (tri is Sq r) x += 100; else if (tri is Tri t && t.Kind == K.B) x += 10; if (none is Sq n) x = -1;")]
    [InlineData("if (S(sq) is Sq q && q.W > T(1)) x = q.W; if (!(S(none) is Tri)) x++; if (S(tri) is not null) x += 2; if (S(none) is null) x += 4;")]
    [InlineData("bool b = sq is Sq q && q.W > T(2); if (b) x = (tri is Tri t ? t.Sides : 0) + (sq is Sq q3 ? q3.W : T(7)); x += S(tri) is Tri t2 ? T(t2.Sides) : T(0);")]
    [InlineData("IShape cur = sq; while (cur is Sq q && x < 20) { x += q.W; cur = q.Next; }")]
    [InlineData("if (C(false) && S(sq) is Sq q && q.W > T(0)) x = 1; if (C(true) || S(sq) is Sq) x += 2;")]
    // Constants, relations, not, and, or: the input is evaluated once
    [InlineData("if (k is K.A or K.C) x = 1; if (k is not K.B) x += 2; if (x is > 0 and < 10 or 100) x += T(5); if (T(x) is 0 or 5 or > 20) x = 9;")]
    [InlineData("if (name is \"n\" or \"m\") x = 1; if (name is not null and not \"zz\") x += 2; if (N(name) is null) x += 4; float f = x; if (f is 5f or > 6.5f) x += 8; bool on = x > 3; if (on is true) x += 16;")]
    [InlineData("float z = 0f; float nan = z / z; if (nan is float.NaN) x += 1; if (!(z is float.NaN)) x += 2; if (nan is not float.NaN) x += 4;")]
    // A property pattern reads each member once, after the test of the object
    [InlineData("if (sq is Sq { W: 3, Name: \"a\" or \"b\" }) x = 1; if (sq is Sq { Area: > 5 } big) x += big.W; if (tri is { Sides: 3 }) x += 10; if (none is { }) x = -1; if (sq is not { Sides: 4 }) x += 1000;")]
    [InlineData("if (S(sq) is Sq { Next: { W: 7 } }) x += 100; if (S(sq) is Sq { Area: 9 or 49, Sides: 4 }) x += 1; if (S(tri) is Sq { Area: > 0 }) x += 2;")]
    // A switch statement: the first section with a case that matches, the default when none does, and the breaks
    [InlineData("switch (k) { case K.A: x = 1; break; case K.B: case K.C: if (x > 3) { x = T(2); break; } x = T(3); break; default: x = 4; break; }")]
    [InlineData("switch (T(x)) { case 0: Text(\"zero\"); break; case 7: Text(\"seven\"); x++; break; } switch (name) { case \"n\": x += 1; break; case null: x += 2; break; default: x += 3; break; }")]
    [InlineData("switch (x) { default: x = 9; break; case 5: x = 1; break; case 0: x = 2; break; } switch (x) { case 1: default: x += 10; break; case 2: x = 0; break; }")]
    [InlineData("switch (S(sq)) { case Sq q when q.W > T(5): x = 1; break; case Sq q2 when C(q2.W == 3): x = q2.W; break; case Tri t: x = t.Sides; break; case null: x = -1; break; }")]
    [InlineData("for (int i = 0; i < 6; i++) { switch (i) { case 0: continue; case 1: x += 1; break; case 2: if (x > 100) break; x += 2; break; case 4: return x; default: { x += 10; break; } } x += 100; }")]
    [InlineData("switch (k) { case K.B: while (true) { x++; if (x > 7) break; } x += 10; break; default: switch (x) { case 0: x = 50; break; default: if (x == 0) break; x = 60; break; } x++; break; }")]
    [InlineData("switch (x) { case < 0: x = -1; break; case 0 or 1: x = 10; break; case > 1 and < 6: x = 20; break; default: x = 30; break; }")]
    [InlineData("switch (sq) { case Sq { W: 0 }: x = 1; break; case Sq { W: > 2, Kind: K.A } s2: x = s2.W * 2; break; case { Sides: 3 }: x = 3; break; default: x = 4; break; }")]
    // A `when` writes the local the switch is over: the input was evaluated once, before the first test
    [InlineData("switch (x) { case 5 when (x = T(0)) > 0: x = 1; break; case 0: x = 2; break; case 5: x += 3; break; default: x = 7; break; }")]
    [InlineData("switch (T(x)) { default: x++; break; } switch (S(none)) { case null: break; }")]
    // A switch expression evaluates the arm it chooses, and nothing of the others
    [InlineData("x = k switch { K.A => T(1), K.B => T(2), _ => T(3) }; Text(x switch { 0 => \"zero\", > 0 and < 5 => \"few\", 5 or 6 => \"some\", _ => \"many\" });")]
    [InlineData("x = S(sq) switch { Sq q when q.W > T(1) => q.W, Tri t => t.Sides, _ => 0 } + T(1);")]
    [InlineData("x = T(1) + (name switch { \"n\" => T(2), null => T(3), _ => T(4) }) + T(5) + x;")]
    [InlineData("Text(x switch { 5 => sq switch { Sq q => \"sq\" + q.W, _ => \"?\" }, _ => \"other\" }); int y = 0; x = x switch { 5 => (y = T(1)), _ => (y = T(2)) + 1 }; x += y;")]
    [InlineData("x = x + (x switch { 5 => x = T(9), _ => x++ }) + x;")]
    public void Patterns_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Patterns(body), "P");
    }

    [Theory]
    // No arm matches
    [InlineData("x = T(1); x = k switch { K.A => 1, K.C => 3 };")]
    [InlineData("x = T(1) + (name switch { \"zz\" => 1 }) + T(2);")]
    // The chosen arm, a `when` and a member of a property pattern fault where they are evaluated
    [InlineData("x = x switch { 5 => T(1) / (x - 5), _ => 0 };")]
    [InlineData("switch (sq) { case Sq q when q.Next.Next.W > T(0): x = 1; break; default: x = 2; break; }")]
    [InlineData("if (S(sq) is Sq q && q.Next.Next.W == T(1)) x = 1;")]
    [InlineData("if (S(sq) is Sq { Next: { Next: { W: 0 } } }) x = 1; x = T(1) / x;")]
    [InlineData("if (none is Sq { W: 0 }) x = 1; x = T(1) / (x - 5);")]
    public void PatternFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Patterns(body), "P");
    }
}
