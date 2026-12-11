using System.Collections.Generic;

namespace Tcs;

// Type predicates (on TypeSym), and what a declaration is in IL.
// Tuples are treated as the library's System.ValueTuple<...> (TinySystem/ValueTuple.cs), a generic mutable struct
public static class IlTypes
{
    public static TypeSym UnwrapNullable(TypeSym t)
    {
        return t.Kind == TypeKind.Nullable ? t.Elem : t;
    }

    public static bool IsNullableValueType(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Nullable;
    }

    public static bool IsFloating(TypeSym? t)
    {
        if (t == null) return false;
        var u = UnwrapNullable(t);
        return u.Kind == TypeKind.Float || u.Kind == TypeKind.Double;
    }

    public static bool IsIntegral(TypeSym? t)
    {
        if (t == null) return false;
        var u = UnwrapNullable(t);
        switch (u.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Long:
            case TypeKind.Short:
            case TypeKind.Byte:
            case TypeKind.UInt:
                return true;
        }
        return false;
    }

    // The number of bits of an integer type. byte and sbyte are 8, short and ushort are 16, and the others are 32 (the value is held as i32)
    public static int IntegerBits(TypeSym t)
    {
        if (t.Kind == TypeKind.Byte) return 8;
        if (t.Kind == TypeKind.Short) return t.Name == "sbyte" ? 8 : 16;
        return 32;
    }

    // Unsigned integer types (byte, ushort, uint)
    public static bool IsUnsignedInteger(TypeSym t)
    {
        return t.Kind == TypeKind.Byte || t.Kind == TypeKind.UInt || (t.Kind == TypeKind.Short && t.Name == "ushort");
    }

    // v wrapped into the range of the integer type t (C#'s unchecked conversion). Unsigned keeps the low bits, signed sign-extends. A 32 bit type is unchanged
    public static int WrapInteger(TypeSym t, int v)
    {
        int bits = IntegerBits(t);
        if (bits == 32) return v;
        if (IsUnsignedInteger(t)) return v & ((1 << bits) - 1);
        int shift = 32 - bits;
        return (v << shift) >> shift;
    }

    // The underlying type of an enum (and T? of an enum). null when it is not an enum
    public static TypeSym? EnumUnderlying(TypeSym? t)
    {
        if (t == null) return null;
        var u = UnwrapNullable(t);
        if (u.Kind != TypeKind.Enum || u.Decl == null) return null;
        return u.Decl.EnumBase != null ? u.Decl.EnumBase : TypeSym.IntType;
    }

    // An enum whose underlying type is uint (and T? of that enum). The value is held as 32 bit two's complement and ordered as unsigned
    public static bool IsUIntEnum(TypeSym? t)
    {
        var b = EnumUnderlying(t);
        return b != null && b.Kind == TypeKind.UInt;
    }

    // Integral source type (including char)
    public static bool IsIntegralSource(TypeSym? t)
    {
        if (t == null) return false;
        return IsIntegral(t) || t.Kind == TypeKind.Char;
    }

    public static bool IsChar(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Char;
    }

    public static bool IsBool(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Bool;
    }

    public static bool IsString(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.String;
    }

    public static bool IsList(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.List;
    }

    public static bool IsDict(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Dict;
    }

