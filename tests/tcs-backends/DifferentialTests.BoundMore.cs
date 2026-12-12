namespace TinyCs.Backends.Tests;

// What the bound tree builds beyond classes and structs: `T?` and its lifted operators, enums, text and formats, initializers, `?.`, patterns,
// deconstruction, generic bodies, operators the program declares. What they evaluate, in what order, and where they fault, compared with the same program on CoreCLR
public class BoundMoreDifferentialTests
{
    private static string Program(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using TinySystem.Linq;
        public enum Color { Red, Green, Blue }
        [Flags] public enum Bits : byte { None = 0, A = 1, B = 2, C = 4 }
        public enum Big : uint { Lo = 1, Hi = 0x80000000 }
        public struct V
        {
            public int X;
            public int Y;
            public V(int x, int y) { X = x; Y = y; }
            public int Sum => X + Y;
            public void Inc() { X++; }
            public static V operator +(V a, V b) { Console.WriteLine("op+"); return new V(a.X + b.X, a.Y + b.Y); }
            public static V operator *(V a, int k) { Console.WriteLine("op*"); return new V(a.X * k, a.Y * k); }
            public static V operator -(V a) { return new V(-a.X, -a.Y); }
            public override string ToString() { return "(" + X + "," + Y + ")"; }
        }
        public record Pt(int X, int Y);
        public record struct RS(int A, string B);
        public interface IShape { int Area(); }
        public class Sq : IShape { public int S; public V Pos; public Sq(int s) { S = s; } public int Area() { return S * S; } public override string ToString() { return "Sq" + S; } }
        public class Circ : IShape { public int R; public int Area() { return 3 * R * R; } }
        public class Inner { public int A; public V Pos; public List<int> Tags = new List<int>(); }
        public class Box
        {
            public int F;
            public string Name = "";
            public int? Opt;
            public V? Maybe;
            public Inner In = new Inner();
            public V P;
            public Box Next;
            public int[] Arr = new int[3];
            public Func<int, int> Fn;
            public int Prop { get { Console.WriteLine("get"); return F; } set { Console.WriteLine("set " + value); F = value; } }
            public int Get() { Console.WriteLine("Get"); return F; }
            public Box Self() { Console.WriteLine("Self"); return this; }
        }
        public class Cell<T>
        {
            public T Value;
            public Cell(T v) { Value = v; }
            public static Cell<T> Of(T v) { return new Cell<T>(v); }
            public U Map<U>(Func<T, U> f) { return f(Value); }
            public string Show() { return "Cell(" + Value + ")"; }
        }
        public static class Util
        {
            public static T Id<T>(T x) { return x; }
            public static T First<T>(List<T> xs, T fallback = default!) { return xs.Count > 0 ? xs[0] : fallback; }
            public static int Twice(this int x) { return x * 2; }
            public static string Named(this object o) { return o == null ? "null" : "obj"; }
            public static int AreaTwice(this IShape s) { return s.Area() * 2; }
            public static int Total<T>(this List<T> xs, Func<T, int> f) { int s = 0; foreach (var x in xs) s += f(x); return s; }
            public static int AreaOf<T>(T s) where T : IShape { return s.Area(); }
            public static T Make<T>() where T : new() { return new T(); }
            public static void Swap<T>(List<T> xs, int i, int j) { T t = xs[i]; xs[i] = xs[j]; xs[j] = t; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static int? N(int? v) { Console.WriteLine("N"); return v; }
            static bool C(bool v) { Console.WriteLine("C"); return v; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static V MakeV(int a) { Console.WriteLine("MakeV"); return new V(a, a); }
            static (int, string) Pair() { Console.WriteLine("Pair"); return (7, "p"); }
            static (int, (int, int)) Nest() { return (1, (2, 3)); }
            static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
            static int Run(Box b, Box none, int x, int? some, int? nil)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Next = new Box();
                Console.WriteLine(Run(b, null, 5, 4, null));
                Console.WriteLine(b.F + "," + b.Name + "," + b.Opt + "," + b.Next.F + "," + b.Arr[1] + "," + b.P + "," + b.In.A);
            }
        }
        """;

    private static void AssertBound(Func<string, string> program, string body)
    {
        Assert.Equal(Unbound(program("")), Unbound(program(body)));
    }

    // The bodies of the program as the backends read it (generics specialized, with the library) that IlBuild built
    private static List<string> Unbound(string source)
    {
        var export = IlExport.Export([source], specializeGenerics: true);
        Assert.Empty(export.Diagnostics);
        return export.UnboundBodies;
    }

    // `T?`: the lifted operators, ??, ??=, GetValueOrDefault, the text of a value that may be none
    [Theory]
    [InlineData("Console.WriteLine(some + x); Console.WriteLine(some + nil); Console.WriteLine(some * T(2) - nil); Console.WriteLine(-some); Console.WriteLine(some / 3); Console.WriteLine(nil % 3);")]
    [InlineData("Console.WriteLine(some > 2); Console.WriteLine(nil > 2); Console.WriteLine(some == nil); Console.WriteLine(some != nil); Console.WriteLine(nil == nil); Console.WriteLine(some == 4); Console.WriteLine(nil != 4); Console.WriteLine(some <= N(4));")]
    [InlineData("x = some ?? T(9); x += nil ?? T(8); x += N(some) ?? T(7); x += N(nil) ?? T(6); int? z = nil ?? some; Console.WriteLine(z); z = nil ?? N(null); Console.WriteLine(z.HasValue);")]
    [InlineData("x = nil.GetValueOrDefault() + some.GetValueOrDefault() + nil.GetValueOrDefault(T(5)) + some.GetValueOrDefault(T(6)) + N(nil).GetValueOrDefault(T(7));")]
    [InlineData("some++; some += 2; nil ??= T(7); nil ??= T(8); some ??= T(9); Console.WriteLine(some); Console.WriteLine(nil); x = (b.Opt ??= T(1)) + (b.Opt ??= T(2)); B(b).Opt ??= T(3); B(b.Next).Opt ??= T(4); Console.WriteLine(b.Next.Opt);")]
    [InlineData("string s = null; s ??= \"a\"; s ??= \"b\"; b.Name = null; b.Name ??= s + T(1); B(b).Name ??= \"z\" + T(2); string t = (s ??= \"q\") + (b.Next.Name ??= \"n\"); Console.WriteLine(t);")]
    [InlineData("Console.WriteLine(\"n=\" + some + \",\" + nil + \".\"); Console.WriteLine($\"{some}|{nil}|{some:D3}\"); Console.WriteLine(some.ToString() + nil.ToString() + some.HasValue + some.Value);")]
    [InlineData("float? f = some; Console.WriteLine(f); f = nil; Console.WriteLine(f.HasValue); bool? t = true; bool? u = null; Console.WriteLine(t & u); Console.WriteLine(t | u); Console.WriteLine(!t); Console.WriteLine((t ^ t) == false);")]
    [InlineData("int? m = new int?(T(5)); int? e = new int?(); Console.WriteLine(m); Console.WriteLine(e.HasValue); Color? c = Color.Blue; Console.WriteLine(c); Console.WriteLine(c == Color.Blue); c = null; Console.WriteLine(\"[\" + c + \"]\");")]
    [InlineData("V? mv = new V(1, 2); V? nv = null; Console.WriteLine(mv.Value.Sum); Console.WriteLine(nv.HasValue); var w = mv.Value; w.X = 9; Console.WriteLine(mv.Value.X); mv = MakeV(3); Console.WriteLine(mv.Value.X); b.Maybe = mv; Console.WriteLine(b.Maybe.HasValue);")]
    public void ANullableValue_IsWhatCoreClrGives(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Numbers of other types, enums, casts, text and formats
    [Theory]
    [InlineData("var c = Color.Green; Console.WriteLine(c); Console.WriteLine((int)c); Console.WriteLine((Color)T(2)); Console.WriteLine(c + 1); Console.WriteLine(c - Color.Red); Console.WriteLine(c < Color.Blue); c++; Console.WriteLine(c); c -= 2; Console.WriteLine(c);")]
    [InlineData("var bits = Bits.A | Bits.C; bits |= Bits.B; bits &= ~Bits.A; Console.WriteLine(bits); Console.WriteLine((Bits)(x + 295)); Console.WriteLine(bits + 250); Console.WriteLine((bits & Bits.C) != 0); bits ^= Bits.C; Console.WriteLine((int)bits);")]
    [InlineData("var big = Big.Hi; Console.WriteLine(big > Big.Lo); Console.WriteLine(Big.Lo < big); Console.WriteLine(big >= Big.Hi); Console.WriteLine(big is > Big.Lo); uint u = 5; Console.WriteLine(u); short sh = -3; Console.WriteLine(sh + x); byte by = 200; Console.WriteLine(by + 100);")]
    [InlineData("Console.WriteLine((float)Math.Sqrt(16f)); Console.WriteLine((int)Math.Sqrt(17f)); Console.WriteLine(Math.Sqrt(16f) > Math.Sqrt(4f)); Console.WriteLine(7.5f % 2f); Console.WriteLine(-7.5f % 2f); Console.WriteLine(TinySystem.Math.Sqrt(9f));")]
    [InlineData("Console.WriteLine(3.CompareTo(4)); Console.WriteLine(2.5f.CompareTo(1f)); Console.WriteLine(x.CompareTo(T(5))); Console.WriteLine(x.CompareTo(x = 9)); Console.WriteLine(b.F.CompareTo(b.F = T(1))); Console.WriteLine(B(b).F.CompareTo(T(1))); Console.WriteLine(b.Arr[T(1)].CompareTo(b.Arr[1] = 4));")]
    [InlineData("var c = Color.Blue; Console.WriteLine($\"{c:D} {c:G} {x:D3} {1.5f:F2} [{x,4}] [{x,-4}] [{c,6}]\"); Console.WriteLine(x.ToString(\"D4\") + 2.5f.ToString(\"F1\") + c.ToString(\"D\") + x.ToString(\"X\"));")]
    [InlineData("object o = x; Console.WriteLine(o); Console.WriteLine(\"o=\" + o); Console.WriteLine((int)o + 1); Console.WriteLine(o.ToString()); o = 1.5f; Console.WriteLine((float)o * 2); o = \"s\"; Console.WriteLine((string)o + o);")]
    [InlineData("var v = new V(1, 2); Console.WriteLine(v); Console.WriteLine(\"v=\" + v + $\"{v}\"); var q = new Sq(3); Console.WriteLine(q); Sq no = null; Console.WriteLine(\"q=\" + q + no + $\"[{no}]\"); Console.WriteLine(v.ToString() + q.ToString());")]
    [InlineData("Console.WriteLine((char)(x + 60)); Console.WriteLine((int)'a' + x); char ch = 'b'; ch++; Console.WriteLine(ch); Console.WriteLine(ch > 'a'); Console.WriteLine(\"\" + ch + 'z'); foreach (var r in \"aé\".EnumerateRunes()) Console.WriteLine(r.Value); for (char k = 'a'; k < 'd'; k++) Console.WriteLine(k);")]
    public void NumbersAndText_AreWhatCoreClrGives(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Operators the program declares are calls, in the order of their operands
    [Theory]
    [InlineData("var v = new V(1, 2) + new V(3, 4) * T(2); Console.WriteLine(v); v += MakeV(1); Console.WriteLine(\"\" + v + (-v)); b.P = v; b.P += b.P * 2; B(b).P += MakeV(T(5)); var w = (b.P += v) + v; Console.WriteLine(w);")]
    public void AnOperatorOfTheProgram_IsACall(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // An initializer sets the members in order on the new value, and `?.` evaluates what follows only when the receiver is not null
    [Theory]
    [InlineData("var o = new Box { F = T(1), Name = \"a\", In = { A = T(2), Pos = { X = 3 }, Tags = { T(4), 5 } }, P = { Y = 6 }, Prop = T(7) }; Console.WriteLine(o.F + o.In.A + o.In.Pos.X + o.In.Tags.Count + o.P.Y);")]
    [InlineData("var v = new V { X = T(8), Y = 9 }; Console.WriteLine(v.Sum); var d = new Dictionary<string, int> { { \"a\", T(1) }, { \"b\", T(2) } }; Console.WriteLine(d[\"a\"] + d[\"b\"]); var h = new HashSet<int> { T(1), 2, 1 }; Console.WriteLine(h.Count);")]
    [InlineData("var cs = new char[] { 'a', 'b' }; Console.WriteLine(cs.Length); var bs = new byte[4]; Console.WriteLine(bs[0]); var l = new List<int?> { 1, null, T(3) }; Console.WriteLine(l.Count); Console.WriteLine(l[1].HasValue); var p = G(T(1), new Box { F = T(2) }.F);")]
    [InlineData("Console.WriteLine(none?.F); Console.WriteLine(b?.F); Console.WriteLine(none?.Name); Console.WriteLine(b?.Name); Console.WriteLine(none?.Get()); Console.WriteLine(b?.Get()); Console.WriteLine(b?.Self().Get()); Console.WriteLine(none?.Self().Get());")]
    [InlineData("Console.WriteLine(b?.Next?.F); Console.WriteLine(none?.Next?.F); Console.WriteLine(b?.Next?.Self().Name); Console.WriteLine(b.Next.Next?.F); none?.Get(); b?.Get(); b?.Next?.Get(); none?.Next?.Get(); B(b)?.Self().Get(); B(none)?.Self().Get();")]
    [InlineData("Console.WriteLine(b?.In.Tags.Count); Console.WriteLine(b?.Arr?[T(1)]); Console.WriteLine(none?.Arr?[T(1)]); Console.WriteLine(b?.Fn?.Invoke(T(3))); b.Fn = v => v + 1; Console.WriteLine(b?.Fn?.Invoke(T(3))); b.Fn?.Invoke(T(5)); none?.Fn?.Invoke(T(6));")]
    [InlineData("Console.WriteLine(b?.Maybe?.Sum); b.Maybe = new V(1, 2); Console.WriteLine(b?.Maybe?.Sum); Console.WriteLine(b?.P.Sum); Console.WriteLine(b.Maybe?.X); b.Maybe?.Inc(); Console.WriteLine(b.Maybe.Value.X); Console.WriteLine((none?.F ?? -1) + (b?.F ?? -1));")]
    [InlineData("string s = null; Console.WriteLine(s?.Trim()); s = \" q \"; Console.WriteLine(s?.Trim()); Console.WriteLine(none?.Name ?? \"nil\"); Console.WriteLine(b?.Name.Trim() ?? \"nil\"); x = G(T(1), none?.Get() ?? T(2)) + G(b?.Get() ?? T(3), T(4)); Console.WriteLine(some?.CompareTo(T(4)));")]
    public void InitializersAndConditionalAccess_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Patterns on a `T?`, on a struct, on an object and on an enum
    [Theory]
    [InlineData("Console.WriteLine(some is 4); Console.WriteLine(nil is 4); Console.WriteLine(some is null); Console.WriteLine(nil is null); Console.WriteLine(some is not null); Console.WriteLine(some is > 2); Console.WriteLine(nil is > 2); Console.WriteLine(some is int); Console.WriteLine(nil is int);")]
    [InlineData("if (some is int v) Console.WriteLine(v + 1); if (nil is int w) Console.WriteLine(w); else Console.WriteLine(\"no w\"); if (N(some) is int z && z > 2) Console.WriteLine(z); if (N(nil) is int q) Console.WriteLine(q);")]
    [InlineData("Func<int?, string> k = n => n switch { null => \"none\", 0 => \"zero\", > 0 and < 5 => \"few\", >= 5 => \"many\", _ => \"neg\" }; Console.WriteLine(k(null) + k(0) + k(3) + k(9) + k(-1));")]
    [InlineData("Func<IShape, string> k = s => s switch { Sq { S: > 2 } q => \"big\" + q.S, Sq q => \"sq\" + q.S, Circ c when c.R > 0 => \"circ\", _ => \"other\" }; Console.WriteLine(k(new Sq(3)) + k(new Sq(1)) + k(new Circ { R = 1 }) + k(new Circ()));")]
    [InlineData("Func<V, string> k = v => v switch { { X: 0, Y: 0 } => \"origin\", { X: 0 } => \"yaxis\", { Sum: > 10 } w => \"far\" + w.X, _ => \"v\" }; Console.WriteLine(k(new V(0, 0)) + k(new V(0, 1)) + k(new V(9, 9)) + k(new V(1, 2)));")]
    [InlineData("object o = \"hi\"; object o2 = new Sq(2); IShape sh = new Sq(3); Console.WriteLine(o is \"hi\"); Console.WriteLine(o is string s && s == \"hi\"); Console.WriteLine(o2 is Sq { S: 2 }); Console.WriteLine(o2 is IShape and not null); Console.WriteLine(sh is Sq or Circ); if (sh is Sq { Pos: { X: 0 } } sq) Console.WriteLine(sq.S);")]
    [InlineData("var v = new V(1, 2); V? mv = v; V? nv = null; Console.WriteLine(v is { X: 1 }); Console.WriteLine(v is V); Console.WriteLine(MakeV(1) is V); Console.WriteLine(MakeV(2) is { X: 2, Y: 2 }); Console.WriteLine(mv is { X: 1 }); Console.WriteLine(nv is { X: 1 }); Console.WriteLine(mv is V w && w.Y == 2); Console.WriteLine(nv is V); Console.WriteLine(mv is null);")]
    [InlineData("var v = new V(1, 2); V? mv = v; if (mv is { Y: 2 } got) { got.X = 50; Console.WriteLine(got.X + v.X + mv.Value.X); } if (v is var same) { same.X = 7; Console.WriteLine(same.X + v.X); } if (v is V copy) { copy.Y = 0; Console.WriteLine(copy.Y + v.Y); }")]
    [InlineData("Console.WriteLine(Color.Blue is >= Color.Green); Console.WriteLine(1.5f is > 1f and < 2f); Console.WriteLine('c' is >= 'a' and <= 'z'); float? f = 0f / 0f; Console.WriteLine(f is float.NaN); f = null; Console.WriteLine(f is float.NaN); switch (Color.Green) { case Color.Red: x = 1; break; case >= Color.Blue: x = 2; break; default: x = 3; break; }")]
    public void APattern_MatchesWhatCoreClrMatches(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // A deconstruction evaluates the operands of its targets, then the right side, then writes from left to right
    [Theory]
    [InlineData("int a = 1; int c = 2; (a, c) = (c, a); Console.WriteLine(a * 10 + c); var (d, e) = (T(3), T(4)); Console.WriteLine(d + e); (int f, string g) = Pair(); Console.WriteLine(f + g); var (h, _) = Pair(); Console.WriteLine(h);")]
    [InlineData("(b.F, b.Arr[T(1)]) = (T(5), T(6)); (B(b).F, B(b).Next.F) = (T(8), T(9)); var (h, (i, j)) = Nest(); Console.WriteLine(h + i + j); float fx; float? fy; (fx, fy) = (1, 2); Console.WriteLine(fx + fy);")]
    [InlineData("var p = new Pt(4, 5); var (px, py) = p; Console.WriteLine(px + py); var rs = new RS(6, \"r\"); var (ra, rb) = rs; Console.WriteLine(ra + rb); var t = (1, 2); (t.Item1, t.Item2) = (t.Item2, t.Item1); Console.WriteLine(t.Item1 * 10 + t.Item2);")]
    [InlineData("var list = new List<(int, string)> { (1, \"a\"), (2, \"b\") }; foreach (var (n, s) in list) Console.WriteLine(n + s); foreach (var (n, _) in list) x += n; var ints = new List<int> { 1, 2 }; foreach (float fl in ints) Console.WriteLine(fl / 2);")]
    [InlineData("int[] arr = new int[2]; int k = 0; (arr[k], k) = (5, 1); Console.WriteLine(arr[0] * 10 + k); (x, b.F) = (b.F, x); (b.P.X, b.P.Y) = (T(1), T(2)); var (m, n2) = (b.P, T(3)); m.X = 0; Console.WriteLine(m.X + b.P.X);")]
    public void ADeconstruction_IsInTheOrderOfCoreClr(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Generic types and methods, extension methods and the library's Linq
    [Theory]
    [InlineData("var c = new Cell<int>(3); Console.WriteLine(c.Value); c.Value = Util.Id(T(5)); Console.WriteLine(c.Show()); var s = Cell<string>.Of(\"hi\"); Console.WriteLine(s.Value + s.Map(v => v + \"!\")); Console.WriteLine(c.Map(v => v + 1));")]
    [InlineData("var xs = new List<int> { 1, 2, 3 }; Console.WriteLine(Util.First(xs)); Console.WriteLine(Util.First(new List<int>())); Console.WriteLine(Util.First(new List<string>()) == null); Console.WriteLine(4.Twice() + Util.Twice(T(1))); Console.WriteLine(xs.Total(v => v * 2)); Util.Swap(xs, 0, 2); Console.WriteLine(xs[0]);")]
    [InlineData("Console.WriteLine(Util.AreaOf(new Sq(3))); var m = Util.Make<Box>(); Console.WriteLine(m.F); var vs = new List<V> { new V(1, 2), new V(3, 4) }; Console.WriteLine(Util.First(vs).X); Util.Swap(vs, 0, 1); Console.WriteLine(vs[0].X); var cv = new Cell<V>(vs[0]); cv.Value.X = 9; Console.WriteLine(vs[0].X + cv.Value.X);")]
    [InlineData("var xs = new List<int> { 3, 1, 2 }; var ys = xs.Where(v => v > 1).Select(v => v * 10); Console.WriteLine(ys.Count + ys[0]); Console.WriteLine(xs.FirstOrDefault(v => v > 100)); Console.WriteLine(xs.Sum() + xs.Max(v => v) + xs.Count(v => v > 1)); Console.WriteLine(xs.OrderBy(v => v)[0]); Console.WriteLine(xs.Any(v => T(v) == 1));")]
    [InlineData("var d = new Dictionary<string, int> { { \"a\", 1 }, { \"b\", 2 } }; Console.WriteLine(d.Keys.Count + d.Values.Count); foreach (var k in d.Keys) Console.WriteLine(k); var ks = new List<string>(d.Keys); Console.WriteLine(string.Join(\",\", ks) + string.Join(\"+\", d.Values)); Console.WriteLine(d.Values.Sum(v => v));")]
    [InlineData("Console.WriteLine(new Sq(3).Named() + \"s\".Named() + none.Named() + b.Next.Named()); Console.WriteLine(new Sq(3).AreaTwice() + Util.AreaTwice(new Circ { R = 1 }));")]
    public void GenericBodies_RunAsOnCoreClr(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Where these fault
    [Theory]
    [InlineData("x = nil.Value + T(1);")]
    [InlineData("x = T(1) + nil.Value;")]
    [InlineData("Console.WriteLine(some / (x - 5));")]
    [InlineData("Console.WriteLine(some % N(0));")]
    [InlineData("x = G(T(1), none?.F ?? none.F);")]
    [InlineData("x = b.Next.Next?.F ?? b.Next.Next.F;")]
    [InlineData("var o = new Box { F = T(1), Next = { F = T(2) } };")]
    [InlineData("(none.F, x) = (T(1), T(2));")]
    [InlineData("(b.Arr[T(7)], x) = (T(1), T(2));")]
    [InlineData("(x, none.P.X) = (T(1), T(2));")]
    [InlineData("var (p, q) = (T(1), none.F);")]
    [InlineData("object o = \"s\"; x = (int)o + T(1);")]
    [InlineData("x = x.CompareTo(none.F) + T(1);")]
    [InlineData("x = none.F.CompareTo(T(1));")]
    [InlineData("none.Opt ??= T(1);")]
    [InlineData("var v = new V(1, 1) + none.P * T(2);")]
    [InlineData("Console.WriteLine(none switch { { F: 1 } => T(1), _ => T(2) } / (x - 5));")]
    [InlineData("var xs = new List<int>(); Console.WriteLine(xs.Min(v => T(v)));")]
    [InlineData("(b.Next.Arr[T(7)], x) = (T(1), T(2));")]
    [InlineData("(none.Arr[T(1)], x) = (T(1), T(2));")]
    [InlineData("var l = new List<int> { 1 }; (l[T(7)], x) = (T(1), T(2));")]
    public void TheirFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Program, body);
        Backends.AssertFaultParity(Program(body), "P");
    }
}
