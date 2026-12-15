using Tcs;
namespace TinyCs.Tests;

/// <summary>IL が型を構造で持つこと (Compiler/IlType.cs) を、export した field の型で確かめる。</summary>
public class IlTypeTests
{
    // One line per node kind, so that a failure shows the whole shape
    private static string Shape((IlType Type, Labels Labels) field) => Shape(field.Type, field.Labels);

    private static string Shape(IlType t, Labels labels)
    {
        string args = string.Join(", ", t.Args.Select(a => Shape(a, labels)));
        switch (t.Kind)
        {
            case IlTypeKind.Named: return "Named:" + IlType.Text(t, labels);
            case IlTypeKind.Class:
            case IlTypeKind.Struct:
            case IlTypeKind.Interface:
            case IlTypeKind.Enum:
                return t.Kind + ":" + labels.Name(t.Def!);
            case IlTypeKind.Func: return "Func(" + args + ") -> " + (t.Ret != null ? Shape(t.Ret, labels) : "void");
        }
        return t.Args.Count == 0 ? t.Kind.ToString() : t.Kind + "(" + args + ")";
    }

    private static string Text((IlType Type, Labels Labels) field) => IlType.Text(field.Type, field.Labels);

    // The type of the field `F` of class `Holder`, declared with the given type syntax, and the labels of its export
    private static (IlType Type, Labels Labels) FieldType(string type, string declarations = "")
    {
        var program = IlExport.Export(["""
            using System;
            using System.Collections.Generic;
            using TinySystem;
            using TinySystem.Text;
            #nullable enable
            """ + "\n" + declarations + "\npublic class Holder { public " + type + " F = default!; }"]);
        Assert.Empty(program.Diagnostics);
        return (program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Fields.Single(f => program.Labels.Name(f.Id) == "F").Type, program.Labels);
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
    [InlineData("ushort", "UShort")]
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
    [InlineData("Game.Player", "Class:Game.Player")]
    [InlineData("Game.Point", "Struct:Game.Point")]
    [InlineData("Game.IThing", "Interface:Game.IThing")]
    [InlineData("Game.Color", "Enum:Game.Color")]
    [InlineData("List<Game.Player>", "List(Class:Game.Player)")]
    [InlineData("Game.Point?", "Nullable(Struct:Game.Point)")]
    // A user type whose name is spelled like a built-in type is still the user type
    [InlineData("Game.@float", "Class:Game.@float")]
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
        var holder = program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder");
        Assert.Contains(program.Classes, c => c.Id == holder.Fields[0].Type.Def);
        Assert.Contains(program.Structs, s => s.Id == holder.Fields[1].Type.Def);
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
        Assert.Equal("DictKeys(Dict(String, Int))", Shape(keys.Type!, program.Labels));
        Assert.Equal("System.Collections.Generic.Dictionary<string, int>.KeyCollection", IlType.Text(keys.Type!, program.Labels));
    }

    [Fact]
    public void TextIsTheDisplayName()
    {
        Assert.Equal("System.Collections.Generic.Dictionary<string, float[]>?", Text(FieldType("Dictionary<string, float[]>?")));
        Assert.Equal("System.Func<int, bool>", Text(FieldType("Predicate<int>")));
        Assert.Equal("Game.Player", Text(FieldType("Game.Player", Declared)));
    }

    // A generic type is in the IL only as its closed instances
    [Fact]
    public void GenericTypeIsItsClosedInstance()
    {
        var (t, labels) = FieldType("Box<int>", "public class Box<T> { public T Value = default!; }");
        Assert.Equal("Class", t.Kind.ToString());
        Assert.Equal("Box<int>", labels.Name(t.Def!));
    }

    [Fact]
    public void TupleIsTheClosedValueTupleStruct()
    {
        Assert.Equal("Struct:System.ValueTuple<int,float>", Shape(FieldType("(int, float)")));
    }
}
