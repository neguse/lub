using Tcs;
namespace TinyCs.Tests;

/// <summary>構文の式から作った IL の式が、検査済みの型 (Ty) を持つことを確かめる。</summary>
public class IlExprTypeTests
{
    // The value of `return <expr>;` in the body of `static <type> F(...)`
    private static IlExpr Returned(string returnType, string expr, string parameters = "", string declarations = "") => Returned(returnType, expr, parameters, declarations, out _);

    // The same, and the labels of its export
    private static IlExpr Returned(string returnType, string expr, string parameters, string declarations, out Labels labels)
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            """ + "\n" + declarations + "\npublic class Holder { public int Field; public static int G(int v) { return v; } public static " + returnType + " F(" + parameters + ") { return " + expr + "; } }"]);
        Assert.Empty(program.Diagnostics);
        var body = program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!;
        labels = program.Labels;
        return IlShape.Returned(body);
    }

    [Theory]
    [InlineData("int", "1 + 2", "", "int")]
    [InlineData("float", "x * 2f", "float x", "float")]
    [InlineData("bool", "x < y", "int x, int y", "bool")]
    [InlineData("string", "s + x", "string s, int x", "string")]
    [InlineData("int", "x", "int x", "int")]
    [InlineData("int", "h.Field", "Holder h", "int")]
    [InlineData("int", "xs[0]", "List<int> xs", "int")]
    [InlineData("int", "xs.Count", "List<int> xs", "int")]
    [InlineData("string", "d[k]", "Dictionary<int, string> d, int k", "string")]
    [InlineData("int", "G(x)", "int x", "int")]
    [InlineData("List<float>", "new List<float>()", "", "System.Collections.Generic.List<float>")]
    public void ExpressionCarriesItsCheckedType(string returnType, string expr, string parameters, string type)
    {
        var e = Returned(returnType, expr, parameters, "public static class Ext { }", out var labels);
        Assert.NotNull(e.Ty);
        Assert.Equal(type, IlType.Text(e.Ty!, labels));
    }

    [Fact]
    public void SubexpressionsCarryTheirTypes()
    {
        var program = IlExport.Export(["""
            public class Holder
            {
                public static float F(int x, float y) { return x * 2 + y; }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var value = Assert.IsType<IlReturn>(program.Classes.Single().Methods.Single().Body!.Stats.Last()).Value!;
        var typed = new List<string>();
        Collect(value, typed, program.Labels);
        Assert.Contains("IlVar:int", typed);
        Assert.Contains("IlVar:float", typed);
        Assert.Contains("IlLit:int", typed);
        Assert.Equal("float", IlType.Text(value.Ty!, program.Labels));
    }

    private static void Collect(object node, List<string> into, Labels labels)
    {
        if (node is IlExpr e && e.Ty != null) into.Add(IlNodes.Name(e) + ":" + IlType.Text(e.Ty, labels));
        foreach (var child in IlNodes.Children(node)) Collect(child, into, labels);
    }

    [Fact]
    public void TypeIsNotPartOfTheDumpText()
    {
        var e = Returned("int", "x + 1", "int x", "", out var labels);
        Assert.DoesNotContain("int", IlNodes.Dump(e, labels));
    }

    [Fact]
    public void NullLiteralHasNoTypeOfItsOwn()
    {
        var e = Returned("string?", "null");
        Assert.Null(e.Ty);
    }

    [Fact]
    public void DoubleValueIsFloat()
    {
        // MathF is not in the subset, and System.Math returns double: the IL value is f32
        var e = Returned("float", "(float)System.Math.Sqrt(x)", "float x", "", out var labels);
        var types = new List<string>();
        Collect(e, types, labels);
        Assert.DoesNotContain(types, t => t.EndsWith(":double"));
        Assert.Contains("IlCall:float", types);
    }

    [Fact]
    public void TypeChecksAndVoidCallsMadeByTheBuilderCarryTypes()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Item { int v; public int Value { get { return v; } set { v = value; } } }
            public class Holder
            {
                public static bool IsText(object o) { return o is string s && s == "a"; }
                public static bool IsString(object o) { return o is string; }
                public static HashSet<int> Set() { return new HashSet<int> { 1 }; }
                public static Item Make() { return new Item { Value = 2 }; }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var typed = new List<string>();
        foreach (var m in program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods) Collect(m.Body!, typed, program.Labels);
        Assert.Contains("IlIsPrimType:bool", typed);
        Assert.Contains("IlAs:string", typed);
        // The Add of an element of a set gives a bool, which is dropped
        Assert.Contains("IlCall:bool", typed);
        Assert.Contains("IlInvoke:void", typed);
    }

