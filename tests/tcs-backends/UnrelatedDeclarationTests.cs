using System.Text;
using System.Text.RegularExpressions;
using Tcs;

namespace TinyCs.Backends.Tests;

/// <summary>
/// No name and no code depends on declarations it does not refer to: nothing is numbered in the order the program declares things.
/// The identities, labels and IL of the entities of a program, the names of the functions of its tcs VM module and of its C output stay as they were when
/// declarations it does not name are added in front of it. The code of a function in a tcs VM module is position-independent (docs/tcs/vm-design.md §9.3):
/// it refers to functions, types, statics, fields, string constants, selectors and runtime functions through its own import list, each import the identity
/// of what it names, never through the number of an entry of a table of the module. So its code, its registers and its import list are unchanged too.
/// </summary>
public class UnrelatedDeclarationTests
{
    // The code of one function, the kinds and types of its registers, return values and captures, and its imports (kind, identity and leaf), as text.
    // At is where the function is in the module's table of functions, which the other declarations move
    private sealed record Code(string Words, string Registers, string Imports, int At)
    {
        public bool Same(Code other) => Words == other.Words && Registers == other.Registers && Imports == other.Imports;
    }

    private const string Program = """
        using System;
        using System.Collections.Generic;
        public interface IShape { int Area(); }
        public sealed class Square : IShape { public int Side; public Square(int side) { Side = side; } public int Area() => Side * Side; }
        public struct Point { public int X; public int Y; }
        public enum Color { Red, Green, Blue }
        public sealed class Box<T> { public T Value; public Box(T value) { Value = value; } public T Get() => Value; }
        public static class Game
        {
            static int frames;
            static Point at = new Point { X = 1, Y = 2 };
            static List<IShape> shapes = new List<IShape>();
            public static int Step(int by)
            {
                frames = frames + by;
                at.X = at.X + by;
                shapes.Add(new Square(by));
                Func<int, int> twice = v => v * 2 + frames;
                int total = 0;
                foreach (var s in shapes) total += s.Area();
                var box = new Box<string>("step ");
                Console.WriteLine(box.Get() + twice(total) + " " + at.Y + " " + (Color)(by % 3));
                return total;
            }
            public static void Main() { Step(1); Step(2); }
        }
        """;

    // Declarations that nothing in Program names: types, a generic closed with other arguments, statics, strings and function values of their own
    private const string Unrelated = "using System;\nusing System.Collections.Generic;\n" + Declarations;

    private const string Declarations = """
        public sealed class Other { public float W; public string Name = "other"; public static int Count = 3; public int Twice() => (int)(W * 2) + Count; }
        public struct Extra { public bool On; public Other? Of; }
        public enum Size { Small, Large }
        public static class Helpers
        {
            public static List<Other> All = new List<Other>();
            public static string Say(Extra e) => e.On ? "on" : "off";
            public static int Sum(Box<int> b) { Func<int> f = () => b.Get() + 1; return f() + (int)Size.Large; }
        }
        """;

    [Fact]
    public void AddingAnUnrelatedDeclaration_KeepsEveryOtherEntity()
    {
        var alone = Entities(IlExport.Export([Program]));
        var withMore = Entities(IlExport.Export([Unrelated, Program]));
        Assert.Contains(alone.Keys, k => k.StartsWith("Game.Step(int)<lambda0> "));
        foreach (var (key, il) in alone) Assert.Equal(il, withMore.GetValueOrDefault(key));
        var vmAlone = Functions(Backends.EmitVm([Program], "Game"));
        var vmWithMore = Functions(Backends.EmitVm([Unrelated, Program], "Game"));
        Assert.All(vmAlone.Keys, name => Assert.Contains(name, vmWithMore.Keys));
        var cAlone = CSymbols(Backends.EmitC([Program], "Game"));
        var cWithMore = CSymbols(Backends.EmitC([Unrelated, Program], "Game"));
        Assert.Contains(Names.CMethod("Game", "Step(int)<lambda0>"), cAlone);
        Assert.All(cAlone, name => Assert.Contains(name, cWithMore));
    }

    [Fact]
    public void FunctionCode_IsUnchanged_WhenAnUnrelatedDeclarationIsAdded()
    {
        var alone = Functions(Backends.EmitVm([Program], "Game"));
        // Added in front, in a file before the program's, and the program's types in another order with them after
        var withMore = Functions(Backends.EmitVm([Unrelated, Program], "Game"));
        var reordered = Functions(Backends.EmitVm([Program.Replace("public struct Point { public int X; public int Y; }", "") + "public struct Point { public int X; public int Y; }\n" + Declarations], "Game"));
        Assert.Contains("Game.Step(int)<lambda0>", alone.Keys);
        // The tables of the module are in another order: the functions, and so the types they name first
        Assert.NotEqual(alone["Game.Step(int)"].At, withMore["Game.Step(int)"].At);
        foreach (var (name, code) in alone)
        {
            Assert.True(code.Same(withMore[name]), name);
            Assert.True(code.Same(reordered[name]), name);
        }
    }

