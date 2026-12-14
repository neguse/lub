namespace TinyCs.Backends.Tests;

// User identifiers keep their C# spelling on both backends, and no spelling is reserved: the names the compiler makes have their own forms,
// and the C name of an entity is an injective encoding of its C# path (Compiler/Names.cs). Each program runs as on .NET
public class IdentifiersDifferentialTests
{
    // Names that start with `__`: an operator is named by its metadata name (`op_Addition(V,V)`) and the compiler's temporaries `<b0>`, so `__add`, `__tcs_b0` and `__vm_tmp1_0` are the program's own
    [CFact]
    public void DoubleUnderscoreNames_RunLikeDotnet()
    {
        const string program = """
            using System;
            using System.Collections.Generic;
            public struct V
            {
                public int X;
                public int __hp;
                public V(int x) { X = x; __hp = 0; }
                public static V operator +(V a, V b) => new V(a.X + b.X);
                public static V __add(V a, V b) => new V(a.X * 100 + b.X);
                public static V operator -(V a) => new V(-a.X);
                public static V __unm(V a) => new V(a.X + 1000);
                public V __copy() => new V(X + 7);
            }
            public class __T { public int __f = 4; public int __m() => __f + 1; }
            public static class P
            {
                static int __tcs_a(int __tcs_b) => __tcs_b + 1;
                public static void Main()
                {
                    var a = new V(1);
                    var b = new V(2);
                    Console.WriteLine((a + b).X);
                    Console.WriteLine(V.__add(a, b).X);
                    Console.WriteLine((-a).X + " " + V.__unm(a).X + " " + a.__copy().X);
                    var __tcs_b0 = 5;
                    var list = new List<int> { 3, 1, 2 };
                    int __tcs_b1 = 0;
                    foreach (var x in list) __tcs_b1 += x * __tcs_b0;
                    var __tcs_elements = list.Count;
                    Console.WriteLine(__tcs_b1 + " " + __tcs_elements + " " + __tcs_a(1));
                    var t = new __T();
                    Console.WriteLine(t.__m());
                    int __vm_tmp1_0 = 3; int __a0 = 4; int __tcs_r = 5;
                    Func<int, int> f = __tcs_a => __tcs_a + __vm_tmp1_0 + __a0 + __tcs_r;
                    Console.WriteLine(f(1));
                }
            }
            """;
        Assert.Equal("3\n102\n-1 1001 8\n30 3 2\n5\n13", Backends.AssertParity(program, "P"));
    }

    // `self` as a type, a field, a parameter and a local: IL names the receiver `<this>`
    [CFact]
    public void SelfAsAName_RunsLikeDotnet()
    {
        const string program = """
            using System;
            public class self { public int v = 1; }
            public class Thing
            {
                public int self = 2;
                public int N = 3;
                public int Add(int self) => self + N + this.self;
                public int Local() { var self = 10; return self + N; }
                public Func<int, int> Lam() => self => self + N;
            }
            public struct Pt
            {
                public int X;
                public Pt(int x) { X = x; }
                public int Plus(int self) => self + X;
                public int Get(Pt self) => self.X + X;
            }
            public static class P
            {
                public static void Main()
                {
                    var t = new Thing();
                    Console.WriteLine(t.Add(5) + " " + t.Local() + " " + t.Lam()(1));
                    Console.WriteLine(new self().v);
                    var p = new Pt(4);
                    Console.WriteLine(p.Plus(1) + " " + p.Get(new Pt(6)));
                }
            }
            """;
        Assert.Equal("10 13 4\n1\n5 10", Backends.AssertParity(program, "P"));
    }

    // Members named `new` and `ctor`: a constructor is `new(int)` and a method `@new(int)`, and the constructor a struct has without declaring one is `ctor` without a parameter list
    [CFact]
    public void MembersNamedNewAndCtor_RunLikeDotnet()
    {
        const string program = """
            using System;
            public class K
            {
                public int V;
                public K(int v) { V = v; }
                public int @new(int x) => x + V;
                public int ctor(int x) => x * V;
                public static K Make() => new K(3);
            }
            public struct S
            {
                public int V;
                public S(int v) { V = v; }
                public int ctor(int x) => x + V + 100;
                public int @new() => V * 2;
            }
            public record R(int A) { public int @new(int b) => A + b; }
            public static class P
            {
                public static void Main()
                {
                    var k = new K(2);
                    Console.WriteLine(k.@new(1) + " " + k.ctor(5) + " " + K.Make().V);
                    var s = new S(4);
                    Console.WriteLine(s.ctor(1) + " " + s.@new());
                    Console.WriteLine(new R(5).@new(6));
                }
            }
            """;
        Assert.Equal("3 10 3\n105 8\n11", Backends.AssertParity(program, "P"));
    }

