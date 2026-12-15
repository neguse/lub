using System.Collections;
using System.Reflection;
using System.Text;
using Tcs;

// The symbol table is made by Declare from the signatures alone, so a body has no say in what it holds.
// A dump of it lists every public field of every symbol, reading the objects it points to by who they are (the same object, or another one),
// so two dumps are equal only when the two tables hold the same declarations with the same links between them.
public class SymbolTableTests
{
    private const string Program = """
        using System;
        using System.Collections.Generic;
        public interface IShape { float Area(); }
        public interface IBox<T> { T Get(); }
        public enum Color { Red, Green = 4, Blue }
        public struct Box<T> : IBox<T> { public T Value; public Box(T v) { Value = v; } public T Get() { return Value; } }
        public record Point(int X, int Y);
        public class Circle : IShape
        {
            public const float Pi = 3.14f;
            public const int Twice = Size * 2;
            public const int Size = 3;
            public static Box<int> Shared = new Box<int>(Size);
            public float R { get; set; } = 1f;
            public float Area() { return Pi * R * R; }
            public static T Id<T>(T x) { return x; }
            public static (int, string) Pair(int n = Twice) { return (n, "a"); }
        }
        public static class P
        {
            public static void Main()
            {
                var c = new Circle();
                var b = new Box<string>("s");
                Console.WriteLine(c.Area() + Circle.Id(1) + b.Get() + Circle.Pair().Item2 + Color.Blue + new Point(1, 2).Y);
            }
        }
        """;

    [Fact]
    public void EditingOneBody_KeepsTheSymbolTable()
    {
        // The edit adds a tuple and a qualified name of a library namespace, which once decided which libraries the compile declares
        var edited = Program.Replace("public float Area() { return Pi * R * R; }",
            "public float Area() { var t = (R, 2); return Pi * t.Item1 * R + TinySystem.Linq.Enumerable.Sum(new List<int>()); }");
        Assert.NotEqual(Program, edited);
        Assert.Equal(Dump(Compiled(Program), new Dictionary<object, int>(ReferenceEqualityComparer.Instance)),
            Dump(Compiled(edited), new Dictionary<object, int>(ReferenceEqualityComparer.Instance)));
    }

    // The symbol table of a whole compile, the way a host compiles: the session chooses the files it declares
    private static Compilation Compiled(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session.Declarations!;
    }

    // ---- The dump ----

    private static string Dump(Compilation c, Dictionary<object, int> ids)
    {
        var sb = new StringBuilder();
        foreach (var t in c.Types)
        {
            Object(sb, t, ids, 0);
            foreach (var m in t.Members) Object(sb, m, ids, 1);
            foreach (var m in t.Ctors) Object(sb, m, ids, 1);
        }
        return sb.ToString();
    }

    private static void Object(StringBuilder sb, object o, Dictionary<object, int> ids, int depth)
    {
        sb.Append(o.GetType().Name).Append(' ').Append(Id(o, ids)).Append('\n');
        foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            sb.Append(' ', depth * 2 + 2).Append(f.Name).Append(" = ");
            Value(sb, f.GetValue(o), ids, depth + 1);
            sb.Append('\n');
        }
    }

    private static void Value(StringBuilder sb, object? v, Dictionary<object, int> ids, int depth)
    {
        switch (v)
        {
            case null: sb.Append("null"); return;
            case string s: sb.Append('"').Append(s).Append('"'); return;
            case Hash128 h: sb.Append(h.Key()); return;
            case EntityId e: sb.Append(e.Hash.Key()); return;
            case TypeSym t: sb.Append("type ").Append(t.Id.Key()).Append(' ').Append(Id(t, ids)); return;
            case Symbol or TypeDeclSym or TypeTable: sb.Append(v.GetType().Name).Append(' ').Append(Id(v, ids)); return;
            case ParamSym p: Object(sb, p, ids, depth); return;
            case IDictionary d:
                sb.Append('{');
                foreach (DictionaryEntry kv in d)
                {
                    Value(sb, kv.Key, ids, depth);
                    sb.Append(": ");
                    Value(sb, kv.Value, ids, depth);
                    sb.Append(", ");
                }
                sb.Append('}');
                return;
            case IEnumerable list:
                sb.Append('[');
                foreach (var x in list)
                {
                    Value(sb, x, ids, depth);
                    sb.Append(", ");
                }
                sb.Append(']');
                return;
        }
        if (v.GetType().IsValueType) sb.Append(v);
        else sb.Append(v.GetType().Name).Append(' ').Append(Id(v, ids));
    }

    // The number of an object: the same object has the same number in every dump that shares ids
    private static int Id(object o, Dictionary<object, int> ids)
    {
        if (!ids.TryGetValue(o, out var n))
        {
            n = ids.Count + 1;
            ids[o] = n;
        }
        return n;
    }
}
