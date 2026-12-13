using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Rules for IL names (names of user-type methods, constructors, operators, and parameters). Host type names are in HostNames in Declarer.cs.
// The references IL nodes hold to entities (IlRef) are made here, once for each entity, with the text these rules give
public static class IlNames
{
    // The name of the export entry of the type a member is a member of ("" for a member of a built-in type)
    private static string OwnerName(Symbol member)
    {
        return member.Owner != null ? member.Owner.IlName : "";
    }

    // The name of a member that is not a method: a member of a --ref type has the name the host gives it
    private static string MemberName(Symbol member)
    {
        return member.Owner != null && member.Owner.IsRef ? member.IlName : member.Name;
    }

    /// <summary>field、auto property (その field)、組み込みの型の値の member への参照。</summary>
    public static IlRef Field(Symbol field)
    {
        if (field.Ref == null) field.Ref = new IlRef(IlRefKind.Field, field.Owner, field, OwnerName(field), MemberName(field));
        return field.Ref;
    }

    /// <summary>method への参照。program が宣言した operator は operator の名前を持つ。</summary>
    public static IlRef Method(Symbol method)
    {
        if (method.Ref == null)
        {
            string? name = method.Operator != "" ? OperatorName(method) : null;
            if (name == null) name = method.Owner != null && method.Owner.IsRef ? method.IlName : MethodName(method);
            method.Ref = new IlRef(IlRefKind.Method, method.Owner, method, OwnerName(method), name);
        }
        return method.Ref;
    }

    /// <summary>組み込みの型の method への参照で、IL が決めた名前を持つもの (Random の Next、NextFloat、Range)。</summary>
    public static IlRef Builtin(Symbol method, string name)
    {
        if (method.Ref == null || method.Ref.Name != name) method.Ref = new IlRef(IlRefKind.Method, null, method, "", name);
        return method.Ref;
    }

    /// <summary>property の get accessor への参照。</summary>
    public static IlRef Getter(Symbol property)
    {
        if (property.GetterRef == null) property.GetterRef = new IlRef(IlRefKind.Getter, property.Owner, property, OwnerName(property), "get_" + MemberName(property));
        return property.GetterRef;
    }

    /// <summary>property の set accessor への参照。</summary>
    public static IlRef Setter(Symbol property)
    {
        if (property.SetterRef == null) property.SetterRef = new IlRef(IlRefKind.Setter, property.Owner, property, OwnerName(property), "set_" + MemberName(property));
        return property.SetterRef;
    }