    // Dictionary's Keys / Values (the runtime returns an array)
    public static bool IsDictCollection(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.KeyCollection || t.Kind == TypeKind.ValueCollection);
    }

    public static bool IsQueue(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Queue;
    }

    public static bool IsHashSet(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.HashSet;
    }

    public static bool IsArray(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Array;
    }

    public static bool IsRune(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Rune;
    }

    public static bool IsUtf8Bytes(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Utf8Bytes;
    }

    public static bool IsTuple(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Tuple;
    }

    // Whether it is a value type (same as Roslyn's ITypeSymbol.IsValueType). Type arguments are not value types
    public static bool IsValueType(TypeSym t)
    {
        return t.IsValueType;
    }

    // A struct declared in the source (tuples are the library's ValueTuple)
    public static bool IsUserStruct(TypeSym? t)
    {
        if (t == null) return false;
        if (t.Kind == TypeKind.Tuple) return true;
        return t.Kind == TypeKind.Struct && t.Decl != null;
    }

    // A mutable struct (not readonly)
    public static bool IsMutableStruct(TypeSym? t)
    {
        if (!IsUserStruct(t)) return false;
        if (t!.Kind == TypeKind.Tuple) return true;
        return !t.Decl!.Decl.Has(Mods.Readonly);
    }

    // Element of a List / array
    public static TypeSym? ElementOf(TypeSym? t)
    {
        if (t == null) return null;
        if (t.Kind == TypeKind.Array || t.Kind == TypeKind.List) return t.Elem;
        if (t.Args != null && t.Args.Count == 1) return t.Args[0];
        return null;
    }

    // An array whose element default is null (the elements of `new T[n]` may be null; TCS1003)
    public static bool HasNilableElements(TypeSym? t)
    {
        if (t == null || t.Kind != TypeKind.Array) return false;
        var e = t.Elem;
        return !e.IsValueType || e.Kind == TypeKind.TypeParam || e.Kind == TypeKind.Nullable;
    }

    // Names spelled like a C# keyword are displayed with @ (`@event.C`)
    private static string EscapedName(string fullName)
    {
        var parts = fullName.Split('.');
        for (int i = 0; i < parts.Length; i++)
        {
            if (Lexer.IsKeyword(parts[i])) parts[i] = "@" + parts[i];
        }
        return string.Join(".", parts);
    }

    // The name of the entry of a declared type in the export, which is the name an IL type of it carries.
    // A --ref class or struct is under its full name (namespace and outer types joined with _), and a --ref enum under its display name
    public static string EntryName(TypeDeclSym d)
    {
        if (!d.IsRef) return d.IlName;
        if (d.IsEnum) return Display(d.SelfType());
        return d.FullName.Replace(".", "_");
    }

    // The type as IL holds it
    public static IlType Type(TypeSym t)
    {
        if (t.Il != null) return t.Il;
        var plain = PlainType(t);
        // `string?`: the annotation of a reference type
        t.Il = t.Annotated ? IlType.Annotated(plain) : plain;
        return t.Il;
    }

    // The type of the value of an expression. A double is computed as f32 and a Rune is its code point (il-spec §3), so they are float and int here
    public static IlType ValueType(TypeSym t)
    {
        if (t.Kind == TypeKind.Double) return IlType.Float;
        if (t.Kind == TypeKind.Rune) return IlType.Int;
        return Type(t);
    }

    private static IlType PlainType(TypeSym t)
    {
        string text = DisplayPlain(t);
        switch (t.Kind)
        {
            case TypeKind.Void: return new IlType(IlTypeKind.Void, text);
            case TypeKind.Int: return new IlType(IlTypeKind.Int, text);
            case TypeKind.Float: return new IlType(IlTypeKind.Float, text);
            case TypeKind.Bool: return new IlType(IlTypeKind.Bool, text);
            case TypeKind.String: return new IlType(IlTypeKind.String, text);
            case TypeKind.Object: return new IlType(IlTypeKind.Object, text);
            case TypeKind.Char: return new IlType(IlTypeKind.Char, text);
            case TypeKind.Byte: return new IlType(IlTypeKind.Byte, text);
            case TypeKind.UInt: return new IlType(IlTypeKind.UInt, text);
            case TypeKind.Short: return new IlType(IlTypeKind.Short, text);
            case TypeKind.Utf8Bytes: return new IlType(IlTypeKind.Utf8Bytes, text);
            case TypeKind.Random: return new IlType(IlTypeKind.Random, text);
            case TypeKind.Nullable: return IlType.Of1(IlTypeKind.Nullable, text, Type(t.Elem));
            case TypeKind.Array: return IlType.Of1(IlTypeKind.Array, text, Type(t.Elem));
            case TypeKind.List: return IlType.Of1(IlTypeKind.List, text, Type(t.Elem));
            case TypeKind.HashSet: return IlType.Of1(IlTypeKind.HashSet, text, Type(t.Elem));
            case TypeKind.Queue: return IlType.Of1(IlTypeKind.Queue, text, Type(t.Elem));
            case TypeKind.Dict:
            case TypeKind.KeyValuePair:
                {
                    var r = new IlType(t.Kind == TypeKind.Dict ? IlTypeKind.Dict : IlTypeKind.KeyValuePair, text);
                    r.Args.Add(Type(t.Arg(0)));
                    r.Args.Add(Type(t.Arg(1)));
                    return r;
                }
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                {
                    var dict = new IlType(IlTypeKind.Dict, "System.Collections.Generic.Dictionary<" + Display(t.Arg(0)) + ", " + Display(t.Arg(1)) + ">");
                    dict.Args.Add(Type(t.Arg(0)));
                    dict.Args.Add(Type(t.Arg(1)));
                    return IlType.Of1(t.Kind == TypeKind.KeyCollection ? IlTypeKind.DictKeys : IlTypeKind.DictValues, text, dict);
                }
            case TypeKind.Delegate:
                {
                    var r = new IlType(IlTypeKind.Func, text);
                    foreach (var a in t.Args!) r.Args.Add(Type(a));
                    if (t.Ret!.Kind != TypeKind.Void) r.Ret = Type(t.Ret);
                    return r;
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                {
                    var d = t.Decl;
                    if (d == null) break;
                    if (d.IsRef && t.Kind == TypeKind.Interface)
                    {
                        var host = new IlType(IlTypeKind.HostInterface, text);
                        host.Name = text;
                        return host;
                    }
                    // A generic type that is not closed (IL that is not specialized)
                    if ((t.Args != null && t.Args.Count > 0) || d.TypeParams.Count > 0)
                    {
                        var g = new IlType(IlTypeKind.Generic, text);
                        if (t.Args != null)
                        {
                            foreach (var a in t.Args) g.Args.Add(Type(a));
                        }
                        return g;
                    }
                    var kind = t.Kind == TypeKind.Class ? IlTypeKind.Class : t.Kind == TypeKind.Struct ? IlTypeKind.Struct : t.Kind == TypeKind.Interface ? IlTypeKind.Interface : IlTypeKind.Enum;
                    var r = new IlType(kind, text);
                    r.Name = EntryName(d);
                    return r;
                }
        }
        return new IlType(IlTypeKind.Named, text);
    }

    // Roslyn's ToDisplayString (the type notation for the C backend)
    public static string Display(TypeSym t)
    {
        if (t.Annotated) return DisplayPlain(t) + "?";
        return DisplayPlain(t);
    }

    private static string DisplayPlain(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Nullable: return Display(t.Elem) + "?";
            case TypeKind.Array: return Display(t.Elem) + "[]";
            case TypeKind.List: return "System.Collections.Generic.List<" + Display(t.Elem) + ">";
            case TypeKind.Dict: return "System.Collections.Generic.Dictionary<" + Display(t.Arg(0)) + ", " + Display(t.Arg(1)) + ">";
            case TypeKind.HashSet: return "System.Collections.Generic.HashSet<" + Display(t.Elem) + ">";
            case TypeKind.Queue: return "System.Collections.Generic.Queue<" + Display(t.Elem) + ">";
            case TypeKind.KeyValuePair: return "System.Collections.Generic.KeyValuePair<" + Display(t.Arg(0)) + ", " + Display(t.Arg(1)) + ">";
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                return "System.Collections.Generic.Dictionary<" + Display(t.Arg(0)) + ", " + Display(t.Arg(1)) + ">." + t.Name;
            case TypeKind.Tuple:
                {
                    // If elements have names, write them after the type (`(int x, int y)`)
                    var parts = new List<string>();
                    for (int i = 0; i < t.Args!.Count; i++)
                    {
                        string name = t.Names != null && i < t.Names.Count ? t.Names[i] : "";
                        parts.Add(name != "" ? Display(t.Args[i]) + " " + name : Display(t.Args[i]));
                    }
                    return "(" + string.Join(", ", parts) + ")";
                }
            case TypeKind.Delegate:
                {
                    var parts = new List<string>();
                    foreach (var a in t.Args!) parts.Add(Display(a));
                    if (t.Ret!.Kind == TypeKind.Void)
                    {
                        if (parts.Count == 0) return "System.Action";
                        return "System.Action<" + string.Join(", ", parts) + ">";
                    }
                    parts.Add(Display(t.Ret));
                    return "System.Func<" + string.Join(", ", parts) + ">";
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                // The library's System.ValueTupleN is displayed in tuple syntax (`(T1, T2)`)
                if (t.Decl != null && t.Decl.Decl.File.IsLibrary && t.Decl.FullName.StartsWith("System.ValueTuple"))
                {
                    var parts = new List<string>();
                    if (t.Args != null && t.Args.Count > 0)
                    {
                        foreach (var a in t.Args) parts.Add(Display(a));
                    }
                    else
                    {
                        foreach (var p in t.Decl.TypeParams) parts.Add(p);
                    }
                    return "(" + string.Join(", ", parts) + ")";
                }
                if (t.Decl != null)
                {
                    var name = EscapedName(t.Decl.FullName);
                    if (t.Args != null && t.Args.Count > 0)
                    {
                        var parts = new List<string>();
                        foreach (var a in t.Args) parts.Add(Display(a));
                        return name + "<" + string.Join(", ", parts) + ">";
                    }
                    if (t.Decl.TypeParams.Count > 0) return name + "<" + string.Join(", ", t.Decl.TypeParams) + ">";
                    return name;
                }
                break;
            case TypeKind.Utf8Bytes: return "TinySystem.Text.Utf8Bytes";
            case TypeKind.Rune: return "System.Text.Rune";
            case TypeKind.Random: return "TinySystem.Random";
        }
        return t.Name;
    }

    // The members that make up the value (fields and auto-implemented properties, including positional properties).
    // A positional parameter that inherits a member of the same name from the base record does not become a property
    public static List<ValueMember> ValueMembers(TypeSym? t)
    {
        var r = new List<ValueMember>();
        if (t == null) return r;
        if (t.Kind == TypeKind.Tuple)
        {
            for (int i = 0; i < t.Args!.Count; i++) r.Add(new ValueMember("Item" + (i + 1), t.Args[i]));
            return r;
        }
        if (t.Decl == null) return r;
        bool generic = t.Args != null && t.Args.Count > 0;
        foreach (var m in t.Decl.Members)
        {
            if (m.IsStatic || m.IsConst) continue;
            if (m.Kind == SymKind.Field || (m.Kind == SymKind.Property && m.IsAuto))
            {
                if (m.Kind == SymKind.Property && t.Decl.BaseClass != null && t.Decl.BaseClass.Lookup(m.Name) != null) continue;
                r.Add(new ValueMember(m.Name, generic ? m.Type.Subst(t.Args, null) : m.Type));
            }
        }
        return r;
    }

    // Same order as Roslyn's AllInterfaces (starting from the base type, collect base interfaces in post-order in reverse declaration order, then reverse at the end)
    public static List<TypeSym> AllInterfaces(TypeDeclSym t)
    {
        var result = new List<TypeSym>();
        var visited = new List<TypeDeclSym>();
        TypeDeclSym? cur = t;
        while (cur != null)
        {
            for (int i = cur.Interfaces.Count - 1; i >= 0; i--) AddAllInterfaces(cur.Interfaces[i], visited, result);
            cur = cur.BaseClass;
        }
        var reversed = new List<TypeSym>();
        for (int i = result.Count - 1; i >= 0; i--) reversed.Add(result[i]);
        return reversed;
    }

    private static void AddAllInterfaces(TypeSym iface, List<TypeDeclSym> visited, List<TypeSym> result)
    {
        if (iface.Decl == null || visited.Contains(iface.Decl)) return;
        visited.Add(iface.Decl);
        var bases = iface.Decl.Interfaces;
        for (int i = bases.Count - 1; i >= 0; i--) AddAllInterfaces(bases[i], visited, result);
        result.Add(iface);
    }

    // Types that receive type-argument defaults (generic classes / structs in the source)
    public static bool PassesTypeArgDefaults(TypeDeclSym? t)
    {
        if (t == null || t.TypeParams.Count == 0) return false;
        return t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.Struct || t.DeclKind == DeclKinds.RecordClass || t.DeclKind == DeclKinds.RecordStruct;
    }

    // Whether the type declares ToString()
    public static bool HasToStringOverride(TypeSym t)
    {
        if (t.Decl == null) return false;
        var cands = t.Decl.Lookup("ToString");
        if (cands == null) return false;
        foreach (var c in cands)
        {
            if (c.Kind == SymKind.Method && c.ParamCount == 0 && !c.IsStatic) return true;
        }
        return false;
    }


    // Auto-implemented property (none of the accessors has a body)
    private static bool IsAutoProperty(Node prop)
    {
        if (prop.B == null && prop.C == null) return false;
        if (prop.B != null && (prop.B.A != null || prop.B.B != null)) return false;
        if (prop.C != null && (prop.C.A != null || prop.C.B != null)) return false;
        // An expression-bodied property (`int P => e;`) is a get with the expression in B
        return true;
    }

    // Whether there is an accessor with a body / expression body (false for auto-implemented and built-in properties)
    public static bool IsCustomProperty(Symbol p)
    {
        if (p.Kind != SymKind.Property) return false;
        if (p.Owner != null && p.Owner.IsInterface) return true;
        var d = p.Decl;
        if (d == null || d.Kind != NodeKind.Property) return false;
        return !IsAutoProperty(d);
    }
}

// A member that makes up a struct value (name and type)
public sealed class ValueMember
{
    public string Name;
    public TypeSym Type;

    public ValueMember(string name, TypeSym type)
    {
        Name = name;
        Type = type;
    }
}
