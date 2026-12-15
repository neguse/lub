using Tcs;
namespace TinyCs.Tests;

/// <summary>static な member の参照が、種類ごとに決まった IL の形になることを確かめる。</summary>
public class IlStaticRefTests
{
    // The value of `return <expr>;` in the body of `static <type> F()`
    private static ExportResult Program(string returnType, string expr, string declarations, string[]? refs = null)
    {
        var program = IlExport.Export([declarations + "\npublic class Holder { public static " + returnType + " F() { return " + expr + "; } }"], referenceSources: refs);
        Assert.Empty(program.Diagnostics);
        return program;
    }

    private static IlExpr Returned(ExportResult program)
    {
        var body = program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!;
        return IlShape.Returned(body);
    }

    [Theory]
    [InlineData("Color.Green", 5)]
    [InlineData("Game.Color.Blue", 6)]
    [InlineData("Flags.High", int.MinValue)]
    public void EnumMemberIsItsNumber(string expr, int value)
    {
        string type = expr.Substring(0, expr.LastIndexOf('.'));
        var e = Returned(Program(type, expr, """
            using Game;
            namespace Game { public enum Color { Red, Green = 5, Blue } }
            public enum Flags : uint { High = 0x80000000 }
            """));
        var lit = Assert.IsType<IlLit>(e);
        Assert.Equal(IlLitKind.Int, lit.Kind);
        Assert.Equal(value, lit.I);
        Assert.Equal(IlTypeKind.Enum, lit.Ty!.Kind);
    }

    [Fact]
    public void EnumMemberOfTheOwnEnumIsItsNumber()
    {
        var program = IlExport.Export(["""
            public enum Color { Red, Green = 5 }
            public class Holder { public static bool F(Color c) { return c == Color.Green; } }
            """]);
        Assert.Empty(program.Diagnostics);
        var cmp = Assert.IsType<IlBin>(Returned(program));
        Assert.Equal(5, Assert.IsType<IlLit>(cmp.R).I);
    }

    [Theory]
    [InlineData("namespace Host { public enum Mode { Off = 0, On = 3 } }", "Host.Mode.On")]
    [InlineData("public enum Mode { Off = 0, On = 3 }", "Mode.On")]
    public void EnumMemberOfTheHostIsItsNumber(string host, string expr)
    {
        var program = Program(expr.Substring(0, expr.LastIndexOf('.')), expr, "", [host]);
        var lit = Assert.IsType<IlLit>(Returned(program));
        Assert.Equal(3, lit.I);
        // The host is not asked for the number
        Assert.Empty(program.ForeignValues);
    }

    [Theory]
    [InlineData("using TinySystem;", "Random.Shared")]
    [InlineData("", "TinySystem.Random.Shared")]
    public void SharedRandomIsACallOfTheBuiltIn(string usings, string expr)
    {
        var e = Returned(Program("TinySystem.Random", expr, usings));
        var call = Assert.IsType<IlCall>(e);
        Assert.Equal(BuiltinOp.RandomShared, call.Op);
        Assert.Empty(call.Args);
        Assert.Equal(IlTypeKind.Random, call.Ty!.Kind);
    }

    private const string Functions = """
        namespace Game
        {
            public class Tools
            {
                public static int Twice(int x) { return x * 2; }
                public static int Stored { get { return 1; } set { } }
                public static int Both(int x) { return Twice(x) + Stored; }
            }
            public struct Point
            {
                public int X;
                public Point(int x) { X = x; }
                public int Plus(int d) { return X + d; }
                public int Size { get { return X; } }
            }
        }
        public class Char { public static bool IsDigit(int c) { return true; } public static bool Own(int c) { return IsDigit(c); } }
        """;

    [Theory]
    [InlineData("int", "Game.Tools.Twice(3)", "Game.Tools", "Twice(int)", 1)]
    [InlineData("int", "Game.Tools.Stored", "Game.Tools", "get_Stored", 0)]
    [InlineData("int", "new Game.Point(1).Plus(2)", "Game.Point", "Plus(int)", 2)]
    [InlineData("int", "new Game.Point(1).Size", "Game.Point", "get_Size", 1)]
    [InlineData("Game.Point", "new Game.Point(1)", "Game.Point", "new(int)", 1)]
    // A user type named like a built-in owner is still the user's
    [InlineData("bool", "Char.IsDigit(0)", "Char", "IsDigit(int)", 1)]
    public void CallOfAFunctionOfTheProgramNamesItsOwnerAndMethod(string type, string expr, string owner, string method, int args)
    {
        var program = Program(type, expr, Functions);
        var e = Returned(program);
        while (e is IlStructCopy copy) e = copy.E;
        var call = Assert.IsType<IlStaticCall>(e);
        Assert.Equal(owner, program.Labels.Owner(call.Callee));
        Assert.Equal(method, program.Labels.Name(call.Callee));
        Assert.Equal(args, call.Args.Count);
    }

