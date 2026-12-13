namespace TinyCs.Backends.Tests;

// What a generic body does depends on its type arguments only where C# says so: the default value, `new T()`, the text of a value, a conversion,
// a member of an interface the parameter is limited to, a comparison with null. The overloads and operators the body names are decided once, on the generic body.
// The expected values are the stdout of running the same program on CoreCLR
public class InstantiateDifferentialTests
{
    [CFact]
    public void ValueAndReferenceArguments_DefaultsTextAndNull()
    {
        Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public enum Color { Red, Green }
            public struct P2 { public int X; public int Y; public override string ToString() => "(" + X + "," + Y + ")"; }
            public class Named { public string Name = "n"; public override string ToString() => "Named:" + Name; }
            public class Plain { }
            public static class G
            {
                public static T Zero<T>() => default!;
                public static bool IsNull<T>(T x) => x == null;
                public static bool NotNull<T>(T x) => null != x;
                public static string Text<T>(T x) => "<" + x + ">";
                public static string Hole<T>(T x) => $"{x}";
                public static string Called<T>(T x) where T : notnull => x.ToString() ?? "";
                public static object Boxed<T>(T x) => x!;
                public static T[] Filled<T>(int n) { var a = new T[n]; return a; }
                public static List<T> Twice<T>(T x) { var l = new List<T>(); l.Add(x); l.Add(x); return l; }
            }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(G.Zero<int>() + "|" + G.Zero<float>() + "|" + G.Zero<bool>() + "|" + (G.Zero<string>() == null) + "|" + G.Zero<Color>() + "|" + G.Zero<P2>() + "|" + (G.Zero<Named>() == null));
                    Console.WriteLine(G.IsNull(1) + "|" + G.IsNull("s") + "|" + G.IsNull<string?>(null) + "|" + G.IsNull(new P2()) + "|" + G.NotNull(Color.Green) + "|" + G.NotNull<Named?>(null));
                    Console.WriteLine(G.Text(1) + G.Text(1.5f) + G.Text(true) + G.Text('c') + G.Text("s") + G.Text<string?>(null) + G.Text(Color.Green) + G.Text(new P2 { X = 1, Y = 2 }) + G.Text(new Named()) + G.Text<Named?>(null));
                    Console.WriteLine(G.Hole(2) + G.Hole("s") + G.Hole<string?>(null) + "!" + G.Hole(new Named()) + G.Hole(Color.Red));
                    Console.WriteLine(G.Called(3) + G.Called("s") + G.Called(new P2 { X = 3 }) + G.Called(new Named()) + G.Called(Color.Green) + G.Called(2.5f) + G.Called(false));
                    object a = G.Boxed(4); object b = G.Boxed("t"); object c = G.Boxed(1.5f); object d = G.Boxed(true);
                    Console.WriteLine((int)a + "|" + (string)b + "|" + (float)c + "|" + (bool)d + "|" + ((Named)G.Boxed(new Named())).Name);
                    Console.WriteLine(G.Filled<int>(2)[1] + "|" + (G.Filled<string>(2)[1] == null) + "|" + G.Filled<P2>(2)[1] + "|" + G.Filled<bool>(1)[0]);
                    var twice = G.Twice(new P2 { X = 5 });
                    var first = twice[0]; first.X = 9;
                    Console.WriteLine(twice[0].X + "|" + twice[1].X + "|" + G.Twice("x").Count);
                }
            }
            """, "P");
    }

    [CFact]
    public void GenericTypes_NestedMethodsStaticsAndLambdas()
    {
        Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public struct V { public int N; }
            public class Box<T>
            {
                public T Value;
                public Box<T>? Next;
                public Box(T value) { Value = value; }
                public static int Size => 1;
                public static Box<T> Of(T value) => new Box<T>(value);
                public Box<U> Map<U>(Func<T, U> f) => new Box<U>(f(Value));
                public Pair<T, U> With<U>(U other) => new Pair<T, U>(Value, other);
                public Func<T> Getter() => () => Value;
                public Action<T> Setter() { return v => { Value = v; }; }
                public int Depth() { int n = 1; var b = Next; while (b != null) { n++; b = b.Next; } return n; }
            }
            public struct Pair<A, B>
            {
                public A First; public B Second;
                public Pair(A first, B second) { First = first; Second = second; }
                public Pair<B, A> Swap() => new Pair<B, A>(Second, First);
            }
            public static class P
            {
                static T Apply<T>(T x, Func<T, T> f) => f(f(x));
                public static void Main()
                {
                    var b = Box<int>.Of(3);
                    var s = b.Map(x => "n" + x);
                    var nested = new Box<Box<string>>(s);
                    Console.WriteLine(b.Value + "|" + s.Value + "|" + nested.Value.Value + "|" + Box<int>.Size + Box<string>.Size);
                    var p = b.With("w").Swap();
                    Console.WriteLine(p.First + "|" + p.Second);
                    var get = b.Getter(); var set = b.Setter(); set(7);
                    Console.WriteLine(get() + "|" + b.Value);
                    b.Next = Box<int>.Of(4); b.Next.Next = Box<int>.Of(5);
                    Console.WriteLine(b.Depth());
                    var bv = new Box<V>(new V { N = 1 });
                    var copy = bv.Value; copy.N = 2;
                    var gv = bv.Getter(); var read = gv(); read.N = 3;
                    Console.WriteLine(bv.Value.N + "|" + copy.N + "|" + read.N);
                    Console.WriteLine(Apply(2, x => x * 3) + "|" + Apply("a", x => x + "b") + "|" + Apply(new V { N = 1 }, v => new V { N = v.N + 1 }).N);
                    var t = (b.Value, s);
                    var list = new List<(int, Box<string>)>(); list.Add(t);
                    Console.WriteLine(list[0].Item1 + "|" + list[0].Item2.Value);
                }
            }
            """, "P");
    }

    [CFact]
    public void ConstraintMembers_AreTheMembersOfTheArgument()
    {
        Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public interface IShape { int Sides { get; } string Name(); int Scale(int by); }
            public class Tri : IShape { public int Sides { get; set; } = 3; public string Name() => "tri"; public int Scale(int by) => Sides * by; public int Scale(float by) => -1; }
            public class Quad : IShape { public int Sides => 4; public string Name() => "quad"; public int Scale(int by) => Sides * by; }
            public class Zero { public int N = 5; }
            public static class G
            {
                public static string Describe<T>(T s) where T : IShape => s.Name() + s.Sides + ":" + s.Scale(2);
                public static T Fresh<T>() where T : new() => new T();
                public static int Total<T>(List<T> all) where T : IShape { int n = 0; foreach (var s in all) n += s.Sides; return n; }
                public static bool Same<T>(T a, T b) where T : class => a == b;
                public static bool Differ<T>(T a, T b) where T : class => a != b;
            }
            public record R(int X);
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(G.Describe(new Tri()) + "|" + G.Describe(new Quad()) + "|" + G.Describe<IShape>(new Quad()));
                    Console.WriteLine(G.Fresh<Zero>().N + "|" + G.Fresh<Tri>().Sides);
                    var tris = new List<Tri>(); tris.Add(new Tri()); tris.Add(new Tri());
                    Console.WriteLine(G.Total(tris));
                    var r1 = new R(1); var r2 = new R(1);
                    Console.WriteLine((r1 == r2) + "|" + G.Same(r1, r2) + "|" + G.Same(r1, r1) + "|" + G.Differ(r1, r2) + "|" + G.Same("a", "a"));
                }
            }
            """, "P");
    }

    [CFact]
    public void OverloadsAndOperators_AreChosenOnTheGenericBody()
    {
        Backends.AssertParity("""
            using System;
            public static class G
            {
                static string Kind(object o) => "object";
                static string Kind(int i) => "int";
                static string Kind(string s) => "string";
                public static string Of<T>(T x) => Kind(x!);
                public static string Opt<T>(T? x) => x == null ? "none" : "some:" + x;
                public static T? Nothing<T>() => default;
            }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(G.Of(1) + "|" + G.Of("s") + "|" + G.Of(1.5f));
                    Console.WriteLine(G.Opt(0) + "|" + G.Opt("s") + "|" + G.Opt<string>(null) + "|" + G.Nothing<int>() + "|" + (G.Nothing<string>() == null));
                }
            }
            """, "P");
    }

    [CFact]
    public void GenericInterfaceMethods_AndGenericInterfaces()
    {
        Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public interface IVisitor { string Visit<T>(T value); }
            public interface IStore<T> { void Put(T value); T Get(); }
            public class Shower : IVisitor { public string Visit<T>(T value) => "[" + value + "]"; }
            public class Counter : IVisitor { public int N; public string Visit<T>(T value) { N++; return "" + N; } }
            public class Cell<T> : IStore<T> { T _v = default!; public void Put(T value) { _v = value; } public T Get() => _v; }
            public class Ints : IStore<int> { int _v; public void Put(int value) { _v = value * 2; } public int Get() => _v; }
            public static class P
            {
                static string Both(IVisitor v) => v.Visit(1) + v.Visit("s");
                static T Round<T>(IStore<T> s, T v) { s.Put(v); return s.Get(); }
                public static void Main()
                {
                    Console.WriteLine(Both(new Shower()) + "|" + Both(new Counter()) + "|" + new Shower().Visit(2.5f));
                    Console.WriteLine(Round(new Cell<int>(), 3) + "|" + Round(new Ints(), 3) + "|" + Round(new Cell<string>(), "x"));
                }
            }
            """, "P");
    }

    [CFact]
    public void ToStringOnNull_FaultsInsideAGenericBody()
    {
        Backends.AssertFaultParity("""
            using System;
            public class Named { public override string ToString() => "n"; }
            public static class G { public static string Called<T>(T x) => x!.ToString()!; }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(G.Called(new Named()));
                    Console.WriteLine(G.Called<Named?>(null));
                }
            }
            """, "P");
    }
}
