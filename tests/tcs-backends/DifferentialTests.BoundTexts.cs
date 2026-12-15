namespace TinyCs.Backends.Tests;

// Text, static built-ins, char and byte, Utf8Bytes, in bodies that go through the bound tree: the order and the faults of CoreCLR (DifferentialTests.BoundOrder.cs)
public class BoundTextsDifferentialTests
{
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
        Backends.AssertFaultParity(Texts(body), "P");
    }
}