    [Theory]
    [InlineData("Game.Tools", "Both", "Game.Tools", "Twice(int)")]
    [InlineData("Char", "Own", "Char", "IsDigit(int)")]
    public void CallWithoutTheTypeNameIsTheSameNode(string cls, string from, string owner, string method)
    {
        var program = Program("int", "0", Functions);
        var body = program.Classes.Single(c => program.Labels.Name(c.Id) == cls).Methods.Single(m => program.Labels.ShortName(m.Id) == from).Body!;
        IlExpr e = IlShape.Returned(body);
        if (e is IlBin sum) e = sum.L;
        var call = Assert.IsType<IlStaticCall>(e);
        Assert.Equal(owner, program.Labels.Owner(call.Callee));
        Assert.Equal(method, program.Labels.Name(call.Callee));
    }

    private const string Fields = """
        namespace Game
        {
            public class Counter
            {
                public static int Count;
                public static int Auto { get; set; }
                public static System.Func<int, int> Step = x => x + 1;
                public static int Own() { Count = Count + 1; return Count; }
            }
            public struct Origin { public static float X = 2; }
        }
        """;

    [Theory]
    [InlineData("int", "Game.Counter.Count", "Game.Counter", "Count", "int")]
    [InlineData("int", "Game.Counter.Auto", "Game.Counter", "Auto", "int")]
    [InlineData("float", "Game.Origin.X", "Game.Origin", "X", "float")]
    public void StaticFieldNamesItsOwnerAndHasItsType(string type, string expr, string owner, string name, string ty)
    {
        var program = Program(type, expr, Fields);
        var field = Assert.IsType<IlStaticField>(Returned(program));
        Assert.Equal(owner, program.Labels.Owner(field.Field));
        Assert.Equal(name, program.Labels.Name(field.Field));
        Assert.Equal(ty, IlType.Text(field.Ty!, program.Labels));
    }

    [Fact]
    public void StaticFieldWithoutTheTypeNameIsTheSameNodeAsReadAndAsTarget()
    {
        var program = Program("int", "0", Fields);
        var body = program.Classes.Single(c => program.Labels.Name(c.Id) == "Game.Counter").Methods.Single(m => program.Labels.ShortName(m.Id) == "Own").Body!;
        var assign = body.Stats.OfType<IlAssign>().Single();
        Assert.Equal("Count", program.Labels.Name(Assert.IsType<IlStaticField>(assign.Target).Field));
        Assert.Equal("Game.Counter", program.Labels.Owner(Assert.IsType<IlStaticField>(Assert.IsType<IlReturn>(body.Stats.Last()).Value).Field));
    }

    [Fact]
    public void CallOfAStaticDelegateFieldCallsTheValueOfTheField()
    {
        var program = Program("int", "Game.Counter.Step(1)", Fields);
        var call = Assert.IsType<IlDynCall>(Returned(program));
        Assert.Equal("Step", program.Labels.Name(Assert.IsType<IlStaticField>(Assert.IsType<IlNonNull>(call.Callee).E).Field));
    }

    private const string Host = """
        namespace Eng
        {
            public static class Gfx
            {
                public static void Begin(int pass) { }
                public static bool Poll(out int x) { x = 0; return false; }
                public static int Width;
            }
        }
        """;

    [Fact]
    public void CallOfAFunctionOfTheHostNamesItsEntry()
    {
        var program = IlExport.Export(["public class Holder { public static void F() { Eng.Gfx.Begin(1); } }"], referenceSources: [Host]);
        Assert.Empty(program.Diagnostics);
        var stat = Assert.IsType<IlCallStat>(program.Classes.Single().Methods.Single().Body!.Stats.Single());
        var call = Assert.IsType<IlHostCall>(stat.Call);
        Assert.Contains(program.ForeignMethods, m => m.Id == call.Callee);
        Assert.Single(call.Args);
    }

    [Fact]
    public void CallOfAFunctionOfTheHostWithOutIsTheSameNode()
    {
        var program = IlExport.Export(["public class Holder { public static bool F() { return Eng.Gfx.Poll(out int x) && x > 0; } }"], referenceSources: [Host]);
        Assert.Empty(program.Diagnostics);
        var calls = new List<IlHostCall>();
        Collect(program.Classes.Single().Methods.Single().Body!, calls);
        var call = Assert.Single(calls);
        Assert.Contains(program.ForeignMethods, m => m.Id == call.Callee);
    }

    [Fact]
    public void StaticFieldOfTheHostIsAValueOfTheHost()
    {
        var program = Program("int", "Eng.Gfx.Width", "", [Host]);
        var value = Assert.IsType<IlHostValue>(Returned(program));
        Assert.Contains(program.ForeignValues, v => v.Id == value.Value);
        Assert.Equal("int", IlType.Text(value.Ty!, program.Labels));
    }

    private static void Collect(object node, List<IlHostCall> into)
    {
        if (node is IlHostCall call) into.Add(call);
        foreach (var child in IlNodes.Children(node)) Collect(child, into);
    }

