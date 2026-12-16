using System.Text.RegularExpressions;
using Tcs;

namespace TinyCs.Backends.Tests;

/// <summary>
/// The C name of an entity is its display text (Compiler/Names.cs) encoded into a C identifier, and the encoding is injective:
/// Names.CDecode gives the display text back, and the display text names one entity. Names that have no `_` and are ASCII keep their old spelling.
/// </summary>
public class CNameTests
{
    [Theory]
    [InlineData("Game", "Game")]
    [InlineData("Lub.Gfx.Pass", "Lub_Gfx_Pass")]
    [InlineData("Game.OnError(string)", "Game_OnError__string")]
    [InlineData("G.SetA(Node,Node)", "G_SetA__NodeZcNode")]
    [InlineData("P.Keep(List<int>)", "P_Keep__ListZlintZg")]
    [InlineData("P.Main()", "P_Main__")]
    [InlineData("Tcs.Binder.Bind(Tcs.Node,int[],float?)", "Tcs_Binder_Bind__Tcs_NodeZcintZaZcfloatZq")]
    [InlineData("P.Map<int,string>(List<int>)", "P_Map__ZlintZcstringZgZpListZlintZg")]
    [InlineData("A.B_C", "A_B_0C")]
    [InlineData("A_B.C", "A_0B_C")]
    [InlineData("A._x", "A__0x")]
    [InlineData("N.Box<int,N.Item>", "N_Box_2int_4N_Item_3")]
    [InlineData("P.M(My_Type)", "P_M__MyZuType")]
    [InlineData("速度", "_1e9_180_19f_1e5_1ba_1a6")]
    public void C_WritesTheDisplayText(string display, string c)
    {
        Assert.Equal(c, Names.C(display));
        Assert.Equal(display, Names.CDecode(c));
    }

    // Texts that a looser encoding would give one C name: each has its own, and it decodes back
    [Fact]
    public void C_IsInjective()
    {
        string[] texts =
        [
            "A.B.C", "A.B_C", "A_B.C", "A_B_C", "A__B", "A._B", "A_.B", "_A", "__A", "A_0B", "Z", "ZZ", "A.Z(Z)", "A.Z(ZZ)",
            "Box<int>", "Box_of_int", "Box<Box<int>>", "Box<int>.Inner", "Box<int,int>", "Box<(int,int)>", "Box<int[]>", "Box<int?>",
            "P.M()", "P.M(int)", "P.M(int,int)", "P.M(int[])", "P.M(int?)", "P.M(List<int>)", "P.M<int>(int)", "P.M(out int)", "P.M(N.T)", "P.M(N_T)",
            "P.M(Dictionary<int,string>.Keys)", "P.M((int,int))", "P.M(!!0)", "P.Put(int:!0)", "P.@new(int)", "P.get_X", "P.get.X", "P.M(@int)",
            "名前.型", "名前_型", "P.M(名前)", "P.M(global::List<int>)",
        ];
        var seen = new Dictionary<string, string>();
        foreach (var text in texts)
        {
            var c = Names.C(text);
            Assert.Matches("^[A-Za-z0-9_]+$", c);
            Assert.False(seen.ContainsKey(c), $"{text} and {(seen.TryGetValue(c, out var other) ? other : "")} are both {c}");
            seen[c] = text;
            Assert.Equal(text, Names.CDecode(c));
        }
    }

    private const string Program = """
        using System;
        using System.Collections.Generic;
        namespace A { public static class B_C { public static int V = 1; public static int Get() => V; } }
        namespace A.B { public static class C { public static int V = 2; public static int Get() => V; } }
        namespace A_B { public static class C { public static int V = 3; public static int Get(int x) => V + x; } }
        namespace 名前 { public class 型 { public int 値 = 4; public int 足す(int 数) => 値 + 数; } }
        namespace N
        {
            public class Box<T> { public T Item; public Box(T item) { Item = item; } public T Get() => Item; }
            public struct Pair<K, V> { public K Key; public V Value; public Pair(K k, V v) { Key = k; Value = v; } }
        }
        public struct Vec { public int X_part; public int Y; public Vec(int x, int y) { X_part = x; Y = y; } }
        public record Point(int X, int Y);
        public interface IShape { int Area(); }
        public class Rect : IShape { public int W = 2; public int H = 3; public int Area() => W * H; public int Size { get; set; } = 5; }
        public enum Color { Red, Green_Blue }
        public class Holder_
        {
            public static List<N.Box<string>> Boxes = new List<N.Box<string>>();
            public int _hidden = 1;
            public int M(int a) => a + _hidden;
            public int M(int a, Vec v) => a + v.Y;
            public int M(N.Box<int> b) => b.Get();
            public static T Id<T>(T x) => x;
        }
        public static class P
        {
            public static void Setup()
            {
                var h = new Holder_();
                Holder_.Boxes.Add(new N.Box<string>("s"));
                var p = new N.Pair<int, Point>(1, new Point(2, 3));
                IShape s = new Rect();
                Func<int, int> twice = x => x * 2;
                Console.WriteLine(A.B_C.Get() + A.B.C.Get() + A_B.C.Get(1) + new 名前.型().足す(1) + h.M(1) + h.M(1, new Vec(1, 2)) + h.M(new N.Box<int>(7))
                    + Holder_.Id(3) + Holder_.Id("x") + p.Value.Y + s.Area() + new Rect().Size + twice(2) + Color.Green_Blue);
            }
        }
        """;

