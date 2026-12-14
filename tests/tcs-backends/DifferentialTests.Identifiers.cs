namespace TinyCs.Backends.Tests;

// User identifiers become names in both backends with their C# spelling. Spellings
// that collide with names reserved by the generated code stop on both backends with the same shared facts diagnostic before
// IL is produced
public class IdentifiersDifferentialTests
{
    private const string IdentifierProgram = """
        using System;
        namespace Game_Core { public class X { } }
        public class My_Type { public int __hp; }
        public class P
        {
            public void @new() { }
            public static void Main()
            {
                var 速度 = 1;
                Console.WriteLine(速度);
            }
        }
        """;

    [Fact]
    public void ReservedIdentifiers_BothBackendsStopWithDiagnostic()
    {
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([IdentifierProgram], "P"),
                     () => Backends.EmitC([IdentifierProgram], "P"),
                 })
        {
            var ex = Assert.Throws<InvalidOperationException>(run);
            Assert.Contains("(3,35): error TCS1001: unsupported syntax: DoubleUnderscoreIdentifier(__hp)", ex.Message);
            Assert.Contains("(6,5): error TCS1001: unsupported syntax: ReservedClassKey(new)", ex.Message);
        }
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
