namespace TinyCs.Backends.Tests;

// Bodies that go through the bound tree (tests/tcs/BoundTreeTests.cs): what they evaluate, in what order, and where a null receiver is found,
// compared with the same program on CoreCLR
public class BoundOrderDifferentialTests
{
    // The statements under test are the body of Run, which has nothing else in it: the methods that print are built by IlBuild
    private static string Program(string body) => $$"""
        using System;
        public class Box
        {
            public int F;
            public bool On;
            public Box Next;
            public static int Count;
            public int Plus(int v) { Console.WriteLine("Plus " + v); return F + v; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static bool C(bool v) { Console.WriteLine("C"); return v; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static int Run(Box b, Box none, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Next = new Box();
                Console.WriteLine(Run(b, null, 5));
                Console.WriteLine(b.F);
                Console.WriteLine(Box.Count);
            }
        }
        """;

    // The body under test goes through the bound tree: the program has no more bodies built by IlBuild than the same program with an empty body
    private static void AssertBound(Func<string, string> program, string body)
    {
        Assert.Equal(Unbound(program("")), Unbound(program(body)));
    }

    private static List<string> Unbound(string source)
    {
        var session = new Tcs.Session("") { ExportOnly = true };
        session.SetSource("p.cs", source);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return result.Export!.UnboundBodies;
    }

    [Theory]
    [InlineData("x = b.F + T(1);")]
    [InlineData("x = T(1) + b.F;")]
    [InlineData("x = T(6) / T(2) - T(1) * b.F;")]
    [InlineData("b.F = T(2);")]
    [InlineData("b.F += T(2);")]
    [InlineData("b.Next.F -= T(2) + b.F; x = b.Next.F;")]
    [InlineData("B(b).F += T(2);")]
    [InlineData("B(b).F = T(2);")]
    [InlineData("Box.Count += T(2); Box.Count++; Box.Count -= b.Plus(T(1));")]
    [InlineData("x = b.Plus(T(1)) + b.Plus(b.F);")]
    [InlineData("x = B(b).Plus(T(1));")]
    [InlineData("if (C(false) && b.F + T(1) > 0) x = 1; else if (C(true) || T(2) > 0) x = 2;")]
    [InlineData("while (b.F + T(1) > x) x++;")]
    [InlineData("while (x > 0) { x--; if (x == 2) continue; if (x == 1) break; b.F += x; }")]
    public void Order_IsTheOrderOfCoreClr(string body)
    {
        AssertBound(Program, body);
        Backends.AssertParity(Program(body), "P");
    }