    // A collection call on struct elements carries the values, and an operation that compares elements carries how it compares them as its last argument:
    // for a struct, its equality member. The backends compare as the IL says, not by the element type
    [Theory]
    [InlineData("bool", "Data.list.Contains(new S())", BuiltinOp.ListContains, 3)]
    [InlineData("int", "Data.list.IndexOf(new S())", BuiltinOp.ListIndexOf, 3)]
    [InlineData("bool", "Data.list.Remove(new S())", BuiltinOp.ListRemove, 3)]
    [InlineData("bool", "Data.queue.Contains(new S())", BuiltinOp.QueueContains, 3)]
    [InlineData("System.Collections.Generic.List<S>", "Data.list.GetRange(0, 1)", BuiltinOp.ListGetRange, 3)]
    [InlineData("System.Collections.Generic.List<S>", "new System.Collections.Generic.List<S>(Data.list)", BuiltinOp.ListCopy, 1)]
    public void CollectionCallOnStructElementsTakesOnlyValues(string type, string expr, BuiltinOp op, int count)
    {
        var program = Program(type, expr, """
            public struct S { public int X; }
            public class Data
            {
                public static System.Collections.Generic.List<S> list = new System.Collections.Generic.List<S>();
                public static System.Collections.Generic.Queue<S> queue = new System.Collections.Generic.Queue<S>();
            }
            """);
        var call = Assert.IsType<IlCall>(Returned(program));
        Assert.Equal(op, call.Op);
        Assert.Equal(count, call.Args.Count);
        if (BuiltinTable.Row(op).Params[count - 1] == BuiltinParam.Equality)
        {
            var equality = Assert.IsType<IlMethodGroup>(call.Args[count - 1]);
            Assert.Equal(EntityKind.Method, equality.Method.Kind);
            Assert.Equal(Names.Equality, equality.Method.DeclaredName);
            Assert.Equal("S", program.Labels.Owner(equality.Method));
        }
    }

    // Elements of other types are compared in a way (ElementEquality) the call carries as an int literal: as EqualityComparer<T>.Default compares
    [Theory]
    [InlineData("int", ElementEquality.Value)]
    [InlineData("float", ElementEquality.Float)]
    [InlineData("string", ElementEquality.Text)]
    [InlineData("object", ElementEquality.Object)]
    [InlineData("R", ElementEquality.Object)]
    [InlineData("C", ElementEquality.Identity)]
    public void ACollectionOfOtherElements_IsSearchedInAWay(string element, ElementEquality way)
    {
        var program = Program("bool", "Data.list.Contains(default(" + element + "))", $$"""
            public record R(int X);
            public class C { }
            public class Data { public static System.Collections.Generic.List<{{element}}> list = new System.Collections.Generic.List<{{element}}>(); }
            """);
        var call = Assert.IsType<IlCall>(Returned(program));
        var lit = Assert.IsType<IlLit>(call.Args[2]);
        Assert.Equal((int)way, lit.I);
    }

    // No variable node names a type: every static reference has its own node
    [Fact]
    public void NoVariableNamesAType()
    {
        var program = IlExport.Export(["""
            using System;
            namespace Game
            {
                public enum Color { Red, Green }
                public struct Size { public static int Unit = 3; public int W; public static Size Make(int w) { var s = new Size(); s.W = w; return s; } }
                public class Counter
                {
                    public static int Count;
                    static int backing;
                    public static int Total { get { return backing; } set { backing = value; } }
                    public static Func<int, int> Twice = x => x * 2;
                    public static Func<int, int> Thrice { get { return x => x * 3; } }
                    public static int Next() { return Count + 1; }
                }
            }
            public class Holder
            {
                public static int F()
                {
                    Game.Counter.Count = Game.Counter.Next();
                    Game.Counter.Total += 2;
                    Game.Counter.Total++;
                    Eng.Gfx.Begin(Eng.Gfx.Width);
                    var c = Game.Color.Green;
                    return Game.Counter.Twice(1) + Game.Counter.Thrice(1) + Game.Size.Make(2).W + Game.Size.Unit + (int)c + (Eng.Gfx.Poll(out int x) ? x : 0);
                }
            }
            """], referenceSources: [Host]);
        Assert.Empty(program.Diagnostics);
        var types = new HashSet<string> { "Game", "Eng", "Eng.Gfx", "Eng_Gfx", "Gfx", "Holder" };
        foreach (var c in program.Classes) types.Add(program.Labels.Name(c.Id));
        foreach (var s in program.Structs) types.Add(program.Labels.Name(s.Id));
        foreach (var e in program.EnumTypes) types.Add(program.Labels.Name(e.Id));
        var names = new List<string>();
        foreach (var c in program.Classes)
            foreach (var m in c.Methods)
                if (m.Body != null) CollectVars(m.Body, names);
        Assert.NotEmpty(names);
        Assert.DoesNotContain(names, n => types.Contains(n));
    }

    private static void CollectVars(object node, List<string> into)
    {
        if (node is IlVar v) into.Add(v.Name);
        foreach (var child in IlNodes.Children(node)) CollectVars(child, into);
    }
}
