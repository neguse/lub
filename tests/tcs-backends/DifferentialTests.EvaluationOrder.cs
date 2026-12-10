namespace TinyCs.Backends.Tests;

// The order in which the parts of a statement are evaluated: the place and the value of an assignment, the operands of an operator, the receiver and
// the arguments of a call, the members of an initializer, and the arms that are not taken.
// Every case writes what it evaluates and then the state it left. The expected value is the stdout of the same program run on CoreCLR
public class EvaluationOrderDifferentialTests
{
    private static readonly string[] Cases = new[]
    {
        "a[T(1)] = T(2);",
        "a[T(1)] += T(2);",
        "b.Arr[T(1)] = T(2) + T(3);",
        "B(b).Arr[T(1)] = T(2);",
        "B(b).F = T(2);",
        "B(b).F += T(2);",
        "B(b).P.X = T(2);",
        "B(b).P.X += T(2);",
        "B(b).Prop = T(2);",
        "B(b).Prop += T(2);",
        "B(b).Prop++;",
        "b.L[T(1)] = T(2);",
        "b.L[T(1)] += T(2);",
        "b.D[T(1)] = T(2);",
        "b.D[T(1)] = T(2); b.D[T(1)] += T(3); x = b.D[1];",
        "x = x + Bump() + x;",
        "x += Bump() + x;",
        "n = n + Bump();",
        "n += Bump();",
        "x = T(1) + T(2) * T(3) - T(4);",
        "x = b.Add(T(1), T(2)) + b.Add(T(3), T(4));",
        "x = B(b).Add(T(1), B(b).Add(T(2), T(3)));",
        "Console.WriteLine(S(\"a\") + S(\"b\") + T(1) + S(\"c\"));",
        "Console.WriteLine($\"{S(\"a\")}{T(1)}{S(\"b\")}\");",
        "x = C(true) ? T(1) : T(2);",
        "if (C(false) && C(true) || C(true)) x = T(5);",
        "var p = new Pt(T(1), T(2)); x = p.X + p.Y;",
        "var p = new Pt { Y = T(1), X = T(2) }; x = p.X * 10 + p.Y;",
        "var r = new Rec(T(1), T(2)); var q = r with { B = T(3), A = T(4) }; x = q.A * 10 + q.B;",
        "var l = new List<int> { T(1), T(2), T(3) }; x = l[T(0)] + l[T(2)];",
        "var d = new Dictionary<int, int> { [T(1)] = T(2), [T(3)] = T(4) }; x = d[1] + d[3];",
        "int i = 0; a[i++] = i; a[i++] = i; x = i;",
        "int i = 0; a[i] = i++ + i; x = a[0];",
        "int i = 1; x = i + (i = 5) + i;",
        "int i = 1; x = i++ + i++ * i;",
        "int i = 1; i = i++ + ++i; x = i;",
        "var t = (T(1), T(2)); (x, n) = (T(3), T(4)); x += t.Item1 + t.Item2;",
        "int? m = null; x = m ?? T(7);",
        "int? m = 3; x = m ?? T(7);",
        "string s = null; Console.WriteLine(s ?? S(\"z\"));",
        "Box o = null; x = o?.Add(T(1), T(2)) ?? T(9);",
        "x = Math.Max(T(1), T(2)) + Math.Min(T(3), T(4));",
        "b.P = new Pt(T(1), b.P.X + T(2)); x = b.P.Y;",
        "var p = new Pt(1, 2); p = new Pt(p.Y, p.X); x = p.X * 10 + p.Y;",
        "var p = new Pt(1, 2); p = new Pt { X = p.Y, Y = p.X }; x = p.X * 10 + p.Y;",
        "var r = new Rec(1, 2); r = r with { A = r.B, B = r.A }; x = r.A * 10 + r.B;",
        "(a[T(0)], a[T(1)]) = (T(5), T(6));",
        "for (int i = T(0); i < T(2); i += T(1)) a[i] = T(7);",
        "switch (T(2)) { case 1: x = T(10); break; case 2: x = T(20); break; default: x = T(30); break; }",
        "x = T(2) switch { 1 => T(10), 2 => T(20), _ => T(30) };",
    };

    private const string Header = """
        using System;
        using System.Collections.Generic;
        public struct Pt { public int X; public int Y; public Pt(int x, int y) { X = x; Y = y; } }
        public record Rec(int A, int B);
        public class Box
        {
            public int F;
            public Pt P;
            public int[] Arr = new int[4];
            public List<int> L = new List<int> { 0, 0, 0, 0 };
            public Dictionary<int, int> D = new Dictionary<int, int>();
            public int Prop { get { Console.WriteLine("get"); return F; } set { Console.WriteLine("set " + value); F = value; } }
            public int Add(int a, int b) { Console.WriteLine("add " + a + " " + b); return a + b; }
        }
        public static class P
        {
            static int n;
            static int T(int v) { Console.WriteLine("t" + v); return v; }
            static int Bump() { n++; Console.WriteLine("bump " + n); return n; }
            static Box B(Box b) { Console.WriteLine("box"); return b; }
            static string S(string s) { Console.WriteLine("s" + s); return s; }
            static bool C(bool c) { Console.WriteLine("c" + c); return c; }

        """;

    [CFact]
    public void PartsOfAStatement_AreEvaluatedInTheOrderOfCSharp()
    {
        var methods = new System.Text.StringBuilder();
        var calls = new System.Text.StringBuilder();
        for (int i = 0; i < Cases.Length; i++)
        {
            methods.Append("    static void Case" + i + "()\n    {\n        n = 0;\n        var b = new Box();\n        var a = new int[4];\n        int x = 1;\n        ");
            methods.Append(Cases[i]);
            methods.Append("\n        Console.WriteLine(x + \" \" + n + \" \" + b.F + \" \" + b.P.X + \" \" + a[0] + a[1] + a[2] + a[3] + \" \" + b.Arr[1] + b.L[1]);\n    }\n");
            calls.Append("        Console.WriteLine(\"case " + i + "\");\n        Case" + i + "();\n");
        }
        var program = Header + methods + "    public static void Main()\n    {\n" + calls + "    }\n}\n";
        var output = Backends.AssertParity(program, "P");
        // The .NET run is the oracle; these pin that the program reached the end and that an assignment evaluates its place before its value
        Assert.Contains("case 0\nt1\nt2\n", output);
        Assert.Contains("case " + (Cases.Length - 1) + "\n", output);
    }
}