    // Every entity of an export by its identity and its labels, with its IL: types, fields and their initial values, functions and their bodies
    private static Dictionary<string, string> Entities(ExportResult export)
    {
        Assert.Empty(export.Diagnostics);
        var l = export.Labels;
        var all = new Dictionary<string, string>();
        void Add(EntityId id, object? il) => all[l.Owner(id) + "." + l.Name(id) + " " + id.Hash.Key()] = IlNodes.Dump(il, l);
        foreach (var c in export.Classes)
        {
            Add(c.Id, null);
            foreach (var f in c.Fields) Add(f.Id, f.Init);
            foreach (var m in c.Methods) Add(m.Id, m.Body);
            foreach (var k in c.Ctors) Add(k.Id, k.Body);
        }
        foreach (var s in export.Structs)
        {
            Add(s.Id, null);
            foreach (var f in s.Fields) Add(f.Id, f.Init);
            foreach (var f in s.StaticFields) Add(f.Id, f.Init);
            foreach (var m in s.Methods) Add(m.Id, m.Body);
            foreach (var k in s.Ctors) Add(k.Id, k.Body);
        }
        foreach (var e in export.EnumTypes) Add(e.Id, null);
        foreach (var f in export.Lambdas) Add(f.Id, f.Body);
        return all;
    }

    // The symbols of entities in a C text (each kind of entity has a prefix of its own)
    private static HashSet<string> CSymbols(string text)
    {
        var symbols = new HashSet<string>();
        foreach (Match m in Regex.Matches(text, @"\b[A-Za-z_][A-Za-z0-9_]*\b"))
        {
            foreach (var p in Names.CPrefixes())
            {
                if (m.Value.StartsWith(p, StringComparison.Ordinal)) symbols.Add(m.Value);
            }
        }
        return symbols;
    }

    // The functions of a module by name (the reader of docs/tcs/vm-design.md §9.2)
    private static Dictionary<string, Code> Functions(byte[] module)
    {
        var r = new Reader(module);
        Assert.Equal(0x42534354, r.I32());
        r.I32();
        r.I32();
        r.I32();
        var strings = new List<string>();
        for (int n = r.I32(), i = 0; i < n; i++) strings.Add(Encoding.UTF8.GetString(r.Bytes(r.I32())));
        for (int n = r.I32(), i = 0; i < n; i++)
        {
            r.Bytes(r.I32());
            r.U64();
        }
        var classFields = new List<int>();
        int types = r.I32();
        for (int i = 0; i < types; i++)
        {
            int kind = r.U8();
            r.I32();
            r.I32();
            r.U8();
            if (kind == 1 || kind == 2)
            {
                int fields = r.U16();
                for (int k = 0; k < fields; k++)
                {
                    r.I32();
                    r.U8();
                    r.U16();
                }
                if (kind == 1)
                {
                    classFields.Add(fields);
                    r.Bytes(2 * r.U16());
                    r.Bytes(4 * r.U16());
                }
            }
            else if (kind == 3 || kind == 5 || kind == 12 || kind == 13) r.Bytes(3);
            else if (kind == 6) r.Bytes(6);
            else if (kind == 7)
            {
                r.Bytes(3 * r.U16());
                r.Bytes(3 * r.U16());
            }
            else if (kind == 10) r.U8();
            else if (kind == 11) r.Bytes(8 * r.I32());
        }
        r.Bytes(8 * types);
        foreach (var n in classFields) r.Bytes(8 * n);
        r.Bytes(14 * r.I32());
        r.Bytes(13 * r.I32());
        r.Bytes(3 * r.I32());
        r.Bytes(19 * r.I32());
        var functions = new Dictionary<string, Code>();
        for (int n = r.I32(), i = 0; i < n; i++)
        {
            var name = strings[r.I32()];
            r.I32();
            r.I32();
            r.U64();
            int parameters = r.U16(), rets = r.U16(), regs = r.U16();
            var imports = new StringBuilder();
            for (int k = r.U16(); k > 0; k--)
            {
                int kind = r.U8();
                imports.Append(kind).Append(':').Append(r.U64().ToString("x16"));
                // An import of a field or a static names a leaf of it
                if (kind == 2 || kind == 3) imports.Append('.').Append(r.U16());
                imports.Append(' ');
            }
            var registers = new StringBuilder().Append(parameters).Append(';');
            for (int k = 0; k < regs + rets; k++) registers.Append(r.U8()).Append('/').Append(r.U16()).Append(' ');
            for (int k = r.U16(); k > 0; k--) registers.Append(r.U8()).Append('/').Append(r.U16()).Append(' ');
            var words = Convert.ToHexString(r.Bytes(8 * r.I32()));
            r.Bytes(8 * r.I32());
            functions[name] = new Code(words, registers.ToString(), imports.ToString(), functions.Count);
        }
        return functions;
    }

    private sealed class Reader(byte[] bytes)
    {
        private int _at;

        public int U8() => bytes[_at++];

        public int U16() => U8() | U8() << 8;

        public int I32() => U16() | U16() << 16;

        public ulong U64() => (uint)I32() | (ulong)(uint)I32() << 32;

        public byte[] Bytes(int n)
        {
            var b = bytes[_at..(_at + n)];
            _at += n;
            return b;
        }
    }
}
