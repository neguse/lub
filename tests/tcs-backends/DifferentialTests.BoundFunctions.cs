namespace TinyCs.Backends.Tests;

// Function values: lambdas, method groups, calls of a function value, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundFunctionsDifferentialTests
{
    private static string Functions(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Fb
        {
            public int F;
            public Func<int, int> Fn;
            public Action Act;
            public static Func<int, int> Shared;
            public Func<int, int> Prop { get { Console.WriteLine("Prop"); return Fn; } }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static Fb B(Fb b) { Console.WriteLine("B"); return b; }
            static int Twice(int v) { Console.WriteLine("Twice " + v); return v * 2; }
            static void Show(int v) { Console.WriteLine("Show " + v); }
            static int Apply(Func<int, int> f, int v) { Console.WriteLine("Apply " + v); return f(v); }
            static int Both(Func<int, int> f, Func<int, int> g, int v) { return f(v) * 100 + g(v); }
            static void Do(Action a) { Console.WriteLine("Do"); a(); }
            static Func<int, int> Adder(int n) { return v => v + n; }
            static Func<int> Counter() { int c = 0; return () => ++c; }
            static Func<int, int> Pick(Func<int, int> f) { Console.WriteLine("Pick"); return f; }
            static int Run(Fb b, Fb none, Func<int, int> nothing, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Fb();
                b.F = 3;
                Console.WriteLine(Run(b, null, null, 5));
                Console.WriteLine(b.F);
            }
        }
        """;

    [Theory]
    // A function value has the variable, not its value: it sees a later write, and its write is seen
    [InlineData("int y = 1; Func<int, int> f = v => v + y; x = f(1); y = 10; x += f(1); Action up = () => { y += 5; }; up(); up(); x += y + f(0);")]
    [InlineData("int y = 1; Func<int> get = () => y; Action<int> set = v => y = v; set(T(4)); x = get() + y; y++; x += get(); Do(() => y *= 2); x += get();")]
    // A call between two operands writes a local they read: the read before the call is the value before the write
    [InlineData("int y = 1; x = y + Apply(v => { y = y + 10; return v; }, T(1)) + y;")]
    [InlineData("int y = 1; Action up = () => y++; x = y + T(y) + y; Func<int, int> g = v => { up(); return v; }; x += y + g(T(2)) + y; x += y * 10 + Apply(g, y) + y;")]
    [InlineData("int y = 2; Action up = () => { y = y * 3; }; b.Act = up; x = y - B(b).F + y; b.Act(); x = y + (y = T(1)) + y; Do(b.Act); x += y;")]
    // The function value that writes the local reads it too, and so does another one
    [InlineData("int y = 1; Func<int, int> f = null; f = v => v <= 0 ? y : y + f(v - (y = y + 1) + 1) + y; x = f(2); Func<int> other = () => y + Apply(f, 1) + y; x += other();")]
    // A parameter and a local of a function value, written by a function value inside it
    [InlineData("Func<int, Func<int>> make = n => { int k = n; Func<int> step = () => { n++; k += n; return k; }; return () => n + step() + k + step() + n; }; var one = make(T(1)); var two = make(T(10)); x = one() + two() + one();")]
    // Each call of the method that makes the function value has its own variable
    [InlineData("var a = Counter(); var c = Counter(); x = a() + a() * 10 + c() * 100 + a() * 1000; var add = Adder(T(3)); x += add(T(4)) + Adder(1)(2);")]
    // The value called, then the arguments, then the call. A function value in a field, a static field and a property
    [InlineData("b.Fn = Twice; x = b.Fn(T(1)) + B(b).Fn(T(2)); Fb.Shared = v => v - T(7); x += Fb.Shared(T(3)); x += b.Prop(T(4)) + Pick(Twice)(T(5)) + Pick(b.Fn)(x);")]
    [InlineData("Func<int, int> f = Twice; Func<int, int> g = v => v + 1; x = Both(f, g, T(2)) + Both(v => v + x, Twice, x) + Apply(Twice, T(1)); Action<int> show = Show; show(x); f = g; x = f(x);")]
    // A function value that is null, compared and replaced
    [InlineData("if (nothing == null) x++; Func<int, int> twice = Twice; Func<int, int> f = nothing ?? twice; x += f(x); f = x > 0 ? nothing : f; if (f != null) x = -1; b.Act = null; if (b.Act == null && b.Fn == null) x += 100;")]
    // Function values in a collection, and the statements of a function value
    [InlineData("var fs = new List<Func<int, int>>(); for (int i = 0; i < 3; i++) { int k = i; fs.Add(v => v * 10 + k); } fs.Add(Twice); foreach (var f in fs) x += f(T(1)); x += fs[T(0)](2) + fs[fs.Count - 1](T(3));")]
    [InlineData("Func<int, int> f = v => { int s = 0; for (int i = 0; i < v; i++) { if (i == 3) continue; s += i; if (s > 20) break; } while (s > 30) s--; return s + x; }; x = f(T(4)) + f(9); Func<int, string> name = v => { if (v > 5) return \"big\"; return \"small\" + v; }; Console.WriteLine(name(x) + name(T(2)));")]
    [InlineData("Func<int, bool> even = v => v % 2 == 0; Func<object, int> len = o => o is string s ? s.Split('b').Length : -1; Func<string, int> parse = t => int.TryParse(t, out var n) ? n : -1; x = (even(T(4)) ? 1 : 0) + len(\"abc\") + len(null) + parse(\"12\") + parse(\"x\");")]
    public void Functions_AreInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(Functions(body), "P");
    }

    // A null function value is found at the call, after the value called and the arguments are evaluated
    [Theory]
    [InlineData("x = T(1) + nothing(T(2)) + T(3);")]
    [InlineData("x = b.Fn(T(1));")]
    [InlineData("x = B(b).Fn(T(1)) + T(2);")]
    [InlineData("x = none.Fn(T(1));")]
    [InlineData("b.Act(); x = T(1);")]
    [InlineData("x = Fb.Shared(T(1));")]
    [InlineData("x = Pick(nothing)(T(1));")]
    [InlineData("x = Apply(nothing, T(1));")]
    [InlineData("Func<int, int> f = v => v / (v - 2); x = f(T(1)) + f(T(2)) + T(3);")]
    [InlineData("int y = 1; Action up = () => y--; x = y + Apply(v => { up(); return v / y; }, T(1)) + y;")]
    public void FunctionFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(Functions(body), "P");
    }
}
