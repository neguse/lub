namespace TinyCs.Backends.Tests;

// How List.Contains, IndexOf, Remove and Queue.Contains compare elements (EqualityComparer<T>.Default), and how == compares records and record structs,
// for each kind of element, compared with the same program on CoreCLR
public class ElementEqualityDifferentialTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        public struct S { public int X; public string Name; public S(int x, string name) { X = x; Name = name; } }
        public struct F { public float V; public F(float v) { V = v; } }
        public struct Inner { public int N; public object O; }
        public struct Outer { public Inner I; public int? M; public R Rec; }
        public record R(int A, string B);
        public record Holder(object O, R Rec, float F, int? N, S S);
        public record struct RS(float F, string T);
        public class C { public int X; }
        """;

    private static string Program(string body) => Types + $$"""
        public static class P
        {
            static void Show(bool b) { Console.WriteLine(b ? "y" : "n"); }
            public static void Main()
            {
                {{body}}
            }
        }
        """;

    [Theory]
    // Numbers, NaN, strings, nulls
    [InlineData("var l = new List<int> { 1, 2, 3 }; Show(l.Contains(2)); Console.WriteLine(l.IndexOf(3)); Show(l.Remove(1)); Show(l.Contains(1));")]
    [InlineData("var l = new List<float> { 1f, float.NaN, -0f }; Show(l.Contains(float.NaN)); Console.WriteLine(l.IndexOf(0f)); Show(l.Remove(float.NaN));")]
    [InlineData("var l = new List<string> { \"a\", null, \"b\" + \"c\" }; Show(l.Contains(\"bc\")); Console.WriteLine(l.IndexOf(null)); Show(l.Remove(\"a\")); Console.WriteLine(l.Count);")]
    // References: identity, and records and boxes by what they are
    [InlineData("var c = new C(); var l = new List<C> { new C(), c }; Show(l.Contains(new C())); Console.WriteLine(l.IndexOf(c));")]
    [InlineData("var l = new List<R> { new R(1, \"a\"), null }; Show(l.Contains(new R(1, \"a\"))); Show(l.Contains(new R(1, \"b\"))); Console.WriteLine(l.IndexOf(null)); Show(l.Remove(new R(1, \"a\")));")]
    [InlineData("var l = new List<object> { 1, \"s\", new R(2, \"x\"), 2.5f, true }; Show(l.Contains(1)); Show(l.Contains(\"s\")); Show(l.Contains(new R(2, \"x\"))); Show(l.Contains(2.5f)); Show(l.Contains(true)); Show(l.Contains(2));")]
    // Structs, structs with a struct, a `T?` and a record in them, and `T?` elements
    [InlineData("var l = new List<S> { new S(1, \"a\"), new S(2, \"b\") }; Show(l.Contains(new S(2, \"b\"))); Console.WriteLine(l.IndexOf(new S(1, \"a\"))); Show(l.Remove(new S(2, \"x\"))); Show(l.Remove(new S(2, \"b\"))); Console.WriteLine(l.Count);")]
    [InlineData("var l = new List<F> { new F(float.NaN) }; Show(l.Contains(new F(float.NaN)));")]
    [InlineData("var a = new Outer(); a.I.N = 1; a.I.O = new R(1, \"a\"); a.M = 3; a.Rec = new R(2, \"b\"); var b = a; b.I.O = new R(1, \"a\"); var l = new List<Outer> { a }; Show(l.Contains(b)); b.M = null; Show(l.Contains(b));")]
    [InlineData("var l = new List<int?> { 1, null }; Show(l.Contains(null)); Show(l.Contains(1)); Console.WriteLine(l.IndexOf(2)); var f = new List<float?> { float.NaN }; Show(f.Contains(float.NaN));")]
    [InlineData("var q = new Queue<S>(); q.Enqueue(new S(1, \"a\")); q.Enqueue(new S(2, \"b\")); q.Dequeue(); Show(q.Contains(new S(1, \"a\"))); Show(q.Contains(new S(2, \"b\"))); var qs = new Queue<string>(); qs.Enqueue(\"x\"); Show(qs.Contains(\"x\"));")]
    // == of records and record structs, by their members
    [InlineData("var h = new Holder(1, new R(1, \"a\"), float.NaN, null, new S(1, \"s\")); var k = new Holder(1, new R(1, \"a\"), float.NaN, null, new S(1, \"s\")); Show(h == k); Show(h != k); Show(h == new Holder(2, null, 0f, 1, new S(1, \"s\"))); Holder n = null; Show(n == h); Show(h != null);")]
    [InlineData("var a = new RS(float.NaN, \"t\"); var b = new RS(float.NaN, \"t\"); Show(a == b); Show(a != new RS(1f, \"t\"));")]
    public void Elements_CompareAsEqualityComparerDefault(string body)
    {
        Backends.AssertParity(Program(body), "P");
    }

    // A KeyValuePair is read from a Dictionary, and compares as ValueType.Equals: its key and its value, each as EqualityComparer<T>.Default compares it
    private static string PairProgram(string body, string declarations = "") => Types + declarations + $$"""
        public static class P
        {
            static void Show(bool b) { Console.WriteLine(b ? "y" : "n"); }
            static KeyValuePair<K, V> Pair<K, V>(K k, V v)
            {
                var d = new Dictionary<K, V>();
                d[k] = v;
                var r = new List<KeyValuePair<K, V>>();
                foreach (var kv in d) r.Add(kv);
                return r[0];
            }
            static bool Has<K, V>(List<KeyValuePair<K, V>> l, KeyValuePair<K, V> p) { return l.Contains(p); }
            public static void Main()
            {
                {{body}}
            }
        }
        """;

    [Theory]
    // A key and a value of a string by their text, of a float as float.Equals, of a class by identity
    [InlineData("string a = \"ab\"; string b = \"a\"; b = b + \"b\"; var l = new List<KeyValuePair<string, int>> { Pair(a, 1) }; Show(l.Contains(Pair(b, 1))); Console.WriteLine(l.IndexOf(Pair(b, 1))); Show(l.Contains(Pair(b, 2))); Show(l.Remove(Pair(b, 1))); Console.WriteLine(l.Count);")]
    [InlineData("var l = new List<KeyValuePair<int, float>> { Pair(1, float.NaN), Pair(2, -0f) }; Show(l.Contains(Pair(1, float.NaN))); Console.WriteLine(l.IndexOf(Pair(2, 0f))); Show(l.Contains(Pair(1, 1f)));")]
    [InlineData("var c = new C(); var l = new List<KeyValuePair<C, string>> { Pair(c, \"x\") }; Show(l.Contains(Pair(c, \"x\"))); Show(l.Contains(Pair(new C(), \"x\"))); Show(l.Contains(Pair(c, \"y\")));")]
    // A value of a struct, a record, a record struct, an object, a `T?`, a KeyValuePair, a tuple by its own equality
    [InlineData("var l = new List<KeyValuePair<string, S>> { Pair(\"k\", new S(1, \"a\")) }; Show(l.Contains(Pair(\"k\", new S(1, \"a\")))); Show(l.Contains(Pair(\"k\", new S(1, \"b\")))); var f = new List<KeyValuePair<int, F>> { Pair(1, new F(float.NaN)) }; Show(f.Contains(Pair(1, new F(float.NaN))));")]
    [InlineData("var l = new List<KeyValuePair<int, R>> { Pair(1, new R(1, \"a\")), Pair(2, (R)null) }; Show(l.Contains(Pair(1, new R(1, \"a\")))); Show(l.Contains(Pair(1, new R(1, \"b\")))); Console.WriteLine(l.IndexOf(Pair(2, (R)null))); var s = new List<KeyValuePair<int, RS>> { Pair(1, new RS(float.NaN, \"t\")) }; Show(s.Contains(Pair(1, new RS(float.NaN, \"t\")))); Show(s.Contains(Pair(1, new RS(1f, \"t\"))));")]
    [InlineData("var l = new List<KeyValuePair<string, object>> { Pair(\"a\", (object)1), Pair(\"b\", (object)new R(2, \"x\")), Pair(\"c\", (object)\"s\"), Pair(\"d\", (object)new C()) }; Show(l.Contains(Pair(\"a\", (object)1))); Show(l.Contains(Pair(\"b\", (object)new R(2, \"x\")))); Show(l.Contains(Pair(\"c\", (object)\"s\"))); Show(l.Contains(Pair(\"a\", (object)2))); Show(l.Contains(Pair(\"d\", (object)new C())));")]
    [InlineData("var l = new List<KeyValuePair<int, int?>> { Pair(1, (int?)null), Pair(2, (int?)3) }; Show(l.Contains(Pair(1, (int?)null))); Show(l.Contains(Pair(2, (int?)3))); Show(l.Contains(Pair(1, (int?)0))); var f = new List<KeyValuePair<int, float?>> { Pair(1, (float?)float.NaN) }; Show(f.Contains(Pair(1, (float?)float.NaN)));")]
    [InlineData("var l = new List<KeyValuePair<int, KeyValuePair<string, float>>> { Pair(1, Pair(\"a\", float.NaN)) }; Show(l.Contains(Pair(1, Pair(\"a\", float.NaN)))); Show(l.Contains(Pair(1, Pair(\"b\", float.NaN)))); var t = new List<KeyValuePair<int, (int, string)>> { Pair(1, (2, \"x\")) }; Show(t.Contains(Pair(1, (2, \"x\")))); Show(t.Contains(Pair(1, (2, \"y\"))));")]
    // Every operation that compares elements, and a KeyValuePair in a `T?` and in a tuple
    [InlineData("var q = new Queue<KeyValuePair<string, int>>(); q.Enqueue(Pair(\"a\", 1)); Show(q.Contains(Pair(\"a\", 1))); Show(q.Contains(Pair(\"a\", 2))); var l = new List<KeyValuePair<string, int>> { Pair(\"a\", 1) }; Show(TinySystem.List.Contains(l, Pair(\"a\", 1)));")]
    [InlineData("var n = new List<KeyValuePair<string, float>?> { Pair(\"a\", float.NaN), null }; Show(n.Contains(Pair(\"a\", float.NaN))); Show(n.Contains(null)); Console.WriteLine(n.IndexOf(Pair(\"b\", float.NaN))); var t = new List<(int, KeyValuePair<string, int>)> { (1, Pair(\"a\", 1)) }; Show(t.Contains((1, Pair(\"a\", 1)))); Show(t.Contains((1, Pair(\"b\", 1))));")]
    // In a generic method, as the type arguments compare
    [InlineData("string a = \"ab\"; string b = \"a\"; b = b + \"b\"; Show(Has(new List<KeyValuePair<string, float>> { Pair(a, float.NaN) }, Pair(b, float.NaN))); Show(Has(new List<KeyValuePair<int, R>> { Pair(1, new R(1, a)) }, Pair(1, new R(1, b))));")]
    public void Pairs_CompareAsEqualityComparerDefault(string body)
    {
        Backends.AssertParity(PairProgram(body), "P");
    }

    // A struct, a record and a record struct with a KeyValuePair member compare it by its key and its value
    [Fact]
    public void MembersOfAPair_CompareAsEqualityComparerDefault()
    {
        Backends.AssertParity(PairProgram("""
            var l = new List<Slot> { new Slot { P = Pair("a", float.NaN), Tag = 1 } };
            Show(l.Contains(new Slot { P = Pair("a", float.NaN), Tag = 1 }));
            Show(l.Contains(new Slot { P = Pair("b", float.NaN), Tag = 1 }));
            var a = new PR(Pair("a", float.NaN), 1);
            Show(a == new PR(Pair("a", float.NaN), 1));
            Show(a != new PR(Pair("a", 1f), 1));
            var rl = new List<PR> { a };
            Show(rl.Contains(new PR(Pair("a", float.NaN), 1)));
            var rs = new PRS(Pair("a", float.NaN));
            Show(rs == new PRS(Pair("a", float.NaN)));
            Show(rs != new PRS(Pair("b", float.NaN)));
            """, """
            public struct Slot { public KeyValuePair<string, float> P; public int Tag; }
            public record PR(KeyValuePair<string, float> P, int N);
            public record struct PRS(KeyValuePair<string, float> P);

            """), "P");
    }
}
