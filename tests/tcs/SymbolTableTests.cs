using System.Collections;
using System.Reflection;
using System.Text;
using Tcs;

// The symbol table is made by Declare from the signatures alone, so a body has no say in what it holds, and nothing writes it after that.
// A dump of it lists the fields of what it holds, reading the objects it points to by who they are (the same object, or another one),
// so that a write after Declare shows up even when it puts back an equal value in a new object.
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
        public class IntBox : IBox<int> { public int Get() { return 1; } }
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
                IBox<int> i = new IntBox();
                Func<int, int> f = x => x + Circle.Size;
                Console.WriteLine(c.Area() + Circle.Id(1) + b.Get() + Circle.Pair().Item2 + Color.Blue + new Point(1, 2).X + i.Get() + f(1));
            }
        }
        """;

    // The files of a compile: the program and the libraries tcs ships, read as Session reads them, declared into a symbol table of their own
    private static (Compilation, CompileReports) Declared(string program)
    {
        var files = new List<(string Path, string Text, SourceRole Role)> { ("p.cs", program, SourceRole.User) };
        foreach (var lib in new[] { "TinySystem/Linq.cs", "TinySystem/ValueTuple.cs" }) files.Add((lib, TcsFiles.Shipped("lib/" + lib)!, SourceRole.Library));
        var syntax = new List<SyntaxFile>();
        foreach (var f in files) syntax.Add(Parser.Parse(new SourceFile(f.Path, f.Text, f.Role)));
        var symbols = new SymbolTable();
        var types = new TypeTable();
        types.Reset(symbols.TypesByFullName);
        var c = new Compilation(syntax, symbols, types, new Identity());
        var reports = new CompileReports();
        var declare = Reports.Of(c);
        new Declarer(c, declare).DeclareAll();
        reports.Add(c, declare.Taken());
        return (c, reports);
    }

    [Fact]
    public void EveryObjectOfTheSymbolTable_IsAsDeclaredAfterBindFlowAssembleAndExport()
    {
        var (c, reports) = Declared(Program);
        var declared = Everything(c.Symbols);
        var bodies = new Bodies();
        var consts = Session.Constants(c, bodies, reports);
        var flows = new List<FlowBody>();
        Session.BindBodies(c, consts, bodies, flows, reports);
        Assert.True(flows.Count > 4, "flows: " + flows.Count);
        foreach (var f in flows) Flow.Analyze(f.Body);
        Assert.True(reports.Diags.ErrorCount == 0, string.Join("\n", reports.Diags.Items));
        var set = Assemble.Program(c.Files, reports.UsedLibraries, c.Symbols.Types, bodies, c.Interner, c.Ids, c);
        Assert.Empty(set.Diagnostics);
        var export = new IlExporter(c, set, consts, bodies, reports.HostUses, new LowerMemo(false)).Export();
        Assert.Empty(export.InternalErrors);
        Assert.Equal(declared, Everything(c.Symbols));
    }

    [Fact]
    public void EditingOneBody_KeepsTheSymbolTable()
    {
        // The edit adds a tuple and a qualified name of a library namespace, which once decided which libraries the compile declares
        var edited = Program.Replace("public float Area() { return Pi * R * R; }",
            "public float Area() { var t = (R, 2); return Pi * t.Item1 * R + TinySystem.Linq.Enumerable.Sum(new List<int>()); }");
        Assert.NotEqual(Program, edited);
        Assert.Equal(Dump(Compiled(Program), new Dictionary<object, int>(ReferenceEqualityComparer.Instance)),
            Dump(Compiled(edited), new Dictionary<object, int>(ReferenceEqualityComparer.Instance)));
        // In one session, the compile after the edit reads the symbol table the one before declared: the same object, as it was
        var inputs = new TcsInputs();
        inputs.Source("p.cs", Program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        Assert.True(session.Compile().Ok);
        var symbols = session.Declarations!.Symbols;
        var dump = Everything(symbols);
        session.SetSource("p.cs", edited);
        Assert.True(session.Compile().Ok);
        Assert.False(session.Redeclared);
        Assert.Same(symbols, session.Declarations!.Symbols);
        Assert.Equal(dump, Everything(symbols));
        // An edit of a signature declares the files again
        session.SetSource("p.cs", edited.Replace("public float R { get; set; }", "public float Radius { get; set; } public float R { get; set; }"));
        Assert.True(session.Compile().Ok);
        Assert.True(session.Redeclared);
        Assert.NotSame(symbols, session.Declarations!.Symbols);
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

    // ---- The dumps ----

    // Every object the symbol table reaches through the instance fields, public and private, of what it reaches (into lists and dictionaries), each named by
    // reference, in the order a walk from the table finds them. The table of types belongs to the session, which interns the types of bodies in it as they are
    // bound: the dump names it and does not read it. The table reaches no parse
    private static string Everything(SymbolTable symbols)
    {
        var ids = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var todo = new Queue<object>();
        var sb = new StringBuilder();
        Name(symbols, ids, todo);
        while (todo.Count > 0)
        {
            var o = todo.Dequeue();
            sb.Append('#').Append(ids[o]).Append(' ').Append(o.GetType().Name).Append('\n');
            Assert.False(o is SyntaxFile || o is Syntax || o is SourceFile || o is TokenList, "the symbol table reaches a parse: " + o.GetType().Name);
            if (o is IDictionary d)
            {
                foreach (DictionaryEntry kv in d)
                {
                    sb.Append("  ");
                    Item(sb, kv.Key, ids, todo);
                    sb.Append(": ");
                    Item(sb, kv.Value, ids, todo);
                    sb.Append('\n');
                }
                continue;
            }
            if (o is IEnumerable list && o is not string)
            {
                foreach (var x in list)
                {
                    sb.Append("  ");
                    Item(sb, x, ids, todo);
                    sb.Append('\n');
                }
                continue;
            }
            Fields(sb, o, ids, todo);
        }
        return sb.ToString();
    }

    private static void Fields(StringBuilder sb, object o, Dictionary<object, int> ids, Queue<object> todo)
    {
        for (var t = o.GetType(); t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
        {
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                sb.Append("  ").Append(f.Name).Append(" = ");
                Item(sb, f.GetValue(o), ids, todo);
                sb.Append('\n');
            }
        }
    }

    // A value as the dump writes it: a scalar as it is, a struct by its fields, an object by its name (and the walk reads it later)
    private static void Item(StringBuilder sb, object? v, Dictionary<object, int> ids, Queue<object> todo)
    {
        switch (v)
        {
            case null: sb.Append("null"); return;
            case string s: sb.Append('"').Append(s).Append('"'); return;
            case TypeTable: sb.Append("the session's types"); return;
        }
        var type = v.GetType();
        if (type.IsPrimitive || type.IsEnum) sb.Append(v);
        else if (type.IsValueType)
        {
            sb.Append('{');
            var inner = new StringBuilder();
            Fields(inner, v, ids, todo);
            sb.Append(inner.Replace('\n', ' ')).Append('}');
        }
        else sb.Append('#').Append(Name(v, ids, todo));
    }

    private static int Name(object o, Dictionary<object, int> ids, Queue<object> todo)
    {
        if (!ids.TryGetValue(o, out var n))
        {
            n = ids.Count + 1;
            ids[o] = n;
            todo.Enqueue(o);
        }
        return n;
    }

    private static string Dump(Compilation c, Dictionary<object, int> ids)
    {
        var sb = new StringBuilder();
        foreach (var t in c.Symbols.Types)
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