    // Where the null is found: after the value and the arguments, and before the value of a compound assignment
    [Theory]
    [InlineData("none.F = T(2);")]
    [InlineData("none.F += T(2);")]
    [InlineData("x = none.Plus(T(1));")]
    [InlineData("x = none.F + T(1);")]
    [InlineData("x = T(1) + none.F;")]
    [InlineData("x = T(1) / (x - 5) + T(2);")]
    [InlineData("b.Next.Next.F = T(1);")]
    public void Fault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Program, body);
        Backends.AssertFaultParity(Program(body), "P");
    }

    // ---- Arrays, Lists, Dictionaries, HashSets and Queues ----

    private static string Collections(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Bag
        {
            public int F;
            public int[] Arr;
            public List<int> Items;
            public Dictionary<string, int> Map;
            public Bag Next;
            public Bag(int f, int n)
            {
                Console.WriteLine("Bag " + f + " " + n);
                F = f;
                Arr = new int[n];
                Items = new List<int>();
                Map = new Dictionary<string, int>();
                for (int i = 0; i < n; i++) { Arr[i] = i + 1; Items.Add(10 * (i + 1)); Map["k" + i] = 100 * (i + 1); }
            }
            public int Plus(int v) { Console.WriteLine("Plus " + v); return F + v; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static string K(string v) { Console.WriteLine("K" + v); return v; }
            static Bag B(Bag b) { Console.WriteLine("B"); return b; }
            static int[] A(int[] a) { Console.WriteLine("A"); return a; }
            static List<int> L(List<int> l) { Console.WriteLine("L"); return l; }
            static Dictionary<string, int> D(Dictionary<string, int> d) { Console.WriteLine("D"); return d; }
            static int Shrink(List<int> l) { Console.WriteLine("Shrink"); l.Clear(); return 1; }
            static int Run(Bag b, Bag none, int[] noArray, List<int> noList, Dictionary<string, int> noMap, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Bag(3, 3);
                b.Next = new Bag(4, 2);
                Console.WriteLine(Run(b, null, null, null, null, 5));
                Console.WriteLine(b.F + " " + b.Next.F);
                Console.WriteLine(string.Join(",", b.Arr) + " " + string.Join(",", b.Items) + " " + string.Join(",", b.Next.Arr) + " " + string.Join(",", b.Next.Items));
                foreach (var kv in b.Map) Console.WriteLine(kv.Key + "=" + kv.Value);
            }
        }
        """;

    [Theory]
    // Reads
    [InlineData("x = b.Arr[T(1)] + T(2);")]
    [InlineData("x = T(1) + b.Items[T(2)] * b.Arr[0];")]
    [InlineData("x = A(b.Arr)[T(1)] + L(b.Items)[T(2)] + D(b.Map)[K(\"k0\")];")]
    [InlineData("x = b.Arr.Length + b.Items.Count * T(2) + b.Map.Count + b.Next.Arr.Length;")]
    // Writes: the receiver, the index, the value, then the write
    [InlineData("b.Arr[T(1)] = T(7);")]
    [InlineData("A(b.Arr)[T(1)] = T(7); L(b.Items)[T(0)] = T(8); D(b.Map)[K(\"k1\")] = T(9); D(b.Map)[K(\"new\")] = T(6);")]
    [InlineData("B(b).Next.Arr[T(1)] = b.Arr[T(2)];")]
    // Compound assignment: the receiver and the index once, the read, the value, the write
    [InlineData("b.Arr[T(1)] += T(7);")]
    [InlineData("A(b.Arr)[T(1)] -= T(7); L(b.Items)[T(0)] *= T(8); D(b.Map)[K(\"k1\")] /= T(9);")]
    [InlineData("b.Arr[T(0)]++; b.Items[T(1)]--; b.Map[K(\"k2\")]++; B(b).Next.Items[T(1)]++;")]
    [InlineData("b.Items[T(1)] += b.Items[T(0)] + b.Arr[T(2)];")]
    [InlineData("int i = 0; while (i < b.Arr.Length) { b.Arr[i] += b.Items[i]; b.Next.Items[0] += b.Arr[i]; i++; }")]
    // Built-in methods: the receiver, the arguments, then the method
    [InlineData("L(b.Items).Add(T(4)); b.Items.Insert(T(0), T(5)); b.Items.RemoveAt(T(2)); x = b.Items.IndexOf(T(20)) + b.Items.Count;")]
    [InlineData("if (b.Items.Contains(T(10)) && D(b.Map).ContainsKey(K(\"k0\")) && !b.Map.ContainsKey(K(\"no\"))) x = 1; b.Map.Remove(K(\"k1\")); b.Map.Add(K(\"z\"), T(1));")]
    [InlineData("b.Items.Add(T(1)); b.Items.Sort(); b.Items.Remove(T(20)); List<int> part = b.Items.GetRange(T(0), T(2)); x = part.Count * 100 + part[1]; b.Next.Items.Clear(); b.Next.Items.Add(part[0]);")]
    [InlineData("var q = new Queue<int>(); q.Enqueue(T(1)); q.Enqueue(b.Arr[T(2)]); x = q.Dequeue() * 10 + q.Count; if (q.Contains(T(3))) x += 100; q.Clear(); x += q.Count;")]
    [InlineData("var h = new HashSet<string>(); if (h.Add(K(\"a\")) && !h.Add(K(\"a\")) && h.Contains(K(\"a\"))) x = h.Count; h.Remove(K(\"a\")); x += h.Count; h.Add(\"b\"); h.Clear(); x += h.Count;")]
    // New objects, collections and arrays
    [InlineData("var c = new Bag(T(1), T(2)); x = c.Arr.Length + new Bag(T(2), T(1)).Plus(T(3)) + new Bag(T(5), 0).F; b.Next = c;")]
    [InlineData("var a = new int[T(2)]; a[T(1)] = T(4); var l = new List<int>(); l.Add(a[1]); var d = new Dictionary<string, int>(); d[K(\"a\")] = l[0]; x = a.Length + a[0] + d[\"a\"]; b.Arr = a; b.Items = l; b.Map = d;")]
    [InlineData("var names = new string[2]; var flags = new bool[T(1)]; var fs = new float[1]; fs[0] += 2f; if (!flags[0] && names != null && fs[0] > 1f) x = names.Length;")]
    // null and collections as values
    [InlineData("List<int> l = noList; if (l == null && noArray == null && null == noMap && b.Items != null) l = b.Items; b.Next.Items = l; l.Add(T(1));")]
    [InlineData("var bags = new List<Bag>(); bags.Add(b); bags.Add(B(b).Next); bags[T(1)].F += bags[0].Arr[T(1)]; x = bags.Count + bags[1].Plus(T(1));")]
    [InlineData("var lists = new Dictionary<string, List<int>>(); lists[K(\"a\")] = b.Items; lists[\"a\"].Add(T(1)); lists[\"a\"][T(0)] += T(2); x = lists[\"a\"].Count;")]
    public void Collections_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Collections, body);
        Backends.AssertParity(Collections(body), "P");
    }

    // Where a null collection, an index out of range and a key that is not there are found
    [Theory]
    // A read faults at the read, after its receiver and its index
    [InlineData("x = noArray[T(1)] + T(2);")]
    [InlineData("x = T(1) + noList[T(2)];")]
    [InlineData("x = noMap[K(\"a\")] + T(1);")]
    [InlineData("x = b.Arr[T(3)] + T(1);")]
    [InlineData("x = b.Arr[T(-1)] + T(1);")]
    [InlineData("x = b.Items[T(3)] + T(1);")]
    [InlineData("x = b.Map[K(\"no\")] + T(1);")]
    [InlineData("x = none.Arr[T(1)];")]
    [InlineData("x = T(1) + noArray.Length;")]
    [InlineData("x = noList.Count + T(1);")]
    [InlineData("x = noMap.Count + T(1);")]
    // A write faults after the value
    [InlineData("noArray[T(1)] = T(2);")]
    [InlineData("noList[T(1)] = T(2);")]
    [InlineData("noMap[K(\"a\")] = T(2);")]
    [InlineData("b.Arr[T(3)] = T(2);")]
    [InlineData("b.Items[T(3)] = T(2);")]
    [InlineData("b.Items[T(-1)] = T(2);")]
    [InlineData("none.Arr[T(1)] = T(2);")]
    // A compound assignment faults at the read, before the value
    [InlineData("noArray[T(1)] += T(2);")]
    [InlineData("noList[T(1)] -= T(2);")]
    [InlineData("noMap[K(\"a\")] += T(2);")]
    [InlineData("b.Arr[T(3)] += T(2);")]
    [InlineData("b.Items[T(3)]++;")]
    [InlineData("b.Map[K(\"no\")] += T(2);")]
    [InlineData("b.Arr[T(1)] /= T(0);")]
    // The value empties the List after the element was read: the write finds the index out of range
    [InlineData("b.Items[T(1)] += Shrink(b.Items);")]
    // A built-in method faults after its arguments
    [InlineData("noList.Add(T(1));")]
    [InlineData("noList.Insert(T(0), T(1));")]
    [InlineData("x = noList.IndexOf(T(1)) + T(2);")]
    [InlineData("if (noMap.ContainsKey(K(\"a\"))) x = 1;")]
    [InlineData("noMap.Add(K(\"a\"), T(1));")]
    [InlineData("b.Map.Add(K(\"k0\"), T(1));")]
    [InlineData("b.Items.RemoveAt(T(5));")]
    [InlineData("b.Items.Insert(T(9), T(1));")]
    [InlineData("var q = new Queue<int>(); x = q.Dequeue() + T(1);")]
    [InlineData("Queue<int> q = null; q.Enqueue(T(1));")]
    [InlineData("HashSet<string> h = null; h.Add(K(\"a\"));")]
    [InlineData("noList.Clear();")]
    [InlineData("noList.Sort();")]
    // A new array faults on a negative length, after the length is evaluated
    [InlineData("var a = new int[T(-1)]; x = T(2);")]
    public void CollectionFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Collections, body);
        Backends.AssertFaultParity(Collections(body), "P");
    }
}
