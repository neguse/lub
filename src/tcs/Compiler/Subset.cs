using System.Collections.Generic;

namespace Tcs;

// What the subset leaves out of C#, as facts about types and symbols. The binder asks these where it binds a construct and reports what is left out.
public static class Subset
{
    public static bool IsUInt(TypeSym? t) => t != null && IlTypes.UnwrapNullable(t).Kind == TypeKind.UInt;

    public static bool IsByte(TypeSym? t) => t != null && IlTypes.UnwrapNullable(t).Kind == TypeKind.Byte;

    // double is the type of a value that Math of System returns, and of nothing that holds a value: a variable, an element and a type argument are not double
    public static bool HoldsDouble(TypeSym? t)
    {
        if (t == null) return false;
        if (t.Kind == TypeKind.Double) return true;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (HoldsDouble(a)) return true;
            }
        }
        return HoldsDouble(t.Ret);
    }

    // A value that is put into an object or an interface as a struct: no backend boxes one
    public static bool IsBoxedStruct(TypeSym t)
    {
        var u = IlTypes.UnwrapNullable(t);
        return (u.Kind == TypeKind.Struct && u.Decl != null) || u.Kind == TypeKind.Utf8Bytes || u.Kind == TypeKind.Tuple;
    }

    public static bool IsReferenceTarget(TypeSym t)
    {
        return t.Kind == TypeKind.Object || t.Kind == TypeKind.Interface;
    }

    // Types whose default value is nil (reference types, Nullable, type arguments)
    public static bool CanDefaultToNil(TypeSym? t)
    {
        if (t == null || t.IsError) return false;
        return !t.IsValueType || t.IsNullable || t.Kind == TypeKind.TypeParam;
    }

    // C#'s implicit numeric conversions (the value range widens)
    public static bool IsWideningNumeric(TypeKind from, TypeKind to)
    {
        bool fromIntegral = from == TypeKind.Int || from == TypeKind.UInt || from == TypeKind.Short || from == TypeKind.Byte || from == TypeKind.Char || from == TypeKind.Long;
        if (fromIntegral && (to == TypeKind.Float || to == TypeKind.Double)) return true;
        if (from == TypeKind.Float && to == TypeKind.Double) return true;
        switch (from)
        {
            case TypeKind.Byte: return to == TypeKind.Int || to == TypeKind.UInt || to == TypeKind.Short || to == TypeKind.Long;
            case TypeKind.Char: return to == TypeKind.Int || to == TypeKind.UInt || to == TypeKind.Long;
            case TypeKind.Short: return to == TypeKind.Int || to == TypeKind.Long;
            case TypeKind.Int: return to == TypeKind.Long;
            case TypeKind.UInt: return to == TypeKind.Long;
        }
        return false;
    }

    // An explicit numeric conversion that a checked context checks and the backends do not: every one but float / double → int (which faults out of range, as a division does)
    public static bool IsCheckedConversion(TypeSym? src, TypeSym? target)
    {
        if (target == null || src == null) return false;
        if (!(src.IsNumeric || src.Kind == TypeKind.Enum) || !(target.IsNumeric || target.Kind == TypeKind.Enum)) return false;
        // A cast that is an implicit (widening) conversion does not overflow
        if (TypeSym.Same(src, target) || IsWideningNumeric(src.Kind, target.Kind)) return false;
        return !((src.Kind == TypeKind.Float || src.Kind == TypeKind.Double) && target.Kind == TypeKind.Int);
    }

    // Implicit reference conversions (same type, base class, implemented interface)
    public static bool ImplicitReference(TypeSym from, TypeSym to)
    {
        if (TypeSym.Same(from, to)) return true;
        TypeDeclSym? cur = from.Decl;
        while (cur != null)
        {
            if (cur == to.Decl) return true;
            foreach (var i in cur.Interfaces)
            {
                if (i.Decl == to.Decl) return true;
            }
            cur = cur.BaseClass;
        }
        return false;
    }

    // A struct passed for a type argument with an interface constraint
    public static bool IsStructForInterface(TypeSym arg, List<TypeSym> constraints)
    {
        if (!(arg.Kind == TypeKind.Struct && arg.Decl != null) && arg.Kind != TypeKind.Tuple) return false;
        foreach (var c in constraints)
        {
            if (c.Kind == TypeKind.Interface) return true;
        }
        return false;
    }

    // Types that contain Utf8Bytes as a value (.NET equality compares the byte[] inside Utf8Bytes by reference)
    public static bool ContainsUtf8Bytes(TypeSym t)
    {
        var u = IlTypes.UnwrapNullable(t);
        if (u.Kind == TypeKind.Utf8Bytes) return true;
        if (u.Kind == TypeKind.Tuple)
        {
            foreach (var a in u.Args!)
            {
                if (ContainsUtf8Bytes(a)) return true;
            }
            return false;
        }
        if (u.Kind == TypeKind.Struct && u.Decl != null) return HasUtf8BytesField(u);
        return false;
    }

    public static bool HasUtf8BytesField(TypeSym t)
    {
        foreach (var m in IlTypes.ValueMembers(t))
        {
            if (ContainsUtf8Bytes(m.Type)) return true;
        }
        return false;
    }

    // Keys compared by value (struct, tuple, record, etc.): a Dictionary or a HashSet of them is left out
    public static bool HasValueEquality(TypeSym t)
    {
        var u = IlTypes.UnwrapNullable(t);
        switch (u.Kind)
        {
            case TypeKind.Struct:
            case TypeKind.Tuple:
            case TypeKind.KeyValuePair:
            case TypeKind.Rune:
            case TypeKind.Utf8Bytes:
                return true;
            case TypeKind.Class:
                return u.Decl != null && u.Decl.DeclKind == DeclKinds.RecordClass;
        }
        return false;
    }

    // The public methods named as m on a host (--ref) type and its bases. Overloads of host types do not get types appended to their names, so they cannot be told apart
    public static int HostOverloadCount(Symbol m)
    {
        int count = 0;
        TypeDeclSym? t = m.Owner;
        while (t != null)
        {
            foreach (var x in t.Members)
            {
                if (x.Kind == SymKind.Method && x.Name == m.Name && !(x.Decl != null && x.Decl.Has(Mods.Private))) count++;
            }
            t = t.BaseClass;
        }
        return count;
    }

    // Overloads get a separate key by appending the parameter types to the name. A declaration whose resulting name has the same spelling as another member of the same type is left out
    public static bool IsCollidingOverload(TypeDeclSym t, Symbol m)
    {
        var name = IlNames.MethodName(m);
        foreach (var other in t.Members)
        {
            if (other == m) continue;
            var otherName = other.Kind == SymKind.Method && other.Decl != null && other.Decl.Kind == NodeKind.Method ? IlNames.MethodName(other) : other.Name;
            if (otherName == name) return true;
        }
        return false;
    }

    // Whether impl has the parameters of the member iface of the interface type ifaceType
    public static bool SameParams(Symbol impl, Symbol iface, TypeSym ifaceType)
    {
        if (impl.ParamCount != iface.ParamCount) return false;
        for (int i = 0; i < impl.ParamCount; i++)
        {
            if (!TypeSym.Same(impl.Params![i].Type, iface.Params![i].Type.Subst(ifaceType.Args, null))) return false;
        }
        return true;
    }

    public static string ParamList(Symbol m, TypeSym iface)
    {
        var parts = new List<string>();
        if (m.Params != null)
        {
            foreach (var p in m.Params) parts.Add(p.Type.Subst(iface.Args, null).Display());
        }
        return string.Join(", ", parts);
    }
}