    // A call carries the type it returns wherever the builder makes it: in a lowering, as the value of several results, as an accessor
    [Fact]
    public void CallsCarryTheTypeTheyReturn()
    {
        var program = IlExport.Export(["""
            using System;
            using System.Collections.Generic;
            public struct V
            {
                public int X;
                public int P { get { return X; } set { X = value; } }
                public static V operator +(V a, V b) { var r = new V(); r.X = a.X + b.X; return r; }
                public V(int x) { X = x; }
            }
            public record struct R(int A);
            public class Item
            {
                public V Pos;
                int count;
                public int Count { get { return count; } set { count = value; } }
                public static int Total { get { return 1; } set { } }
                public bool Try(out int n) { n = count; return true; }
                public static void Fill(out int a, out int b) { a = 1; b = 2; }
            }
            public class Holder
            {
                public static int F(Item item, Dictionary<string, int> d, HashSet<int> set, object o, string s)
                {
                    item.Count += 2;
                    item.Count++;
                    Item.Total += 1;
                    item.Pos.P += 3;
                    item.Pos += new V(1);
                    var m = new Dictionary<string, int> { { "a", 1 } };
                    int n = 0;
                    foreach (var i in set) n += i;
                    Item.Fill(out var a, out var b);
                    if (item.Try(out var c) && d.TryGetValue("k", out var v) && int.TryParse(s, out var p) && float.TryParse(s, out var f)) n += a + b + c + v + p + (int)f;
                    if (o is Item { Count: 3 }) n++;
                    bool same = new R(1) != new R(2) && o == (object)item;
                    return same ? n : Eng.Gfx.Poll(out int x) ? x : 0;
                }
            }
            """], referenceSources: ["namespace Eng { public static class Gfx { public static bool Poll(out int x) { x = 0; return false; } } }"]);
        Assert.Empty(program.Diagnostics);
        var untyped = new List<string>();
        foreach (var c in program.Classes)
            foreach (var m in c.Methods)
                if (m.Body != null) UntypedCalls(m.Body, untyped, program.Labels);
        foreach (var st in program.Structs)
            foreach (var m in st.Methods)
                if (m.Body != null) UntypedCalls(m.Body, untyped, program.Labels);
        Assert.Empty(untyped);
    }

    // The expressions a lowering makes carry a type: only null has none
    [Fact]
    public void LoweredExpressionsCarryTypes()
    {
        var program = IlExport.Export(["""
            using System;
            using System.Collections.Generic;
            public enum Bits : uint { A = 1, B = 0x80000000 }
            public interface IShape { int Area(); }
            public struct V { public int X; public int P { get { return X; } set { X = value; } } }
            public class Node
            {
                public Node? Next;
                public int Count;
                public V Pos;
                public Func<int, int>? F;
                public Func<int, int> G = x => x;
                public Node Self() { return this; }
                public int Call(int x) { return G(x); }
                public static V Make() { return new V(); }
            }
            public class Holder
            {
                public static int? F(Node? n, object o, List<Bits> bits, int? b, float? h)
                {
                    bits.Sort();
                    var shape = o as IShape;
                    b++;
                    h++;
                    int? viaCall = n?.Self()?.Count;
                    int? viaDelegate = n?.Next?.F?.Invoke(1);
                    return n?.Next?.Count + n.G(2) + (shape == null ? 0 : 1) + viaCall + viaDelegate + b + (h == null ? 0 : 1);
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var untyped = new List<string>();
        foreach (var c in program.Classes)
            foreach (var m in c.Methods)
                if (m.Body != null) Untyped(m.Body, untyped, program.Labels);
        Assert.Empty(untyped);
    }

    private static void Untyped(object node, List<string> into, Labels labels)
    {
        if (node is IlExpr e && e.Ty == null && !IlLiterals.IsNull(e)) into.Add(IlNodes.Dump(e, labels));
        foreach (var child in IlNodes.Children(node)) Untyped(child, into, labels);
    }

    private static void UntypedCalls(object node, List<string> into, Labels labels)
    {
        if (node is IlExpr e && e.Ty == null && (e is IlCall || e is IlStaticCall || e is IlHostCall || e is IlInvoke)) into.Add(IlNodes.Dump(e, labels));
        foreach (var child in IlNodes.Children(node)) UntypedCalls(child, into, labels);
    }
}
