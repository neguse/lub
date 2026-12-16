using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Kinds of name and member references (Info of Name / Member)
public static class RefKind
{
    public const int None = 0;
    public const int Local = 1;
    public const int Field = 2;
    public const int Property = 3;
    public const int MethodGroup = 4;
    public const int Type = 5;
    public const int Namespace = 6;
    public const int EnumMember = 7;
    public const int Error = 8;
}

// What a name or a member access finds, before it is read as a value, written as a place or called: every candidate, with no choice among them.
// Local: Local. Field, Property, EnumMember: Sym (the first member of the name), and Const when it is a constant. MethodGroup: Cands (every method of the name;
// Extension when they are extension methods). Type: Type is the type named. Namespace and Error have nothing
public struct Found
{
    public int Kind;
    public LocalSym? Local;
    public Symbol? Sym;
    public List<Symbol>? Cands;
    public bool Extension;
    // The type of the value found, the type named, MethodGroupType for methods, and ErrorType when nothing is found
    public TypeSym Type;
    public ConstValue? Const;

    public Found(int kind, TypeSym type)
    {
        Kind = kind;
        Type = type;
        Local = null;
        Sym = null;
        Cands = null;
        Extension = false;
        Const = null;
    }
}

// Lookup: what a simple name means where it is written, and what a name means as a member of a type. It reports a name that is not there
// (and what C# reports of the member it finds: an instance member named without an object), and leaves what is done with the result to the caller.
public sealed class Lookup
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly TypeNames _names;

    public Lookup(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    private void Refuse(Refusal r, Syntax at) => _b.Out.Refuse(r, _b.File!, at);

    private static Found Group(List<Symbol> cands, bool extension)
    {
        var f = new Found(RefKind.MethodGroup, TypeSym.MethodGroupType);
        f.Cands = cands;
        f.Extension = extension;
        return f;
    }

    // ---- Simple names ----

    /// <summary>単純名 e が、書かれた所で指すもの。</summary>
    public Found Name(NameSyntax e)
    {
        string name = e.Name;
        // Built-in type names, as in int.Parse
        if (e.Predef) return new Found(RefKind.Type, PredefStatic(name, e));
        string qualifier = _b.File!.AliasQualifier(e);
        if (qualifier == "global") return Rooted(e);
        // Semantic: a name qualified with a using alias (`S::X`) is not implemented. It is refused at the alias, and is an error
        if (qualifier != "")
        {
            if (_b.Refusable) _b.Out.RefuseAt(Refusal.Syntax("AliasQualifiedName", Reason.Semantic), _b.File, e.First - 2);
            return new Found(RefKind.Error, TypeSym.ErrorType);
        }
        if (e.TypeArgs == null)
        {
            var l = _b.LookupLocal(name, e);
            if (l != null)
            {
                var f = new Found(RefKind.Local, l.Type);
                f.Local = l;
                if (l.IsConst && l.ConstVal != null) f.Const = l.ConstVal;
                return f;
            }
        }
        // args of top-level statements (command-line arguments are not mapped to the VM / C)
        if (_b.Type == null && name == "args" && e.TypeArgs == null)
        {
            Refuse(Refusal.Syntax("TopLevelArgs", Reason.Runtime), e);
            return new Found(RefKind.Error, TypeSym.ErrorType);
        }
        // Type members (own and enclosing types)
        var cur = _b.Type;
        while (cur != null)
        {
            var members = cur.Lookup(name);
            if (members != null)
            {
                var f = MemberRef(e, null, cur, members, cur == _b.Type ? !_b.Static : false, true);
                if (_b.InstanceFieldInit && cur == _b.Type && IsInstanceMember(members))
                    Error("CS0236", "A field initializer cannot reference the non-static field, method, or property '" + cur.Name + "." + name + "'", e);
                return f;
            }
            cur = cur.Outer;
        }
        // The top-level statements are a part of the partial type Program: its members are named there without a type, as in a static member of it
        var program = _b.Type == null ? TopLevelProgram() : null;
        if (program != null)
        {
            var members = program.Lookup(name);
            if (members != null) return MemberRef(e, null, program, members, false, true);
        }
        // Types
        var tsym = _names.LookupTypeByName(name, TypeArgCount(e), _b.Scope!);
        if (tsym != null)
        {
            _b.Out.UseLibrary(_b.File!, tsym.Decl);
            return new Found(RefKind.Type, tsym.Decl != null && e.TypeArgs != null ? _c.Interner.OfDecl(tsym.Decl, TypeArgsOf(e)) : tsym);
        }
        // Static members of using static types
        foreach (var usingType in _names.StaticUsingTypes(_b.Scope!))
        {
            var sms = usingType.Lookup(name);
            if (sms == null) continue;
            var statics = new List<Symbol>();
            foreach (var sm in sms)
            {
                if (sm.IsStatic || sm.IsConst || sm.Kind == SymKind.EnumMember) statics.Add(sm);
            }
            if (statics.Count == 0) continue;
            return MemberRef(e, null, usingType, statics, false, true);
        }
        var st = TypeNames.BuiltinVisible(name, _b.Scope!) ? Builtins.StaticType(_c.Interner, name) : null;
        // In a file with only `using TinySystem;`, Math is TinySystem.Math (facade)
        if (st != null && name == "Math" && UsesTinySystemOnly(_b.File!)) st = _c.Interner.StaticRef("TinySystem.Math");
        if (st != null) return new Found(RefKind.Type, st);
        var bt = TypeNames.BuiltinVisible(name, _b.Scope!) ? _names.BuiltinType(name, TypeArgsOf(e), null) : null;
        if (bt != null) return new Found(RefKind.Type, bt);
        // An unqualified ToString() inside a type is object.ToString (stringifying a type that does not override ToString is outside the subset)
        if (name == "ToString" && e.TypeArgs == null && _b.Type != null && !_b.Static)
        {
            Refuse(Refusal.Syntax("UnsupportedToString(" + _b.Type.SelfType().FullDisplay() + ")", Reason.Semantic), e);
            return new Found(RefKind.Error, TypeSym.ErrorType);
        }
        // BCL types that exist in .NET but not in the subset (member references report TCS1002)
        string? bclKey = _names.BclTypeKey(name, TypeArgCount(e), _b.Scope!);
        if (bclKey != null) return new Found(RefKind.Type, _c.Interner.Bcl(bclKey));
        // namespace
        if (_c.Symbols.Namespaces.Contains(name) || name == "System" || name == "TinySystem") return new Found(RefKind.Namespace, TypeSym.ErrorType);
        // Every type inherits the members of object, which the subset leaves out
        if (_b.Type != null && e.TypeArgs == null && IsObjectMemberName(name))
        {
            string? owner = BclOwnerOf(_b.Type.SelfType(), false, name);
            Refuse(Refusal.Api((owner ?? "object") + "." + name, Reason.Runtime), e);
            return new Found(RefKind.Error, TypeSym.ErrorType);
        }
        // A name of a member that a refused base of the type or of a type it is nested in has: an error without a report
        if (!InRefusedBase()) Error("CS0103", "The name '" + name + "' does not exist in the current context", e);
        return new Found(RefKind.Error, TypeSym.ErrorType);
    }

    // A name written after `global::`: a type or a namespace of the global namespace, which no local or member of the name hides
    private Found Rooted(NameSyntax e)
    {
        TypeDeclSym? t;
        if (_c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(e.Name, TypeArgCount(e)), out t) && t.Outer == null)
        {
            _b.Out.UseLibrary(_b.File!, t);
            return new Found(RefKind.Type, _c.Interner.OfDecl(t, TypeArgsOf(e)));
        }
        if (_c.Symbols.Namespaces.Contains(e.Name) || e.Name == "System" || e.Name == "TinySystem") return new Found(RefKind.Namespace, TypeSym.ErrorType);
        Error("CS0400", "The type or namespace name '" + e.Name + "' could not be found in the global namespace", e);
        return new Found(RefKind.Error, TypeSym.ErrorType);
    }

    // Whether the type being bound, or a type it is nested in, has a refused base (TypeDeclSym.RefusedBase)
    private bool InRefusedBase()
    {
        for (var t = _b.Type; t != null; t = t.Outer)
        {
            if (t.RefusedBase) return true;
        }
        return false;
    }

    // The partial type Program that a source of the program declares in the global namespace (null: none). C# makes the top-level statements a member of it
    private TypeDeclSym? TopLevelProgram()
    {
        TypeDeclSym? t;
        if (!_c.Symbols.TypesByFullName.TryGetValue("Program", out t) || (t.Modifiers & Mods.Partial) == 0 || t.IsRef || _c.File(t.Decl).IsLibrary) return null;
        return t;
    }

    /// <summary>単純名か member access の e に書いた型引数 (無ければ null)。</summary>
    public List<TypeSym>? TypeArgsOf(Syntax e)
    {
        var written = TypeArgSyntax(e);
        if (written == null) return null;
        var args = new List<TypeSym>();
        foreach (var a in written) args.Add(_names.ResolveType(a, _b.Scope!));
        return args;
    }

    // The type arguments written on a simple name or a member access (null: none)
    private static List<TypeSyntax>? TypeArgSyntax(Syntax e)
    {
        if (e is NameSyntax name) return name.TypeArgs;
        if (e is MemberAccessSyntax member) return member.TypeArgs;
        return null;
    }

    private static int TypeArgCount(Syntax e)
    {
        var written = TypeArgSyntax(e);
        return written == null ? 0 : written.Count;
    }

    private TypeSym PredefStatic(string name, Syntax at)
    {
        switch (name)
        {
            case "int": return _c.Interner.StaticRef("int.static");
            case "float": return _c.Interner.StaticRef("float.static");
            case "string": return _c.Interner.StaticRef("string.static");
            case "char": return _c.Interner.StaticRef("char.static");
            case "bool": return _c.Interner.StaticRef("bool.static");
            case "object": return _c.Interner.StaticRef("object.static");
        }
        Refuse(Refusal.Api(name, Reason.Runtime), at);
        return TypeSym.ErrorType;
    }

    // this of a struct is a copy of the receiver, which a lambda may outlive, so a lambda inside a struct cannot use it or its instance members (CS1673)
    // A static lambda has no this (CS8821); nameof reads only the name, so there it may name this
    public void CheckThisInLambda(Syntax at)
    {
        if (_b.Lambda == null || _b.Type == null || _b.Static) return;
        if (_b.Type.IsStruct) Error("CS1673", "Anonymous methods, lambda expressions, query expressions, and local functions inside structs cannot access instance members of 'this'. Consider copying 'this' to a local variable outside the anonymous method, lambda expression, query expression, or local function and using the local instead.", at);
        else if (_b.Lambda.Static && !_b.Nameof) Error("CS8821", "A static anonymous function cannot contain a reference to 'this' or 'base'.", at);
    }

    // The members of a name, found in the type owner. recvType is the type of what they are named on (null: named without a receiver, on an implicit this or statically)
    private Found MemberRef(Syntax e, TypeSym? recvType, TypeDeclSym owner, List<Symbol> members, bool instanceOk, bool implicitThis)
    {
        var first = members[0];
        if (first.Kind == SymKind.Method) return Group(members, false);
        Found f;
        if (first.Kind == SymKind.EnumMember)
        {
            f = new Found(RefKind.EnumMember, first.Type);
            f.Sym = first;
            _b.UseOfHost(e, first, null, 0);
            // The host holds the values of host (--ref) enums (they may not be numbers). They are referenced by name instead of being folded to constants
            if (!owner.IsRef) f.Const = _b.Consts.EnumValue(first);
            return f;
        }
        if (first.Kind == SymKind.Field)
        {
            f = new Found(RefKind.Field, first.Type);
            if (first.IsConst) f.Const = _b.Consts.ConstOfField(first);
        }
        else f = new Found(RefKind.Property, first.Type);
        f.Sym = first;
        _b.Read(first);
        if (implicitThis && !first.IsStatic && !instanceOk)
        {
            Error("CS0120", "An object reference is required for the non-static field, method, or property '" + owner.Name + "." + first.Name + "'", e);
        }
        else if (implicitThis && !first.IsStatic && !_b.Nameof) CheckThisInLambda(e);
        _b.UseOfHost(e, first, null, 0);
        if (first.Owner != null && first.Owner.TypeParams.Count > 0 && recvType != null) f.Type = first.Type.Subst(recvType.Args, null);
        return f;
    }

    // Whether name in t is a static member (const, enum member, or a method whose overloads are all static) or a nested type
    public static bool IsStaticMemberOf(TypeDeclSym t, string name)
    {
        foreach (var nested in t.Nested)
        {
            if (nested.Name == name) return true;
        }
        var ms = t.Lookup(name);
        if (ms == null) return false;
        foreach (var m in ms)
        {
            if (!m.IsStatic && !m.IsConst && m.Kind != SymKind.EnumMember) return false;
        }
        return true;
    }

    // The methods named name of the interfaces t inherits, each from the nearest interface on its path that has the name.
    // A method that one of them hides (it is of an interface another one inherits) is not one of them, as C# hides it on every path
    private static List<Symbol> InheritedMethods(TypeDeclSym t, string name)
    {
        var found = new List<Symbol>();
        CollectInheritedMethods(t, name, found);
        var visible = new List<Symbol>();
        foreach (var m in found)
        {
            bool hidden = false;
            foreach (var other in found)
            {
                if (other.Owner != m.Owner && other.Owner!.Implements(m.Owner!)) hidden = true;
            }
            if (!hidden) visible.Add(m);
        }
        return visible;
    }

    private static void CollectInheritedMethods(TypeDeclSym t, string name, List<Symbol> into)
    {
        foreach (var i in t.Interfaces)
        {
            if (i.Decl == null) continue;
            List<Symbol>? own;
            if (!i.Decl.ByName.TryGetValue(name, out own))
            {
                CollectInheritedMethods(i.Decl, name, into);
                continue;
            }
            foreach (var m in own)
            {
                if (m.Kind == SymKind.Method && !into.Contains(m)) into.Add(m);
            }
        }
    }

    private static bool HasInheritedMember(TypeDeclSym t, string name)
    {
        foreach (var i in t.Interfaces)
        {
            if (i.Decl != null && (i.Decl.Lookup(name) != null || HasInheritedMember(i.Decl, name))) return true;
        }
        return false;
    }

    // The dotted name a simple name or a member access that names a namespace writes
    public static string NamespaceText(ExprSyntax n)
    {
        if (n is MemberAccessSyntax member) return NamespaceText(member.Receiver) + "." + member.Name;
        return n is NameSyntax name ? name.Name : "";
    }

    // string is UTF-8; only .NET is UTF-16. Diagnostics for members that deal with positions mention the replacement
    public static string StringApiHint(string name)
    {
        switch (name)
        {
            case "this[]": return " (use new Utf8Bytes(s)[i] from TinySystem.Text, or foreach over s.EnumerateRunes())";
            case "Length": return " (use s.RuneCount() or new Utf8Bytes(s).Length from TinySystem.Text)";
            case "Substring": return " (use s.RuneSubstring(start, count) or Utf8Bytes.Slice from TinySystem.Text)";
            case "IndexOf": return " (use Contains or Split, or scan new Utf8Bytes(s) from TinySystem.Text)";
            case "GetEnumerator": return " (foreach over a string: use s.EnumerateRunes(), or scan new Utf8Bytes(s) from TinySystem.Text)";
        }
        return "";
    }

    // Members of object (the subset maps only ToString)
    private static bool IsObjectMemberName(string name) =>
        name == "Equals" || name == "GetHashCode" || name == "GetType" || name == "ReferenceEquals" || name == "MemberwiseClone";

    // If name on the receiver's type is a member that exists in .NET but not in the subset, the display name of the BCL type that declares it (null otherwise)
    private string? BclOwnerOf(TypeSym rt, bool isStatic, string name)
    {
        // Members of object: records have their own Equals / GetHashCode, and structs have ValueType's
        if (IsObjectMemberName(name) && rt.Kind != TypeKind.TypeParam)
        {
            if (rt.Decl != null && rt.Decl.IsRecord && (name == "Equals" || name == "GetHashCode")) return rt.Decl.FullName;
            if (rt.Decl != null && rt.Decl.IsStruct && (name == "Equals" || name == "GetHashCode")) return "System.ValueType";
            if (rt.Kind != TypeKind.String && rt.Kind != TypeKind.Int && rt.Kind != TypeKind.Float && rt.Kind != TypeKind.Char && rt.Kind != TypeKind.List
                && rt.Kind != TypeKind.Dict && rt.Kind != TypeKind.Array && rt.Kind != TypeKind.Enum) return "object";
        }
        string? key = Builtins.BclKey(Builtins.OwnerKey(rt, isStatic));
        if (rt.Kind == TypeKind.Enum && !isStatic) key = "System.Enum";
        if (key != null)
        {
            string? owner = Builtins.BclMemberOwner(key, name);
            if (owner != null) return owner;
        }
        // Extension methods from using System.Linq (System.Linq.Enumerable)
        if (!isStatic && _b.Scope != null && _b.Scope.Usings.Contains("System.Linq") && IsSequence(rt))
            return BclCatalog.MemberOwner("System.Linq.Enumerable", name);
        return null;
    }

    public static bool IsReservedTupleName(string name)
    {
        if (name == "Rest") return true;
        var u = new Utf8Bytes(name);
        if (u.Length < 5 || !name.StartsWith("Item")) return false;
        for (int i = 4; i < u.Length; i++)
        {
            if (u[i] < '0' || u[i] > '9') return false;
        }
        return u[4] != '0';
    }

    public static bool IsSequence(TypeSym t) =>
        t.Kind == TypeKind.List || t.Kind == TypeKind.Array || t.Kind == TypeKind.Dict || t.Kind == TypeKind.HashSet
        || t.Kind == TypeKind.Queue || t.Kind == TypeKind.String || t.Kind == TypeKind.KeyCollection || t.Kind == TypeKind.ValueCollection;

    // Symbol of a tuple element (can be looked up by name or by ItemN; the IL field is ItemN)
    public static Symbol? TupleElement(TypeSym t, string name)
    {
        for (int i = 0; i < t.Args!.Count; i++)
        {
            string item = "Item" + (i + 1);
            bool named = t.Names != null && i < t.Names.Count && t.Names[i] == name;
            if (name == item || named)
            {
                var s = new Symbol(SymKind.Field, item, t.Args[i]);
                return s;
            }
        }
        return null;
    }

    private static bool IsInstanceMember(List<Symbol> members)
    {
        foreach (var m in members)
        {
            if (m.IsStatic || m.IsConst || m.Kind == SymKind.EnumMember) return false;
        }
        return true;
    }

    // The file has `using TinySystem;` and does not have `using System;`
    private static bool UsesTinySystemOnly(SyntaxFile file)
    {
        int u = UsingFlags(file.Root.Usings, file.Root.Members);
        return (u & 1) != 0 && (u & 2) == 0;
    }

    // 1: `using TinySystem;` and 2: `using System;` among the usings, and in the namespaces among the members
    private static int UsingFlags(List<UsingSyntax>? usings, List<MemberSyntax>? members)
    {
        int r = 0;
        if (usings != null)
        {
            foreach (var n in usings)
            {
                if (n.Name == "TinySystem") r = r | 1;
                if (n.Name == "System") r = r | 2;
            }
        }
        if (members != null)
        {
            foreach (var m in members)
            {
                if (m is NamespaceSyntax ns) r = r | UsingFlags(ns.Usings, ns.Members);
            }
        }
        return r;
    }

    // ---- Members ----

    /// <summary>型 rt の member としての name。recvType は、それを書いた相手の型 (`?.` の中では値型が `T?` になった型)。isStatic は、相手が型の名前のとき。</summary>
    public Found Member(Syntax e, TypeSym recvType, TypeSym rt, string name, bool isStatic)
    {
        // A type that is an error (or a BCL type outside the subset, refused where it was named) has no members to miss
        if (rt.IsError) return OfBclType(e, rt, name);
        // A name that is missing (`x.`, which the parser reported) names no member to miss
        if (name == "") return new Found(RefKind.Error, TypeSym.ErrorType);
        if (rt.Kind == TypeKind.Tuple && !isStatic)
        {
            var el = TupleElement(rt, name);
            if (el != null)
            {
                var f = new Found(RefKind.Field, el.Type);
                f.Sym = el;
                return f;
            }
        }
        if (rt.Kind == TypeKind.TypeParam && !isStatic)
        {
            // Members of a type argument are looked up in the constraint types
            var cs = _b.Conv.ConstraintsOf(rt);
            if (cs != null)
            {
                foreach (var c in cs)
                {
                    if (c.Decl != null && (c.Decl.Lookup(name) != null || HasInheritedMember(c.Decl, name))) return Member(e, recvType, c, name, false);
                }
                // Members of BCL interface constraints not in the subset (IComparable<T> etc.)
                foreach (var c in cs)
                {
                    if (!c.IsBcl) continue;
                    string? owner = Builtins.BclMemberOwner(c.BclKey, name);
                    if (owner == null) continue;
                    Refuse(Refusal.Api(owner + "." + name, Reason.Runtime), e);
                    return new Found(RefKind.Error, _c.Interner.Bcl(""));
                }
            }
        }
        if (rt.Decl != null)
        {
            var members = rt.Decl.Lookup(name);
            if (members != null)
            {
                var first = members[0];
                // A const field and an enum member are static too
                bool memberStatic = first.IsStatic || first.IsConst || first.Kind == SymKind.EnumMember;
                if (first.Kind != SymKind.Method && memberStatic != isStatic)
                {
                    if (isStatic) Error("CS0120", "An object reference is required for the non-static field, method, or property '" + rt.Decl.Name + "." + name + "'", e);
                    else Error("CS0176", "Member '" + rt.Decl.Name + "." + name + "' cannot be accessed with an instance reference; qualify it with a type name instead", e);
                }
                return MemberRef(e, recvType, rt.Decl, members, true, false);
            }
            if (isStatic)
            {
                foreach (var nested in rt.Decl.Nested)
                {
                    if (nested.Name == name && nested.TypeParams.Count == TypeArgCount(e)) return new Found(RefKind.Type, _c.Interner.OfDecl(nested, TypeArgsOf(e)));
                }
            }
            if (!isStatic && name == "ToString")
            {
                // Stringifying a class / record / struct / interface that does not override ToString (C# writes the type name or the record's members)
                if (rt.Kind != TypeKind.Enum)
                {
                    Refuse(Refusal.Syntax("UnsupportedToString(" + rt.FullDisplay() + ")", Reason.Semantic), e);
                    return Group(Builtins.Lookup(_c.Interner, TypeSym.ObjectType, name, false)!, false);
                }
                var obj = Builtins.Lookup(_c.Interner, TypeSym.ObjectType, name, false);
                if (obj != null && !rt.IsValueType || rt.Kind == TypeKind.Enum)
                    return Group(Builtins.Lookup(_c.Interner, rt.Kind == TypeKind.Enum ? rt : TypeSym.ObjectType, name, false)!, false);
            }
            if (rt.Kind == TypeKind.Interface && !isStatic)
            {
                // Members of inherited interfaces. The methods of the name in all of them are one group: two interfaces it inherits can each have some
                var inherited = InheritedMethods(rt.Decl, name);
                if (inherited.Count > 1 && inherited[0].Owner != inherited[inherited.Count - 1].Owner) return Group(inherited, false);
                foreach (var bi in rt.Decl.Interfaces)
                {
                    if (bi.Decl != null && (bi.Decl.Lookup(name) != null || HasInheritedMember(bi.Decl, name))) return Member(e, recvType, bi, name, false);
                }
            }
        }
        var builtins = Builtins.Lookup(_c.Interner, rt, name, isStatic);
        if (builtins != null)
        {
            var first = builtins[0];
            if (first.Kind == SymKind.Method) return Group(builtins, false);
            var f = new Found(first.Kind == SymKind.Field ? RefKind.Field : RefKind.Property, first.Type.Subst(rt.Args, null));
            f.Sym = first;
            if (first.IsConst) f.Const = Builtins.Constant(first.Builtin);
            return f;
        }
        // Extension methods, when one of them is visible here: C# finds them only through the namespaces in scope, and every library's are declared
        if (!isStatic && _c.Symbols.Extensions.TryGetValue(name, out var exts) && _b.Overloads.AnyVisibleExtension(exts)) return Group(exts, true);
        if (rt.Kind == TypeKind.String && name == "Length")
        {
            Refuse(Refusal.Api("string.Length" + StringApiHint("Length"), Reason.Runtime), e);
            return new Found(RefKind.None, TypeSym.ErrorType);
        }
        string? bclOwner = BclOwnerOf(rt, isStatic, name);
        if (bclOwner != null) Refuse(Refusal.Api(bclOwner + "." + name + (bclOwner == "string" ? StringApiHint(name) : ""), Reason.Runtime), e);
        // A member that a refused base of the type has: an error without a report
        else if (!TypeFacts.HasRefusedBase(rt)) Error("CS1061", "'" + rt.Display() + "' does not contain a definition for '" + name + "'", e);
        // For BCL members whose value type is known, keep the type so the following expression can be checked too (.Length of string.Empty etc.)
        return new Found(RefKind.Error, bclOwner == "string" && name == "Empty" ? TypeSym.StringType : TypeSym.ErrorType);
    }

    /// <summary>namespace ns の中の name。型でなければ、さらに内側の namespace とする。</summary>
    public Found InNamespace(ExprSyntax e, string ns, string name)
    {
        string full = ns + "." + name;
        if (_c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(full, TypeArgCount(e)), out var td))
        {
            // A qualified name (`TinySystem.Linq.Enumerable`) is how a program uses a library without importing it
            _b.Out.UseLibrary(_b.File!, td);
            return new Found(RefKind.Type, _c.Interner.OfDecl(td, TypeArgsOf(e)));
        }
        TypeSym? st;
        if (ns == "TinySystem" && name == "List") st = _c.Interner.StaticRef("TinySystem.List");
        else if (ns == "TinySystem" && name == "Math") st = _c.Interner.StaticRef("TinySystem.Math");
        else if (ns == "TinySystem" && name == "String") st = _c.Interner.StaticRef("TinySystem.String");
        else if (ns == "TinySystem" && name == "Dict") st = _c.Interner.StaticRef("TinySystem.Dict");
        else st = Builtins.StaticType(_c.Interner, name);
        if (st != null) return new Found(RefKind.Type, st);
        var bt = _names.BuiltinType(name, TypeArgsOf(e), ns);
        if (bt != null) return new Found(RefKind.Type, bt);
        string bclKey = ns + "." + TypeNames.BclMetadataName(name, TypeArgCount(e));
        if (BclCatalog.TypeDisplay(bclKey) != null) return new Found(RefKind.Type, _c.Interner.Bcl(bclKey));
        return new Found(RefKind.Namespace, TypeSym.ErrorType);
    }

    /// <summary>subset に無い BCL の型 rt の member name。</summary>
    public Found OfBclType(Syntax e, TypeSym rt, string name)
    {
        // Member of a BCL type not in the subset
        if (rt.IsBcl)
        {
            string? owner = Builtins.BclMemberOwner(rt.BclKey, name);
            if (owner == null) owner = BclCatalog.TypeDisplay(rt.BclKey);
            if (owner != null) Refuse(Refusal.Api(owner + "." + name, Reason.Runtime), e);
            // The value is a BCL one too (passing it to a built-in call selects a different .NET overload)
            return new Found(RefKind.Error, _c.Interner.Bcl(""));
        }
        return new Found(RefKind.Error, TypeSym.ErrorType);
    }
}
