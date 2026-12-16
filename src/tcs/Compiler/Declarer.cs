using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public sealed class Declarer
{
    private readonly Compilation _c;
    // Where Declare reports: every position at its signature token, so that what Declare reports is kept with the symbol table while the signatures are the same
    private readonly Reports _out;
    // The resolution of the type names written in the program, which this pass gives the scopes of the declared types
    public readonly TypeNames TypeNames;
    // The declarations of a partial type after its first, in the order they are written (a type written once has none)
    private readonly Dictionary<TypeDeclSym, List<TypePart>> _parts = new Dictionary<TypeDeclSym, List<TypePart>>();
    private Dictionary<string, string>? _aliases;

    // Declare reports into output, and fills the symbol table of c
    public Declarer(Compilation c, Reports output)
    {
        _c = c;
        _out = output;
        TypeNames = new TypeNames(c, output, null);
    }


    public void DeclareAll()
    {
        foreach (var file in _c.Syntax)
        {
            if (file.Root.Usings == null) continue;
            foreach (var n in file.Root.Usings)
            {
                if (n.Global && n.Alias == "")
                {
                    string u = n.Static ? TypeNames.StaticUsingPrefix + n.Name : n.Name;
                    if (!TypeNames.GlobalUsings.Contains(u)) TypeNames.GlobalUsings.Add(u);
                }
            }
        }
        for (int i = 0; i < _c.Syntax.Count; i++)
        {
            var file = _c.Syntax[i];
            RefuseUsings(file.Root.Usings, file);
            var usings = new List<string>();
            var levels = new List<string>();
            TypeNames.CollectUsings(file.Root.Usings, usings, levels, "");
            foreach (var g in TypeNames.GlobalUsings)
            {
                if (usings.Contains(g)) continue;
                usings.Add(g);
                levels.Add("");
            }
            _aliases = TypeNames.CollectAliases(file.Root.Usings, null);
            CollectMembers(i, file.Root.Members, 0, "", usings, levels, null);
        }
        foreach (var t in _c.Symbols.Types) DeclareHeader(t);
        CheckInterfaceCycles();
        foreach (var t in _c.Symbols.Types) DeclareMembers(t);
        foreach (var t in _c.Symbols.Types) ImplementedConstraints(t);
        foreach (var t in _c.Symbols.Types) MarkPrivate(t);
        foreach (var t in _c.Symbols.Types) CheckReadonlyStruct(t);
        foreach (var t in _c.Symbols.Types) MarkImmutable(t);
        CheckHostNames();
        CheckStructCycles();
        foreach (var t in _c.Symbols.Types)
        {
            if (TypeNames.Refusable(_c.FileOf(t.Decl))) CheckImplementations(t);
        }
    }

    // What a type of the program implements, once every member is declared: the members of its interfaces (CS0535), and the rows of the declaration table
    // that read its members and interfaces
    private void CheckImplementations(TypeDeclSym t)
    {
        foreach (var i in t.Interfaces)
        {
            // If a user type implements a host (--ref) interface, calls of the C output by the host name (snake_case) do not reach the implementation.
            // The VM calls it by the C# name
            if (i.Decl != null && i.Decl.IsRef) _out.Refuse(Refusal.Syntax("RefInterfaceImplementation(" + i.FullDisplay() + ")", Reason.Runtime, Outputs.C), _c.FileOf(t.Decl), BaseTypeNode(_c.DeclOf(t), i.Decl));
        }
        // A refused base of the type can implement the members, which the symbol table does not have
        if (!t.IsInterface && !t.IsEnum && !t.RefusedBase) CheckInterfaceMembers(t);
        foreach (var m in t.Members)
        {
            // Runtime: the host calls a method of a --ref interface by its C# name, so a type implements one method of each name of it
            if (m.Kind == SymKind.Method && _c.DeclOf(m) is MethodSyntax && Subset.ImplementsRefInterfaceOverload(t, m)) _out.Refuse(Refusal.Syntax("MethodOverload", Reason.Runtime), m.Decl!.Value);
        }
        // Records with a Utf8Bytes field are left out (.NET record value equality compares the byte[] inside Utf8Bytes by reference)
        if (t.IsRecord && Subset.HasUtf8BytesField(t.SelfType())) _out.Refuse(Refusal.Syntax("Utf8BytesInRecord", Reason.Semantic), t.Decl);
    }

    // The type syntax in the base list of the type declaration written that refers to decl (the type declaration if there is none)
    private static Syntax BaseTypeNode(TypeDeclSyntax written, TypeDeclSym decl)
    {
        if (written.Bases != null)
        {
            foreach (var b in written.Bases)
            {
                if (b is TypeNameSyntax name && (name.Name == decl.Name || name.Name.EndsWith("." + decl.Name))) return b;
            }
        }
        return written;
    }

    // Whether the interface members are implemented (CS0535)
    private void CheckInterfaceMembers(TypeDeclSym t)
    {
        foreach (var iface in t.AllInterfaces())
        {
            var d = iface.Decl!;
            if (d.IsRef) continue;
            foreach (var member in d.Members)
            {
                // A member with a default implementation needs none (it is refused where it is written)
                var written = _c.DeclOf(member);
                if (member.IsStatic || written != null && IsDefaultImplementation(written)) continue;
                bool found = false;
                foreach (var cand in t.Members)
                {
                    // An explicit implementation (`void I.M()`, refused where it is written) implements the member too
                    if (cand.Name != member.Name && cand.Name != d.Name + "." + member.Name || cand.IsStatic) continue;
                    // A property is implemented by a property, and an event (a field of an error type) by an event
                    if (member.Kind != SymKind.Method && cand.Kind == member.Kind) found = true;
                    if (member.Kind == SymKind.Method && cand.Kind == SymKind.Method && Subset.SameParams(cand, member, iface)) found = true;
                }
                if (found) continue;
                var shown = member.Kind == SymKind.Method ? d.Name + "." + member.Name + "(" + Subset.ParamList(member, iface) + ")" : d.Name + "." + member.Name;
                _out.Error("CS0535", "'" + t.Name + "' does not implement interface member '" + shown + "'", t.Decl);
            }
        }
    }

    private void AddNamespace(string ns)
    {
        if (ns == "") return;
        var parts = ns.Split('.');
        string acc = "";
        foreach (var p in parts)
        {
            acc = acc == "" ? p : acc + "." + p;
            _c.Symbols.Namespaces.Add(acc);
        }
    }

    // The namespaces and the types of members, which are written in the file numbered fileIndex (Compilation.Syntax), the first of them at the ordinal first of its declarations (SyntaxFile.Decls)
    private void CollectMembers(int fileIndex, List<MemberSyntax>? members, int first, string ns, List<string> usings, List<string> levels, TypeDeclSym? outer)
    {
        if (members == null) return;
        int ordinal = first;
        foreach (var n in members)
        {
            if (n is NamespaceSyntax nsSyntax)
            {
                string inner = ns == "" ? nsSyntax.Name : ns + "." + nsSyntax.Name;
                AddNamespace(inner);
                RefuseUsings(nsSyntax.Usings, _c.Syntax[fileIndex]);
                var innerUsings = new List<string>();
                foreach (var u in usings) innerUsings.Add(u);
                var innerLevels = new List<string>();
                foreach (var l in levels) innerLevels.Add(l);
                TypeNames.CollectUsings(nsSyntax.Usings, innerUsings, innerLevels, inner);
                var saveAliases = _aliases;
                _aliases = TypeNames.CollectAliases(nsSyntax.Usings, _aliases);
                CollectMembers(fileIndex, nsSyntax.Members, ordinal + 1, inner, innerUsings, innerLevels, null);
                _aliases = saveAliases;
            }
            else if (n is TypeDeclSyntax typeDecl && typeDecl.Name != "")
            {
                DeclareType(new DeclRef(fileIndex, ordinal, DeclRef.Whole), typeDecl, ns, usings, levels, outer);
            }
            ordinal = SyntaxFile.After(n, ordinal);
        }
    }

    // The rows of the table of using directives the directives written (of a file or of a namespace) have none for
    private void RefuseUsings(List<UsingSyntax>? written, SyntaxFile file)
    {
        if (written == null || !TypeNames.Refusable(file)) return;
        foreach (var u in written)
        {
            // Semantic: a using written for every file is not implemented (they are the usings of each file)
            if (u.Global) _out.Refuse(Refusal.Syntax("global using", Reason.Semantic), file, u);
            // Semantic: an alias of a constructed generic type is not implemented. It is refused at its `<`
            if (u.TypeArgs != null) _out.RefuseAt(Refusal.Syntax("generic using alias", Reason.Semantic), file, u.TypeArgs[0].First - 1);
        }
    }

    // The token of the keyword k written among the modifiers of a declaration whose modifiers start at the token head
    private static int ModifierToken(SyntaxFile file, int head, string k)
    {
        int i = head;
        while (!(file.Tokens.Kind[i] == TokenKind.Keyword && file.Tokens.Text[i] == k)) i++;
        return i;
    }

    // The type declared by n, which is at the declaration position at
    private void DeclareType(DeclRef at, TypeDeclSyntax n, string ns, List<string> usings, List<string> levels, TypeDeclSym? outer)
    {
        var file = _c.FileOf(at);
        if (TypeNames.Refusable(file))
        {
            // Semantic: the escape rules of a ref struct are not checked, so C# programs it rejects would pass. Refused at its `ref`
            if ((n.Mods & Mods.Ref) != 0) _out.RefuseAt(Refusal.Syntax("RefStructDeclaration", Reason.Semantic), file, ModifierToken(file, n.Head, "ref"));
            // Semantic: delegates are Func and Action only. Refused at its `delegate`
            if ((n.Mods & Mods.Delegate) != 0) _out.RefuseAt(Refusal.Syntax("DelegateDeclaration", Reason.Semantic), file, ModifierToken(file, n.Head, "delegate"));
            // Semantic: a type nested in a generic type is generic in the type parameters of what it is nested in, which is not implemented.
            // Those type parameters are error types inside it (LookupTypeByName)
            if (outer != null && InGeneric(outer)) _out.Refuse(Refusal.Syntax("NestedTypeInGenericType", Reason.Semantic), file, n);
            // An empty primary parameter list of a record struct is a parameterless struct constructor, which tcs does not run (`new R()` is the zero value)
            if (n.Kind == DeclKinds.RecordStruct && n.Positional != null && (n.Positional.Params == null || n.Positional.Params.Count == 0)) _out.Refuse(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), file, n);
        }
        string full;
        if (outer != null) full = outer.FullName + "." + n.Name;
        else full = ns == "" ? n.Name : ns + "." + n.Name;
        var t = new TypeDeclSym(_c.Interner, _c.Ids.Type(outer != null ? outer.Id : NamespaceId(ns), n.Name, n.TypeParams != null ? n.TypeParams.Count : 0), n.Name, full, ns, KindOf(n), n.Mods, at);
        t.Outer = outer;
        t.IsStatic = (n.Mods & Mods.Static) != 0;
        t.IsReadonly = (n.Mods & Mods.Readonly) != 0;
        if ((n.Mods & Mods.Abstract) != 0 && (n.Mods & (Mods.Static | Mods.Sealed)) != 0) _out.Error("CS0418", "'" + n.Name + "': an abstract type cannot be sealed or static", file, n);
        t.IsRef = file.Source.IsRef;
        t.Order = _c.Symbols.Types.Count;
        if (n.TypeParams != null)
        {
            foreach (var tp in n.TypeParams) t.TypeParams.Add(tp.Name);
        }
        string key = SymbolTable.DeclKey(file.Source, full, t.TypeParams.Count);
        // Semantic: one type written in parts is not implemented. A later part still declares its members, nested types and bases in the type of its name
        if ((n.Mods & Mods.Partial) != 0) _out.Refuse(Refusal.Syntax("PartialTypeDeclaration", Reason.Semantic), file, n);
        TypeDeclSym? declared;
        if (_c.Symbols.TypesByFullName.TryGetValue(key, out declared))
        {
            if ((n.Mods & Mods.Partial) != 0)
            {
                var part = new TypeScope(at.File, ns, usings, levels, declared, _aliases, null, null);
                List<TypePart>? parts;
                if (!_parts.TryGetValue(declared, out parts))
                {
                    parts = new List<TypePart>();
                    _parts[declared] = parts;
                }
                parts.Add(new TypePart(at, part));
                DeclareNested(at, n, ns, usings, levels, declared);
            }
            else _out.Error("CS0101", "The namespace '" + ns + "' already contains a definition for '" + n.Name + "'", file, n);
            return;
        }
        _c.Symbols.TypesByFullName[key] = t;
        _c.Symbols.Types.Add(t);
        if (outer != null) outer.Nested.Add(t);
        var scope = new TypeScope(at.File, ns, usings, levels, t, _aliases, null, null);
        TypeNames.Scope(t, scope);
        if (n.Attrs != null)
        {
            foreach (var a in n.Attrs)
            {
                if (a.Name == "Flags" || a.Name == "System.Flags" || a.Name == "FlagsAttribute") t.IsFlags = true;
            }
        }
        DeclareNested(at, n, ns, usings, levels, t);
    }

    // The types declared inside the declaration n of the type t, which is at the declaration position at
    private void DeclareNested(DeclRef at, TypeDeclSyntax n, string ns, List<string> usings, List<string> levels, TypeDeclSym t)
    {
        if (n.Members == null) return;
        int ordinal = at.Ordinal + 1;
        foreach (var m in n.Members)
        {
            if (m is TypeDeclSyntax nested && nested.Name != "") DeclareType(new DeclRef(at.File, ordinal, DeclRef.Whole), nested, ns, usings, levels, t);
            ordinal = SyntaxFile.After(m, ordinal);
        }
    }


    // Whether t or a type it is nested in is generic
    private static bool InGeneric(TypeDeclSym t)
    {
        for (var o = t; o != null; o = o.Outer)
        {
            if (o.TypeParams.Count > 0) return true;
        }
        return false;
    }

    // The rows of the declaration table a member m of the type written owner has none for: hiding and inheritance modifiers,
    // the parameterless constructor of a struct, interface fields, default implementations and operators, `this(...)` initializers, [Conditional]
    private void RefuseMember(TypeDeclSyntax owner, MemberSyntax m, SyntaxFile file)
    {
        if (m is TypeDeclSyntax || m is EnumMemberSyntax) return;
        bool isClass = owner.Kind == DeclKinds.Class || owner.Kind == DeclKinds.RecordClass;
        bool isStruct = owner.Kind == DeclKinds.Struct || owner.Kind == DeclKinds.RecordStruct;
        int mods = Modifiers(m);
        if ((mods & Mods.New) != 0) _out.Refuse(Refusal.Syntax("NewMemberHiding", Reason.Semantic), file, m);
        else if ((isClass || isStruct) && !IsToStringOverride(m))
        {
            string inherit = InheritanceModifierName(mods);
            if (inherit != "") _out.Refuse(Refusal.Syntax(inherit, Reason.Semantic), file, m);
        }
        if (isStruct && m is CtorSyntax c && (mods & Mods.Static) == 0 && c.Params == null) _out.Refuse(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), file, m);
        if (owner.Kind == DeclKinds.Interface && m is FieldSyntax) _out.Refuse(Refusal.Syntax("InterfaceField", Reason.Semantic), file, m);
        // Semantic: an implementation would need a second name in the IL. An explicit implementation (of a method, a property or an indexer) is refused
        // at the name of the interface it names; one of an event is refused as an event
        var iface = m is MethodSyntax im ? im.Interface : m is PropertySyntax ip ? ip.Interface : m is IndexerSyntax ix ? ix.Interface : null;
        if (iface != null) _out.RefuseAt(Refusal.Syntax("ExplicitInterfaceImplementation", Reason.Semantic), file, iface.First);
        switch (m)
        {
            case FieldSyntax field:
                RefuseAttributes(field.Attrs, file);
                return;
            case PropertySyntax property:
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(property)) _out.Refuse(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), file, m);
                return;
            case MethodSyntax method:
                RefuseAttributes(method.Attrs, file);
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(method)) _out.Refuse(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), file, m);
                return;
            case CtorSyntax ctor:
                if (ctor.Init != null && ctor.Init.Keyword == "this") _out.Refuse(Refusal.Syntax("ThisConstructorInitializer", Reason.Semantic), file, ctor.Init);
                return;
            case OperatorSyntax op:
                // Operator overloads are only binary + - * / % and unary -. A refused operator is still declared: its uses are errors that are not reported
                if (IsConversion(op.Op)) _out.Refuse(Refusal.Syntax("ConversionOperatorDeclaration", Reason.Semantic), file, m);
                else if (owner.Kind == DeclKinds.Interface) _out.Refuse(Refusal.Syntax("InterfaceOperatorDeclaration", Reason.Semantic), file, m);
                else if (!Subset.IsDeclarableOperator(op.Op, op.Params == null ? 0 : op.Params.Count)) _out.Refuse(Refusal.Syntax("OperatorDeclaration(" + op.Op + ")", Reason.Semantic), file, m);
                return;
        }
    }

    // The name of a member named name, which explicitly implements a member of the interface iface when it is not null (`void I.M()`):
    // `I.M`, the dotted names of the interface and the name of the member, which no member of the type can have
    private static string ImplementedName(TypeNameSyntax? iface, string name) => iface == null ? name : DottedName(iface) + "." + name;

    private static string DottedName(TypeNameSyntax n) => n.Qualifier == null ? n.Name : DottedName(n.Qualifier) + "." + n.Name;

    // A type parameter of an explicit implementation of a generic method has the constraints of the type parameter of the method it implements, as in C#
    // (with the type arguments of the interface the implementation names): the methods of the interfaces of every type are declared by now
    private void ImplementedConstraints(TypeDeclSym t)
    {
        foreach (var m in t.Members)
        {
            if (m.Kind != SymKind.Method || m.Implements == null || m.TypeParams == null || m.Implements.Decl == null || !m.Implements.Decl.IsInterface) continue;
            var written = (MethodSyntax)_c.DeclOf(m)!;
            var own = new List<TypeSym>();
            for (int i = 0; i < m.TypeParams.Count; i++) own.Add(_c.Interner.TypeParam(m.TypeParams[i], i, true, (Constraints.Flags(written.TypeParams, written.Constraints, i) & 2) != 0));
            var implemented = ImplementedMethod(m, written.Name, own);
            if (implemented == null) continue;
            var constraints = new List<List<TypeSym>>();
            foreach (var list in implemented.TypeParamConstraints!)
            {
                var substituted = new List<TypeSym>();
                foreach (var c in list) substituted.Add(c.Subst(m.Implements.Args, own));
                constraints.Add(substituted);
            }
            m.TypeParamConstraints = constraints;
            m.TypeParamClass = implemented.TypeParamClass;
        }
    }

    // The method of the interface m implements that is named name and has the type parameters and parameters of m (own: the type parameters of m)
    private static Symbol? ImplementedMethod(Symbol m, string name, List<TypeSym> own)
    {
        foreach (var c in m.Implements!.Decl!.Members)
        {
            if (c.Kind != SymKind.Method || c.Name != name || c.TypeParams == null || c.TypeParams.Count != own.Count || c.ParamCount != m.ParamCount || c.TypeParamConstraints == null) continue;
            bool same = true;
            for (int i = 0; i < m.ParamCount; i++)
            {
                if (c.Params![i].Type.Subst(m.Implements.Args, own).Canon != m.Params![i].Type.Canon) same = false;
            }
            if (same) return c;
        }
        return null;
    }

    // The partial method of t that the partial method s declares again (null: none)
    private static Symbol? OtherPartial(TypeDeclSym t, Symbol s)
    {
        var same = t.Lookup(s.Name);
        if (same == null) return null;
        foreach (var other in same)
        {
            if (other.Kind == SymKind.Method && other.Id == s.Id && (other.Modifiers & Mods.Partial) != 0) return other;
        }
        return null;
    }

    // Whether the operator of an operator declaration is that of a conversion operator (`implicit operator T`, `explicit operator T`)
    private static bool IsConversion(string op) => op == "implicit" || op == "explicit";

    // The modifiers written on a member of a type
    private static int Modifiers(MemberSyntax m)
    {
        switch (m)
        {
            case FieldSyntax field: return field.Mods;
            case PropertySyntax property: return property.Mods;
            case MethodSyntax method: return method.Mods;
            case CtorSyntax ctor: return ctor.Mods;
            case OperatorSyntax op: return op.Mods;
        }
        return 0;
    }

    private static bool IsAutoAccessor(AccessorSyntax? acc) => acc == null || acc.Body == null;

    /// <summary>interface の method か property の宣言 m が本体を持つ (既定の実装)。実装する型はそれを実装しなくてよい。</summary>
    public static bool IsDefaultImplementation(Syntax m)
    {
        // A missing body (BodySyntax) implements nothing
        if (m is MethodSyntax method) return method.Body != null && (method.Body.Block != null || method.Body.Arrow != null);
        if (m is PropertySyntax property) return !IsAutoAccessor(property.Get) || !IsAutoAccessor(property.Set) || property.Init != null;
        return false;
    }

    // `public override string ToString()` (sealed is an inheritance keyword, so it is not allowed)
    private static bool IsToStringOverride(MemberSyntax m) =>
        m is MethodSyntax method && method.Interface == null && method.Name == "ToString" && method.Params == null && (method.Mods & Mods.Override) != 0 && (method.Mods & Mods.Sealed) == 0;

    private static string InheritanceModifierName(int mods)
    {
        if ((mods & Mods.Override) != 0) return "OverrideMember";
        if ((mods & Mods.Virtual) != 0) return "VirtualMember";
        if ((mods & Mods.Abstract) != 0) return "AbstractMember";
        if ((mods & Mods.Sealed) != 0) return "SealedMember";
        if ((mods & Mods.Protected) != 0) return "ProtectedMember";
        return "";
    }


    // [Conditional] would drop calls by a symbol the build defines, which tcs has none of
    private void RefuseAttributes(List<AttributeSyntax>? attrs, SyntaxFile file)
    {
        if (attrs == null) return;
        foreach (var a in attrs)
        {
            if (SimpleAttributeName(a.Name) == "Conditional") _out.Refuse(Refusal.Syntax("ConditionalAttribute", Reason.Semantic), file, a);
        }
    }

    // System.Diagnostics.ConditionalAttribute → Conditional
    private static string SimpleAttributeName(string text)
    {
        var parts = text.Split('.');
        string last = parts[parts.Length - 1];
        if (last.EndsWith("Attribute") && last != "Attribute")
        {
            var b = new Utf8Bytes(last);
            last = b.Slice(0, b.Length - 9).ToString();
        }
        return last;
    }

    // The rows of the parameter table a parameter p has none for: the caller-information attributes, and `out` where it can only be written on a method or an operator
    private void RefuseParameter(ParamSyntax p, bool outAllowed, SyntaxFile file)
    {
        if (p.Attrs != null)
        {
            foreach (var a in p.Attrs)
            {
                string name = SimpleAttributeName(a.Name);
                if (name == "CallerArgumentExpression" || name == "CallerMemberName" || name == "CallerLineNumber" || name == "CallerFilePath") _out.Refuse(Refusal.Syntax("CallerInfoAttribute(" + name + ")", Reason.Semantic), file, a);
            }
        }
        if ((p.Mods & Mods.Out) != 0 && !outAllowed) _out.Refuse(Refusal.Syntax("OutParameter", Reason.Semantic), file, p);
    }

    // The kind of type n declares, as the symbol table names it
    private static TypeDeclKind KindOf(TypeDeclSyntax n)
    {
        if (n.Kind == DeclKinds.Struct) return TypeDeclKind.Struct;
        if (n.Kind == DeclKinds.Interface) return TypeDeclKind.Interface;
        if (n.Kind == DeclKinds.Enum) return TypeDeclKind.Enum;
        if (n.Kind == DeclKinds.RecordClass) return TypeDeclKind.RecordClass;
        if (n.Kind == DeclKinds.RecordStruct) return TypeDeclKind.RecordStruct;
        return TypeDeclKind.Class;
    }


    // The declarations of t after its first, when it is a partial type written more than once (null: none)
    private List<TypePart>? PartsOf(TypeDeclSym t)
    {
        List<TypePart>? parts;
        return _parts.TryGetValue(t, out parts) ? parts : null;
    }

    // The identity of a namespace by its full name (null for the global namespace)
    private EntityId? NamespaceId(string ns)
    {
        if (ns == "") return null;
        EntityId? id = null;
        foreach (var part in ns.Split('.')) id = _c.Ids.Namespace(id, part);
        return id;
    }

    // The parameters as a method's identity names them
    public static List<ParamKey> ParamKeys(List<ParamSym>? ps)
    {
        var keys = new List<ParamKey>();
        if (ps == null) return keys;
        foreach (var p in ps) keys.Add(new ParamKey(p.Type.Id, p.IsOut ? ParamMode.Out : p.IsByRef ? ParamMode.Ref : ParamMode.Value));
        return keys;
    }

    private void DeclareHeader(TypeDeclSym t)
    {
        var scope = TypeNames.ScopeOf(t);
        var file = _c.FileOf(t.Decl);
        var n = _c.DeclOf(t);
        t.TypeParamConstraints = ResolveConstraints(n.TypeParams, n.Constraints, scope, false);
        t.TypeParamClass = ClassFlags(n.TypeParams, n.Constraints);
        // The parameters of a delegate declaration, where `out` cannot be written
        if ((t.Modifiers & Mods.Delegate) != 0 && TypeNames.Refusable(file) && n.DelegateParams != null && n.DelegateParams.Params != null)
        {
            foreach (var p in n.DelegateParams.Params) RefuseParameter(p, false, file);
        }
        if (t.IsEnum)
        {
            t.EnumBase = TypeSym.IntType;
            if (n.Bases != null && n.Bases.Count > 0)
            {
                // The base of an enum is an integral type other than char (CS1008)
                var bt = TypeNames.ResolveType(n.Bases[0], scope);
                if (bt.IsIntegral && bt.Kind != TypeKind.Char) t.EnumBase = bt;
                else if (!bt.IsError) _out.Error("CS1008", "Type byte, sbyte, short, ushort, int, uint, long, or ulong expected", file, n.Bases[0]);
            }
            return;
        }
        DeclareBases(t, n.Bases, scope);
        var parts = PartsOf(t);
        if (parts == null) return;
        foreach (var part in parts) DeclareBases(t, ((TypeDeclSyntax)_c.Member(part.Decl)).Bases, part.Scope);
    }

    // The base list written on a declaration of t, whose names scope resolves: the interfaces t implements, and a base class, which the subset refuses
    private void DeclareBases(TypeDeclSym t, List<TypeSyntax>? bases, TypeScope scope)
    {
        if (bases == null) return;
        var file = _c.Syntax[scope.File];
        foreach (var b in bases)
        {
            // Attribute declarations from --ref (: Attribute). Attributes are used only for name resolution and emit no IL
            if (t.IsRef && b is TypeNameSyntax bn && bn.Name == "Attribute" && (bn.Qualifier == null || bn.Qualifier.Name == "System"))
            {
                t.IsAttribute = true;
                continue;
            }
            var bt = TypeNames.ResolveType(b, scope);
            if (t.IsRef && bt.Decl != null && !bt.Decl.IsInterface && !bt.Decl.IsEnum && t.BaseClass == null)
            {
                // Inheritance of --ref host data classes (host declarations are not diagnosed)
                t.BaseClass = bt.Decl;
                continue;
            }
            if (bt.Kind == TypeKind.Interface) t.Interfaces.Add(bt);
            // `: object` is the same as writing no base
            else if (bt.Kind == TypeKind.Object && !t.IsInterface) continue;
            else if (t.IsInterface)
            {
                if (!bt.IsError) _out.Error("CS0527", "Type '" + bt.Display() + "' in interface list is not an interface", file, b);
            }
            // Semantic: a type has no base class but object. The base is refused where it is written: a user attribute class (inheriting System.Attribute)
            // and another class
            else if (bt.IsBcl && bt.BclKey == "System.Attribute")
            {
                _out.Refuse(Refusal.Syntax("ClassInheritance(System.Attribute)", Reason.Semantic), file, b);
                t.RefusedBase = true;
            }
            else if (!bt.IsError)
            {
                _out.Refuse(Refusal.Syntax("ClassInheritance(" + bt.FullDisplay() + ")", Reason.Semantic), file, b);
                t.RefusedBase = true;
            }
            // A type of the library outside the subset was refused where it was named
            else if (bt.IsBcl && !TypeNames.IsTypeCheckOnlyBcl(bt.BclKey)) t.RefusedBase = true;
        }
    }

    // ---- Member declarations ----

    // A readonly struct cannot be changed after construction: its instance fields are readonly (CS8340) and its instance auto properties have no set accessor (CS8341).
    // Host declarations from --ref are not checked
    private void CheckReadonlyStruct(TypeDeclSym t)
    {
        if (!t.IsStruct || t.IsRef || (t.Modifiers & Mods.Readonly) == 0) return;
        foreach (var m in t.Members)
        {
            if (m.IsStatic) continue;
            if (m.Kind == SymKind.Field && !m.IsReadonly) _out.Error("CS8340", "Instance fields of readonly structs must be readonly.", m.Decl!.Value);
            else if (m.Kind == SymKind.Property && m.IsAuto && m.HasSetter) _out.Error("CS8341", "Auto-implemented instance properties in readonly structs must be readonly.", m.Decl!.Value);
        }
    }

    // `readonly` on a method, a property or an accessor says that the member does not change `this`, so C# takes it once, on an instance member of a struct that could change it:
    // a constructor, an operator and a member outside a struct do not take the modifier (CS0106) and a static member has no `this` (CS8657).
    // Binder and the order pass read these modifiers as that promise, so a misplaced one must not get past here.
    // Host declarations from --ref are not checked
    private void CheckReadonlyPlacement(TypeDeclSym t, MemberSyntax m, Symbol s)
    {
        if (t.IsRef) return;
        var file = _c.FileOf(s.Decl!.Value);
        AccessorSyntax? get = null;
        AccessorSyntax? set = null;
        if (m is PropertySyntax property)
        {
            get = property.Get;
            set = property.Set;
        }
        bool onMember = (s.Modifiers & Mods.Readonly) != 0;
        bool onGet = get != null && (get.Mods & Mods.Readonly) != 0;
        bool onSet = set != null && (set.Mods & Mods.Readonly) != 0;
        if (!t.IsStruct || m is CtorSyntax || m is OperatorSyntax)
        {
            if (onMember) _out.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, m);
            if (onGet) _out.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, get!);
            if (onSet) _out.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, set!);
            return;
        }
        if (m is MethodSyntax)
        {
            if (!onMember || !s.IsStatic) return;
            var types = new List<string>();
            foreach (var p in s.Params!) types.Add(p.Type.Display());
            string typeParams = s.TypeParams != null ? "<" + string.Join(", ", s.TypeParams) + ">" : "";
            _out.Error("CS8657", "Static member '" + t.Name + "." + s.Name + typeParams + "(" + string.Join(", ", types) + ")' cannot be marked 'readonly'.", file, m);
            return;
        }
        string name = t.Name + "." + s.Name;
        if (onMember)
        {
            if (s.IsStatic) _out.Error("CS8657", "Static member '" + name + "' cannot be marked 'readonly'.", file, m);
            else if (s.IsAuto && s.HasSetter) _out.Error("CS8659", "Auto-implemented property '" + name + "' cannot be marked 'readonly' because it has a 'set' accessor.", file, m);
        }
        if (onGet && onSet) _out.Error("CS8661", "Cannot specify 'readonly' modifiers on both accessors of property or indexer '" + name + "'. Instead, put a 'readonly' modifier on the property itself.", file, m);
        else if ((onGet || onSet) && (get == null || set == null)) _out.Error("CS8664", "'" + name + "': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor", file, m);
        if (onGet) CheckReadonlyAccessor(file, s, get!, name);
        if (onSet) CheckReadonlyAccessor(file, s, set!, name);
    }

    // A readonly accessor does not repeat the modifier of its property (CS8660), and it is an accessor that has a `this` it can leave unchanged:
    // a static accessor has no `this` (CS8657), and an init accessor (CS8903) and the set accessor of an auto property (CS8658) exist to write it
    private void CheckReadonlyAccessor(SyntaxFile file, Symbol s, AccessorSyntax acc, string name)
    {
        if ((s.Modifiers & Mods.Readonly) != 0) _out.Error("CS8660", "Cannot specify 'readonly' modifiers on both property or indexer '" + name + "' and its accessor. Remove one of them.", file, acc);
        else if (s.IsStatic) _out.Error("CS8657", "Static member '" + name + "." + acc.Keyword + "' cannot be marked 'readonly'.", file, acc);
        else if (acc.Keyword == "init") _out.Error("CS8903", "'init' accessors cannot be marked 'readonly'. Mark '" + name + "' readonly instead.", file, acc);
        else if (acc.Keyword == "set" && acc.Body == null) _out.Error("CS8658", "Auto-implemented 'set' accessor '" + name + ".set' cannot be marked 'readonly'.", file, acc);
    }

    private void DeclareMembers(TypeDeclSym t)
    {
        var scope = TypeNames.ScopeOf(t);
        var file = _c.FileOf(t.Decl);
        var n = _c.DeclOf(t);
        // The declarations inside the type follow it in the file's declarations (SyntaxFile.Decls)
        int ordinal = t.Decl.Ordinal + 1;
        if (t.IsEnum)
        {
            if (n.Members != null)
            {
                foreach (var m in n.Members)
                {
                    if (m is EnumMemberSyntax em)
                    {
                        var s = new Symbol(SymKind.EnumMember, em.Name, _c.Interner.OfDecl(t, null));
                        s.Id = _c.Ids.Field(t.Id, em.Name);
                        s.Owner = t;
                        s.IsStatic = true;
                        s.IsConst = true;
                        s.Decl = new DeclRef(t.Decl.File, ordinal, DeclRef.Whole);
                        CheckDuplicate(t, s, file, em);
                        t.AddMember(s);
                    }
                    ordinal = SyntaxFile.After(m, ordinal);
                }
            }
            return;
        }
        if (t.IsRecord && n.Positional != null)
        {
            t.RecordParams = new List<ParamSym>();
            var positional = n.Positional.Params != null ? n.Positional.Params : new List<ParamSyntax>();
            for (int i = 0; i < positional.Count; i++)
            {
                var p = positional[i];
                var pt = TypeNames.ResolveParamType(p.Type!, scope);
                var ps = new ParamSym(p.Name, pt);
                ps.Decl = new DeclRef(t.Decl.File, t.Decl.Ordinal, i);
                ps.HasDefault = p.Default != null;
                t.RecordParams.Add(ps);
                var prop = new Symbol(SymKind.Property, p.Name, pt);
                prop.Id = _c.Ids.Property(t.Id, p.Name);
                prop.Owner = t;
                prop.HasGetter = true;
                // Positional properties of a (non-readonly) record struct are writable
                prop.HasSetter = t.DeclKind == TypeDeclKind.RecordStruct && (t.Modifiers & Mods.Readonly) == 0;
                prop.IsInit = true;
                prop.IsAuto = true;
                prop.IsPositional = true;
                prop.Decl = ps.Decl;
                t.AddMember(prop);
            }
            var ctor = new Symbol(SymKind.Ctor, ".ctor", TypeSym.VoidType);
            ctor.Owner = t;
            ctor.Params = t.RecordParams;
            ctor.Id = _c.Ids.Ctor(t.Id, ParamKeys(ctor.Params));
            ctor.IsPositional = true;
            ctor.Decl = new DeclRef(t.Decl.File, t.Decl.Ordinal, DeclRef.ParamList);
            t.AddCtor(ctor);
        }
        DeclarePart(t, t.Decl, n, scope);
        var parts = PartsOf(t);
        if (parts == null) return;
        foreach (var part in parts)
        {
            int members = t.Members.Count;
            int ctors = t.Ctors.Count;
            int refused = t.RefusedMembers.Count;
            DeclarePart(t, part.Decl, (TypeDeclSyntax)_c.Member(part.Decl), part.Scope);
            for (int i = members; i < t.Members.Count; i++) TypeNames.MemberScope(t.Members[i], part.Scope);
            for (int i = ctors; i < t.Ctors.Count; i++) TypeNames.MemberScope(t.Ctors[i], part.Scope);
            for (int i = refused; i < t.RefusedMembers.Count; i++) TypeNames.MemberScope(t.RefusedMembers[i], part.Scope);
        }
    }

    // The members written in the declaration n of t, which is at the declaration position decl and whose names scope resolves
    private void DeclarePart(TypeDeclSym t, DeclRef decl, TypeDeclSyntax n, TypeScope scope)
    {
        if (n.Members == null) return;
        var file = _c.Syntax[scope.File];
        // The declarations inside the type follow it in the file's declarations (SyntaxFile.Decls)
        int ordinal = decl.Ordinal + 1;
        foreach (var m in n.Members)
        {
            var at = new DeclRef(decl.File, ordinal, DeclRef.Whole);
            ordinal = SyntaxFile.After(m, ordinal);
            if (TypeNames.Refusable(file)) RefuseMember(n, m, file);
            switch (m)
            {
                case FieldSyntax field:
                    {
                        TypeSym ft;
                        if (TypeNames.IsVoid(field.Type) && (field.Mods & Mods.Const) == 0)
                        {
                            _out.Error("CS0670", "Field cannot have void type", file, field.Type);
                            ft = TypeSym.ErrorType;
                        }
                        else ft = TypeNames.ResolveType(field.Type, scope);
                        if ((field.Mods & Mods.Const) != 0 && !ft.CanBeConst)
                            _out.Error("CS0283", "The type '" + ft.Display() + "' cannot be declared const", file, field.Type);
                        for (int k = 0; k < field.Vars.Count; k++)
                        {
                            var v = field.Vars[k];
                            var s = new Symbol(SymKind.Field, v.Name, ft);
                            s.Id = _c.Ids.Field(t.Id, v.Name);
                            s.Owner = t;
                            s.IsStatic = (field.Mods & Mods.Static) != 0 || (field.Mods & Mods.Const) != 0;
                            s.IsConst = (field.Mods & Mods.Const) != 0;
                            s.IsReadonly = (field.Mods & Mods.Readonly) != 0 || s.IsConst;
                            s.Decl = new DeclRef(at.File, at.Ordinal, k);
                            s.Modifiers = field.Mods;
                            if (s.IsConst && v.Init == null) _out.Error("CS0145", "A const field requires a value to be provided", file, v);
                            CheckDuplicate(t, s, file, v);
                            t.AddMember(s);
                        }
                        break;
                    }
                case PropertySyntax property:
                    {
                        string name = ImplementedName(property.Interface, property.Name);
                        TypeSym pt;
                        if (TypeNames.IsVoid(property.Type))
                        {
                            _out.Error("CS0547", "'" + t.Name + "." + name + "': property or indexer cannot have void type", file, property);
                            pt = TypeSym.ErrorType;
                        }
                        else pt = TypeNames.ResolveType(property.Type, scope);
                        var get = property.Get;
                        var set = property.Set;
                        var s = new Symbol(SymKind.Property, name, pt);
                        s.Id = _c.Ids.Property(t.Id, name);
                        if (property.Interface != null) s.Implements = TypeNames.ResolveType(property.Interface, scope);
                        s.Owner = t;
                        s.IsStatic = (property.Mods & Mods.Static) != 0;
                        s.Decl = at;
                        s.Modifiers = property.Mods;
                        s.IsExpressionBodied = property.ExpressionBodied;
                        s.IsBodiless = !property.ExpressionBodied && (get != null || set != null) && (get == null || get.Body == null) && (set == null || set.Body == null);
                        s.SetterFirst = get != null && set != null && set.First < get.First;
                        s.HasGetter = get != null;
                        s.HasSetter = set != null && set.Keyword != "init";
                        s.IsInit = set != null && set.Keyword == "init";
                        bool getAuto = get != null && get.Body == null;
                        bool setAuto = set == null || set.Body == null;
                        s.IsAuto = getAuto && setAuto && !t.IsInterface;
                        if (t.IsInterface) s.IsAuto = false;
                        CheckReadonlyPlacement(t, property, s);
                        CheckDuplicate(t, s, file, property);
                        t.AddMember(s);
                        break;
                    }
                // Runtime: a delegate is one closure, with no multicast. An event is refused where it is written (an explicit implementation of one too),
                // and declares its fields, of the type it is written with: their initial values and its accessors bind for what they report (TypeDeclSym.RefusedMembers),
                // and what adds or removes a handler is an error that is not reported
                case EventSyntax ev:
                    {
                        if (TypeNames.Refusable(file)) _out.Refuse(Refusal.Syntax("EventDeclaration", Reason.Runtime), file, ev);
                        var et = TypeNames.ResolveType(ev.Type, scope);
                        var implemented = ev.Interface != null ? TypeNames.ResolveType(ev.Interface, scope) : null;
                        for (int k = 0; k < ev.Vars.Count; k++)
                        {
                            string name = ImplementedName(ev.Interface, ev.Vars[k].Name);
                            var s = new Symbol(SymKind.Field, name, et);
                            s.Id = _c.Ids.Field(t.Id, name);
                            s.Owner = t;
                            s.IsStatic = (ev.Mods & Mods.Static) != 0;
                            s.Decl = new DeclRef(at.File, at.Ordinal, k);
                            s.Modifiers = ev.Mods;
                            s.IsEvent = true;
                            s.Implements = implemented;
                            CheckDuplicate(t, s, file, ev.Vars[k]);
                            t.AddMember(s);
                            if ((ev.Add != null || ev.Remove != null) && TypeNames.Refusable(file)) t.RefusedMembers.Add(s);
                        }
                        break;
                    }
                // Semantic: an indexer symbol is not implemented. An indexer is refused where it is written (an explicit implementation as one), and declares its type
                // and parameters: its accessors bind for what they report (TypeDeclSym.RefusedMembers). The indexers of a type are one member, named by the first of them:
                // what an element of it gives is an error that is not reported
                case IndexerSyntax indexer:
                    {
                        if (TypeNames.Refusable(file) && indexer.Interface == null)
                        {
                            bool inStruct = n.Kind == DeclKinds.Struct || n.Kind == DeclKinds.RecordStruct;
                            _out.Refuse(Refusal.Syntax(inStruct ? "StructMember(IndexerDeclaration)" : "member: IndexerDeclaration", Reason.Semantic), file, indexer);
                        }
                        string name = ImplementedName(indexer.Interface, TypeFacts.IndexerName);
                        TypeSym it;
                        if (TypeNames.IsVoid(indexer.Type))
                        {
                            _out.Error("CS0620", "Indexers cannot have void type", file, indexer);
                            it = TypeSym.ErrorType;
                        }
                        else it = TypeNames.ResolveType(indexer.Type, scope);
                        var s = new Symbol(SymKind.Property, name, it);
                        s.Id = _c.Ids.Property(t.Id, name);
                        s.Owner = t;
                        s.Decl = at;
                        s.Modifiers = indexer.Mods;
                        s.Params = Params(indexer.Params, scope, at, false);
                        if (indexer.Interface != null) s.Implements = TypeNames.ResolveType(indexer.Interface, scope);
                        s.HasGetter = indexer.Get != null;
                        s.HasSetter = indexer.Set != null;
                        if (!t.ByName.ContainsKey(name)) t.AddMember(s);
                        if (TypeNames.Refusable(file)) t.RefusedMembers.Add(s);
                        break;
                    }
                case MethodSyntax method:
                    {
                        var s = new Symbol(SymKind.Method, ImplementedName(method.Interface, method.Name), TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = (method.Mods & Mods.Static) != 0;
                        s.Decl = at;
                        s.Modifiers = method.Mods;
                        s.HasBody = method.Body != null;
                        List<bool>? structFlags = null;
                        if (method.TypeParams != null)
                        {
                            s.TypeParams = new List<string>();
                            structFlags = new List<bool>();
                            for (int i = 0; i < method.TypeParams.Count; i++)
                            {
                                s.TypeParams.Add(method.TypeParams[i].Name);
                                structFlags.Add((Constraints.Flags(method.TypeParams, method.Constraints, i) & 2) != 0);
                            }
                        }
                        var mscope = scope.WithMethodTypeParams(s.TypeParams, structFlags);
                        if (s.TypeParams != null)
                        {
                            s.TypeParamConstraints = ResolveConstraints(method.TypeParams, method.Constraints, mscope, true);
                            s.TypeParamClass = ClassFlags(method.TypeParams, method.Constraints);
                        }
                        s.Type = TypeNames.ResolveReturnType(method.Return, mscope);
                        s.Params = Params(method.Params, mscope, at, true);
                        if (method.Interface != null) s.Implements = TypeNames.ResolveType(method.Interface, scope);
                        s.Id = _c.Ids.Method(t.Id, s.Name, s.TypeParams != null ? s.TypeParams.Count : 0, ParamKeys(s.Params));
                        // The two declarations of a partial method (of a partial type, which is refused) are one method: the declaration with the body declares it
                        var partial = (method.Mods & Mods.Partial) != 0 ? OtherPartial(t, s) : null;
                        if (partial != null)
                        {
                            if (s.HasBody)
                            {
                                partial.Decl = at;
                                partial.HasBody = true;
                                partial.Params = s.Params;
                                partial.Modifiers = method.Mods;
                                TypeNames.MemberScope(partial, scope);
                            }
                            break;
                        }
                        CheckReadonlyPlacement(t, method, s);
                        if (s.Params.Count > 0 && s.Params[0].IsThis)
                        {
                            s.IsExtension = true;
                            if (!_c.Symbols.Extensions.TryGetValue(s.Name, out var list))
                            {
                                list = new List<Symbol>();
                                _c.Symbols.Extensions[s.Name] = list;
                            }
                            list.Add(s);
                        }
                        // --ref host declarations are not diagnosed
                        // override / virtual / abstract are refused where the member is declared (RefuseMember)
                        var sameName = t.Lookup(s.Name);
                        if (sameName != null)
                        {
                            foreach (var other in sameName)
                            {
                                // An override inherits the base signature (including type argument constraints), so it is not compared here (override is outside the subset)
                                if (other.Kind == SymKind.Method && other.Id == s.Id && (method.Mods & Mods.Override) == 0 && !(other.Decl != null && (other.Modifiers & Mods.Override) != 0))
                                {
                                    _out.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + s.Name + "' with the same parameter types", file, method);
                                    break;
                                }
                            }
                        }
                        t.AddMember(s);
                        break;
                    }
                case CtorSyntax ctor:
                    {
                        var s = new Symbol(SymKind.Ctor, ".ctor", TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = (ctor.Mods & Mods.Static) != 0;
                        s.Decl = at;
                        s.Modifiers = ctor.Mods;
                        s.HasBody = ctor.Body != null;
                        s.Params = Params(ctor.Params, scope, at, false);
                        s.Id = _c.Ids.Ctor(t.Id, ParamKeys(s.Params));
                        CheckReadonlyPlacement(t, ctor, s);
                        if (s.IsStatic)
                        {
                            _out.Refuse(Refusal.Syntax("StaticConstructor", Reason.Semantic), file, ctor);
                            if (TypeNames.Refusable(file)) t.RefusedMembers.Add(s);
                            break;
                        }
                        foreach (var other in t.Ctors)
                        {
                            if (other.Id == s.Id)
                            {
                                _out.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + t.Name + "' with the same parameter types", file, ctor);
                                break;
                            }
                        }
                        t.AddCtor(s);
                        break;
                    }
                // Runtime: the GC has no finalization. The destructor is the method Finalize, which no program can call
                case DestructorSyntax destructor:
                    {
                        if (!TypeNames.Refusable(file)) break;
                        _out.Refuse(Refusal.Syntax("DestructorDeclaration", Reason.Runtime), file, destructor);
                        var s = new Symbol(SymKind.Method, "Finalize", TypeSym.VoidType);
                        s.Owner = t;
                        s.Decl = at;
                        s.Modifiers = destructor.Mods;
                        s.HasBody = destructor.Body != null;
                        s.Params = new List<ParamSym>();
                        s.Id = _c.Ids.Method(t.Id, s.Name, 0, ParamKeys(s.Params));
                        t.RefusedMembers.Add(s);
                        break;
                    }
                case OperatorSyntax op:
                    {
                        var s = new Symbol(SymKind.Method, "op_" + TypeNames.OperatorName(op.Op, op.Params == null ? 0 : op.Params.Count), TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = true;
                        s.Decl = at;
                        s.Modifiers = op.Mods;
                        s.Operator = op.Op;
                        s.HasBody = op.Body != null;
                        s.Type = TypeNames.ResolveReturnType(op.Return, scope);
                        s.Params = Params(op.Params, scope, at, true);
                        // An operator is the method of its metadata name (op_Addition), as in C#. A conversion operator is also told apart by the type it converts to
                        var keys = ParamKeys(s.Params);
                        if (IsConversion(op.Op)) keys.Add(new ParamKey(s.Type.Id, ParamMode.Value));
                        s.Id = _c.Ids.Method(t.Id, s.Name, 0, keys);
                        CheckReadonlyPlacement(t, op, s);
                        if (!t.IsInterface) CheckOperator(t, op, s);
                        t.AddMember(s);
                        break;
                    }
            }
        }
    }

    // A user-defined operator of a class or struct is public and static (CS0558), returns a value (CS0590),
    // and takes the containing type (or its T?): as its parameter when unary (CS0562), as one of its parameters when binary (CS0563).
    // An interface operator is a static abstract member, which tcs does not support
    private void CheckOperator(TypeDeclSym t, OperatorSyntax m, Symbol s)
    {
        var file = _c.FileOf(s.Decl!.Value);
        if ((m.Mods & Mods.Public) == 0 || (m.Mods & Mods.Static) == 0)
        {
            var types = new List<string>();
            foreach (var p in s.Params!) types.Add(p.Type.Display());
            _out.Error("CS0558", "User-defined operator '" + t.Name + ".operator " + m.Op + "(" + string.Join(", ", types) + ")' must be declared static and public", file, m);
        }
        if (s.Type.Kind == TypeKind.Void) _out.Error("CS0590", "User-defined operators cannot return void", file, m);
        bool takesOwner = false;
        foreach (var p in s.Params!)
        {
            if (p.Type.IsError || TypeFacts.UnwrapNullable(p.Type).Decl == t) takesOwner = true;
        }
        // A conversion converts from or to the containing type (CS0556)
        if (IsConversion(m.Op))
        {
            if (!takesOwner && !s.Type.IsError && TypeFacts.UnwrapNullable(s.Type).Decl != t) _out.Error("CS0556", "User-defined conversion must convert to or from the enclosing type", file, m);
            return;
        }
        if (takesOwner) return;
        if (s.Params!.Count == 1) _out.Error("CS0562", "The parameter of a unary operator must be the containing type", file, m);
        else if (s.Params.Count == 2) _out.Error("CS0563", "One of the parameters of a binary operator must be the containing type", file, m);
    }

    // where T : class on each type parameter (bit 1 of its constraint flags)
    private static List<bool> ClassFlags(List<TypeParamSyntax>? typeParams, List<ConstraintSyntax>? constraints)
    {
        var result = new List<bool>();
        if (typeParams == null) return result;
        for (int i = 0; i < typeParams.Count; i++) result.Add((Constraints.Flags(typeParams, constraints, i) & 1) != 0);
        return result;
    }

    // The constraint types of each type parameter. methodParams: typeParams are the type parameters of a method (a constraint can also name the containing type's)
    private List<List<TypeSym>> ResolveConstraints(List<TypeParamSyntax>? typeParams, List<ConstraintSyntax>? constraints, TypeScope scope, bool methodParams)
    {
        var result = new List<List<TypeSym>>();
        if (typeParams == null) return result;
        for (int i = 0; i < typeParams.Count; i++)
        {
            var list = new List<TypeSym>();
            var types = Constraints.Types(typeParams, constraints, i);
            if (types != null)
            {
                foreach (var c in types) list.Add(TypeNames.ResolveType(c, scope));
            }
            result.Add(list);
        }
        var path = new List<int>();
        var done = new HashSet<int>();
        for (int i = 0; i < typeParams.Count; i++) DropCircularConstraints(i, typeParams, result, methodParams, path, done, _c.Syntax[scope.File]);
        return result;
    }

    // A constraint that leads back to a type parameter on the current path through the type parameters of the same declaration is CS0454.
    // Like C#, the walk follows declaration order, reports such a constraint at the type parameter it names, and drops it,
    // so walks over the constraints in binding (conversions, member lookup) end
    private void DropCircularConstraints(int i, List<TypeParamSyntax> typeParams, List<List<TypeSym>> constraints, bool methodParams, List<int> path, HashSet<int> done, SyntaxFile file)
    {
        if (done.Contains(i)) return;
        path.Add(i);
        var kept = new List<TypeSym>();
        foreach (var c in constraints[i])
        {
            if (c.Kind == TypeKind.TypeParam && c.IsMethodParam == methodParams)
            {
                if (path.Contains(c.Index))
                {
                    _out.Error("CS0454", "Circular constraint dependency involving '" + typeParams[c.Index].Name + "' and '" + typeParams[i].Name + "'", file, typeParams[c.Index]);
                    continue;
                }
                DropCircularConstraints(c.Index, typeParams, constraints, methodParams, path, done, file);
            }
            kept.Add(c);
        }
        constraints[i] = kept;
        path.RemoveAt(path.Count - 1);
        done.Add(i);
    }


    // An interface must not inherit itself (CS0529)
    // As in C#, each base of an interface that leads back to it is reported on that interface and dropped, so later passes see an acyclic hierarchy
    // A cycle left in Interfaces would not end walks over the bases (Implements), and monomorphization would expand I<T> : I<I<T>> without end
    private void CheckInterfaceCycles()
    {
        var owners = new List<TypeDeclSym>();
        var cyclic = new List<TypeSym>();
        foreach (var t in _c.Symbols.Types)
        {
            if (!t.IsInterface) continue;
            foreach (var bt in t.Interfaces)
            {
                if (bt.Decl == null || !DependsOn(bt.Decl, t, new HashSet<TypeDeclSym>())) continue;
                _out.Error("CS0529", "Inherited interface '" + bt.Display() + "' causes a cycle in the interface hierarchy of '" + t.SelfType().Display() + "'", t.Decl);
                owners.Add(t);
                cyclic.Add(bt);
            }
        }
        // Dropped only after every interface is checked, since each check follows the bases as declared
        for (int i = 0; i < owners.Count; i++) owners[i].Interfaces.Remove(cyclic[i]);
    }

    // Whether from is target or depends on it
    // As in C#, an interface depends on its base interfaces whatever their type arguments are, and a type depends on the type it is nested in
    private static bool DependsOn(TypeDeclSym from, TypeDeclSym target, HashSet<TypeDeclSym> visited)
    {
        if (from == target) return true;
        if (!visited.Add(from)) return false;
        if (from.IsInterface)
        {
            foreach (var bt in from.Interfaces)
            {
                if (bt.Decl != null && DependsOn(bt.Decl, target, visited)) return true;
            }
        }
        return from.Outer != null && DependsOn(from.Outer, target, visited);
    }

    // If a struct's instance fields (including auto property backing fields) contain the struct itself, the value size is undetermined (CS0523)
    private void CheckStructCycles()
    {
        foreach (var t in _c.Symbols.Types)
        {
            if (!t.IsStruct) continue;
            foreach (var m in t.Members)
            {
                if (!IsInstanceStorage(m)) continue;
                var ft = StructOf(m.Type);
                if (ft != null && ReachesStruct(ft, t, new HashSet<TypeDeclSym>()))
                {
                    _out.Error("CS0523", "Struct member '" + t.Name + "." + m.Name + "' of type '" + m.Type.Display() + "' causes a cycle in the struct layout", m.Decl!.Value);
                    break;
                }
            }
        }
    }

    private static bool IsInstanceStorage(Symbol m) =>
        !m.IsStatic && !m.IsConst && (m.Kind == SymKind.Field || m.Kind == SymKind.Property && m.IsAuto);

    private static TypeDeclSym? StructOf(TypeSym t)
    {
        if (t.Kind == TypeKind.Nullable) return StructOf(t.Elem);
        if (t.Decl != null && t.Decl.IsStruct) return t.Decl;
        return null;
    }

    private static bool ReachesStruct(TypeDeclSym from, TypeDeclSym target, HashSet<TypeDeclSym> visited)
    {
        if (from == target) return true;
        if (!visited.Add(from)) return false;
        foreach (var m in from.Members)
        {
            if (!IsInstanceStorage(m)) continue;
            var ft = StructOf(m.Type);
            if (ft != null && ReachesStruct(ft, target, visited)) return true;
        }
        return false;
    }

    // at is the declaration of s, a member of t, written in file
    private void CheckDuplicate(TypeDeclSym t, Symbol s, SyntaxFile file, Syntax at)
    {
        var existing = t.Lookup(s.Name);
        if (existing != null)
            _out.Error("CS0102", "The type '" + t.Name + "' already contains a definition for '" + s.Name + "'", file, at);
    }

    // The parameters written on the declaration decl, which is written in scope.File
    // outAllowed: the parameters are of a method or an operator, where `out` can be written
    private List<ParamSym> Params(List<ParamSyntax>? written, TypeScope scope, DeclRef decl, bool outAllowed)
    {
        var result = new List<ParamSym>();
        if (written == null) return result;
        for (int i = 0; i < written.Count; i++)
        {
            var p = written[i];
            var pt = TypeNames.ResolveParamType(p.Type!, scope);
            var ps = new ParamSym(p.Name, pt);
            ps.IsOut = (p.Mods & Mods.Out) != 0;
            ps.IsByRef = (p.Mods & Mods.Out) != 0 || (p.Mods & Mods.Ref) != 0 || (p.Mods & Mods.In) != 0;
            ps.IsThis = (p.Mods & Mods.This) != 0;
            ps.IsParams = (p.Mods & Mods.Params) != 0;
            ps.Decl = new DeclRef(decl.File, decl.Ordinal, i);
            ps.HasDefault = p.Default != null;
            // Runtime: IL has no managed references (an out parameter is a value the call returns)
            if ((p.Mods & Mods.Ref) != 0) _out.Refuse(Refusal.Syntax("RefParameter", Reason.Runtime), _c.Syntax[scope.File], p);
            if ((p.Mods & Mods.In) != 0) _out.Refuse(Refusal.Syntax("InParameter", Reason.Runtime), _c.Syntax[scope.File], p);
            if ((p.Mods & Mods.Params) != 0) _out.Refuse(Refusal.Syntax("ParamsParameter", Reason.Semantic), _c.Syntax[scope.File], p);
            if (TypeNames.Refusable(_c.Syntax[scope.File])) RefuseParameter(p, outAllowed, _c.Syntax[scope.File]);
            result.Add(ps);
        }
        return result;
    }

    // A struct none of whose instance fields and auto properties can be written after it is made (IsImmutable)
    private static void MarkImmutable(TypeDeclSym t)
    {
        if (t.IsStruct)
        {
            bool immutable = (t.Modifiers & Mods.Readonly) != 0;
            if (!immutable)
            {
                immutable = true;
                foreach (var m in t.Members)
                {
                    if (m.IsStatic) continue;
                    if (m.Kind == SymKind.Field && !m.IsReadonly) immutable = false;
                    if (m.Kind == SymKind.Property && m.IsAuto && m.HasSetter) immutable = false;
                }
            }
            t.IsImmutable = immutable;
        }
    }

    // ---- host names ----

    // The host binds a --ref declaration by its host name: a type by its path (Names.HostPath), a field of a data class or a struct by its name in the layout,
    // and a member the program reaches (one that is not private) by its name in its type; the C output binds such a host function or value by its C symbol (Names.CHost).
    // None of these is injective (Gfx and GFX are gfx, DrawRect and draw_rect are draw_rect, a.b_c.d and a.b.c_d are tcs_host_a_b_c_d),
    // so a declaration whose host name another --ref declaration already has is refused where it is declared.
    // An enum has the path of what contains it and binds its members within itself. Overloads (one C# name) are refused where they are called (MethodOverload)
    private void CheckHostNames()
    {
        var paths = new Dictionary<string, TypeDeclSym>();
        var symbols = new Dictionary<string, Symbol>();
        foreach (var t in _c.Symbols.Types)
        {
            if (!t.IsRef) continue;
            string path = Names.HostPath(t);
            if (!t.IsEnum)
            {
                TypeDeclSym? same;
                if (paths.TryGetValue(path, out same)) _out.Refuse(HostNameCollision(path, same.SelfType().FullDisplay()), t.Decl);
                else paths[path] = t;
            }
            var layout = new Dictionary<string, Symbol>();
            var reached = new Dictionary<string, Symbol>();
            foreach (var m in t.Members)
            {
                if (!m.IsDeclared) continue;
                if (!m.IsStatic && !m.IsConst && (m.Kind == SymKind.Field || m.Kind == SymKind.Property && !m.IsCustomProperty))
                {
                    Claim(layout, Names.Member(m), m);
                    continue;
                }
                if (m.IsPrivate) continue;
                foreach (var text in ReachedTexts(m))
                {
                    if (!Claim(reached, text, m) || t.IsEnum) continue;
                    // Of one path, the same C symbol is the same text, refused by Claim
                    var symbol = Names.CHost(path + "." + text);
                    Symbol? other;
                    if (symbols.TryGetValue(symbol, out other) && Names.HostPath(other.Owner!) != path) _out.Refuse(HostCSymbolCollision(symbol, MemberDisplay(other)), m.Decl!.Value);
                    else symbols[symbol] = m;
                }
            }
        }
    }

    // false: another member of the type has the text (refused unless the two are overloads)
    private bool Claim(Dictionary<string, Symbol> texts, string text, Symbol m)
    {
        Symbol? other;
        if (!texts.TryGetValue(text, out other))
        {
            texts[text] = m;
            return true;
        }
        if (!(m.Kind == SymKind.Method && other.Kind == SymKind.Method && m.Name == other.Name)) _out.Refuse(HostNameCollision(text, MemberDisplay(other)), m.Decl!.Value);
        return false;
    }

    // The texts the host binds a member the program reaches by: its host name, or for a property reached through its accessors, theirs
    private static List<string> ReachedTexts(Symbol m)
    {
        var texts = new List<string>();
        if (m.IsCustomProperty)
        {
            if (m.HasGetter) texts.Add(Names.Getter(m));
            if (m.HasSetter || m.IsInit) texts.Add(Names.Setter(m));
        }
        else if (m.Kind == SymKind.Method && m.Operator == "") texts.Add(Names.Method(m));
        else if (m.Kind == SymKind.Field || m.Kind == SymKind.Property || m.Kind == SymKind.EnumMember) texts.Add(Names.Member(m));
        return texts;
    }

    // Runtime: the host binds --ref declarations by their host names
    private static Refusal HostNameCollision(string name, string other) => Refusal.Syntax("HostNameCollision(" + name + ", " + other + ")", Reason.Runtime);

    // Runtime: the C output binds a host function or value by its C symbol (the tcs VM binds it by its host name)
    private static Refusal HostCSymbolCollision(string symbol, string other) => Refusal.Syntax("HostCSymbolCollision(" + symbol + ", " + other + ")", Reason.Runtime, Outputs.C);

    private static string MemberDisplay(Symbol m) => m.Owner!.SelfType().FullDisplay() + "." + m.Name;

    // ---- access ----

    // A member written private, or written with no access modifier in a class or a struct, is private.
    // The members of an interface and of an enum, and the positional members of a record, are public
    private static void MarkPrivate(TypeDeclSym t)
    {
        if (t.IsInterface || t.IsEnum) return;
        foreach (var m in t.Members)
        {
            if (!m.IsDeclared || m.IsPositional) continue;
            m.IsPrivate = (m.Modifiers & Mods.Private) != 0 || (m.Modifiers & (Mods.Public | Mods.Internal | Mods.Protected)) == 0;
        }
    }
}
