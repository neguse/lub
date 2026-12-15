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
}
