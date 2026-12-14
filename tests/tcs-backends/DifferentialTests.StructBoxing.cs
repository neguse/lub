namespace TinyCs.Backends.Tests;

// Putting a struct into object / interface (boxing) is outside the subset. C does not accept it, so both backends stop with the same
// TCS1001, also where the generic code a struct type argument closes converts the type parameter to its interface constraint.
// A struct as a type argument with an interface constraint is otherwise a struct: calls through the constraint run on the variable, as in .NET
public class StructBoxingDifferentialTests
{
    [Theory]
    [InlineData("object o = new M { X = 3 };", "StructBoxing")]
    [InlineData("IShape s = new M { X = 3 };", "StructBoxing")]
    [InlineData("var o = (object)new M();", "StructBoxing")]
    [InlineData("Console.WriteLine(new M());", "StructBoxing")]
    [InlineData("foreach (IShape s in new List<M> { new M() }) Console.WriteLine(s.Area());", "StructBoxing")]
    [InlineData("Console.WriteLine(G.Box(new M { X = 3 }).Area());", "conversion from M to IShape")]
    public void StructBoxing_BothBackendsStopWithDiagnostic(string statement, string rule)
    {
        var program = $$"""
            using System;
            using System.Collections.Generic;
            public interface IShape { int Area(); }
            public struct M : IShape { public int X; public int Area() => X * X; }
            public static class G { public static int AreaOf<T>(T x) where T : IShape => x.Area(); public static IShape Box<T>(T x) where T : IShape => x; }
            public class Holder<T> where T : IShape { public int Count; }
            public static class P
            {
                public static void Main()
                {
                    {{statement}}
                }
            }
            """;
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([program], "P"),
                     () => Backends.EmitC([program], "P"),
                 })
        {
            var ex = Assert.Throws<InvalidOperationException>(run);
            Assert.Contains($"error TCS1001: unsupported syntax: {rule}", ex.Message);
        }
    }

    [CFact]
    public void StructWithInterfaceConstraint_CallsRunOnTheVariable()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public interface ICounter { void Inc(); int Get(); int Count { get; } }
            public struct S : ICounter
            {
                public int N;
                public void Inc() { N = N + 1; }
                public int Get() => N;
                public int Count => N * 10;
            }
            public record struct R(int A) : ICounter { public int B; public void Inc() { B = B + A; } public int Get() => B; public int Count => A; }
            public class Holder<T> where T : ICounter
            {
                public T V;
                public readonly T Ro;
                public List<T> Items = new List<T>();
                public int Bump() { V.Inc(); V.Inc(); return V.Get(); }
                public int BumpRo() { Ro.Inc(); return Ro.Get(); }
                public int BumpItem() { Items.Add(V); var x = Items[0]; x.Inc(); return Items[0].Get() * 100 + x.Get(); }
            }
            public static class P
            {
                static int Twice<T>(T x) where T : ICounter { x.Inc(); x.Inc(); return x.Get() + x.Count; }
                static int Copied<T>(T x) where T : struct, ICounter { var copy = x; copy.Inc(); return x.Get() * 10 + copy.Get(); }
                static int Sum<T>(List<T> xs) where T : ICounter { int s = 0; foreach (var x in xs) s += x.Get(); return s; }
                public static void Main()
                {
                    var s = new S();
                    Console.WriteLine(Twice(s) + " " + s.N);
                    Console.WriteLine(Copied(s) + " " + Twice(new R(3)));
                    var h = new Holder<S>();
                    Console.WriteLine(h.Bump() + " " + h.V.N + " " + h.BumpRo() + " " + h.Ro.N + " " + h.BumpItem());
                    var hr = new Holder<R> { V = new R(2) };
                    Console.WriteLine(hr.Bump() + " " + hr.V.B);
                    Console.WriteLine(Sum(new List<S> { new S { N = 1 }, new S { N = 2 } }));
                }
            }
            """, "P");
        Assert.Equal("22 0\n1 9\n2 2 0 0 203\n4 4\n3", output);
    }
}
