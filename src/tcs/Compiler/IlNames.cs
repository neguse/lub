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

    // The text of a method in its type: its name and the text of its parameter types (`Add(int,List<Node>)`). It follows from the declaration of the method alone
    // (not from what else the type declares), and two methods of one type never have the same text: an identifier has no `(`.
    // A method that implements an interface method has the text of that method: the two are one slot of the type.
    // A closed generic method has its type arguments after the name (`Map<int,string>(List<int>)`).
    // A member of a closed type whose parameter types name a type parameter has the types as declared after the closed ones (`Put(int:!0)`),
    // because another member can have the same closed types (`Put(T)` and `Put(int)` of `Box<int>`)
    public static string MethodName(Symbol m)
    {
        if (m.Kind != SymKind.Method) return m.Name;
        if (m.MethodText == null) m.MethodText = NameOfMethod(m);
        return m.MethodText;
    }

    // The name a method has in C# (a closed generic method: the name of the generic method)
    public static string CsName(Symbol m)
    {
        return m.MethodArgs != null && m.Open != null ? m.Open.Name : m.Name;
    }

    private static string NameOfMethod(Symbol m)
    {
        if (m.Owner != null && m.Owner.IsRef) return m.IlName;
        if (m.Owner == null) return m.Name;
        var implemented = ImplementedInterfaceMethod(m, out bool closes);
        // Methods of a --ref interface use the C# name (not the host name; tcs check stops at RefInterfaceImplementation, and the tcs VM and C call by the C# name)
        if (implemented != null && implemented.Owner != null && implemented.Owner.IsRef) return implemented.Name;
        // The method of a generic interface, as the type names the interface (`IHandle<int>`): the text the member has in the closed interface
        if (implemented != null && closes) return implemented.Name + "(" + Closed(Signature(m, null), Signature(implemented, implemented.Owner!.TypeParams)) + ")";
        if (implemented != null) return MethodName(implemented);
        var parts = new List<string>();
        if (m.MethodArgs != null && m.Open != null)
        {
            parts.Add(m.Open.Name);
            parts.Add("<");
            for (int i = 0; i < m.MethodArgs.Count; i++)
            {
                if (i > 0) parts.Add(",");
                parts.Add(TypeText(m.MethodArgs[i], null, null));
            }
            parts.Add(">");
        }
        else parts.Add(m.Name);
        string closed = Signature(m, null);
        parts.Add("(");
        parts.Add(m.MethodArgs == null && m.Open != null && m.Open.Owner != null ? Closed(closed, Signature(m.Open, m.Open.Owner.TypeParams)) : closed);
        parts.Add(")");
        return string.Join("", parts);
    }

    // The parameter types of a member of a closed type: the closed types, and the types as declared when they name a type parameter
    private static string Closed(string closed, string declared)
    {
        return declared == closed ? closed : closed + ":" + declared;
    }

    // The interface method that an instance method implements (from the interfaces of the declaring type)
    // closes: the type names the interface with type arguments, and the method found is the member of the generic interface
    private static Symbol? ImplementedInterfaceMethod(Symbol m, out bool closes)
    {
        closes = false;
        if (m.IsStatic || m.Owner == null || m.Owner.IsInterface) return null;
        var ifaces = new List<TypeSym>();
        CollectAllInterfaces(m.Owner, ifaces);
        // A member of a closed type implements what its member of the generic type implements: two members can have the same parameter types once closed
        if (m.Open != null && m.MethodArgs == null && m.Owner.Open != null)
        {
            var declared = ImplementedInterfaceMethod(m.Open, out bool ignored);
            if (declared == null || declared.Owner == null) return null;
            foreach (var iface in ifaces)
            {
                var decl = iface.Decl!;
                if (decl != declared.Owner && decl.Open != declared.Owner || declared.Slot >= decl.Members.Count) continue;
                var cand = decl.Members[declared.Slot];
                if (cand.Kind != SymKind.Method || cand.Name != m.Name || !SameSignature(m, cand, iface)) continue;
                closes = decl.TypeParams.Count > 0 && iface.Args != null && iface.Args.Count > 0;
                return cand;
            }
            return null;
        }
        foreach (var iface in ifaces)
        {
            var decl = iface.Decl!;
            foreach (var cand in decl.Members)
            {
                if (cand.Kind != SymKind.Method || cand.Name != m.Name || (cand.TypeParams != null) != (m.TypeParams != null)) continue;
                if (!SameSignature(m, cand, iface)) continue;
                closes = decl.TypeParams.Count > 0 && iface.Args != null && iface.Args.Count > 0;
                return cand;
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
                if (TypeSym.Same(x, i)) seen = true;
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

    // The text of the parameter types of a method or a constructor: `int,out string`. A type parameter of the method is its position (`!!0`),
    // and so is one of the type (ofType: their names, `!0`), so that the text does not depend on how they are named
    private static string Signature(Symbol m, List<string>? ofType)
    {
        var parts = new List<string>();
        if (m.Params != null)
        {
            for (int i = 0; i < m.Params.Count; i++)
            {
                if (i > 0) parts.Add(",");
                if (m.Params[i].IsOut) parts.Add("out ");
                parts.Add(TypeText(m.Params[i].Type, m.TypeParams, ofType));
            }
        }
        return string.Join("", parts);
    }

    // The text of a type in the text of a method: two types have the same text only when C# takes them for the same parameter type.
    // A type the program declares is the name of its export entry, and `?` on a reference type is left out (it does not make another type)
    public static string TypeText(TypeSym t, List<string>? own, List<string>? ofType)
    {
        switch (t.Kind)
        {
            case TypeKind.Nullable:
                return IlTypes.IsNullableValueType(t) ? TypeText(t.Elem, own, ofType) + "?" : TypeText(t.Elem, own, ofType);
            case TypeKind.Array: return TypeText(t.Elem, own, ofType) + "[]";
            case TypeKind.Tuple: return "(" + TypeTexts(t.Args!, own, ofType) + ")";
            case TypeKind.Delegate:
                if (t.Ret!.Kind == TypeKind.Void) return t.Args!.Count == 0 ? "Action" : "Action<" + TypeTexts(t.Args, own, ofType) + ">";
                return "Func<" + (t.Args!.Count == 0 ? "" : TypeTexts(t.Args, own, ofType) + ",") + TypeText(t.Ret, own, ofType) + ">";
            case TypeKind.KeyCollection: return "Dictionary<" + TypeTexts(t.Args!, own, ofType) + ">.Keys";
            case TypeKind.ValueCollection: return "Dictionary<" + TypeTexts(t.Args!, own, ofType) + ">.Values";
            case TypeKind.TypeParam:
                if (own != null)
                {
                    for (int i = 0; i < own.Count; i++)
                    {
                        if (own[i] == t.Name) return "!!" + i;
                    }
                }
                if (ofType != null)
                {
                    for (int i = 0; i < ofType.Count; i++)
                    {
                        if (ofType[i] == t.Name) return "!" + i;
                    }
                }
                return t.Name;
        }
        string name = t.Decl != null ? t.Decl.IlName : t.Name;
        if (t.Args != null && t.Args.Count > 0) return name + "<" + TypeTexts(t.Args, own, ofType) + ">";
        return name;
    }

    private static string TypeTexts(List<TypeSym> types, List<string>? own, List<string>? ofType)
    {
        var parts = new List<string>();
        foreach (var a in types) parts.Add(TypeText(a, own, ofType));
        return string.Join(",", parts);
    }

    // The text of a constructor the type declares: `new` for a class and `ctor` for a struct, and the text of its parameter types (`new(int,float)`).
    // The constructor a type has without declaring one, and the positional constructor of a record, are `new` and `ctor` alone (IlNames.New, IlNames.StructCtor)
    public static string CtorName(Symbol ctor)
    {
        return (ctor.Owner!.IsStruct ? "ctor" : "new") + "(" + Signature(ctor, null) + ")";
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

    // The text of an operator a type declares: the base name and the text of its parameter types (`__mul(Vec,float)`). null for an operator that has no base name
    // sym is the operator as a member of its type (of a closed type: with the closed parameter types)
    public static string? OperatorName(Symbol sym)
    {
        var mm = BaseOperatorName(sym);
        if (mm == null) return null;
        return mm + "(" + Signature(sym, null) + ")";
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
