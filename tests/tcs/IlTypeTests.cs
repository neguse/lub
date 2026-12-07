using Tcs;
namespace TinyCs.Tests;

/// <summary>IL の型の表示名を構造に読む関数 (Compiler/IlType.cs) を確かめる。</summary>
public class IlTypeTests
{
    // One line per node kind, so that a failure shows the whole shape
    private static string Shape(IlType t)
    {
        string args = string.Join(", ", t.Args.Select(Shape));
        switch (t.Kind)
        {
            case IlTypeKind.Named: return t.Text;
            case IlTypeKind.Generic: return "Generic:" + t.Text;
            case IlTypeKind.Func: return "Func(" + args + ") -> " + (t.Ret != null ? Shape(t.Ret) : "void");
        }
        return t.Kind + (t.Short ? "~" : "") + "(" + args + ")";
    }

    [Theory]
    [InlineData("int", "int")]
    [InlineData(" int ", "int")]
    [InlineData("global::Game.Player", "Game.Player")]
    [InlineData("int[]", "Array(int)")]
    [InlineData("int[][]", "Array(Array(int))")]
    [InlineData("int?", "Nullable(int)")]
    [InlineData("string?[]", "Array(Nullable(string))")]
    [InlineData("System.Nullable<int>", "Nullable(int)")]
    [InlineData("Nullable<int>", "Nullable~(int)")]
    [InlineData("System.Collections.Generic.List<int>", "List(int)")]
    [InlineData("List<int>", "List~(int)")]
    [InlineData("System.Collections.Generic.Dictionary<string, int>", "Dict(string, int)")]
    [InlineData("Dictionary<string, int>", "Dict~(string, int)")]
    [InlineData("System.Collections.Generic.HashSet<int>", "HashSet(int)")]
    [InlineData("HashSet<int>", "HashSet~(int)")]
    [InlineData("System.Collections.Generic.Queue<Game.Item>", "Queue(Game.Item)")]
    [InlineData("System.Collections.Generic.KeyValuePair<int, string>", "KeyValuePair(int, string)")]
    [InlineData("System.Collections.Generic.Dictionary<int, string>.KeyCollection", "DictKeys(Dict(int, string))")]
    [InlineData("System.Collections.Generic.Dictionary<int, string>.ValueCollection", "DictValues(Dict(int, string))")]
    [InlineData("System.Action", "Func() -> void")]
    [InlineData("Action", "Func() -> void")]
    [InlineData("System.Action<int, string>", "Func(int, string) -> void")]
    [InlineData("System.Func<int>", "Func() -> int")]
    [InlineData("System.Func<int, float, bool>", "Func(int, float) -> bool")]
    [InlineData("System.Predicate<int>", "Predicate(int)")]
    [InlineData("System.Comparison<Game.Item>", "Comparison(Game.Item)")]
    public void ReadsTheShapeOfADisplayName(string text, string shape)
    {
        Assert.Equal(shape, Shape(IlType.Read(text)));
    }

    [Theory]
    // Commas inside a nested type argument, a tuple, or an array rank do not split the arguments
    [InlineData("System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(int a, float b)>>", "Dict(int, List((int a, float b)))")]
    [InlineData("System.Func<(int, int), System.Func<int, int>, bool>", "Func((int, int), Func(int) -> int) -> bool")]
    [InlineData("System.Collections.Generic.List<System.Collections.Generic.Dictionary<string, int[]>?>", "List(Nullable(Dict(string, Array(int))))")]
    public void SplitsTypeArgumentsAtTheTopLevelOnly(string text, string shape)
    {
        Assert.Equal(shape, Shape(IlType.Read(text)));
    }

    [Theory]
    // A name that is not one of the built-in generic types, or has another number of arguments, is left to the lookup by name
    [InlineData("Game.Box<int>", "Generic:Game.Box<int>")]
    [InlineData("System.IEquatable<Game.Item>", "Generic:System.IEquatable<Game.Item>")]
    [InlineData("System.Collections.Generic.List<int, int>", "Generic:System.Collections.Generic.List<int, int>")]
    [InlineData("System.Collections.Generic.Dictionary<int>", "Generic:System.Collections.Generic.Dictionary<int>")]
    [InlineData("(int, float)", "(int, float)")]
    [InlineData("Game.Outer.KeyCollection", "Game.Outer.KeyCollection")]
    public void LeavesOtherNamesToTheLookup(string text, string shape)
    {
        Assert.Equal(shape, Shape(IlType.Read(text)));
    }

    [Fact]
    public void GenericKeepsItsArguments()
    {
        var t = IlType.Read("Game.Pair<int, System.Collections.Generic.List<float>>");
        Assert.Equal(IlTypeKind.Generic, t.Kind);
        Assert.Equal(["int", "List(float)"], t.Args.Select(Shape));
    }

    [Fact]
    public void ExportHoldsTypesAsShapes()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Bag
            {
                public List<int> Items = new List<int>();
                public Dictionary<string, float[]> Find(int? key) { return new Dictionary<string, float[]>(); }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var bag = Assert.Single(program.Classes);
        Assert.Equal("List(int)", Shape(bag.Fields[0].Type));
        var find = bag.Methods.Single(m => m.Name == "Find");
        Assert.Equal("Dict(string, Array(float))", Shape(find.ReturnType));
        Assert.Equal("Nullable(int)", Shape(Assert.Single(find.ParameterTypes)));
    }
}
