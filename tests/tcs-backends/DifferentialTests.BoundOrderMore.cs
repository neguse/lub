namespace TinyCs.Backends.Tests;

// Copies and elements of collections, foreach over sets and dictionaries, records, checked, do while, T?, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundOrderMoreDifferentialTests
{
    private static string More(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public record Pt(int X, int Y);
        public class Bag
        {
            public List<int> Items;
            public HashSet<int> Set;
            public Dictionary<string, int> Map;
            public K? Kind;
            public int? N;
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static Bag B(Bag b) { Console.WriteLine("B"); return b; }
            static Pt Q(int x, int y) { Console.WriteLine("Q" + x + y); return new Pt(x, y); }
            static K? Pick(int v) { Console.WriteLine("Pick" + v); if (v > 2) return null; return (K)v; }
            static int? Num(int v) { Console.WriteLine("Num" + v); if (v > 5) return null; return v * 2; }
            static int Run(Bag b, Bag none, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Bag();
                b.Items = new List<int>();
                b.Items.Add(1); b.Items.Add(2); b.Items.Add(3);
                b.Set = new HashSet<int>();
                b.Set.Add(5); b.Set.Add(6);
                b.Map = new Dictionary<string, int>();
                b.Map["a"] = 1; b.Map["b"] = 2;
                Console.WriteLine(Run(b, new Bag(), 4));
                Console.WriteLine(b.Items.Count);
            }
        }
        """;

    [Theory]
    // A new List with the elements of a List, of an array, of the keys and of the values of a Dictionary: a copy
    [InlineData("var l = new List<int>(b.Items); l.Add(T(4)); x = l.Count * 10 + b.Items.Count; var a = new int[] { T(1), T(2), x }; var m = new List<int>(a); a[0] = 9; var ks = new List<string>(b.Map.Keys); var vs = new List<int>(B(b).Map.Values); b.Map[\"c\"] = 3; x += m[0] + m.Count + ks.Count + vs[T(1)]; Console.WriteLine(string.Join(\",\", ks));")]
    // The elements of a new List and of a new array are evaluated in order
    [InlineData("var l = new List<int> { T(1), x, T(2) + x, x++, x, b.Items[T(0)] }; foreach (var v in l) Console.WriteLine(v); var s = new string[] { \"a\", \"b\" + T(3) }; var e = new List<string> { }; x = l.Count + s.Length + e.Count; Console.WriteLine(string.Join(\"+\", s));")]
    // foreach over a HashSet, over a Dictionary (its pairs), and over its keys and its values
    [InlineData("foreach (var v in B(b).Set) x += v * T(2); foreach (var kv in B(b).Map) { Console.WriteLine(kv.Key + \"=\" + kv.Value); x += kv.Value + T(kv.Value) + kv.Key.Split('a').Length; }")]
    [InlineData("foreach (var k in b.Map.Keys) { Console.WriteLine(k); b.Map[k] = b.Map[k] + T(10); } foreach (var v in B(b).Map.Values) { x += v; if (v > 11) break; } foreach (string k in B(b).Map.Keys) { if (k == \"a\") continue; x += b.Map[k]; }")]
    // Records are compared by their members, and collections by identity
    [InlineData("var p = Q(1, 2); var q = Q(1, T(2)); if (p == q) x += 10; if (p != Q(T(1), 3)) x += 100; Pt no = null; if (no == p || p == no) x = -1; if (p != no) x++; var l = b.Items; if (l == b.Items) x += 1000; if (l != new List<int>(l)) x += 2000; var d = b.Map; if (d == B(b).Map && b.Set != null) x += 4000;")]
    // checked arithmetic that does not overflow, and unchecked arithmetic that does
    [InlineData("x = checked(x + T(1) * 3 - -x); x += unchecked(x * 1000000 * 1000000); x = checked(-T(5) + (x > 0 ? T(1) : T(2)));")]
    // do while: the body runs before the first test, and a continue goes to the test
    [InlineData("do { x += T(1); if (x == 7) continue; if (x > 9) break; } while (x < T(8)); do x--; while (x > 0);")]
    [InlineData("do { x++; if (x % 2 == 0) continue; Console.WriteLine(x); if (x > 20) break; } while (b.Items.Count + T(x) < 12); int n = 0; do { n++; do { x += n; } while (x % 3 != 0 && b.Items[0] + T(x) > 0); } while (n < 3);")]
    // T?: a value or nothing
    [InlineData("var k = Pick(T(1)); if (k == null) x = -1; else x = (int)k.Value; K? o = null; o = k; b.Kind = o; int? n = Num(x); bool has = n.HasValue && null != k; x += (has ? n.Value : 0) + (int)b.Kind.Value; K? c = x > 0 ? k : null; if (c != null) x++; b.N = T(3); x += b.N.Value; if (Pick(T(7)) == null && !Num(9).HasValue && none.N == null) x += 1000;")]
    // null is of every type whose values can be null
    [InlineData("Bag z = (Bag)null; string s = (string)null; if (z == null && s == null) x++; if ((List<int>)null == null) x += 2; object o = (object)null; if (o == null) x += 4;")]
    public void More_IsInTheOrderOfCoreClr(string body)
    {
        Backends.AssertParity(More(body), "P");
    }

    [Theory]
    [InlineData("x = T(1); var l = new List<int>(none.Items); x = T(2);")]
    [InlineData("x = T(1); foreach (var v in none.Set) x++; x = T(2);")]
    [InlineData("x = T(1); foreach (var kv in none.Map) x++; x = T(2);")]
    [InlineData("x = T(1); foreach (var k in none.Map.Keys) x++; x = T(2);")]
    [InlineData("x = T(1); var l = new List<int> { T(2), none.Items[0], T(3) };")]
    [InlineData("x = checked(T(2147483647) + T(1)) + T(3);")]
    [InlineData("x = T(1) + checked(-T(-2147483647 - 1)) + T(3);")]
    [InlineData("x = checked(T(65536) * T(65536) - T(1));")]
    [InlineData("x = T(1) + Num(9).Value + T(2);")]
    [InlineData("K? k = null; x = T(1); x = (int)k.Value + T(2);")]
    [InlineData("x = T(1) + b.N.Value;")]
    [InlineData("do { x = T(1) / (x - 4); } while (T(2) > 0);")]
    public void MoreFault_IsWhereCoreClrFaults(string body)
    {
        Backends.AssertFaultParity(More(body), "P");
    }
}