    // Every identifier of the C that has the prefix of an entity's C name decodes to the display text of an entity of the program,
    // and that text is the display of one entity: the runtime has no name in those spaces, and no two entities share a C name
    [Fact]
    public void CSymbols_DecodeToTheirIdentity()
    {
        var job = TcsCompile.Il(Outputs.C);
        job.Inputs.Source("p.cs", Program);
        var compiled = job.Run();
        Assert.True(compiled.Il != null, string.Join("\n", compiled.Blocking.Select(d => d.ToString())));
        var program = compiled.Il!;
        var labels = program.Labels;
        var entities = new HashSet<string>();
        var types = new List<(string Name, List<ExField> Fields, List<ExMethod> Methods, List<ExCtor> Ctors)>();
        foreach (var c in program.Classes) types.Add((labels.Name(c.Id), c.Fields, c.Methods, c.Ctors));
        foreach (var s in program.Structs) types.Add((labels.Name(s.Id), [.. s.Fields, .. s.StaticFields], s.Methods, s.Ctors));
        foreach (var t in types)
        {
            Assert.True(entities.Add(t.Name), "two types are " + t.Name);
            foreach (var f in t.Fields) Assert.True(entities.Add(Names.Display(t.Name, labels.Name(f.Id))), "two fields are " + t.Name + "." + labels.Name(f.Id));
            foreach (var m in t.Methods) Assert.True(entities.Add(Names.Display(t.Name, labels.Name(m.Id))), "two methods are " + t.Name + "." + labels.Name(m.Id));
            foreach (var m in t.Methods) entities.Add(Names.Display(t.Name, labels.ShortName(m.Id)));
            foreach (var x in t.Ctors) entities.Add(Names.Display(t.Name, labels.Name(x.Id)));
        }
        foreach (var e in program.EnumTypes) Assert.True(entities.Add(labels.Name(e.Id)), "two types are " + labels.Name(e.Id));
        // A function lifted out of a body is an entity of its own: the function it is made in and its number there
        foreach (var f in program.Lambdas) Assert.True(entities.Add(Names.Display(labels.Owner(f.Id), labels.Name(f.Id))), "two functions are " + labels.Name(f.Id));
        // The C output declares the library's Utf8Bytes as a struct of its own
        entities.Add("TinySystem.Text.Utf8Bytes");
        foreach (var t in types)
        {
            entities.Add(Names.Display(t.Name, Names.New));
            entities.Add(Names.Display(t.Name, Names.StructCtor));
            entities.Add(Names.Display(t.Name, Names.Equality));
        }

        var text = Backends.EmitC([Program], null, lib: true);
        var symbols = new HashSet<string>();
        foreach (Match m in Regex.Matches(text, @"\b[A-Za-z_][A-Za-z0-9_]*\b")) symbols.Add(m.Value);
        int decoded = 0;
        foreach (var symbol in symbols)
        {
            string? prefix = null;
            foreach (var p in Names.CPrefixes())
            {
                if (symbol.StartsWith(p, StringComparison.Ordinal) && (prefix == null || p.Length > prefix.Length)) prefix = p;
            }
            if (prefix == null) continue;
            var display = Names.CDecode(symbol[prefix.Length..]);
            Assert.True(display != null && entities.Contains(display), $"{symbol} ({display}) names no entity of the program");
            Assert.Equal(symbol, prefix + Names.C(display!));
            decoded++;
        }
        Assert.True(decoded > 50, decoded + " C names of entities");
        foreach (var name in new[] { "A.B_C", "A.B.C", "A_B.C", "名前.型", "N.Box<int>", "N.Box<string>", "N.Pair<int,Point>", "Holder_", "Vec" })
        {
            Assert.Contains(name, entities);
            Assert.Contains("Tcs_" + Names.C(name), symbols);
        }
    }
}