    // Types named like the runtime's (`Math`, `List`, `String`, ...; `Math` and `TinySystem` in a namespace, as the .NET run of the tests names the library's by those names) and like its macros (`STRING`, `RECORD`, `BOX.I32`): types are named by their paths, built-in operations by their rows, and the runtime has no name in the spaces of the C names of entities
    [CFact]
    public void TypesNamedLikeTheRuntime_RunLikeDotnet()
    {
        const string program = """
            using System;
            using System.Collections.Generic;
            namespace Game { public class Math { public static int Max(int a, int b) => a + b; } public class TinySystem { public int T = 5; } }
            public class List { public int N = 3; }
            public class Dict { public int N = 4; }
            public class String { public string S = "s"; }
            public class TcsQueue { public int Q = 6; }
            public class TcsHashSet { public int H = 7; }
            public class STRING { public int V = 8; }
            public class RECORD { public int V = 9; }
            namespace BOX { public class I32 { public int V = 10; } }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(Game.Math.Max(1, 2) + " " + System.Math.Max(1, 2));
                    var l = new List<int> { 1, 2 };
                    Console.WriteLine(l.Count + new List().N + new Dict().N);
                    var d = new Dictionary<string, int>();
                    d["a"] = 1;
                    Console.WriteLine(d.Count + new String().S + new Game.TinySystem().T + new TcsQueue().Q + new TcsHashSet().H);
                    var q = new Queue<int>(); q.Enqueue(1);
                    var h = new HashSet<int> { 1, 2 };
                    Console.WriteLine(q.Count + h.Count);
                    Console.WriteLine(new STRING().V + new RECORD().V + new BOX.I32().V);
                    object o = new RECORD();
                    Console.WriteLine(o is RECORD);
                    object s = "x";
                    Console.WriteLine(s is string);
                }
            }
            """;
        Assert.Equal("3 2\n9\n1s567\n3\n27\nTrue\nTrue", Backends.AssertParity(program, "P"));
    }

    // `Math` and `TinySystem` of the program in the global namespace. The .NET run of the tests names the library's by those names,
    // so the expected stdout is that of a plain .NET run of the same program
    [CFact]
    public void GlobalTypesNamedMathAndTinySystem_RunOnBothBackends()
    {
        const string program = """
            using System;
            public class Math { public static int Max(int a, int b) => a + b; }
            public class TinySystem { public int T = 5; }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(Math.Max(1, 2) + " " + System.Math.Max(1, 2) + " " + new TinySystem().T);
                }
            }
            """;
        Assert.Equal("3 2 5", Backends.AssertBackendParity(program, "P"));
    }

    // A generic `List<T>` of the program beside the library's: the text of the program's type in a parameter list is `global::List<int>`, so the two overloads of `M` are two methods
    [CFact]
    public void AGenericListOfTheProgram_RunsLikeDotnet()
    {
        const string program = """
            using System;
            public class List<T> { public T Only; public List(T x) { Only = x; } public int Count => 1; }
            public class Random { public int Next() => 4; }
            public static class P
            {
                static int M(List<int> a) => a.Count * 10;
                static int M(System.Collections.Generic.List<int> a) => a.Count;
                public static void Main()
                {
                    var mine = new List<int>(5);
                    var lib = new System.Collections.Generic.List<int> { 1, 2, 3 };
                    Console.WriteLine(M(mine) + " " + M(lib) + " " + mine.Only + " " + new Random().Next());
                    object o = mine;
                    Console.WriteLine((o is List<int>));
                }
            }
            """;
        Assert.Equal("10 3 5 4\nTrue", Backends.AssertParity(program, "P"));
    }

    // Methods that differ only by their type parameter count: the text of a closed generic method has its type arguments
    [CFact]
    public void OverloadsByTypeParameterCount_RunLikeDotnet()
    {
        const string program = """
            using System;
            public class G
            {
                public static string M(int x) => "plain" + x;
                public static string M<T>(int x) => "generic" + x;
                public static string M<T, U>(int x) => "two" + x;
            }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(G.M(1) + G.M<string>(2) + G.M<int, int>(3));
                }
            }
            """;
        Assert.Equal("plain1generic2two3", Backends.AssertParity(program, "P"));
    }

