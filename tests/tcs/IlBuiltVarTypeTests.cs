using Tcs;
namespace TinyCs.Tests;

/// <summary>builder が自分で作る変数と field の参照 (一時の変数、self、accessor の中の field) が型を持つことを確かめる。</summary>
public class IlBuiltVarTypeTests
{
    private const string Source = """
        using System.Collections.Generic;
        public struct Pt { public int X; public int Y; }
        public record Rec(int A, string B);
        public interface INamed { string Name { get; set; } }
        public class Item : INamed
        {
            public string Name { get; set; } = "";
            public int Count;
            public Pt Pos;
            public Item? Next;
            public int Twice() { return Count * 2; }
            public int UsesSelf() { return Twice() + Count; }
        }
        public class Holder
        {
            public static int Step(Item item) { return item.Count++; }
            public static int? Chain(Item? item) { return item?.Next?.Count; }
            public static Item Init() { return new Item { Count = 1, Name = "a" }; }
            public static HashSet<int> Set() { return new HashSet<int> { 1, 2 }; }
            public static int Parse(string s) { return int.TryParse(s, out var v) ? v : -1; }
            public static int Lookup(Dictionary<string, int> d) { return d.TryGetValue("k", out var v) ? v : 0; }
            public static string Switch(int x) { return x switch { 1 => "one", _ => "many" }; }
            public static int Nested(Item item) { item.Pos.X += 2; return item.Pos.X; }
            public static int Assign(Item item) { int y; return (y = item.Count) + y; }
            static void Two(out int a, out string b) { a = 1; b = "b"; }
            public static int Outs(string s) { int.TryParse(s, out _); Two(out var a, out string b); Two(out _, out b); return a + (b == "" ? 0 : 1); }
            public static float Decon() { var (a, b) = (1, "x"); int c; string d; (c, d) = (2, "y"); (_, var e) = (3, 4f); return a + c + e + (b == d ? 0 : 1); }
            public static int Each(List<Pt> points, HashSet<int> set) { int n = 0; foreach (var p in points) n += p.X; foreach (var i in set) n += i; return n; }
            public static void Clear(Dictionary<string, int> d, List<int> l) { d.Clear(); l.Clear(); }
            public static T Dflt<T>() { return default(T)!; }
        }
        """;

    // Variables and fields without a type, as `name` and `.name`
    private static void Untyped(object node, List<string> into)
    {
        if (node is IlVar v && v.Ty == null) into.Add(v.Name);
        if (node is IlField f && f.Ty == null) into.Add("." + f.Name);
        foreach (var child in TcsVm.IlNodes.Children(node)) Untyped(child, into);
    }

    [Fact]
    public void TemporariesSelfAndFieldsCarryTypes()
    {
        var program = IlExport.Export([Source]);
        Assert.Empty(program.Diagnostics);
        var untyped = new List<string>();
        foreach (var c in program.Classes)
        {
            foreach (var m in c.Methods)
            {
                if (m.Body != null) Untyped(m.Body, untyped);
            }
            foreach (var ctor in c.Ctors)
            {
                if (ctor.Body != null) Untyped(ctor.Body, untyped);
            }
        }
        Assert.Empty(untyped);
    }

    [Fact]
    public void TemporaryHasTheTypeOfItsValue()
    {
        var program = IlExport.Export([Source]);
        var body = program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "Init").Body!;
        var vars = new List<IlVar>();
        CollectVars(body, vars);
        var init = vars.First(v => v.Name == "__tcs_init");
        Assert.Equal(IlTypeKind.Class, init.Ty!.Kind);
        Assert.Equal("Item", init.Ty.Name);
    }

    [Theory]
    [InlineData("Outs", "a", "Int")]
    [InlineData("Outs", "b", "String")]
    [InlineData("Outs", "_", "Int")]
    [InlineData("Decon", "a", "Int")]
    [InlineData("Decon", "d", "String")]
    [InlineData("Decon", "e", "Float")]
    [InlineData("Each", "p", "Struct")]
    [InlineData("Each", "i", "Int")]
    [InlineData("Clear", "k", "String")]
    [InlineData("Dflt", "__tcs_dm_T", "Named")]
    public void VariableHasTheTypeOfItsDeclaration(string method, string name, string kind)
    {
        var program = IlExport.Export([Source]);
        var body = program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == method).Body!;
        var vars = new List<IlVar>();
        CollectVars(body, vars);
        Assert.Empty(program.Diagnostics);
        Assert.Equal(kind, vars.First(v => v.Name == name).Ty!.Kind.ToString());
    }

    private static void CollectVars(object node, List<IlVar> into)
    {
        if (node is IlVar v) into.Add(v);
        foreach (var child in TcsVm.IlNodes.Children(node)) CollectVars(child, into);
    }
}
