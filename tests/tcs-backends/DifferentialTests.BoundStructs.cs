namespace TinyCs.Backends.Tests;

// Structs in bodies that go through the bound tree: where a value is copied (a change to the copy is not seen in the original),
// where a place is written (a change through the place is seen), in what order the operands of a place are evaluated and where it faults,
// compared with the same program on CoreCLR
public class BoundStructsDifferentialTests
{
    private static string Program(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public struct V
        {
            public int X;
            public int Y;
            public V(int x, int y) { X = x; Y = y; }
            public void Inc() { X++; }
            public void S0() { Y = 0; }
            public int Bump(int d) { X += d; return X; }
            public readonly int Sum() { return X + Y; }
            public int P { get { return X; } set { X = value; } }
            public int Counted { get { X++; return X; } }
            public V Moved(int d) { var c = this; c.X += d; return c; }
            public static V Make(int a) { return new V(a, a); }
            // `this` of a struct is the variable the method is called on: a read of it before something in the same expression writes it is the value before
            public int Mix() { return Q.G(X, Bump(1)) + Q.G(Bump(1), X); }
            public int Self() { return Q.G(X, X = 7) + Q.G(X++, X) + Q.G(Y, Y += 2); }
            public V Kept() { var c = this; X = 0; return c; }
            public int Whole() { return Q.Take(this) + X + Q.G(Q.Take(this), Bump(3)); }
        }
        public struct Seg { public V A; public V B; public Seg(V a, V b) { A = a; B = b; } public void Swap() { var t = A; A = B; B = t; } }
        public record struct RP(int A, int B);
        public readonly struct RO { public readonly int N; public RO(int n) { N = n; } public int Twice() { return N * 2; } }
        public class Holder
        {
            public V Val;
            public Seg S;
            public readonly V Fixed = new V(7, 7);
            public static V Shared;
            public V Auto { get; set; }
            public V[] Arr = new V[3];
            public List<V> Items = new List<V>();
            public Holder Next;
            public int Touch() { Console.WriteLine("Touch"); Val.X = 100; return 1; }
        }
        public static class Q
        {
            public static int Take(V v) { int was = v.X; v.X = 99; return was; }
            public static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static Holder H(Holder h) { Console.WriteLine("H"); return h; }
            static V Echo(V v) { return v; }
            static int Take(V v) { return Q.Take(v); }
            static int G(int a, int b) { return Q.G(a, b); }
            static void Show(V v) { Console.WriteLine(v.X + "," + v.Y); }
            static int Run(Holder h, Holder none, V a, int x)
            {
                {{body}}
                Show(a);
                Show(h.Val);
                Show(h.S.A);
                Show(h.S.B);
                Show(h.Arr[1]);
                Show(Holder.Shared);
                return x;
            }
            public static void Main()
            {
                var h = new Holder();
                h.Val = new V(3, 4);
                h.Arr[1] = new V(5, 6);
                h.Items.Add(new V(8, 9));
                h.Next = new Holder();
                Holder.Shared = new V(0, 0);
                Console.WriteLine(Run(h, null, new V(1, 2), 5));
                Show(h.Items[0]);
                Show(h.Auto);
                Show(h.Fixed);
            }
        }
        """;

    // Every copy point: what is done to the copy is not done to the original
    [Theory]
    // The initial value of a local, and an assignment to a local
    [InlineData("var b = a; b.X = 10; Show(b); V c; c = a; c.Y = 20; Show(c);")]
    // An assignment into a field, a static field, an element, a property
    [InlineData("h.Val = a; a.X = 50; h.Val.Y = 60;")]
    [InlineData("Holder.Shared = a; a.X = 50; Holder.Shared.Y = 60;")]
    [InlineData("h.Arr[1] = a; a.X = 50; h.Arr[1].Y = 60; h.Arr[2] = h.Arr[1]; h.Arr[2].X = 70; Show(h.Arr[2]);")]
    [InlineData("h.Auto = a; a.X = 50; var got = h.Auto; got.Y = 60; Show(got); Show(h.Auto);")]
    [InlineData("h.S.A = a; h.S.B = h.S.A; h.S.B.X = 30; a.Y = 40;")]
    // An argument, a returned value, a value read from a place
    [InlineData("x = Take(a); x += Take(h.Val) + Take(h.Arr[1]);")]
    [InlineData("var c = Echo(a); c.X = -1; Show(c); var d = Echo(h.Val); d.X = -2; Show(d);")]
    [InlineData("var e = h.Arr[1]; e.X = 0; Show(e); var f = h.S.A; f.Y = 9; Show(f); var g = h.Items[0]; g.X = 1; Show(g);")]
    // Elements of a new List, of an array and of a tuple
    [InlineData("var l = new List<V> { a, h.Val }; a.X = 50; h.Val.X = 51; Show(l[0]); Show(l[1]); var r = new V[] { a }; a.Y = 52; Show(r[0]); var t = (a, 1); a.X = 53; Show(t.Item1);")]
    [InlineData("h.Items.Add(a); a.X = 50; Show(h.Items[1]); h.Items[0] = a; a.X = 51; Show(h.Items[0]);")]
    // The variable of a foreach and the parameter of a function value
    [InlineData("foreach (var it in h.Items) { var q = it; q.X = 0; Show(q); } foreach (var it in h.Arr) { var q = it; q.Y = 1; Show(q); }")]
    [InlineData("Func<V, int> f = v => { v.X = 77; return v.X; }; x = f(a) + f(h.Val) + f(h.Arr[1]);")]
    // The value of an assignment in the position of a value, of a conditional, of a switch expression
    [InlineData("V c; var d = c = a; d.X = 9; c.Y = 8; Show(c); Show(d);")]
    [InlineData("var c = x > 0 ? a : h.Val; c.X = 9; Show(c); var d = x switch { 5 => h.Val, _ => a }; d.Y = 8; Show(d);")]
    // A with on a record struct, a default value, a new value
    [InlineData("var p = new RP(1, 2); var q = p with { B = 5 }; Console.WriteLine(p.B + q.B); Console.WriteLine(p == q); Console.WriteLine(p != q); Console.WriteLine(q == new RP(1, 5));")]
    [InlineData("var d = default(V); d.X = 1; Show(d); var z = new V(); z.Y = 2; Show(z); a = default; h.Val = new V();")]
    public void ACopy_IsAValueOfItsOwn(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    // A place: what is written through it stays
    [Theory]
    [InlineData("a.X = 10; a.Y += 5; a.X++; x = a.X-- + --a.Y;")]
    [InlineData("h.Val.X = 10; h.Val.Y += 5; h.S.A.X = 1; h.S.B.Y -= 2; h.S.A.X++;")]
    [InlineData("h.Arr[1].X = 10; h.Arr[1].Y *= 2; h.Arr[T(2)].X = T(3); h.Arr[2].Y++; Show(h.Arr[2]);")]
    [InlineData("Holder.Shared.X = 4; Holder.Shared.Y += 3; Holder.Shared.Inc();")]
    // A method and an accessor called on a variable work on the variable
    [InlineData("a.Inc(); x = a.Bump(2); h.Val.Inc(); x += h.Val.Bump(T(1)); h.Arr[1].Inc(); x += h.Arr[1].Bump(3); h.S.A.Inc(); h.S.Swap();")]
    [InlineData("a.P = 5; a.P += 2; x = a.P; h.Val.P = T(6); h.Arr[1].P++; x += a.Counted + a.Counted + h.Val.Counted;")]
    // Called on a value they work on a copy: what they write is dropped
    [InlineData("h.Items[0].Inc(); x = h.Items[0].Bump(5); h.Auto.Inc(); x += h.Auto.Bump(1); h.Fixed.Inc(); x += h.Fixed.Bump(2); Echo(a).Inc(); x += V.Make(4).Bump(1) + a.Moved(2).Bump(1);")]
    [InlineData("x = h.Items[0].Counted + h.Auto.Counted + h.Fixed.Counted + new RO(4).Twice();")]
    // A property pattern reads the members of a value: an accessor works on a copy of a member it reads and of an input that is not a local. A local input is the variable
    [InlineData("x = h is { Val: { Counted: 4 } } ? 1 : 0; x += h is { S: { A: { Counted: 1 } } } ? 2 : 0; x += a is { Counted: 2 } ? 4 : 0;")]
    [InlineData("x = h.Val is { Counted: 4 } ? 1 : 0; x += h.Arr[1] is { Counted: 6 } ? 2 : 0; x += Holder.Shared is { Counted: 1 } ? 4 : 0; x += h.S.A is { Counted: 1, Y: 0 } ? 8 : 0;")]
    [InlineData("switch (h.Val) { case { Counted: 4 }: x = 1; break; } x += h.Val switch { { Counted: 4 } => 2, _ => 0 }; V? n = h.Val; x += n is { Counted: 4 } ? 4 : 0; Show(n.Value);")]
    // A struct in a struct in an object: the whole path is one place
    [InlineData("var s = new Seg(a, h.Val); s.A.X = 20; s.B.Inc(); s.Swap(); Show(s.A); Show(s.B); h.S = s; s.A.Y = 0; h.S.A.Inc();")]
    // A struct parameter is the callee's own
    [InlineData("x = Take(a) + a.X; x += Take(h.Val) + h.Val.X;")]
    public void APlace_KeepsWhatIsWritten(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    // The order of the operands of a place, and a struct read before something changes it
    [Theory]
    [InlineData("x = G(a.X, a.Bump(1)); x += G(a.Bump(1), a.X);")]
    [InlineData("x = G(a.X, a.X = 7); x += G(a.X = 8, a.X) + G(a.X++, a.X);")]
    [InlineData("x = G(h.Val.X, h.Touch()); x += G(h.Touch(), h.Val.X);")]
    [InlineData("h.Val.X = h.Touch(); H(h).Val.X = T(1); H(h).Val.Y += T(2); H(h).S.A.X = T(3);")]
    [InlineData("H(h).Arr[T(1)].X = T(2); H(h).Arr[T(1)].Y += T(3); x = H(h).Arr[T(1)].Bump(T(4));")]
    [InlineData("x = H(h).Val.Bump(T(1)); H(h).Val.Inc(); x += H(h).Val.P; H(h).Val.P = T(2);")]
    [InlineData("x = Take(a) + G(a.X, Take(Echo(a)));")]
    [InlineData("var b = a; x = G(Take(b), b.Bump(T(1))) + b.X; Show(b);")]
    [InlineData("var l = new List<V> { a }; x = G(l[0].X, l[0].Bump(1)); Show(l[0]);")]
    [InlineData("Func<int> f = () => a.Bump(10); x = G(a.X, f()) + G(f(), a.X); Show(a);")]
    [InlineData("var t = (T(1), T(2)); x = t.Item1 * 10 + t.Item2; var u = (a, T(3)); a.X = 0; Show(u.Item1); x += u.Item2;")]
    [InlineData("x = a.Mix(); x += h.Val.Mix() + h.Arr[1].Mix(); x += h.Items[0].Mix();")]
    [InlineData("x = a.Self(); x += h.Val.Self(); var k = a.Kept(); Show(k); x += a.Whole() + h.Val.Whole();")]
    [InlineData("h.Arr[T(1)].P = T(2); h.Arr[1].S0(); x = h.Arr[T(2)].Bump(T(3)) + h.Arr[2].X; H(h).Arr[T(0)].Inc(); H(h).S.A.P += T(4); x += H(h).S.A.Counted;")]
    [InlineData("var p = new RP(T(1), T(2)); var q = p with { A = T(3), B = p.A + T(4) }; Console.WriteLine(q.A * 100 + q.B);")]
    public void TheOperandsOfAPlace_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    // Where a null object and an index out of range are found: the place of a struct is found before the value and the arguments
    [Theory]
    [InlineData("none.Val.X = T(1);")]
    [InlineData("none.Val.X += T(1);")]
    [InlineData("none.Val = Echo(a);")]
    [InlineData("none.S.A.X = T(1);")]
    [InlineData("none.Val.Inc();")]
    [InlineData("x = none.Val.Bump(T(1));")]
    [InlineData("x = none.Val.X + T(1);")]
    [InlineData("none.Val.P = T(1);")]
    [InlineData("h.Arr[T(7)].X = T(1);")]
    [InlineData("h.Arr[T(7)].X += T(1);")]
    [InlineData("x = h.Arr[T(7)].Bump(T(1));")]
    [InlineData("h.Arr[T(7)].Inc();")]
    [InlineData("none.Arr[T(1)].X = T(2);")]
    [InlineData("h.Next.Next.Val.X = T(1);")]
    [InlineData("x = G(T(1), none.Val.X);")]
    public void APlaceFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Program(body), "P");
    }
}
