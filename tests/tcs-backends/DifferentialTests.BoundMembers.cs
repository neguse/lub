namespace TinyCs.Backends.Tests;

// foreach, const, properties, conversions to an interface, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundMembersDifferentialTests
{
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
        Backends.AssertFaultParity(Members(body), "P");
    }
}