    // `Box` beside `Box<T>`: types are looked up by name and type parameter count
    [CFact]
    public void TypesThatDifferByTypeParameterCount_RunLikeDotnet()
    {
        const string program = """
            using System;
            public class Box { public int V = 1; }
            public class Box<T> { public T V; public Box(T v) { V = v; } }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(new Box().V + " " + new Box<int>(2).V + new Box<string>("s").V);
                }
            }
            """;
        Assert.Equal("1 2s", Backends.AssertParity(program, "P"));
    }

    // The statics of a generic type: each closed type has its own (`Box<int>.Made` and `Box<string>.Made`), as its name is its own
    [CFact]
    public void StaticsOfGenericTypes_AreOnePerClosedType()
    {
        const string program = """
            using System;
            using System.Collections.Generic;
            public class Box<T>
            {
                public static int Made;
                public static List<T> All = new List<T>();
                public static string Tag { get; set; } = "t";
                public T V;
                public Box(T v) { V = v; Made++; All.Add(v); }
                public static int Count() => All.Count + Made * 100;
            }
            public struct Counter<T> { public static int N = 10; public static T Last; }
            public static class P
            {
                public static void Main()
                {
                    new Box<int>(1); new Box<int>(2); new Box<string>("a");
                    Box<string>.Tag = "s";
                    Counter<int>.N++; Counter<string>.Last = "z"; Counter<int>.Last = 5;
                    Console.WriteLine(Box<int>.Made + " " + Box<string>.Made + " " + Box<int>.All.Count + " " + Box<string>.All[0] + " " + Box<int>.Tag + Box<string>.Tag);
                    Console.WriteLine(Box<int>.Count() + " " + Box<string>.Count());
                    Console.WriteLine(Counter<int>.N + " " + Counter<string>.N + " " + Counter<string>.Last + Counter<int>.Last);
                }
            }
            """;
        Assert.Equal("2 1 2 a ts\n202 101\n11 10 z5", Backends.AssertParity(program, "P"));
    }

    // Non-ASCII names of namespaces, types, members, enum members, record parameters, locals and lambdas run as on .NET:
    // the VM keeps names as UTF-8 text, and C writes each byte of them as an escape (Names.C)
    [CFact]
    public void NonAsciiIdentifiers_RunLikeDotnet()
    {
        const string program = """
            using System;
            using System.Collections.Generic;
            namespace 名前空間 { public static class 道具 { public static int 倍(int x) => x * 2; } }
            public enum 色 { 赤, 青 }
            public record 点(int 横, int 縦);
            public class 敵
            {
                public int 体力 = 10;
                public string 名前 { get; set; } = "スライム";
                public int 攻撃(int 強さ) { 体力 -= 強さ; return 体力; }
            }
            public static class P
            {
                static int 合計(List<int> 値) { int s = 0; foreach (var v in 値) s += v; return s; }
                public static void Main()
                {
                    var 速度 = 1;
                    var e = new 敵();
                    Console.WriteLine(速度 + e.攻撃(3) + ":" + e.名前);
                    var p = new 点(2, 3);
                    Console.WriteLine(p.横 * p.縦 + " " + 色.青 + " " + p.縦);
                    Func<int, int> 二倍 = x => x * 2;
                    Console.WriteLine(合計(new List<int> { 1, 2, 二倍(3) }));
                    Console.WriteLine(e.攻撃(-2) + 名前空間.道具.倍(4));
                }
            }
            """;
        Assert.Equal("8:スライム\n6 青 3\n9\n17", Backends.AssertParity(program, "P"));
    }

