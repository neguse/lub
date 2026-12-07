using Tcs;
namespace TinyCs.Tests;

/// <summary>IL が型を構造で持つこと (Compiler/IlType.cs) を、export した field の型で確かめる。</summary>
public class IlTypeTests
{
    // One line per node kind, so that a failure shows the whole shape
    private static string Shape(IlType t)
    {
        string args = string.Join(", ", t.Args.Select(Shape));
        switch (t.Kind)
        {
            case IlTypeKind.Named: return "Named:" + t.Text;
            case IlTypeKind.Generic: return "Generic:" + t.Text;
            case IlTypeKind.Class:
            case IlTypeKind.Struct:
            case IlTypeKind.Interface:
            case IlTypeKind.Enum:
                return t.Kind + ":" + t.Name;
            case IlTypeKind.Func: return "Func(" + args + ") -> " + (t.Ret != null ? Shape(t.Ret) : "void");
        }
        return t.Args.Count == 0 ? t.Kind.ToString() : t.Kind + "(" + args + ")";
    }

    // The type of the field `F` of class `Holder`, declared with the given type syntax
    private static IlType FieldType(string type, string declarations = "", bool specialize = false)
    {
        var program = IlExport.Export(["""
            using System;
            using System.Collections.Generic;
            using TinySystem;
            using TinySystem.Text;
            #nullable enable
            """ + "\n" + declarations + "\npublic class Holder { public " + type + " F = default!; }"], specializeGenerics: specialize);
        Assert.Empty(program.Diagnostics);
        return program.Classes.Single(c => c.Name == "Holder").Fields.Single(f => f.Name == "F").Type;
    }

    [Theory]
    [InlineData("int", "Int")]
    [InlineData("float", "Float")]
    [InlineData("bool", "Bool")]
    [InlineData("string", "String")]
    [InlineData("object", "Object")]
    [InlineData("char", "Char")]
    [InlineData("byte", "Byte")]
    [InlineData("uint", "UInt")]
    [InlineData("ushort", "Short")]
    [InlineData("Utf8Bytes", "Utf8Bytes")]
    [InlineData("Random", "Random")]
    [InlineData("int[]", "Array(Int)")]
    [InlineData("int[][]", "Array(Array(Int))")]
    [InlineData("int?", "Nullable(Int)")]
    [InlineData("string?", "Nullable(String)")]
    [InlineData("string?[]", "Array(Nullable(String))")]
    [InlineData("List<int>", "List(Int)")]
    [InlineData("Dictionary<string, int>", "Dict(String, Int)")]
    [InlineData("HashSet<int>", "HashSet(Int)")]
    [InlineData("Queue<float>", "Queue(Float)")]
    [InlineData("Dictionary<int, List<float[]>?>", "Dict(Int, Nullable(List(Array(Float))))")]
    [InlineData("Action", "Func() -> void")]
    [InlineData("Action<int, string>", "Func(Int, String) -> void")]
    [InlineData("Func<int>", "Func() -> Int")]
    [InlineData("Func<int, float, bool>", "Func(Int, Float) -> Bool")]
    [InlineData("Predicate<int>", "Func(Int) -> Bool")]
    [InlineData("Comparison<string>", "Func(String, String) -> Int")]
    public void BuiltInTypesHaveTheirOwnKinds(string type, string shape)
    {
        Assert.Equal(shape, Shape(FieldType(type)));
    }

    private const string Declared = """
        namespace Game
        {
            public class Player { }
            public struct Point { public int X; }
            public interface IThing { }
            public enum Color { Red }
            public class @float { }
        }
        public class Random { }
        """;

    [Theory]
    [InlineData("Game.Player", "Class:Game_Player")]
    [InlineData("Game.Point", "Struct:Game_Point")]
    [InlineData("Game.IThing", "Interface:Game_IThing")]
    [InlineData("Game.Color", "Enum:Game_Color")]
    [InlineData("List<Game.Player>", "List(Class:Game_Player)")]
    [InlineData("Game.Point?", "Nullable(Struct:Game_Point)")]
    // A user type whose name is spelled like a built-in type is still the user type
    [InlineData("Game.@float", "Class:Game_float")]
    [InlineData("global::Random", "Class:Random")]
    public void DeclaredTypesCarryTheNameOfTheirExport(string type, string shape)
    {
        var t = FieldType(type, Declared);
        Assert.Equal(shape, Shape(t));
    }

    [Fact]
    public void DeclaredTypeNameIsTheNameOfTheExportedEntry()
    {
        var program = IlExport.Export([Declared + "\npublic class Holder { public Game.Player P = new Game.Player(); public Game.Point Q; }"]);
        Assert.Empty(program.Diagnostics);
        var holder = program.Classes.Single(c => c.Name == "Holder");
        Assert.Contains(program.Classes, c => c.Name == holder.Fields[0].Type.Name);
        Assert.Contains(program.Structs, s => s.Name == holder.Fields[1].Type.Name);
    }

    [Fact]
    public void DictionaryKeysHoldTheDictionary()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Holder
            {
                public static int Count(Dictionary<string, int> d)
                {
                    var keys = d.Keys;
                    return keys.Count;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var body = program.Classes.Single().Methods.Single().Body!;
        var keys = body.Stats.OfType<IlLocal>().Single(l => l.Name == "keys");
        Assert.Equal("DictKeys(Dict(String, Int))", Shape(keys.Type!));
        Assert.Equal("System.Collections.Generic.Dictionary<string, int>.KeyCollection", keys.Type!.Text);
    }

    [Fact]
    public void TextIsTheDisplayName()
    {
        Assert.Equal("System.Collections.Generic.Dictionary<string, float[]>?", FieldType("Dictionary<string, float[]>?").Text);
        Assert.Equal("System.Func<int, bool>", FieldType("Predicate<int>").Text);
        Assert.Equal("Game.Player", FieldType("Game.Player", Declared).Text);
    }

    [Fact]
    public void UnclosedGenericTypeIsLookedUpByText()
    {
        var t = FieldType("Box<int>", "public class Box<T> { public T Value = default!; }");
        Assert.Equal("Generic:Box<int>", Shape(t));
        Assert.Equal("Class", FieldType("Box<int>", "public class Box<T> { public T Value = default!; }", specialize: true).Kind.ToString());
    }

    [Fact]
    public void TypesOutsideTheSubsetAreLookedUpByText()
    {
        Assert.Equal("Named:(int, float)", Shape(FieldType("(int, float)")));
    }
}