    /// <summary>型 t の新しい object を作る constructor への参照 (IlNewObj)。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public static IlRef New(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional && !t.IsStruct)
        {
            if (ctor.Ref == null) ctor.Ref = new IlRef(IlRefKind.Constructor, t, ctor, t.IlName, CtorName(ctor));
            return ctor.Ref;
        }
        if (t.NewRef == null) t.NewRef = new IlRef(IlRefKind.Constructor, t, null, t.IlName, "new");
        return t.NewRef;
    }

    /// <summary>struct t の値を作る constructor (型の関数) への参照。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public static IlRef StructCtor(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional)
        {
            if (ctor.Ref == null) ctor.Ref = new IlRef(IlRefKind.Constructor, t, ctor, t.IlName, CtorName(ctor));
            return ctor.Ref;
        }
        if (t.CtorRef == null) t.CtorRef = new IlRef(IlRefKind.Constructor, t, null, t.IlName, "ctor");
        return t.CtorRef;
    }

    /// <summary>struct t の member ごとの等価 (型の関数) への参照。</summary>
    public static IlRef Equality(TypeDeclSym t)
    {
        if (t.EqualityRef == null) t.EqualityRef = new IlRef(IlRefKind.Equality, t, null, t.IlName, "op_Equality");
        return t.EqualityRef;
    }

    /// <summary>型への参照。名前は export の項の名前。</summary>
    public static IlRef Type(TypeDeclSym t)
    {
        if (t.Ref == null)
        {
            string name = IlTypes.EntryName(t);
            t.Ref = new IlRef(IlRefKind.Type, t, null, name, name);
        }
        return t.Ref;
    }

    /// <summary>symbol を持たない参照: export の項の名前から backend が組み立てる node と、symbol table なしに IL を組み立てるテストのためのもの。</summary>
    public static IlRef Named(IlRefKind kind, string owner, string name)
    {
        return new IlRef(kind, null, null, owner, name);
    }

    // The name of a user-type method. Only when the same type has several methods with the same name
    // are the parameter types appended, joined with `__`. A method implementing an interface method uses the interface method's name
    public static string MethodName(Symbol m)
    {
        if (m.Kind != SymKind.Method) return m.Name;
        if (m.MethodText == null) m.MethodText = NameOfMethod(m);
        return m.MethodText;
    }

    private static string NameOfMethod(Symbol m)
    {
        if (m.Owner != null && m.Owner.IsRef) return m.IlName;
        var implemented = ImplementedInterfaceMethod(m);
        // Methods of a --ref interface use the C# name (not the host name; tcs check stops at RefInterfaceImplementation, and the tcs VM and C call by the C# name)
        if (implemented != null) return implemented.Owner != null && implemented.Owner.IsRef ? implemented.Name : MethodName(implemented);
        var owner = m.Owner;
        if (owner == null) return m.Name;
        int same = 0;
        // A generic method has no IL of its own (its closed instances have, each under its own name): it is not one of the overloads of a method that is not generic
        foreach (var x in owner.Members)
        {
            if (x.Kind == SymKind.Method && x.Name == m.Name && (m.TypeParams != null || x.TypeParams == null)) same++;
        }
        if (same < 2) return m.Name;
        var parts = new List<string>();
        parts.Add(m.Name);
        if (m.Params != null)
        {
            foreach (var p in m.Params)
            {
                parts.Add("__");
                if (p.IsOut) parts.Add("out_");
                parts.Add(TypeToken(p.Type));
            }
        }
        return string.Join("", parts);
    }

    // The interface method that an instance method implements (from the interfaces of the declaring type)
    private static Symbol? ImplementedInterfaceMethod(Symbol m)
    {
        if (m.IsStatic || m.Owner == null || m.Owner.IsInterface) return null;
        var ifaces = new List<TypeSym>();
        CollectAllInterfaces(m.Owner, ifaces);
        foreach (var iface in ifaces)
        {
            var decl = iface.Decl!;
            foreach (var cand in decl.Members)
            {
                if (cand.Kind != SymKind.Method || cand.Name != m.Name || (cand.TypeParams != null) != (m.TypeParams != null)) continue;
                if (SameSignature(m, cand, iface)) return cand;
            }
        }
        return null;
    }

    private static void CollectAllInterfaces(TypeDeclSym t, List<TypeSym> into)
    {
        foreach (var i in t.Interfaces)
        {
            if (i.Decl == null) continue;
            bool seen = false;
            foreach (var x in into)
            {
                if (x.Decl == i.Decl) seen = true;
            }
            if (seen) continue;
            into.Add(i);
            CollectAllInterfaces(i.Decl, into);
        }
    }

    private static bool SameSignature(Symbol impl, Symbol iface, TypeSym ifaceType)
    {
        if (impl.ParamCount != iface.ParamCount) return false;
        for (int i = 0; i < impl.ParamCount; i++)
        {
            var it = iface.Params![i].Type.Subst(ifaceType.Args, null);
            if (!TypeSym.Same(impl.Params![i].Type, it)) return false;
        }
        return true;
    }

    // The name of a user-type constructor. `new` for a class, `ctor` for a struct. For a type with several constructors,
    // those with parameters get the parameter types appended by the same rule as method overloads (`new__int__float`)
    public static string CtorName(Symbol ctor)
    {
        var owner = ctor.Owner!;
        var name = owner.IsStruct ? "ctor" : "new";
        int explicitCtors = 0;
        foreach (var c in owner.Ctors)
        {
            if (!c.IsPositional) explicitCtors++;
        }
        if (explicitCtors < 2 || ctor.ParamCount == 0) return name;
        var parts = new List<string>();
        parts.Add(name);
        foreach (var p in ctor.Params!) parts.Add("__" + TypeToken(p.Type));
        return string.Join("", parts);
    }

    // The base of an operator name (binary + - * / % and unary -). null otherwise
    private static string? BaseOperatorName(Symbol op)
    {
        int arity = op.ParamCount;
        if (arity == 2)
        {
            switch (op.Operator)
            {
                case "+": return "__add";
                case "-": return "__sub";
                case "*": return "__mul";
                case "/": return "__div";
                case "%": return "__mod";
            }
        }
        if (arity == 1 && op.Operator == "-") return "__unm";
        return null;
    }

    // The operator name. If the same type has several operators with the same base name, the parameter types are appended by the same rule as method overloads (`__mul__Vec__float`)
    // sym is the operator as a member of its type (of a closed type: with the closed parameter types)
    public static string? OperatorName(Symbol sym)
    {
        var mm = BaseOperatorName(sym);
        if (mm == null) return null;
        var owner = sym.Owner;
        if (owner == null) return mm;
        int overloads = 0;
        foreach (var m in owner.Members)
        {
            if (m.Kind == SymKind.Method && m.Operator != "" && BaseOperatorName(m) == mm) overloads++;
        }
        if (overloads == 1 || sym.Params == null) return mm;
        var parts = new List<string>();
        parts.Add(mm);
        foreach (var p in sym.Params) parts.Add("__" + TypeToken(p.Type));
        return string.Join("", parts);
    }

    // The name of a closed generic type or method: the name of the generic, `_of_`, and the type arguments joined with `_` (`Box_of_int`, `Pair_of_int_Box_of_string`).
    // key is the key of the closed type, or of the type arguments (Instances: `global::N.Box<int>`, `(int, float)`, `int[],string?`)
    public static string ClosedToken(string key)
    {
        var text = key.Replace("global::", "").Replace("[]", "_arr").Replace("?", "_opt")
            .Replace("(", "ValueTuple_of_").Replace(")", "").Replace("<", "_of_").Replace(">", "").Replace(", ", "_");
        var u = new Utf8Bytes(text);
        var parts = new List<string>();
        for (int i = 0; i < u.Length; i++)
        {
            int c = u[i];
            parts.Add(Strings.IsAsciiLetterOrDigit(c) || c == '_' ? u.Slice(i, 1).ToString() : "_");
        }
        return string.Join("", parts);
    }

    // Type token: in the display string (a nested type includes the outer type's name), `[]` becomes `_arr`, `?` becomes `_opt`, and each run of non-alphanumeric characters becomes a single `_`
    public static string TypeToken(TypeSym type)
    {
        var text = TokenDisplay(type).Replace("[]", "_arr").Replace("?", "_opt");
        var u = new Utf8Bytes(text);
        var parts = new List<string>();
        bool lastUnderscore = false;
        for (int i = 0; i < u.Length; i++)
        {
            int c = u[i];
            if (Strings.IsAsciiLetterOrDigit(c))
            {
                parts.Add(u.Slice(i, 1).ToString());
                lastUnderscore = false;
            }
            else if (parts.Count > 0 && !lastUnderscore)
            {
                parts.Add("_");
                lastUnderscore = true;
            }
        }
        if (lastUnderscore) parts.RemoveAt(parts.Count - 1);
        return string.Join("", parts);
    }

    // Same form as Roslyn's display (NameAndContainingTypes, including type parameters, keywords for special types)
    public static string TokenDisplay(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Nullable: return TokenDisplay(t.Elem) + "?";
            case TypeKind.Array: return TokenDisplay(t.Elem) + "[]";
            case TypeKind.Tuple:
                {
                    var parts = new List<string>();
                    foreach (var a in t.Args!) parts.Add(TokenDisplay(a));
                    return "(" + string.Join(", ", parts) + ")";
                }
            case TypeKind.Delegate:
                {
                    var parts = new List<string>();
                    foreach (var a in t.Args!) parts.Add(TokenDisplay(a));
                    if (t.Ret!.Kind == TypeKind.Void)
                    {
                        if (parts.Count == 0) return "Action";
                        return "Action<" + string.Join(", ", parts) + ">";
                    }
                    parts.Add(TokenDisplay(t.Ret));
                    return "Func<" + string.Join(", ", parts) + ">";
                }
            // Dictionary's Keys / Values are nested types (Dictionary<TKey, TValue>.KeyCollection)
            case TypeKind.KeyCollection:
                return "Dictionary<" + TokenDisplay(t.Arg(0)) + ", " + TokenDisplay(t.Arg(1)) + ">.KeyCollection";
            case TypeKind.ValueCollection:
                return "Dictionary<" + TokenDisplay(t.Arg(0)) + ", " + TokenDisplay(t.Arg(1)) + ">.ValueCollection";
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                if (t.Decl != null)
                {
                    var name = t.Decl.Name;
                    var outer = t.Decl.Outer;
                    while (outer != null)
                    {
                        name = outer.Name + "." + name;
                        outer = outer.Outer;
                    }
                    if (t.Args != null && t.Args.Count > 0)
                    {
                        var parts = new List<string>();
                        foreach (var a in t.Args) parts.Add(TokenDisplay(a));
                        return name + "<" + string.Join(", ", parts) + ">";
                    }
                    if (t.Decl.TypeParams.Count > 0)
                        return name + "<" + string.Join(", ", t.Decl.TypeParams) + ">";
                    return name;
                }
                break;
        }
        if (t.Args != null && t.Args.Count > 0)
        {
            var parts = new List<string>();
            foreach (var a in t.Args) parts.Add(TokenDisplay(a));
            return t.Name + "<" + string.Join(", ", parts) + ">";
        }
        return t.Name;
    }

    // The name String.FormatEnum and String.JoinEnum use for an enum type: the name of its entry in the module's enum metadata (IlExport).
    // null for a type that is not an enum of a supported underlying type
    public static string? EnumTypeRef(TypeSym t)
    {
        if (t.Kind != TypeKind.Enum || t.Decl == null) return null;
        var b = IlTypes.EnumUnderlying(t);
        if (b == null) return null;
        if (b.Kind != TypeKind.UInt && b.Kind != TypeKind.Byte && b.Kind != TypeKind.Short && b.Kind != TypeKind.Int) return null;
        return t.Decl.IsRef ? IlTypes.Display(t.Decl.SelfType()) : t.Decl.IlName;
    }
}
