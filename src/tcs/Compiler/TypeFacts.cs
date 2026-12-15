using System.Collections.Generic;

namespace Tcs;

// Predicates on types (TypeSym): their kind, what they hold, and the members their value is made of.
// Tuples are treated as the library's System.ValueTuple<...> (TinySystem/ValueTuple.cs), a generic mutable struct
public static class TypeFacts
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

    public static bool IsChar(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Char;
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
        return !t.Decl!.IsReadonly;
    }

    // A value that is copied where C# copies a value (il-spec §10): a value of a mutable struct or of a `T?` of one, and a KeyValuePair,
    // which is read from the slot of a Dictionary that the Dictionary can write later
    public static bool IsCopiedValue(TypeSym t)
    {
        var u = t.Kind == TypeKind.Nullable ? t.Elem : t;
        return IsMutableStruct(u) || u.Kind == TypeKind.KeyValuePair;
    }

    // Element of a List / array
    public static TypeSym? ElementOf(TypeSym? t)
    {
        if (t == null) return null;
        if (t.Kind == TypeKind.Array || t.Kind == TypeKind.List) return t.Elem;
        if (t.Args != null && t.Args.Count == 1) return t.Args[0];
        return null;
    }

    // The name String.FormatEnum and String.JoinEnum use for an enum type: the name of its entry in the module's enum metadata (IlExport).
    // null for a type that is not an enum of a supported underlying type
    public static string? EnumTypeRef(TypeSym t)
    {
        if (t.Kind != TypeKind.Enum || t.Decl == null) return null;
        var b = EnumUnderlying(t);
        if (b == null) return null;
        if (b.Kind != TypeKind.UInt && b.Kind != TypeKind.Byte && b.Kind != TypeKind.Short && b.Kind != TypeKind.Int) return null;
        return Names.Type(t.Decl);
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

    // Whether the declaration of t, or of the T of a `T?`, has a refused base (TypeDeclSym.RefusedBase): a lookup on it that misses can miss what C# finds through that base
    public static bool HasRefusedBase(TypeSym t)
    {
        var d = UnwrapNullable(t).Decl;
        return d != null && d.RefusedBase;
    }

    // Whether t, or the T of a `T?`, declares a conversion operator, which the subset refuses (its declaration still declares it)
    public static bool DeclaresConversion(TypeSym t)
    {
        var d = UnwrapNullable(t).Decl;
        return d != null && (d.Lookup("op_Implicit") != null || d.Lookup("op_Explicit") != null);
    }

    // The name of the member an indexer (`this[...]`) declares, which the subset refuses where it is written: one member of the error type for all the indexers of a type
    public const string IndexerName = "this[]";

    // Whether t declares an indexer
    public static bool DeclaresIndexer(TypeSym t) => t.Decl != null && t.Decl.Lookup(IndexerName) != null;

    // Whether a conversion from `from` to `to` that the table of conversions does not have can be one a refused declaration gives:
    // through a refused base of either type, or by a conversion operator either declares. Such a miss is an error without a report
    public static bool ConvertsThroughRefused(TypeSym from, TypeSym to) => HasRefusedBase(from) || HasRefusedBase(to) || DeclaresConversion(from) || DeclaresConversion(to);

    // Whether the type declares ToString()
    public static bool HasToStringOverride(TypeSym t)
    {
        // TinySystem.Text.Utf8Bytes overrides ToString with the text of its bytes (the runtime's Utf8.ToString)
        if (t.Kind == TypeKind.Utf8Bytes) return true;
        if (t.Decl == null) return false;
        var cands = t.Decl.Lookup("ToString");
        if (cands == null) return false;
        foreach (var c in cands)
        {
            if (c.Kind == SymKind.Method && c.ParamCount == 0 && !c.IsStatic) return true;
        }
        return false;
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