    // `_` in namespace and type names: each type is named by its C# path, so `A.B_C`, `A.B.C` and `A_B.C` are three types on every output
    [CFact]
    public void UnderscoresInNamespaceAndTypeNames_RunLikeDotnet()
    {
        const string program = """
            using System;
            namespace A { public static class B_C { public static int V = 1; public static int Get() => V; } }
            namespace A.B { public static class C { public static int V = 2; public static int Get() => V; } }
            namespace A_B { public static class C { public static int V = 3; public static int Get() => V; } }
            namespace Game_Core { public class X { public int Y = 4; } }
            public class My_Type { public int Z = 5; public class In_ner { public int W = 6; } }
            public class Box_<T> { public T Item; public Box_(T t) { Item = t; } }
            public struct S_t { public int Q; public S_t(int q) { Q = q; } }
            public enum E_num { A_a, B_b }
            public static class P
            {
                public static void Main()
                {
                    A.B_C.V += 10;
                    Console.WriteLine(A.B_C.Get() + " " + A.B.C.Get() + " " + A_B.C.Get());
                    Console.WriteLine(new Game_Core.X().Y + new My_Type().Z + new My_Type.In_ner().W);
                    Console.WriteLine(new Box_<int>(7).Item + new Box_<string>("s").Item);
                    object o = new My_Type();
                    Console.WriteLine(o is My_Type);
                    Console.WriteLine(new S_t(9).Q + " " + E_num.B_b);
                }
            }
            """;
        Assert.Equal("11 2 3\n15\n7s\nTrue\n9 B_b", Backends.AssertParity(program, "P"));
    }

    // A generic type in a namespace is closed in its namespace (`N.Box<int>`), apart from one of the same name in another namespace
    [CFact]
    public void GenericTypesInNamespaces_RunLikeDotnet()
    {
        const string program = """
            using System;
            using System.Collections.Generic;
            namespace N
            {
                public class Box<T> { public T V; public Box(T v) { V = v; } public T Get() => V; }
                public struct Pair<A, B> { public A X; public B Y; public Pair(A x, B y) { X = x; Y = y; } }
                public static class Util { public static T Id<T>(T x) => x; }
            }
            namespace M { public class Box<T> { public T W; public Box(T w) { W = w; } } }
            public class Box<T> { public T U; public Box(T u) { U = u; } }
            public static class P
            {
                public static void Main()
                {
                    var b = new N.Box<int>(3);
                    var c = new M.Box<int>(4);
                    var d = new Box<int>(5);
                    var p = new N.Pair<int, string>(1, "x");
                    Console.WriteLine(b.Get() + c.W + d.U + " " + p.Y + N.Util.Id(7));
                    var l = new List<N.Box<string>> { new N.Box<string>("s") };
                    object o = l[0];
                    Console.WriteLine(l[0].V + (o is N.Box<string>));
                }
            }
            """;
        Assert.Equal("12 x7\nsTrue", Backends.AssertParity(program, "P"));
    }

    // The C entry name (`tcs_entry_<Class>_<Method>`) and the C names of members also use the C# spelling
    [Fact]
    public void CSharpNames_ReachBothBackends()
    {
        const string program = """
            using System;
            public enum Kind { BigValue, small }
            public class Player
            {
                public int maxHp = 3;
                public int XMLValue { get; set; } = 4;
                public int AddHp(int n) { maxHp += n; return maxHp; }
            }
            public class P
            {
                public static void Main()
                {
                    var p = new Player();
                    Console.WriteLine(p.AddHp(2) + ":" + p.XMLValue + ":" + (int)Kind.small);
                }
            }
            """;
        Assert.Equal("5:4:1", Backends.AssertParity(program, "P"));
        var c = Backends.EmitC([program], "P", lib: true);
        Assert.Contains("tcs_entry_P_Main", c);
        Assert.Contains("AddHp", c);
        Assert.DoesNotContain("add_hp", c);
    }

    // Names that are not C# reserved words can be used for members, types, and locals even if spelled the same as reserved words of other languages (C)
    [Fact]
    public void NamesLikeOtherLanguageKeywords_ReachBothBackends()
    {
        const string program = """
            using System;
            public record Span(int until);
            public enum Token { nil, then }
            public class local
            {
                public int end_ = 100;
                public int function;
                public int repeat { get; set; }
                public int union;
                public static int typedef = 7;
                public int end() => function + repeat;
                public int elseif(int not) { var auto = not + 1; return auto; }
            }
            public class P
            {
                public static void Main()
                {
                    var end = new local();
                    end.function = 3;
                    end.repeat = 4;
                    end.union = 5;
                    var nil = new Span(6);
                    Console.WriteLine(end.end() + ":" + end.elseif(1) + ":" + nil.until + ":" + (int)Token.then + ":" + end.end_ + ":" + end.union + ":" + local.typedef);
                }
            }
            """;
        Assert.Equal("7:2:6:1:100:5:7", Backends.AssertParity(program, "P"));
    }
}
