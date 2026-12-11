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
            static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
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
    // An assignment in the position of a value: a local is read before and after the write in the same expression
    [InlineData("x = x + (x = 7);")]
    [InlineData("x = (x = 7) + x;")]
    [InlineData("x = G(x, x++) + x;")]
    [InlineData("x = G(x++, x) + x;")]
    [InlineData("x = G(++x, x--) + x;")]
    [InlineData("x = x++ + x++; x += x++; x -= --x;")]
    [InlineData("int y; int z; z = y = T(2) + x; x += y + z; x = (y = x) + (z = y) + y + z;")]
    [InlineData("x = b.Plus(x = T(2)) + x;")]
    [InlineData("x = b.F++ + ++b.F; x += b.F; x += b.Next.F-- + --B(b).Next.F;")]
    [InlineData("x = (b.F = T(4)) + b.F + (B(b).F += T(2)) * 2 + (b.Next.F = b.F);")]
    [InlineData("x = (Box.Count = T(3)) + Box.Count++ + ++Box.Count + (Box.Count -= T(1));")]
    [InlineData("while ((x -= 2) > 0) T(x); while (x++ < 3) T(x);")]
    [InlineData("if ((x = T(0)) > 0 && (x = T(9)) > 0) x = 1; else if ((x = T(3)) > 0 || (x = T(8)) > 0) x += 100;")]
    [InlineData("x = C(true) ? (x = T(1)) + x : (x = T(2)); x = x + (C(false) ? x++ : --x) + x;")]
    [InlineData("float f = 1.5f; float g = f++ + (f *= 2f); if (g == 6.5f && f == 5f) x = 1; string s = \"a\"; string t = (s += \"b\") + s; if (t == \"abab\") x += 2; bool on = false; if ((on = C(true)) && on) x += 4;")]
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
    // The write of an assignment in the position of a value finds the null where the statement does
    [InlineData("x = (none.F = T(2)) + T(3);")]
    [InlineData("x = none.F++ + T(1);")]
    [InlineData("x = G(T(1), ++none.F);")]
    [InlineData("x = (none.F += T(1)) + T(2);")]
    [InlineData("x = (x = T(1)) / (x - 1) + T(2);")]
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
    // An assignment in the position of a value: the index is read before the value writes it, and an element is evaluated once
    [InlineData("int i = 1; b.Arr[i] = i = 2; x = i;")]
    [InlineData("int i = 0; x = b.Arr[i++] + b.Arr[i++] * 10 + i; i = 0; b.Items[i++] = b.Arr[i++] + i;")]
    [InlineData("int i = 0; b.Arr[i++] += T(i); b.Arr[++i] -= T(i); while (i < 3) x += b.Items[i++];")]
    [InlineData("x = b.Items[x = T(1)] + x; x += (b.Arr[T(1)] = T(7)) + b.Arr[1];")]
    [InlineData("x = b.Arr[T(0)]++ + --b.Items[T(1)] + (b.Map[K(\"k0\")] += T(5)) + (A(b.Arr)[T(2)] *= T(3));")]
    [InlineData("List<int> l; int n = (l = L(b.Items)).Count + l[T(0)]; x = n; b.Next.Items = l = b.Next.Items;")]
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
    [InlineData("x = (noArray[T(1)] = T(2)) + T(3);")]
    [InlineData("x = (b.Items[T(3)] = T(2)) + T(3);")]
    [InlineData("x = noList[T(0)]++ + T(1);")]
    [InlineData("x = (noMap[K(\"a\")] += T(1)) + T(2);")]
    [InlineData("int i = 5; x = b.Arr[i = T(1)] + b.Arr[i++ + 2] + T(2);")]
    public void CollectionFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Collections, body);
        Backends.AssertFaultParity(Collections(body), "P");
    }

    // ---- foreach, const, properties, conversions to an interface ----

    private static string Members(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public interface IShape { int Sides { get; set; } }
        public class Shape : IShape
        {
            public const int Max = 8;
            public const float Half = 0.5f;
            public const float Whole = 1;
            public const string Label = "shape";
            int _sides;
            static int _made;
            public int Sides { get { Console.WriteLine("get " + _sides); return _sides; } set { Console.WriteLine("set " + value); _sides = value; } }
            public int Twice => Sides * 2;
            public static int Made { get { Console.WriteLine("get Made"); return _made; } set { Console.WriteLine("set Made " + value); _made = value; } }
            public Shape Next;
            public string Name;
            public List<int> Items = new List<int>();
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static Shape S(Shape s) { Console.WriteLine("S"); return s; }
            static List<int> L(List<int> l) { Console.WriteLine("L"); return l; }
            static int Use(IShape s) { return s.Sides; }
            static int Opt(int a, int b = 2, string t = null, float f = 1.5f) { Console.WriteLine("Opt " + a + " " + b + " " + (t == null) + " " + f); return a + b; }
            static void Say(float f) { Console.WriteLine(f); }
            static void Text(string s) { Console.WriteLine(s); }
            static string K(string v) { Console.WriteLine("K" + v); return v; }
            static int Run(Shape s, Shape none, IShape wide, IShape noWide, List<int> l, List<int> noList, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var s = new Shape();
                s.Sides = 3;
                s.Next = new Shape();
                var l = new List<int>();
                l.Add(1); l.Add(2); l.Add(0); l.Add(3); l.Add(9); l.Add(4);
                Console.WriteLine(Run(s, null, s.Next, null, l, null, 5));
                Console.WriteLine(s.Sides + " " + s.Next.Sides + " " + string.Join(",", l) + " " + string.Join(",", s.Items));
            }
        }
        """;

    [Theory]
    // A property read is a call of get, and a write a call of set after the value
    [InlineData("x = s.Sides + T(1);")]
    [InlineData("x = T(1) + s.Twice + S(s).Sides * wide.Sides;")]
    [InlineData("s.Sides = T(2); S(s).Sides = T(4); wide.Sides = s.Sides;")]
    [InlineData("S(s).Sides += T(2); s.Next.Sides -= s.Sides; wide.Sides++; s.Sides--;")]
    [InlineData("Shape.Made = T(1); Shape.Made += T(2); Shape.Made++; x = Shape.Made;")]
    // In the position of a value the property is set once and not read again (`x++` reads it once, before the set)
    [InlineData("x = (s.Sides = T(2)) + s.Sides++ + ++S(s).Sides + (wide.Sides -= T(1));")]
    [InlineData("x = (Shape.Made = T(1)) + Shape.Made++ + (Shape.Made += 2) + --Shape.Made;")]
    // foreach evaluates the collection once
    [InlineData("foreach (var v in l) { if (v == 0) continue; if (v > Shape.Max) break; x += v; }")]
    [InlineData("foreach (var v in L(l)) x += T(v);")]
    [InlineData("foreach (var v in s.Items) x++; s.Items.Add(T(1)); foreach (int v in S(s).Items) x += v;")]
    [InlineData("var q = new Queue<int>(); q.Enqueue(T(1)); q.Enqueue(T(2)); foreach (var v in q) x += v;")]
    [InlineData("var a = new int[3]; a[1] = 4; foreach (var v in a) { x += v; a[2] = 7; } var shapes = new List<Shape>(); shapes.Add(s); shapes.Add(s.Next); foreach (Shape each in shapes) each.Sides += x;")]
    [InlineData("var copy = l; foreach (var v in l) { l = s.Items; x += v; } x += copy.Count + l.Count;")]
    // A class as an interface
    [InlineData("x = Use(s) + Use(wide); IShape w = S(s); w.Sides = T(9); if (w != null) x++;")]
    // const
    [InlineData("const int k = 3; x = k % 2 + (0 - 2147483647 - 1) % (0 - 1) + Shape.Max; if (Shape.Label == \"shape\") Say(Shape.Half + Shape.Whole + x); float f = 1; Say(f + 2);")]
    // A concatenation writes a null string as the empty string, and a number and a bool as text
    [InlineData("string a = null; string b = \"b\"; Text(a + b + x + 1.5f + true + (a + \"!\") + a); a += b; a += x; a += K(\"k\") + T(1); Text(a);")]
    [InlineData("Text(K(\"a\") + T(1) + K(\"b\") + s.Sides + l.Count + l[T(0)]);")]
    [InlineData("string no = null; Text(no + no); no += no; Text(no + 0.1f + (0f - 0f) + 10000000000f + false + (x - 7) + \"\");")]
    [InlineData("s.Name += K(\"x\"); S(s).Name += T(1); s.Next.Name = s.Name + s.Name; Text(s.Next.Name + (s.Name == \"x1\"));")]
    // Blocks side by side declare locals of the same name
    [InlineData("{ int k = T(1); x += k; } { float k = 2.5f; Say(k); } { string k = K(\"a\"); Text(k); } if (x > 0) { bool k = x > 5; if (k) x++; }")]
    // An omitted argument is the default value of the parameter
    [InlineData("x = Opt(T(1)) + Opt(T(2), T(3)) + Opt(1, 2, K(\"s\")) + (-2147483648 + 2147483647);")]
    // for: a counting loop, and the general form
    [InlineData("for (int i = 0; i < l.Count; i++) x += l[i];")]
    [InlineData("int n = l.Count; for (int i = 0; i < n; i++) { if (l[i] == 0) continue; if (i == 4) break; x += l[i]; }")]
    [InlineData("for (int i = T(1); i <= T(3); i++) x += i; for (int i = T(1) + T(0); i <= 3; i += 1) x += T(i);")]
    [InlineData("int n = 3; for (int i = 0; i < n; i++) { n--; x += T(i); } for (int i = 0; i < 4; i++) { i++; x += T(i); }")]
    [InlineData("int j = 0; for (x = T(0), j = T(9); S(s).Sides + T(0) > x && j > x; x++, j--) { if (x == 1) continue; T(x); }")]
    [InlineData("for (;;) { x++; if (x > 8) break; } for (int i = 0; i < 3; i++) for (int k = i; k < 3; k++) x += k; for (int i = 5; i > 0; i -= 2) x -= i; for (float f = 0f; f < 2f; f += 0.5f) Say(f);")]
    [InlineData("for (int i = 2147483646; i <= 2147483647; i++) { x++; if (x > 9) break; T(i); }")]
    // The bits of an int
    [InlineData("x = (x & 6) | (T(1) << 4) ^ (x >> 1); x <<= 3; x >>= 1; x &= 127; x |= 256; x ^= T(3); x = ~x + (0 - 17 >> 2) + (1 << 33) + (x << T(31)) + (x >> 35);")]
    // The methods of a string
    [InlineData("string t = \" Abc,def \"; if (t.Trim().StartsWith(K(\"Ab\")) && t.Trim().EndsWith(\"f\") && t.Contains(K(\"c,\")) && !t.Contains(\"z\")) x = t.Split(K(\",\")).Length * 10 + t.Split().Length; Text(t.Replace(K(\"b\"), K(\"B\")).ToUpper() + t.ToLower() + t.Trim());")]
    [InlineData("string no = null; Text(K(\"abc\").Replace(K(\"b\"), no) + \"|\");")]
    public void Members_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Members, body);
        Backends.AssertParity(Members(body), "P");
    }

    [Theory]
    [InlineData("x = none.Sides + T(1);")]
    [InlineData("x = T(1) + noWide.Sides;")]
    [InlineData("none.Sides = T(2);")]
    [InlineData("noWide.Sides = T(2);")]
    [InlineData("none.Sides += T(2);")]
    [InlineData("S(none).Sides++;")]
    [InlineData("x = none.Sides++ + T(1);")]
    [InlineData("x = (noWide.Sides = T(1)) + T(2);")]
    [InlineData("string no = null; x = T(1); if (no.StartsWith(K(\"a\"))) x = 2;")]
    [InlineData("string no = null; Text(no.Trim());")]
    [InlineData("for (int i = 0; i < 9; i++) x += l[T(i)];")]
    [InlineData("for (int i = T(1); i < 4; i++) x = x / (i - 2);")]
    [InlineData("for (int i = noList.Count; i < 4; i++) T(i);")]
    [InlineData("none.Name += K(\"x\");")]
    [InlineData("Text(K(\"a\") + none.Name + K(\"b\"));")]
    [InlineData("IShape w = none; x = T(1); x = Use(w);")]
    [InlineData("foreach (var v in noList) x += T(v);")]
    [InlineData("foreach (var v in L(noList)) x++;")]
    // A List the body changed is found when the loop goes to the next element
    [InlineData("foreach (var v in l) { x += T(v); l.Add(v); }")]
    [InlineData("foreach (var v in l) { T(v); if (v == 2) l.Clear(); }")]
    public void MemberFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Members, body);
        Backends.AssertFaultParity(Members(body), "P");
    }

    // ---- out arguments ----

    private static string Outs(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Box
        {
            public int F;
            public Dictionary<string, int> Map = new Dictionary<string, int>();
            public bool Get(int k, out int v) { Console.WriteLine("Get " + k); v = F + k; return v > 3; }
            public void Two(out int a, out string b) { Console.WriteLine("Two"); a = F; b = "two"; }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static string K(string v) { Console.WriteLine("K" + v); return v; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static Dictionary<string, int> D(Dictionary<string, int> d) { Console.WriteLine("D"); return d; }
            static int G(int a, int b) { Console.WriteLine("G " + a + " " + b); return a * 10 + b; }
            static void Text(string s) { Console.WriteLine(s); }
            static void Say(float f) { Console.WriteLine(f); }
            static bool Div(int a, int b, out int q, out int r)
            {
                Console.WriteLine("Div " + a + " " + b);
                q = 0;
                r = 0;
                if (b == 0) return false;
                q = a / b;
                r = a % b;
                if (q > r) q += r - r;
                return true;
            }
            static void Fill(int n, out int sum, out string text)
            {
                sum = 0;
                text = "";
                for (int i = 0; i < n; i++) { sum += i; text += i; }
                if (sum > 3) sum--;
            }
            static int Run(Box b, Box none, Dictionary<string, int> noMap, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.F = 3;
                b.Map["a"] = 1;
                b.Map["b"] = 20;
                Console.WriteLine(Run(b, null, null, 5));
                Console.WriteLine(b.F + " " + b.Map.Count);
            }
        }
        """;

    [Theory]
    // Dictionary.TryGetValue: the receiver, the key, then the call writes found and the value (the default value when the key is not there)
    [InlineData("if (b.Map.TryGetValue(K(\"a\"), out var v)) x = v; if (!b.Map.TryGetValue(K(\"z\"), out v)) x += v + 100;")]
    [InlineData("int v = 9; bool f = D(b.Map).TryGetValue(K(\"b\"), out v) && v > T(5); if (f) x = v; b.Map.TryGetValue(\"zz\", out _); if (b.Map.TryGetValue(\"zz\", out v) || v == 0) x++;")]
    [InlineData("var names = new Dictionary<int, string>(); names[T(1)] = K(\"one\"); if (names.TryGetValue(T(1), out string s) && !names.TryGetValue(2, out var none2)) Text(s + (none2 == null));")]
    // int.TryParse and float.TryParse
    [InlineData("int n; if (int.TryParse(K(\"42\"), out n)) x = n; if (!int.TryParse(\"4x\", out n)) x += n + 1; if (float.TryParse(K(\"1.5\"), out float f) && f > 1f) x += 10; Say(f); if (!float.TryParse(\"\", out f)) Say(f);")]
    // A method of the program: the arguments, the check of the receiver, then the call writes its value and the out values
    [InlineData("if (b.Get(T(1), out int v)) x = v; if (B(b).Get(T(-5), out v)) x = 0; else x += v;")]
    [InlineData("int a; string s; b.Two(out a, out s); x = a; Text(s); b.Two(out _, out var t); Text(t); B(b).Two(out a, out _); x += a;")]
    [InlineData("Fill(T(4), out var sum, out var text); x = sum; Text(text); Fill(0, out sum, out _); x += sum;")]
    // A local an out argument writes is read before and after the call in the same expression
    [InlineData("int y = x; x = y + (Div(y, T(2), out y, out var r) ? y : r) + r + y;")]
    [InlineData("int q = 1; x = G(q, Div(7, 2, out q, out _) ? q : 0) + q;")]
    [InlineData("int q = 9; int r = 8; x = G(q + r, G(r, Div(T(17), x, out q, out r) ? q : 0)) + r;")]
    [InlineData("int y = x; while (Div(y, 2, out y, out var r) && y > 0) T(r); x = y;")]
    [InlineData("int q; if (Div(x, T(0), out q, out _) || Div(x, T(2), out q, out _)) x = q + 1;")]
    [InlineData("int q = 0; x = Div(T(9), T(4), out q, out var r) ? q + r : (Div(1, 1, out q, out r) ? 1 : 2); x += q;")]
    public void Outs_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Outs, body);
        Backends.AssertParity(Outs(body), "P");
    }

    [Theory]
    [InlineData("if (noMap.TryGetValue(K(\"a\"), out var v)) x = v;")]
    [InlineData("x = T(1) + (noMap.TryGetValue(K(\"a\"), out var v) ? v : 0) + T(2);")]
    [InlineData("if (none.Get(T(1), out var v)) x = v;")]
    [InlineData("none.Two(out var a, out _); x = a;")]
    [InlineData("x = T(1) + (Div(T(4), T(0), out var q, out _) ? 1 : 2) / q + T(3);")]
    [InlineData("x = int.TryParse(K(\"0\"), out var n) ? T(1) / n : T(2);")]
    public void OutFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Outs, body);
        Backends.AssertFaultParity(Outs(body), "P");
    }

    // ---- is, switch statements, switch expressions ----

    // Run is called twice, with a Sq and then a Tri as the first shape
    private static string Patterns(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape
        {
            public int W;
            public string Name;
            public Sq Next;
            public K Kind;
            public int Sides { get { Console.WriteLine("Sides"); return 4; } }
            public int Area { get { Console.WriteLine("Area " + W); return W * W; } }
        }
        public class Tri : IShape
        {
            public K Kind;
            public int Sides { get { return 3; } }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static bool C(bool v) { Console.WriteLine("C" + v); return v; }
            static IShape S(IShape s) { Console.WriteLine("S"); return s; }
            static string N(string s) { Console.WriteLine("N" + s); return s; }
            static void Text(string s) { Console.WriteLine(s); }
            static int Run(IShape sq, IShape tri, IShape none, K k, string name, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var sq = new Sq();
                sq.W = 3;
                sq.Name = "a";
                sq.Next = new Sq();
                sq.Next.W = 7;
                var tri = new Tri();
                tri.Kind = K.B;
                Console.WriteLine(Run(sq, tri, null, K.B, "n", 5));
                Console.WriteLine(Run(tri, sq, null, K.C, null, 0));
                Console.WriteLine(sq.W + " " + sq.Next.W);
            }
        }
        """;

    [Theory]
    // A type pattern, and its variable
    [InlineData("if (sq is Sq q) x = q.W; if (tri is Sq r) x += 100; else if (tri is Tri t && t.Kind == K.B) x += 10; if (none is Sq n) x = -1;")]
    [InlineData("if (S(sq) is Sq q && q.W > T(1)) x = q.W; if (!(S(none) is Tri)) x++; if (S(tri) is not null) x += 2; if (S(none) is null) x += 4;")]
    [InlineData("bool b = sq is Sq q && q.W > T(2); if (b) x = (tri is Tri t ? t.Sides : 0) + (sq is Sq q3 ? q3.W : T(7)); x += S(tri) is Tri t2 ? T(t2.Sides) : T(0);")]
    [InlineData("IShape cur = sq; while (cur is Sq q && x < 20) { x += q.W; cur = q.Next; }")]
    [InlineData("if (C(false) && S(sq) is Sq q && q.W > T(0)) x = 1; if (C(true) || S(sq) is Sq) x += 2;")]
    // Constants, relations, not, and, or: the input is evaluated once
    [InlineData("if (k is K.A or K.C) x = 1; if (k is not K.B) x += 2; if (x is > 0 and < 10 or 100) x += T(5); if (T(x) is 0 or 5 or > 20) x = 9;")]
    [InlineData("if (name is \"n\" or \"m\") x = 1; if (name is not null and not \"zz\") x += 2; if (N(name) is null) x += 4; float f = x; if (f is 5f or > 6.5f) x += 8; bool on = x > 3; if (on is true) x += 16;")]
    [InlineData("float z = 0f; float nan = z / z; if (nan is float.NaN) x += 1; if (!(z is float.NaN)) x += 2; if (nan is not float.NaN) x += 4;")]
    // A property pattern reads each member once, after the test of the object
    [InlineData("if (sq is Sq { W: 3, Name: \"a\" or \"b\" }) x = 1; if (sq is Sq { Area: > 5 } big) x += big.W; if (tri is { Sides: 3 }) x += 10; if (none is { }) x = -1; if (sq is not { Sides: 4 }) x += 1000;")]
    [InlineData("if (S(sq) is Sq { Next: { W: 7 } }) x += 100; if (S(sq) is Sq { Area: 9 or 49, Sides: 4 }) x += 1; if (S(tri) is Sq { Area: > 0 }) x += 2;")]
    // A switch statement: the first section with a case that matches, the default when none does, and the breaks
    [InlineData("switch (k) { case K.A: x = 1; break; case K.B: case K.C: if (x > 3) { x = T(2); break; } x = T(3); break; default: x = 4; break; }")]
    [InlineData("switch (T(x)) { case 0: Text(\"zero\"); break; case 7: Text(\"seven\"); x++; break; } switch (name) { case \"n\": x += 1; break; case null: x += 2; break; default: x += 3; break; }")]
    [InlineData("switch (x) { default: x = 9; break; case 5: x = 1; break; case 0: x = 2; break; } switch (x) { case 1: default: x += 10; break; case 2: x = 0; break; }")]
    [InlineData("switch (S(sq)) { case Sq q when q.W > T(5): x = 1; break; case Sq q2 when C(q2.W == 3): x = q2.W; break; case Tri t: x = t.Sides; break; case null: x = -1; break; }")]
    [InlineData("for (int i = 0; i < 6; i++) { switch (i) { case 0: continue; case 1: x += 1; break; case 2: if (x > 100) break; x += 2; break; case 4: return x; default: { x += 10; break; } } x += 100; }")]
    [InlineData("switch (k) { case K.B: while (true) { x++; if (x > 7) break; } x += 10; break; default: switch (x) { case 0: x = 50; break; default: if (x == 0) break; x = 60; break; } x++; break; }")]
    [InlineData("switch (x) { case < 0: x = -1; break; case 0 or 1: x = 10; break; case > 1 and < 6: x = 20; break; default: x = 30; break; }")]
    [InlineData("switch (sq) { case Sq { W: 0 }: x = 1; break; case Sq { W: > 2, Kind: K.A } s2: x = s2.W * 2; break; case { Sides: 3 }: x = 3; break; default: x = 4; break; }")]
    // A `when` writes the local the switch is over: the input was evaluated once, before the first test
    [InlineData("switch (x) { case 5 when (x = T(0)) > 0: x = 1; break; case 0: x = 2; break; case 5: x += 3; break; default: x = 7; break; }")]
    [InlineData("switch (T(x)) { default: x++; break; } switch (S(none)) { case null: break; }")]
    // A switch expression evaluates the arm it chooses, and nothing of the others
    [InlineData("x = k switch { K.A => T(1), K.B => T(2), _ => T(3) }; Text(x switch { 0 => \"zero\", > 0 and < 5 => \"few\", 5 or 6 => \"some\", _ => \"many\" });")]
    [InlineData("x = S(sq) switch { Sq q when q.W > T(1) => q.W, Tri t => t.Sides, _ => 0 } + T(1);")]
    [InlineData("x = T(1) + (name switch { \"n\" => T(2), null => T(3), _ => T(4) }) + T(5) + x;")]
    [InlineData("Text(x switch { 5 => sq switch { Sq q => \"sq\" + q.W, _ => \"?\" }, _ => \"other\" }); int y = 0; x = x switch { 5 => (y = T(1)), _ => (y = T(2)) + 1 }; x += y;")]
    [InlineData("x = x + (x switch { 5 => x = T(9), _ => x++ }) + x;")]
    public void Patterns_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Patterns, body);
        Backends.AssertParity(Patterns(body), "P");
    }

    [Theory]
    // No arm matches
    [InlineData("x = T(1); x = k switch { K.A => 1, K.C => 3 };")]
    [InlineData("x = T(1) + (name switch { \"zz\" => 1 }) + T(2);")]
    // The chosen arm, a `when` and a member of a property pattern fault where they are evaluated
    [InlineData("x = x switch { 5 => T(1) / (x - 5), _ => 0 };")]
    [InlineData("switch (sq) { case Sq q when q.Next.Next.W > T(0): x = 1; break; default: x = 2; break; }")]
    [InlineData("if (S(sq) is Sq q && q.Next.Next.W == T(1)) x = 1;")]
    [InlineData("if (S(sq) is Sq { Next: { Next: { W: 0 } } }) x = 1; x = T(1) / x;")]
    [InlineData("if (none is Sq { W: 0 }) x = 1; x = T(1) / (x - 5);")]
    public void PatternFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Patterns, body);
        Backends.AssertFaultParity(Patterns(body), "P");
    }

    // ---- Text, static built-ins, char and byte, Utf8Bytes ----

    private static string Texts(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using TinySystem.Text;
        public enum K { A, B, C }
        public class Box
        {
            public string Name;
            public K Kind;
            public char Ch = 'q';
            public byte By = 200;
            public List<int> Items = new List<int>();
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static string N(string s) { Console.WriteLine("N" + s); return s; }
            static char Ch(char c) { Console.WriteLine("Ch" + c); return c; }
            static K Kn(K k) { Console.WriteLine("Kn" + k); return k; }
            static float Fl(float f) { Console.WriteLine("Fl" + f); return f; }
            static Box B(Box b) { Console.WriteLine("B"); return b; }
            static int Run(Box b, Box none, string name, string noName, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Box();
                b.Name = "box";
                b.Kind = K.B;
                b.Items.Add(1);
                b.Items.Add(2);
                b.Items.Add(3);
                Console.WriteLine(Run(b, null, "a,b c", null, 5));
                Console.WriteLine(b.Name + " " + b.Kind + " " + b.Ch + " " + b.By);
            }
        }
        """;

    [Theory]
    // An interpolation evaluates its holes in order, and writes each as text
    [InlineData("Console.WriteLine($\"a{N(name)}b{T(x)}c{Fl(1.5f)}{x > 3}{Ch('z')}{Kn(K.C)}{noName}|\"); Console.WriteLine($\"{noName}\" + $\"{x}\" + $\"\" + $\"{name}{noName}\" + $\"{noName}\".Trim() + \"|\");")]
    [InlineData("string s = $\"{b.Name}:{b.Kind}:{b.Ch}:{b.By}:{b.Items.Count}:{b.Items[T(1)]}\"; Console.WriteLine(s); s += $\"{T(1)}{N(\"x\")}\"; Console.WriteLine(s); Console.WriteLine($\"{B(b).Name + T(2)}{x + T(3)}\");")]
    // A concatenation with a char, an enum and a byte
    [InlineData("Console.WriteLine(name + Ch('c') + Kn(K.A) + b.By + K.C + 'x'); string s = \"\"; s += Ch('d'); s += b.Kind; s += b.By; Console.WriteLine(s + noName + b.Ch);")]
    // Console.WriteLine and Console.Write
    [InlineData("Console.WriteLine(x); Console.WriteLine(name); Console.WriteLine(noName); Console.WriteLine(2.5f); Console.WriteLine(x > 3); Console.WriteLine('c'); Console.WriteLine(K.B); Console.WriteLine(b.By); Console.Write(x); Console.Write(name); Console.Write(Kn(K.A)); Console.WriteLine(); Console.WriteLine(T(1) + T(2));")]
    // string.Join
    [InlineData("var l = new List<string>(); l.Add(N(\"p\")); l.Add(noName); l.Add(\"q\"); Console.WriteLine(string.Join(N(\",\"), l) + string.Join(\"-\", b.Items) + string.Join(noName, name.Split(' ')) + string.Join(\"+\", N(\"a\"), N(\"b\"), noName));")]
    [InlineData("var ks = new List<K>(); ks.Add(K.A); ks.Add(K.C); var fs = new float[2]; fs[0] = 1.5f; var bs = new bool[2]; bs[1] = true; var cs = new List<char>(); cs.Add('x'); cs.Add(Ch('y')); Console.WriteLine(string.Join(\",\", ks) + string.Join(\",\", fs) + string.Join(\",\", bs) + string.Join(\"\", cs) + string.Join(\"a\", \"b\", \"c\", \"d\", \"e\"));")]
    // ToString()
    [InlineData("Console.WriteLine(x.ToString() + T(2).ToString() + Fl(0.5f).ToString() + (x > 1).ToString() + Kn(K.B).ToString() + Ch('h').ToString() + N(name).ToString() + b.By.ToString());")]
    // A char and a byte are integers
    [InlineData("char c = Ch('m'); if (c == 'm' && c != b.Ch && c < 'z' && c >= 'a') x = c - 'a'; int d = b.By + c; x += d; char e = b.Ch; b.Ch = c; if (e > c) x++; byte y = b.By; byte z = 7; if (y > z && y == 200 && z < e) x += y;")]
    [InlineData("switch (Ch(b.Ch)) { case 'a': x = 1; break; case >= 'p' and <= 'r': x = b.Ch - 'p'; break; default: x = 9; break; } if (b.Ch is 'q' or 'z') x += 10; if (b.By is > 100 and not 201) x += 100; var cs = new List<char>(); cs.Add(Ch('a')); cs.Add(b.Ch); if (cs.Contains('q') && cs[T(0)] == 'a') x += cs.IndexOf('q');")]
    // A string method that takes a char
    [InlineData("if (name.Contains(Ch(',')) && name.StartsWith('a') && !name.EndsWith(Ch('z'))) x = name.Split(Ch(',')).Length * 10 + name.Split(' ').Length; Console.WriteLine(name.Replace(Ch(','), Ch(';')) + name.Replace('a', b.Ch));")]
    // Utf8Bytes
    [InlineData("var u = new Utf8Bytes(N(name)); int sum = 0; for (int i = 0; i < u.Length; i++) { if (u[i] == ',' || u[i] == ' ') continue; sum += u[i] - 'a'; } x = sum + u.Length; Console.WriteLine(u.Slice(T(2), T(3)).ToString()); var empty = new Utf8Bytes(); x += empty.Length; byte first = u[T(0)]; if (first == 'a') x += 100;")]
    [InlineData("var u = new Utf8Bytes(\"héllo\"); var v = u; u = new Utf8Bytes(\"x\"); x = u.Length * 100 + v.Length + v[1] + new Utf8Bytes(N(\"\")).Length; Console.WriteLine(v.Slice(0, 3).ToString() + u.ToString());")]
    // Static built-ins
    [InlineData("x = int.Parse(N(\"12\")) + Math.Abs(T(-3)) + Math.Max(T(1), T(2)) + Math.Min(x, 2) + Math.Clamp(T(9), 0, 5) + Math.Sign(-x) + (string.IsNullOrEmpty(noName) ? 1 : 0) + (string.IsNullOrEmpty(N(name)) ? 10 : 0) + (string.CompareOrdinal(N(\"a\"), N(\"b\")) < 0 ? 100 : 0) + (string.CompareOrdinal(name, noName) > 0 ? 1000 : 0);")]
    [InlineData("if (char.IsDigit(Ch('7')) && char.IsLetter('x') && !char.IsWhiteSpace('x') && char.ToUpper(Ch('a')) == 'A' && char.ToLower('Q') == b.Ch) x += 1000; Console.WriteLine(float.Parse(\"2.5\") + char.ConvertFromUtf32(T(65)) + char.IsUpper('a') + char.IsLower('a') + char.IsLetterOrDigit('_'));")]
    [InlineData("var q = new Queue<int>(); q.Enqueue(T(4)); q.Enqueue(T(5)); x = q.Peek() * 10 + q.Count + q.Peek();")]
    public void Texts_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Texts, body);
        Backends.AssertParity(Texts(body), "P");
    }

    [Theory]
    [InlineData("Console.WriteLine($\"{T(1)}{none.Name}{T(2)}\");")]
    [InlineData("x = int.Parse(N(\"zz\")) + T(1);")]
    [InlineData("var u = new Utf8Bytes(name); x = T(1) + u[T(99)] + T(2);")]
    [InlineData("var u = new Utf8Bytes(name); Console.WriteLine(u.Slice(T(3), T(99)).ToString() + T(1));")]
    [InlineData("Console.WriteLine(noName.ToString() + T(1));")]
    [InlineData("var q = new Queue<int>(); x = T(1) + q.Peek();")]
    [InlineData("if (noName.Contains(Ch('a'))) x = 1;")]
    [InlineData("Console.WriteLine(name + none.Ch + T(1));")]
    public void TextFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Texts, body);
        Backends.AssertFaultParity(Texts(body), "P");
    }

    // ---- A char, a byte and an enum where an int is expected ----

    private static string Widenings(string body) => $$"""
        using System;
        public enum K { A, B, C }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static char Ch(char c) { Console.WriteLine("Ch" + c); return c; }
            static byte By(byte b) { Console.WriteLine("By" + b); return b; }
            static K Ke(K k) { Console.WriteLine("Ke" + k); return k; }
            static string Text(string s) { Console.WriteLine("Text"); return s; }
            static int Run(bool shift, int key, char c, byte b, K k, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                Console.WriteLine(Run(true, 5, 'x', 3, K.B, 1));
                Console.WriteLine(Run(false, 7, 'q', 200, K.C, 2));
            }
        }
        """;

    // The integer is the same number whatever gives it: a literal, a local, a call, a conditional, a conditional in a conditional, a switch expression
    [Theory]
    [InlineData("x = (shift ? 'A' : 'a') + key - 4;")]
    [InlineData("x = c + key; int w = c; x += w + Ch(c) + T(1); x += (shift ? c : Ch('z')) + (key > 6 ? Ch('a') : shift ? 'b' : c);")]
    [InlineData("int v = shift ? c : Ch(c); int u = key > 6 ? (shift ? 'p' : c) : 'r'; char d = shift ? c : 'z'; x = v + u + d + (d = Ch('m'));")]
    [InlineData("x = b + key + By(b) + (shift ? b : By(9)); int w = b; int v = shift ? By(4) : b; x += w + v;")]
    [InlineData("x = (int)k + (int)Ke(k) + (int)(shift ? k : K.C) + (int)(key > 6 ? Ke(K.A) : shift ? K.B : k); int w = (int)(shift ? Ke(k) : K.A); x += w;")]
    [InlineData("K e = (K)(shift ? T(1) : 2); char d = (char)(shift ? b : By(66)); x = (int)e + d + (key switch { 5 => c, 7 => Ch('y'), _ => 'n' });")]
    [InlineData("string s = Text(null); char n = 'n'; x = (shift ? c : n) + T(1) + (s == null ? Ch('e') : 'f');")]
    public void Widenings_AreTheSameNumberAsOnCoreClr(string body)
    {
        AssertBound(Widenings, body);
        Backends.AssertParity(Widenings(body), "P");
    }

    // ---- Casts, as, object, ??, with ----

    private static string Casts(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape
        {
            public int W;
            public Sq Next;
            public int Sides { get { Console.WriteLine("Sides"); return 4; } }
        }
        public class Tri : IShape { public int Sides { get { return 3; } } }
        public record Pt(int X, int Y, string Tag, Pt Next);
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static float Fl(float f) { Console.WriteLine("Fl" + f); return f; }
            static string N(string s) { Console.WriteLine("N" + s); return s; }
            static IShape S(IShape s) { Console.WriteLine("S"); return s; }
            static object O(object o) { Console.WriteLine("O"); return o; }
            static Pt Q(Pt p) { Console.WriteLine("Q"); return p; }
            static int Use(object o) { if (o is Sq q) return q.W; if (o is string) return 100; if (o == null) return -1; return 7; }
            static void Show(Pt p) { Console.WriteLine(p.X + " " + p.Y + " " + p.Tag + " " + (p.Next == null)); }
            static int Run(IShape sq, IShape tri, IShape none, object boxed, string name, string noName, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var sq = new Sq();
                sq.W = 3;
                Console.WriteLine(Run(sq, new Tri(), null, sq, "n", null, 5));
                Console.WriteLine(sq.W);
            }
        }
        """;

    [Theory]
    // A cast of a number: a float to an int goes toward zero, and an enum, a char and a byte are their int
    [InlineData("float f = Fl(2.7f); x = (int)f + (int)Fl(-2.7f) + (int)(x * 1.5f) + (int)K.C + (int)'a'; float g = (float)x / (float)T(2); if (g > 1f) x++; K k = (K)T(1); if (k == K.B) x += (int)k; char c = (char)T(65); x += c + (int)c; Console.WriteLine(g);")]
    // A cast of a reference is checked at run time, and null is of every type
    [InlineData("Sq q = (Sq)sq; x = q.W + ((Sq)S(sq)).W + ((IShape)q).Sides; object o = (object)tri; Tri t = (Tri)o; x += t.Sides + ((IShape)boxed).Sides; string s = (string)O(name); Console.WriteLine(s); Sq no = (Sq)none; if (no == null) x++; if ((string)O(noName) == null) x++;")]
    // as, to an interface
    [InlineData("IShape i = boxed as IShape; IShape j = O(name) as IShape; x = i.Sides + (j == null ? 10 : 0) + ((O(null) as IShape) == null ? 100 : 0) + (S(tri) as IShape).Sides;")]
    // An object: a reference is the same object, and a number and a bool go to a box
    [InlineData("object a = x; object b = name; object c = sq; object d = 2.5f; object e = x > 3; x = Use(a) + Use(b) + Use(c) + Use(O(null)) + Use(d) + Use(e) + Use(T(1)) + Use(N(\"s\")); if (a == b || c == boxed) x++; if (a != a) x += 1000; var l = new List<object>(); l.Add(sq); l.Add(name); l.Add(1); x += l.Count + Use(l[T(0)]);")]
    // The patterns of an object
    [InlineData("if (boxed is Sq q && q.W > T(1)) x = q.W; if (O(name) is string s) Console.WriteLine(s); if (boxed is not Tri and not null) x++; if (boxed is Sq { W: 3 } big) x += big.W; if (O(noName) is string) x = -9;")]
    [InlineData("switch (O(tri)) { case Sq q2: x = 0; break; case IShape i when i.Sides == T(3): x += 30; break; case string s2: x = -5; break; case null: x = -1; break; default: x = 99; break; } Console.WriteLine(O(x) switch { string t => t, null => \"null\", _ => \"other\" });")]
    // ?? evaluates its right operand only when the left one is null
    [InlineData("string s = noName ?? N(\"d\"); string t = name ?? N(\"never\"); x = (s + t).Trim().Split('d').Length; IShape sh = none ?? S(tri); x += sh.Sides + (none ?? sq ?? tri).Sides; List<int> li = null; x += (li ?? new List<int>()).Count; s = noName ?? (x++ > 0 ? \"p\" : \"q\"); Console.WriteLine(s + x + (name ?? (x++ > 0 ? \"p\" : \"q\")) + x);")]
    // with copies the record, then evaluates the values in order
    [InlineData("var p = new Pt(T(1), T(2), N(\"a\"), null); var q = p with { X = T(9) }; var r = Q(q) with { Y = q.X + T(1), Tag = N(\"r\"), Next = p with { } }; Show(p); Show(q); Show(r); Show(r.Next); x = r.Y; var s = p with { X = p.X + 1, Y = p.X + 2 }; Show(s); Show(s with { Next = s, X = x++, Y = x });")]
    [InlineData("Console.WriteLine(nameof(x) + nameof(Sq) + nameof(sq) + nameof(K.B));")]
    public void Casts_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Casts, body);
        Backends.AssertParity(Casts(body), "P");
    }

    [Theory]
    [InlineData("x = T(1); Sq q = (Sq)tri; x = T(2);")]
    [InlineData("x = T(1) + ((Sq)S(tri)).W + T(2);")]
    [InlineData("Tri t = (Tri)boxed; x = T(1);")]
    [InlineData("IShape i = (IShape)O(name); x = T(1);")]
    [InlineData("string s = (string)boxed; x = T(1);")]
    [InlineData("x = T(1) + ((Sq)none).W + T(2);")]
    [InlineData("Pt no = null; var r = no with { X = T(1) }; x = T(2);")]
    [InlineData("Pt no = null; var r = Q(no) with { X = T(1), Y = T(2) }; x = T(3);")]
    [InlineData("x = (none as IShape).Sides + T(1);")]
    [InlineData("x = T(1) + (none ?? S(none)).Sides;")]
    public void CastFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Casts, body);
        Backends.AssertFaultParity(Casts(body), "P");
    }

    // ---- Function values: lambdas, method groups, calls of a function value ----

    private static string Functions(string body) => $$"""
        using System;
        using System.Collections.Generic;
        public class Fb
        {
            public int F;
            public Func<int, int> Fn;
            public Action Act;
            public static Func<int, int> Shared;
            public Func<int, int> Prop { get { Console.WriteLine("Prop"); return Fn; } }
        }
        public static class P
        {
            static int T(int v) { Console.WriteLine("T" + v); return v; }
            static Fb B(Fb b) { Console.WriteLine("B"); return b; }
            static int Twice(int v) { Console.WriteLine("Twice " + v); return v * 2; }
            static void Show(int v) { Console.WriteLine("Show " + v); }
            static int Apply(Func<int, int> f, int v) { Console.WriteLine("Apply " + v); return f(v); }
            static int Both(Func<int, int> f, Func<int, int> g, int v) { return f(v) * 100 + g(v); }
            static void Do(Action a) { Console.WriteLine("Do"); a(); }
            static Func<int, int> Adder(int n) { return v => v + n; }
            static Func<int> Counter() { int c = 0; return () => ++c; }
            static Func<int, int> Pick(Func<int, int> f) { Console.WriteLine("Pick"); return f; }
            static int Run(Fb b, Fb none, Func<int, int> nothing, int x)
            {
                {{body}}
                return x;
            }
            public static void Main()
            {
                var b = new Fb();
                b.F = 3;
                Console.WriteLine(Run(b, null, null, 5));
                Console.WriteLine(b.F);
            }
        }
        """;

    [Theory]
    // A function value has the variable, not its value: it sees a later write, and its write is seen
    [InlineData("int y = 1; Func<int, int> f = v => v + y; x = f(1); y = 10; x += f(1); Action up = () => { y += 5; }; up(); up(); x += y + f(0);")]
    [InlineData("int y = 1; Func<int> get = () => y; Action<int> set = v => y = v; set(T(4)); x = get() + y; y++; x += get(); Do(() => y *= 2); x += get();")]
    // A call between two operands writes a local they read: the read before the call is the value before the write
    [InlineData("int y = 1; x = y + Apply(v => { y = y + 10; return v; }, T(1)) + y;")]
    [InlineData("int y = 1; Action up = () => y++; x = y + T(y) + y; Func<int, int> g = v => { up(); return v; }; x += y + g(T(2)) + y; x += y * 10 + Apply(g, y) + y;")]
    [InlineData("int y = 2; Action up = () => { y = y * 3; }; b.Act = up; x = y - B(b).F + y; b.Act(); x = y + (y = T(1)) + y; Do(b.Act); x += y;")]
    // The function value that writes the local reads it too, and so does another one
    [InlineData("int y = 1; Func<int, int> f = null; f = v => v <= 0 ? y : y + f(v - (y = y + 1) + 1) + y; x = f(2); Func<int> other = () => y + Apply(f, 1) + y; x += other();")]
    // A parameter and a local of a function value, written by a function value inside it
    [InlineData("Func<int, Func<int>> make = n => { int k = n; Func<int> step = () => { n++; k += n; return k; }; return () => n + step() + k + step() + n; }; var one = make(T(1)); var two = make(T(10)); x = one() + two() + one();")]
    // Each call of the method that makes the function value has its own variable
    [InlineData("var a = Counter(); var c = Counter(); x = a() + a() * 10 + c() * 100 + a() * 1000; var add = Adder(T(3)); x += add(T(4)) + Adder(1)(2);")]
    // The value called, then the arguments, then the call. A function value in a field, a static field and a property
    [InlineData("b.Fn = Twice; x = b.Fn(T(1)) + B(b).Fn(T(2)); Fb.Shared = v => v - T(7); x += Fb.Shared(T(3)); x += b.Prop(T(4)) + Pick(Twice)(T(5)) + Pick(b.Fn)(x);")]
    [InlineData("Func<int, int> f = Twice; Func<int, int> g = v => v + 1; x = Both(f, g, T(2)) + Both(v => v + x, Twice, x) + Apply(Twice, T(1)); Action<int> show = Show; show(x); f = g; x = f(x);")]
    // A function value that is null, compared and replaced
    [InlineData("if (nothing == null) x++; Func<int, int> twice = Twice; Func<int, int> f = nothing ?? twice; x += f(x); f = x > 0 ? nothing : f; if (f != null) x = -1; b.Act = null; if (b.Act == null && b.Fn == null) x += 100;")]
    // Function values in a collection, and the statements of a function value
    [InlineData("var fs = new List<Func<int, int>>(); for (int i = 0; i < 3; i++) { int k = i; fs.Add(v => v * 10 + k); } fs.Add(Twice); foreach (var f in fs) x += f(T(1)); x += fs[T(0)](2) + fs[fs.Count - 1](T(3));")]
    [InlineData("Func<int, int> f = v => { int s = 0; for (int i = 0; i < v; i++) { if (i == 3) continue; s += i; if (s > 20) break; } while (s > 30) s--; return s + x; }; x = f(T(4)) + f(9); Func<int, string> name = v => { if (v > 5) return \"big\"; return \"small\" + v; }; Console.WriteLine(name(x) + name(T(2)));")]
    [InlineData("Func<int, bool> even = v => v % 2 == 0; Func<object, int> len = o => o is string s ? s.Split('b').Length : -1; Func<string, int> parse = t => int.TryParse(t, out var n) ? n : -1; x = (even(T(4)) ? 1 : 0) + len(\"abc\") + len(null) + parse(\"12\") + parse(\"x\");")]
    public void Functions_AreInTheOrderOfCoreClr(string body)
    {
        AssertBound(Functions, body);
        Backends.AssertParity(Functions(body), "P");
    }

    // A null function value is found at the call, after the value called and the arguments are evaluated
    [Theory]
    [InlineData("x = T(1) + nothing(T(2)) + T(3);")]
    [InlineData("x = b.Fn(T(1));")]
    [InlineData("x = B(b).Fn(T(1)) + T(2);")]
    [InlineData("x = none.Fn(T(1));")]
    [InlineData("b.Act(); x = T(1);")]
    [InlineData("x = Fb.Shared(T(1));")]
    [InlineData("x = Pick(nothing)(T(1));")]
    [InlineData("x = Apply(nothing, T(1));")]
    [InlineData("Func<int, int> f = v => v / (v - 2); x = f(T(1)) + f(T(2)) + T(3);")]
    [InlineData("int y = 1; Action up = () => y--; x = y + Apply(v => { up(); return v / y; }, T(1)) + y;")]
    public void FunctionFault_IsWhereCoreClrFaults(string body)
    {
        AssertBound(Functions, body);
        Backends.AssertFaultParity(Functions(body), "P");
    }

    // ---- Copies and elements of collections, foreach over sets and dictionaries, records, checked, do while, T? ----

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
        AssertBound(More, body);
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
        AssertBound(More, body);
        Backends.AssertFaultParity(More(body), "P");
    }

    // ---- Every kind of body: expression bodies, initial values, default values ----

    private const string Kinds = """
        using System;
        using System.Collections.Generic;
        public class C
        {
            public static int Seq;
            // An initial value of a static does not print: when it runs is not the same on .NET
            public static int First = Next() * 10 + Next();
            public static List<int> Made = new List<int> { Next(), Next() * Next() };
            public int A = P.T(5);
            public List<int> Items = new List<int> { P.T(1), P.T(2) + P.T(3) };
            public Func<int, int> Inc = v => v + P.T(6);
            public string Name { get; set; } = "n" + P.T(7);
            public C Other = null;
            public static int Next() => ++Seq;
            public int Twice => A * 2 + P.T(8);
            public int Prop { get => A + P.T(9); set => A = value + P.T(10); }
            public C(int x) => A = A + x + P.T(11);
            public int Sum(int k = 5, string s = null) => A + k + P.T(12) + (s == null ? 1 : 0);
            public void Bump() => A++;
            public void Twist() => Prop = Twice + P.T(13);
            public bool Try(string s, out int n) => int.TryParse(s, out n) && n > P.T(A);
            public void Give(out int n) => n = A + P.T(14);
            public static C operator +(C a, C b) => new C(a.A + b.A + P.T(15));
        }
        public static class P
        {
            public static int T(int v) { Console.WriteLine("T" + v); return v; }
            static C Add(C a, C b) { return a + b; }
            public static void Main()
            {
                var c = new C(100);
                Console.WriteLine(c.A + " " + c.Items.Count + " " + c.Items[1] + " " + c.Name + " " + (c.Other == null));
                Console.WriteLine(c.Inc(1) + c.Twice + c.Prop);
                c.Prop = 3;
                c.Bump();
                c.Twist();
                Console.WriteLine(c.Sum() + c.Sum(1, "s"));
                if (c.Try("999", out var n)) Console.WriteLine(n);
                c.Give(out int g);
                Console.WriteLine(g + Add(c, c).A);
                Console.WriteLine(C.First + " " + C.Made[0] + " " + C.Made[1] + " " + C.Seq);
                C none = null;
                Console.WriteLine(none.Twice);
            }
        }
        """;

    [Fact]
    public void EveryKindOfBody_IsInTheOrderOfCoreClr()
    {
        // The call of the operator, in Add, is the one thing the bound tree lacks here
        Assert.Equal(["user operator"], Unbound(Kinds));
        Backends.AssertFaultParity(Kinds, "P");
    }
}
