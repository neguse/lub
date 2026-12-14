using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public enum IlTypeKind
{
    // A type no backend has: what is outside the subset (double). Text names it
    Named,
    Void,
    Int,
    Float,
    Bool,
    String,
    Object,
    Char,
    Byte,
    UInt,
    // short, ushort and sbyte (Text tells which)
    Short,
    Utf8Bytes,
    Random,
    // A type the program declares. Name is the name of its entry in the export
    Class,
    Struct,
    Interface,
    // An interface of a --ref module: the host declares it, and the export has no entry for it. Name is its name in the host
    HostInterface,
    Enum,
    Array,
    // `T?`. On a reference type it is only an annotation
    Nullable,
    List,
    Dict,
    HashSet,
    Queue,
    KeyValuePair,
    // Dictionary<K, V>.KeyCollection and .ValueCollection. Args[0] is the Dictionary
    DictKeys,
    DictValues,
    // A delegate. Args are the parameters, and Ret is null when it returns nothing
    Func,
}

// The shape of an IL type. Both backends map the kind and the name to their own types, and neither reads the display name
public sealed class IlType
{
    public IlTypeKind Kind;
    // The display name. The layout hash, the fingerprint of a lambda body, and messages use it
    public string Text;
    // Class, Struct, Interface, Enum: the name of the declaration in the export
    public string Name = "";
    public List<IlType> Args = new List<IlType>();
    public IlType? Ret;

    public IlType(IlTypeKind kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    public IlType Elem => Args[0];

    // Kind Nullable is two things. `T?` of a reference type is only an annotation: the same type as `T`.
    // `T?` of a value type is a value with a has-value flag
    public bool IsAnnotation;

    public bool IsNullableValue => Kind == IlTypeKind.Nullable && !IsAnnotation;

    // A collection whose object carries its type arguments at run time, so that a cast and a type test check them (an array does not take those: Conversions.Cast)
    public bool IsTypedCollection => Kind == IlTypeKind.List || Kind == IlTypeKind.Dict || Kind == IlTypeKind.HashSet || Kind == IlTypeKind.Queue;

    // The integer types: they all run as one integer in both backends (an enum is its value)
    public bool IsInteger => Kind == IlTypeKind.Int || Kind == IlTypeKind.Char || Kind == IlTypeKind.Byte || Kind == IlTypeKind.UInt
        || Kind == IlTypeKind.Short || Kind == IlTypeKind.Enum;

    public static readonly IlType Void = new IlType(IlTypeKind.Void, "void");
    public static readonly IlType Int = new IlType(IlTypeKind.Int, "int");
    public static readonly IlType Float = new IlType(IlTypeKind.Float, "float");
    public static readonly IlType Bool = new IlType(IlTypeKind.Bool, "bool");
    public static readonly IlType String = new IlType(IlTypeKind.String, "string");
    public static readonly IlType Random = new IlType(IlTypeKind.Random, "TinySystem.Random");
    // The type of a declaration whose symbol is missing (the program has diagnostics)
    public static readonly IlType Unknown = new IlType(IlTypeKind.Named, "?");

    // A type no backend has, by the name it is shown with
    public static IlType Named(string name)
    {
        return new IlType(IlTypeKind.Named, name);
    }

    // A type the program declares (Class, Struct, Interface, Enum), by the name of its entry in the export
    public static IlType Declared(IlTypeKind kind, string name)
    {
        var t = new IlType(kind, name);
        t.Name = name;
        return t;
    }

    /// <summary>参照型 plain に `?` を付けた型。</summary>
    public static IlType Annotated(IlType plain)
    {
        var t = Of1(IlTypeKind.Nullable, plain.Text + "?", plain);
        t.IsAnnotation = true;
        return t;
    }

    public static IlType Of1(IlTypeKind kind, string text, IlType arg)
    {
        var t = new IlType(kind, text);
        t.Args.Add(arg);
        return t;
    }
}
