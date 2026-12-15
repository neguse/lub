using System.Collections.Generic;

namespace Tcs;

public enum IlTypeKind
{
    // A type no backend has: what is outside the subset (double; Def names it), or a declaration whose symbol is missing (the program has diagnostics; no Def)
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
    Short,
    UShort,
    SByte,
    Utf8Bytes,
    Random,
    // A type the program declares (Def is its identity: of a closed instance of a generic type, the identity of the instance)
    Class,
    Struct,
    Interface,
    // An interface of a --ref module: the host declares it, and the export has no entry for it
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

/// <summary>
/// IL の型の形。backend はどちらも kind と identity を自分の型に写す。宣言した型は identity (Def) で名指し、名前を持たない。
/// 表示の text は型の外の関数 (Text) が、identity の label から作る。
/// </summary>
public sealed class IlType
{
    public IlTypeKind Kind;
    // Class, Struct, Interface, HostInterface, Enum: the identity of the declaration (of a closed type, of the instance). Named: the type outside the subset
    public EntityId? Def;
    public List<IlType> Args = new List<IlType>();
    public IlType? Ret;

    public IlType(IlTypeKind kind)
    {
        Kind = kind;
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
        || Kind == IlTypeKind.Short || Kind == IlTypeKind.UShort || Kind == IlTypeKind.SByte || Kind == IlTypeKind.Enum;

    public static readonly IlType Void = new IlType(IlTypeKind.Void);
    public static readonly IlType Int = new IlType(IlTypeKind.Int);
    public static readonly IlType Float = new IlType(IlTypeKind.Float);
    public static readonly IlType Bool = new IlType(IlTypeKind.Bool);
    public static readonly IlType String = new IlType(IlTypeKind.String);
    public static readonly IlType Object = new IlType(IlTypeKind.Object);
    public static readonly IlType Random = new IlType(IlTypeKind.Random);
    // The type of a declaration whose symbol is missing (the program has diagnostics)
    public static readonly IlType Unknown = new IlType(IlTypeKind.Named);

    /// <summary>program が宣言した型 (Class、Struct、Interface、HostInterface、Enum) と subset の外の型 (Named) を identity で。</summary>
    public static IlType Declared(IlTypeKind kind, EntityId def)
    {
        var t = new IlType(kind);
        t.Def = def;
        return t;
    }

    /// <summary>参照型 plain に `?` を付けた型。</summary>
    public static IlType Annotated(IlType plain)
    {
        var t = Of1(IlTypeKind.Nullable, plain);
        t.IsAnnotation = true;
        return t;
    }

    public static IlType Of1(IlTypeKind kind, IlType arg)
    {
        var t = new IlType(kind);
        t.Args.Add(arg);
        return t;
    }

    /// <summary>parameters を受け、ret を返す (void なら null) 関数の型。</summary>
    public static IlType Function(List<IlType> parameters, IlType? ret)
    {
        var t = new IlType(IlTypeKind.Func);
        foreach (var p in parameters) t.Args.Add(p);
        t.Ret = ret;
        return t;
    }

    /// <summary>a と b が同じ型か: kind、identity、annotation、型の引数と戻り値の型が同じ。</summary>
    public static bool Same(IlType? a, IlType? b)
    {
        if (a == b) return true;
        if (a == null || b == null) return false;
        if (a.Kind != b.Kind || a.Def != b.Def || a.IsAnnotation != b.IsAnnotation || a.Args.Count != b.Args.Count) return false;
        for (int i = 0; i < a.Args.Count; i++)
        {
            if (!Same(a.Args[i], b.Args[i])) return false;
        }
        if (a.Ret == null || b.Ret == null) return a.Ret == b.Ret;
        return Same(a.Ret, b.Ret);
    }

    /// <summary>
    /// 型の C# の表示 (Roslyn の ToDisplayString の形: 組み込みの generic な型は namespace を付け、型の引数は `, ` で区切る)。identity で名指す型は labels の表示で書く。
    /// 診断、IL の text、hot reload が型を比べる text である。
    /// </summary>
    public static string Text(IlType t, Labels labels)
    {
        switch (t.Kind)
        {
            case IlTypeKind.Void: return "void";
            case IlTypeKind.Int: return "int";
            case IlTypeKind.Float: return "float";
            case IlTypeKind.Bool: return "bool";
            case IlTypeKind.String: return "string";
            case IlTypeKind.Object: return "object";
            case IlTypeKind.Char: return "char";
            case IlTypeKind.Byte: return "byte";
            case IlTypeKind.UInt: return "uint";
            case IlTypeKind.Short: return "short";
            case IlTypeKind.UShort: return "ushort";
            case IlTypeKind.SByte: return "sbyte";
            case IlTypeKind.Utf8Bytes: return "TinySystem.Text.Utf8Bytes";
            case IlTypeKind.Random: return "TinySystem.Random";
            case IlTypeKind.Named: return t.Def != null ? labels.Shown(t.Def) : "?";
            case IlTypeKind.Class:
            case IlTypeKind.Struct:
            case IlTypeKind.Interface:
            case IlTypeKind.HostInterface:
            case IlTypeKind.Enum:
                return labels.Shown(t.Def!);
            case IlTypeKind.Array: return Text(t.Elem, labels) + "[]";
            case IlTypeKind.Nullable: return Text(t.Elem, labels) + "?";
            case IlTypeKind.List: return "System.Collections.Generic.List<" + Text(t.Elem, labels) + ">";
            case IlTypeKind.HashSet: return "System.Collections.Generic.HashSet<" + Text(t.Elem, labels) + ">";
            case IlTypeKind.Queue: return "System.Collections.Generic.Queue<" + Text(t.Elem, labels) + ">";
            case IlTypeKind.Dict: return "System.Collections.Generic.Dictionary<" + Text(t.Args[0], labels) + ", " + Text(t.Args[1], labels) + ">";
            case IlTypeKind.KeyValuePair: return "System.Collections.Generic.KeyValuePair<" + Text(t.Args[0], labels) + ", " + Text(t.Args[1], labels) + ">";
            case IlTypeKind.DictKeys: return Text(t.Elem, labels) + ".KeyCollection";
            case IlTypeKind.DictValues: return Text(t.Elem, labels) + ".ValueCollection";
        }
        var parts = new List<string>();
        foreach (var a in t.Args) parts.Add(Text(a, labels));
        if (t.Ret == null) return parts.Count == 0 ? "System.Action" : "System.Action<" + string.Join(", ", parts) + ">";
        parts.Add(Text(t.Ret, labels));
        return "System.Func<" + string.Join(", ", parts) + ">";
    }

}
