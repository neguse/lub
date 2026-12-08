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
        var body = program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!;
        return Assert.IsType<IlReturn>(body.Stats.Last()).Value!;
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
        Assert.Equal("TinySystem.Random.Shared", call.Callee);
        Assert.Empty(call.Args);
        Assert.Equal(IlTypeKind.Random, call.Ty!.Kind);
    }
}
