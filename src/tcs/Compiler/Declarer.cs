using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Context for resolving types (position within a declaration)
public sealed class TypeScope
{
    public TypeDeclSym? Type;
    public string Namespace;
    public List<string> Usings;
    // Namespace in which each Usings element was written ("" is the compilation unit). Used to search extension methods from the inner scope outward
    public List<string>? UsingLevels;
    public List<string>? MethodTypeParams;
    // where T : struct of method type arguments (same order as MethodTypeParams)
    public List<bool>? MethodTypeParamStruct;
    // The file the syntax being resolved is written in
    public SyntaxFile File;
    // using X = A.B;
    public Dictionary<string, string>? Aliases;

    public TypeScope(SyntaxFile file, string ns, List<string> usings)
    {
        File = file;
        Namespace = ns;
        Usings = usings;
    }

    public TypeScope WithType(TypeDeclSym t)
    {
        var s = new TypeScope(File, Namespace, Usings);
        s.UsingLevels = UsingLevels;
        s.Type = t;
        s.MethodTypeParams = MethodTypeParams;
        s.MethodTypeParamStruct = MethodTypeParamStruct;
        s.Aliases = Aliases;
        return s;
    }

    public TypeScope WithMethodTypeParams(List<string>? tps)
    {
        var s = new TypeScope(File, Namespace, Usings);
        s.UsingLevels = UsingLevels;
        s.Type = Type;
        s.MethodTypeParams = tps;
        s.Aliases = Aliases;
        return s;
    }

    public TypeScope WithMethodTypeParams(List<string>? tps, List<bool>? structs)
    {
        var s = WithMethodTypeParams(tps);
        s.MethodTypeParamStruct = structs;
        return s;
    }
}

// A declaration of a partial type after its first: where it is written, and the scope that resolves the names written in it
public sealed class TypePart
{
    public readonly DeclRef Decl;
    public readonly TypeScope Scope;

    public TypePart(DeclRef decl, TypeScope scope)
    {
        Decl = decl;
        Scope = scope;
    }
}

// Declarations of the whole program
public sealed class Compilation : DeclPlaces
{
    // The files of the compile, in their order (the order of the diagnostics), and the syntax of each (same order)
    public List<SourceFile> Files = new List<SourceFile>();
    public List<SyntaxFile> Syntax = new List<SyntaxFile>();
    public Diagnostics Diags = new Diagnostics();
    public List<TypeDeclSym> Types = new List<TypeDeclSym>();
    // Every type of the compile is made once, here
    public readonly TypeTable Interner;
    // The identities of the entities (the session's)
    public readonly Identity Ids;
    // The types the program declares, by full name and type parameter count (TypeKey: `Box` and `Box<T>` are two types)
    public Dictionary<string, TypeDeclSym> TypesByFullName = new Dictionary<string, TypeDeclSym>();

    /// <summary>TypesByFullName の key: 名前と、generic なら type parameter の数 (`N.Box`1`)。</summary>
    public static string TypeKey(string full, int arity) => arity == 0 ? full : full + "`" + arity;

    // The key the type full declared in file has in TypesByFullName. The library's System.ValueTuple of each arity is the tuple of that many elements,
    // which tuple syntax names and a name does not (TypeTable.TupleKey)
    public static string DeclKey(SourceFile file, string full, int arity) => file.IsLibrary && full == "System.ValueTuple" ? TypeTable.TupleKey(arity) : TypeKey(full, arity);

    public HashSet<string> Namespaces = new HashSet<string>();
    // Type resolution context per type declaration
    // Extension methods of static classes (by name)
    public Dictionary<string, List<Symbol>> Extensions = new Dictionary<string, List<Symbol>>();
    // The bodies of the program after binding
    public Bodies Bodies = new Bodies();
    // What the program names of the host (the types and members of --ref declarations), in the order binding found them
    public List<HostUse> HostUses = new List<HostUse>();
    // The libraries the program uses: those a source of the program imports with a using, and those a name written in a source or a --ref declaration resolves into.
    // Every library is declared, so that the symbol table does not depend on bodies; only these have their bodies bound and their declarations output.
    // This is what the program's text and binding found, not a part of the symbol table
    public readonly HashSet<SourceFile> UsedLibraries = new HashSet<SourceFile>();

    public Compilation(Identity ids)
    {
        Interner = new TypeTable(TypesByFullName);
        Ids = ids;
    }

    // An error at the syntax at, which is written in file
    public void Error(string code, string message, SyntaxFile file, Syntax at)
    {
        Diags.Error(code, message, file.Source, file.Pos(at));
    }

    public void Refuse(Refusal r, SyntaxFile file, Syntax at)
    {
        Diags.Refuse(r, file.Source, file.Pos(at));
    }

    // An error at the declaration at
    public void Error(string code, string message, DeclRef at)
    {
        Diags.Error(code, message, File(at), Pos(at));
    }

    public void Refuse(Refusal r, DeclRef at)
    {
        Diags.Refuse(r, File(at), Pos(at));
    }

    // ---- what a declaration position (DeclRef) points at ----

    public SyntaxFile FileOf(DeclRef d) => Syntax[d.File];

    // The declaration d is a part of, as SyntaxFile.Decls has it (of a field's declarator, its field declaration)
    public MemberSyntax Member(DeclRef d) => Syntax[d.File].Decls[d.Ordinal];

    // The syntax d points at
    public Syntax Node(DeclRef d)
    {
        var m = Member(d);
        if (d.Part == DeclRef.Whole) return m;
        switch (m)
        {
            case FieldSyntax field:
                return field.Vars[d.Part];
            case MethodSyntax method:
                return method.Params![d.Part];
            case CtorSyntax ctor:
                return ctor.Params![d.Part];
            case OperatorSyntax op:
                return op.Params![d.Part];
        }
        var positional = ((TypeDeclSyntax)m).Positional!;
        return d.Part == DeclRef.ParamList ? positional : positional.Params![d.Part];
    }

    // The declaration of a member, a positional parameter list or a positional parameter (null: a member of a built-in type)
    public Syntax? DeclOf(Symbol m) => m.Decl != null ? Node(m.Decl.Value) : null;

    public TypeDeclSyntax DeclOf(TypeDeclSym t) => (TypeDeclSyntax)Member(t.Decl);

    // The byte offsets in its file of the initial value written on the field or the property m; InitEnd is 0 when it has none
    public int InitPos(Symbol m)
    {
        var init = InitOf(m);
        return init != null ? FileOf(m.Decl!.Value).Pos(init) : 0;
    }

    public int InitEnd(Symbol m)
    {
        var init = InitOf(m);
        return init != null ? FileOf(m.Decl!.Value).End(init) : 0;
    }

    private ExprSyntax? InitOf(Symbol m)
    {
        var decl = DeclOf(m);
        if (decl is VarDeclaratorSyntax v) return v.Init;
        if (decl is PropertySyntax p) return p.Init;
        return null;
    }

    public SourceFile File(DeclRef d) => Files[d.File];

    // A name written in the file from resolves to the type decl: a library's type named in a source of the program, or in a --ref declaration whose values
    // the program receives (a tuple a host method returns), makes the program use that library. A name a library writes uses nothing
    public void UseLibrary(SyntaxFile from, TypeDeclSym? decl)
    {
        if (decl == null || from.Source.IsLibrary) return;
        var file = File(decl.Decl);
        if (file.IsLibrary) UsedLibraries.Add(file);
    }

    // A tuple of count elements written in the file from is a value of the library's System.ValueTuple
    public void UseTuple(SyntaxFile from, int count) => UseLibrary(from, Interner.TupleDecl(count));

    // Where a diagnostic at the declaration is reported
    public int Pos(DeclRef d) => FileOf(d).Pos(Node(d));
}

// A type or a member of the host (a --ref declaration) that the program names: where it is written, how deep the name is nested in what is written around it
// (of two names at one position the outer one comes first), and the member (Sym) or the type (Type)
public sealed class HostUse
{
    public SourceFile File;
    public int Pos;
    public int Depth;
    public Symbol? Sym;
    public TypeSym? Type;

    public HostUse(SourceFile file, int pos, int depth, Symbol? sym, TypeSym? type)
    {
        File = file;
        Pos = pos;
        Depth = depth;
        Sym = sym;
        Type = type;
    }
}

public sealed class Declarer
{
    private readonly Compilation _c;
    // The scope of each declared type, which the names written in it are resolved in
    private readonly Dictionary<TypeDeclSym, TypeScope> _scopes = new Dictionary<TypeDeclSym, TypeScope>();
    // The declarations of a partial type after its first, in the order they are written (a type written once has none)
    private readonly Dictionary<TypeDeclSym, List<TypePart>> _parts = new Dictionary<TypeDeclSym, List<TypePart>>();
    // The scope of a member written in such a later declaration
    private readonly Dictionary<Symbol, TypeScope> _memberScopes = new Dictionary<Symbol, TypeScope>();
    // How deep the type syntax being resolved is nested in the type syntax around it
    private int _typeDepth;
    private Dictionary<string, string>? _aliases;

    public Declarer(Compilation c)
    {
        _c = c;
    }

    // global usings of all files (excluding aliases)
    public List<string> GlobalUsings = new List<string>();

    public void DeclareAll()
    {
        foreach (var file in _c.Syntax)
        {
            if (file.Root.Usings == null) continue;
            foreach (var n in file.Root.Usings)
            {
                if (n.Global && n.Alias == "")
                {
                    string u = n.Static ? StaticUsingPrefix + n.Name : n.Name;
                    if (!GlobalUsings.Contains(u)) GlobalUsings.Add(u);
                }
            }
        }
        for (int i = 0; i < _c.Syntax.Count; i++)
        {
            var file = _c.Syntax[i];
            var usings = new List<string>();
            var levels = new List<string>();
            CollectUsings(file.Root.Usings, usings, levels, "");
            foreach (var g in GlobalUsings)
            {
                if (usings.Contains(g)) continue;
                usings.Add(g);
                levels.Add("");
            }
            _aliases = CollectAliases(file.Root.Usings, null);
            CollectMembers(i, file.Root.Members, 0, "", usings, levels, null);
        }
        foreach (var t in _c.Types) DeclareHeader(t);
        CheckInterfaceCycles();
        foreach (var t in _c.Types) DeclareMembers(t);
        foreach (var t in _c.Types) MarkPrivate(t);
        foreach (var t in _c.Types) CheckReadonlyStruct(t);
        foreach (var t in _c.Types) MarkImmutable(t);
        CheckHostNames();
        CheckStructCycles();
        foreach (var t in _c.Types)
        {
            if (Refusable(_c.FileOf(t.Decl))) CheckImplementations(t);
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
            if (i.Decl != null && i.Decl.IsRef) _c.Refuse(Refusal.Syntax("RefInterfaceImplementation(" + i.FullDisplay() + ")", Reason.Runtime, Outputs.C), _c.FileOf(t.Decl), BaseTypeNode(_c.DeclOf(t), i.Decl));
        }
        // A refused base of the type can implement the members, which the symbol table does not have
        if (!t.IsInterface && !t.IsEnum && !t.RefusedBase) CheckInterfaceMembers(t);
        foreach (var m in t.Members)
        {
            // Runtime: the host calls a method of a --ref interface by its C# name, so a type implements one method of each name of it
            if (m.Kind == SymKind.Method && _c.DeclOf(m) is MethodSyntax && Subset.ImplementsRefInterfaceOverload(t, m)) _c.Refuse(Refusal.Syntax("MethodOverload", Reason.Runtime), m.Decl!.Value);
        }
        // Records with a Utf8Bytes field are left out (.NET record value equality compares the byte[] inside Utf8Bytes by reference)
        if (t.IsRecord && Subset.HasUtf8BytesField(t.SelfType())) _c.Refuse(Refusal.Syntax("Utf8BytesInRecord", Reason.Semantic), t.Decl);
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
                _c.Error("CS0535", "'" + t.Name + "' does not implement interface member '" + shown + "'", t.Decl);
            }
        }
    }

    public const string StaticUsingPrefix = "static:";

    // Types imported with using static (names that are not found are skipped)
    public List<TypeDeclSym> StaticUsingTypes(TypeScope scope)
    {
        var result = new List<TypeDeclSym>();
        foreach (var u in scope.Usings)
        {
            if (!u.StartsWith(StaticUsingPrefix)) continue;
            string name = u.Replace(StaticUsingPrefix, "");
            if (_c.TypesByFullName.TryGetValue(name, out var t)) result.Add(t);
        }
        return result;
    }

    // The using directives written (of a file or of a namespace), other than aliases
    public static void CollectUsings(List<UsingSyntax>? written, List<string> usings, List<string> levels, string level)
    {
        if (written == null) return;
        foreach (var n in written)
        {
            if (n.Alias == "")
            {
                // using static entries go in the same list with a "static:" prefix (so they do not match namespace usings)
                usings.Add(n.Static ? StaticUsingPrefix + n.Name : n.Name);
                levels.Add(level);
            }
        }
    }

    // Alias of using X = A.B; among the using directives written (of a file or of a namespace)
    public Dictionary<string, string>? CollectAliases(List<UsingSyntax>? written, Dictionary<string, string>? outer)
    {
        Dictionary<string, string>? result = outer;
        if (written == null) return result;
        bool copied = false;
        foreach (var n in written)
        {
            if (n.Alias == "") continue;
            if (!copied)
            {
                copied = true;
                var copy = new Dictionary<string, string>();
                if (outer != null)
                {
                    foreach (var kv in outer) copy[kv.Key] = kv.Value;
                }
                result = copy;
            }
            result![n.Alias] = n.Name;
        }
        return result;
    }

    private void AddNamespace(string ns)
    {
        if (ns == "") return;
        var parts = ns.Split('.');
        string acc = "";
        foreach (var p in parts)
        {
            acc = acc == "" ? p : acc + "." + p;
            _c.Namespaces.Add(acc);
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
                var innerUsings = new List<string>();
                foreach (var u in usings) innerUsings.Add(u);
                var innerLevels = new List<string>();
                foreach (var l in levels) innerLevels.Add(l);
                CollectUsings(nsSyntax.Usings, innerUsings, innerLevels, inner);
                var saveAliases = _aliases;
                _aliases = CollectAliases(nsSyntax.Usings, _aliases);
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

    // The type declared by n, which is at the declaration position at
    private void DeclareType(DeclRef at, TypeDeclSyntax n, string ns, List<string> usings, List<string> levels, TypeDeclSym? outer)
    {
        var file = _c.FileOf(at);
        if (Refusable(file))
        {
            // Semantic: a type nested in a generic type is generic in the type parameters of what it is nested in, which is not implemented.
            // Those type parameters are error types inside it (LookupTypeByName)
            if (outer != null && InGeneric(outer)) _c.Refuse(Refusal.Syntax("NestedTypeInGenericType", Reason.Semantic), file, n);
            // An empty primary parameter list of a record struct is a parameterless struct constructor, which tcs does not run (`new R()` is the zero value)
            if (n.Kind == DeclKinds.RecordStruct && n.Positional != null && (n.Positional.Params == null || n.Positional.Params.Count == 0)) _c.Refuse(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), file, n);
        }
        string full;
        if (outer != null) full = outer.FullName + "." + n.Name;
        else full = ns == "" ? n.Name : ns + "." + n.Name;
        var t = new TypeDeclSym(_c.Interner, _c.Ids.Type(outer != null ? outer.Id : NamespaceId(ns), n.Name, n.TypeParams != null ? n.TypeParams.Count : 0), n.Name, full, ns, KindOf(n), n.Mods, at);
        t.Outer = outer;
        t.IsStatic = (n.Mods & Mods.Static) != 0;
        t.IsReadonly = (n.Mods & Mods.Readonly) != 0;
        if ((n.Mods & Mods.Abstract) != 0 && (n.Mods & (Mods.Static | Mods.Sealed)) != 0) _c.Error("CS0418", "'" + n.Name + "': an abstract type cannot be sealed or static", file, n);
        t.IsRef = file.Source.IsRef;
        t.Order = _c.Types.Count;
        if (n.TypeParams != null)
        {
            foreach (var tp in n.TypeParams) t.TypeParams.Add(tp.Name);
        }
        string key = Compilation.DeclKey(file.Source, full, t.TypeParams.Count);
        // Semantic: one type written in parts is not implemented. A later part still declares its members, nested types and bases in the type of its name
        if ((n.Mods & Mods.Partial) != 0) _c.Refuse(Refusal.Syntax("PartialTypeDeclaration", Reason.Semantic), file, n);
        TypeDeclSym? declared;
        if (_c.TypesByFullName.TryGetValue(key, out declared))
        {
            if ((n.Mods & Mods.Partial) != 0)
            {
                var part = new TypeScope(file, ns, usings);
                part.UsingLevels = levels;
                part.Type = declared;
                part.Aliases = _aliases;
                List<TypePart>? parts;
                if (!_parts.TryGetValue(declared, out parts))
                {
                    parts = new List<TypePart>();
                    _parts[declared] = parts;
                }
                parts.Add(new TypePart(at, part));
                DeclareNested(at, n, ns, usings, levels, declared);
            }
            else _c.Error("CS0101", "The namespace '" + ns + "' already contains a definition for '" + n.Name + "'", file, n);
            return;
        }
        _c.TypesByFullName[key] = t;
        _c.Types.Add(t);
        if (outer != null) outer.Nested.Add(t);
        var scope = new TypeScope(file, ns, usings);
        scope.UsingLevels = levels;
        scope.Type = t;
        scope.Aliases = _aliases;
        _scopes[t] = scope;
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

    // Whether the forms written in file are refused where the subset has no row for them: --ref declarations and the libraries tcs ships are what they are
    private static bool Refusable(SyntaxFile file) => !file.Source.IsRef && !file.Source.IsLibrary;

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
        if ((mods & Mods.New) != 0) _c.Refuse(Refusal.Syntax("NewMemberHiding", Reason.Semantic), file, m);
        else if ((isClass || isStruct) && !IsToStringOverride(m))
        {
            string inherit = InheritanceModifierName(mods);
            if (inherit != "") _c.Refuse(Refusal.Syntax(inherit, Reason.Semantic), file, m);
        }
        if (isStruct && m is CtorSyntax c && (mods & Mods.Static) == 0 && c.Params == null) _c.Refuse(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), file, m);
        if (owner.Kind == DeclKinds.Interface && m is FieldSyntax) _c.Refuse(Refusal.Syntax("InterfaceField", Reason.Semantic), file, m);
        switch (m)
        {
            case FieldSyntax field:
                RefuseAttributes(field.Attrs, file);
                return;
            case PropertySyntax property:
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(property)) _c.Refuse(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), file, m);
                return;
            case MethodSyntax method:
                RefuseAttributes(method.Attrs, file);
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(method)) _c.Refuse(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), file, m);
                return;
            case CtorSyntax ctor:
                if (ctor.Init != null && ctor.Init.Keyword == "this") _c.Refuse(Refusal.Syntax("ThisConstructorInitializer", Reason.Semantic), file, ctor.Init);
                return;
            case OperatorSyntax op:
                // Operator overloads are only binary + - * / % and unary -. A refused operator is still declared: its uses are errors that are not reported
                if (IsConversion(op.Op)) _c.Refuse(Refusal.Syntax("ConversionOperatorDeclaration", Reason.Semantic), file, m);
                else if (owner.Kind == DeclKinds.Interface) _c.Refuse(Refusal.Syntax("InterfaceOperatorDeclaration", Reason.Semantic), file, m);
                else if (!IsSupportedOperator(op.Op, op.Params == null ? 0 : op.Params.Count)) _c.Refuse(Refusal.Syntax("OperatorDeclaration(" + op.Op + ")", Reason.Semantic), file, m);
                return;
        }
    }

    /// <summary>method の宣言 m が interface の member の明示的な実装 (`void I.M()`、名前が `I.M`) か。</summary>
    public static bool IsExplicitImplementation(MethodSyntax m) => m.Name.Contains(".");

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
        m is MethodSyntax method && method.Name == "ToString" && method.Params == null && (method.Mods & Mods.Override) != 0 && (method.Mods & Mods.Sealed) == 0;

    private static string InheritanceModifierName(int mods)
    {
        if ((mods & Mods.Override) != 0) return "OverrideMember";
        if ((mods & Mods.Virtual) != 0) return "VirtualMember";
        if ((mods & Mods.Abstract) != 0) return "AbstractMember";
        if ((mods & Mods.Sealed) != 0) return "SealedMember";
        if ((mods & Mods.Protected) != 0) return "ProtectedMember";
        return "";
    }

    public static bool IsSupportedOperator(string op, int arity)
    {
        if (arity == 2) return op == "+" || op == "-" || op == "*" || op == "/" || op == "%";
        return arity == 1 && op == "-";
    }

    // [Conditional] would drop calls by a symbol the build defines, which tcs has none of
    private void RefuseAttributes(List<AttributeSyntax>? attrs, SyntaxFile file)
    {
        if (attrs == null) return;
        foreach (var a in attrs)
        {
            if (SimpleAttributeName(a.Name) == "Conditional") _c.Refuse(Refusal.Syntax("ConditionalAttribute", Reason.Semantic), file, a);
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
                if (name == "CallerArgumentExpression" || name == "CallerMemberName" || name == "CallerLineNumber" || name == "CallerFilePath") _c.Refuse(Refusal.Syntax("CallerInfoAttribute(" + name + ")", Reason.Semantic), file, a);
            }
        }
        if ((p.Mods & Mods.Out) != 0 && !outAllowed) _c.Refuse(Refusal.Syntax("OutParameter", Reason.Semantic), file, p);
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

    // The scope that resolves the names written in a declared type (closed instances, made after binding, resolve no names)
    public TypeScope ScopeOf(TypeDeclSym t) => _scopes[t];

    // The scope that resolves the names written in the member m of t (null: in t itself): that of the declaration of t that m is written in
    public TypeScope ScopeOf(TypeDeclSym t, Symbol? m)
    {
        TypeScope? part;
        if (m != null && _memberScopes.TryGetValue(m, out part)) return part;
        return _scopes[t];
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
        var scope = ScopeOf(t);
        var file = _c.FileOf(t.Decl);
        var n = _c.DeclOf(t);
        t.TypeParamConstraints = ResolveConstraints(n.TypeParams, n.Constraints, scope, false);
        t.TypeParamClass = ClassFlags(n.TypeParams, n.Constraints);
        // The parameters of a delegate declaration, where `out` cannot be written
        if ((t.Modifiers & Mods.Delegate) != 0 && Refusable(file) && n.DelegateParams != null && n.DelegateParams.Params != null)
        {
            foreach (var p in n.DelegateParams.Params) RefuseParameter(p, false, file);
        }
        if (t.IsEnum)
        {
            t.EnumBase = TypeSym.IntType;
            if (n.Bases != null && n.Bases.Count > 0)
            {
                // The base of an enum is an integral type other than char (CS1008)
                var bt = ResolveType(n.Bases[0], scope);
                if (bt.IsIntegral && bt.Kind != TypeKind.Char) t.EnumBase = bt;
                else if (!bt.IsError) _c.Error("CS1008", "Type byte, sbyte, short, ushort, int, uint, long, or ulong expected", file, n.Bases[0]);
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
        var file = scope.File;
        foreach (var b in bases)
        {
            // Attribute declarations from --ref (: Attribute). Attributes are used only for name resolution and emit no IL
            if (t.IsRef && b is TypeNameSyntax bn && bn.Name == "Attribute" && (bn.Qualifier == null || bn.Qualifier.Name == "System"))
            {
                t.IsAttribute = true;
                continue;
            }
            var bt = ResolveType(b, scope);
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
                if (!bt.IsError) _c.Error("CS0527", "Type '" + bt.Display() + "' in interface list is not an interface", file, b);
            }
            // Semantic: a type has no base class but object. The base is refused where it is written: a user attribute class (inheriting System.Attribute)
            // and another class
            else if (bt.IsBcl && bt.BclKey == "System.Attribute")
            {
                _c.Refuse(Refusal.Syntax("ClassInheritance(System.Attribute)", Reason.Semantic), file, b);
                t.RefusedBase = true;
            }
            else if (!bt.IsError)
            {
                _c.Refuse(Refusal.Syntax("ClassInheritance(" + bt.FullDisplay() + ")", Reason.Semantic), file, b);
                t.RefusedBase = true;
            }
            // A type of the library outside the subset was refused where it was named
            else if (bt.IsBcl && !IsTypeCheckOnlyBcl(bt.BclKey)) t.RefusedBase = true;
        }
    }

    // ---- Type resolution ----
    // The type syntax is written in scope.File

    private static bool IsVoid(TypeSyntax n) => n is PredefTypeSyntax p && p.Name == "void";

    // void is a type only as a return type: ResolveType rejects it (CS1547), and a parameter has its own diagnostic
    public TypeSym ResolveReturnType(TypeSyntax n, TypeScope scope) => IsVoid(n) ? TypeSym.VoidType : ResolveType(n, scope);

    public TypeSym ResolveParamType(TypeSyntax n, TypeScope scope)
    {
        if (!IsVoid(n)) return ResolveType(n, scope);
        _c.Error("CS1536", "Invalid parameter type 'void'", scope.File, n);
        return TypeSym.ErrorType;
    }

    public TypeSym ResolveType(TypeSyntax n, TypeScope scope)
    {
        _typeDepth++;
        var t = ResolveTypeCore(n, scope);
        _typeDepth--;
        var file = scope.File;
        // A Dictionary or a HashSet is refused where its type is written: no value of it can be made, and no backend has the type
        var key = file.Source.IsRef || file.Source.IsLibrary ? null : Subset.KeyRefusal(t);
        // Runtime: no output has keys of value equality, float or delegate types
        if (key != null) _c.Refuse(Refusal.Syntax(key, Reason.Runtime), file, n);
        // A type of the host that is written is a use of it (the type syntax of declarations uses host types too)
        if (n is TypeNameSyntax && t.Decl != null && t.Decl.IsRef) _c.HostUses.Add(new HostUse(file.Source, file.Pos(n), _typeDepth, null, t));
        // A type of a library that is written is a use of it, and a tuple type is one of System.ValueTuple
        if (t.Kind == TypeKind.Tuple) _c.UseTuple(file, t.Args!.Count);
        else _c.UseLibrary(file, t.Decl);
        return t;
    }

    private TypeSym ResolveTypeCore(TypeSyntax n, TypeScope scope)
    {
        switch (n)
        {
            case PredefTypeSyntax predef:
                return Predefined(predef.Name, scope.File, predef);
            case ArrayTypeSyntax array:
                {
                    var elem = ResolveType(array.Elem, scope);
                    if (!array.MultiDim) return _c.Interner.ArrayOf(elem);
                    // A refused type is an error type: what uses it was refused with it
                    _c.Refuse(Refusal.Syntax("MultiDimensionalArray", Reason.Semantic), scope.File, array);
                    return TypeSym.ErrorType;
                }
            case NullableTypeSyntax nullable:
                {
                    var inner = ResolveType(nullable.Elem, scope);
                    if (inner.IsValueType && inner.Kind != TypeKind.Nullable) return _c.Interner.NullableOf(inner);
                    if (inner.Kind == TypeKind.TypeParam)
                    {
                        // T? with where T : struct is Nullable<T>; any other T? is only an annotation
                        if (inner.IsStructParam) return _c.Interner.NullableOf(inner);
                        return inner.WithAnnotation();
                    }
                    if (inner.IsError) return inner;
                    return inner.WithAnnotation();
                }
            case TupleTypeSyntax tuple:
                {
                    var elements = new List<TypeSym>();
                    var names = new List<string>();
                    foreach (var e in tuple.Elems)
                    {
                        elements.Add(ResolveType(e.Type!, scope));
                        names.Add(e.Name);
                    }
                    var t = _c.Interner.Tuple(elements, names);
                    // Reject tuples with 8 or more elements. A refused type is an error type: what uses it was refused with it
                    if (tuple.Elems.Count <= 7 || scope.File.Source.IsRef || scope.File.Source.IsLibrary) return t;
                    _c.Refuse(Refusal.Syntax("TupleArity", Reason.Semantic), scope.File, tuple);
                    return TypeSym.ErrorType;
                }
            case TypeNameSyntax name:
                return ResolveTypeName(name, scope);
        }
        _c.Error("CS0246", "The type or namespace name could not be found", scope.File, n);
        return TypeSym.ErrorType;
    }

    // A predefined type (written at at, in file)
    public TypeSym Predefined(string name, SyntaxFile file, Syntax at)
    {
        switch (name)
        {
            case "int": return TypeSym.IntType;
            case "float": return TypeSym.FloatType;
            case "bool": return TypeSym.BoolType;
            case "string": return TypeSym.StringType;
            case "char": return TypeSym.CharType;
            case "byte": return TypeSym.ByteType;
            case "void":
                _c.Error("CS1547", "Keyword 'void' cannot be used in this context", file, at);
                return TypeSym.ErrorType;
            case "object": return TypeSym.ObjectType;
            case "uint": return TypeSym.UIntType;
            case "short": return TypeSym.ShortType;
            case "sbyte": return TypeSym.SByteType;
            case "ushort": return TypeSym.UShortType;
            case "double":
                _c.Refuse(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), file, at);
                return TypeSym.DoubleType;
            case "long":
            case "ulong":
                _c.Refuse(Refusal.Syntax("LongType (numbers are int and float)", Reason.Runtime), file, at);
                return TypeSym.LongType;
            case "?":
                return TypeSym.ErrorType;
            case "decimal":
                _c.Refuse(Refusal.Syntax("DecimalType", Reason.Runtime), file, at);
                return TypeSym.ErrorType;
        }
        _c.Refuse(Refusal.Api("type '" + name + "'", Reason.Runtime), file, at);
        return TypeSym.ErrorType;
    }

    private List<TypeSym>? TypeArgs(TypeNameSyntax n, TypeScope scope)
    {
        if (n.Args == null) return null;
        var args = new List<TypeSym>();
        foreach (var a in n.Args) args.Add(ResolveType(a, scope));
        return args;
    }

    private TypeSym ResolveTypeName(TypeNameSyntax n, TypeScope scope)
    {
        var args = TypeArgs(n, scope);
        int arity = args == null ? 0 : args.Count;
        if (n.Qualifier != null)
        {
            // Qualified name: the outer part is a namespace or a type
            string? qual = QualifiedText(n.Qualifier);
            if (qual != null)
            {
                TypeDeclSym? decl;
                if (IsRooted(n)) _c.TypesByFullName.TryGetValue(Compilation.TypeKey(qual + "." + n.Name, arity), out decl);
                else
                {
                    qual = WithAliasTarget(qual, scope);
                    decl = FindTypeInNamespaceOrType(qual, n.Name, arity, scope);
                }
                if (decl != null) return Instantiate(decl, args, scope.File, n);
                if (IsLibraryNamespace(qual))
                {
                    var bt = BuiltinType(n.Name, args, qual);
                    if (bt != null) return bt;
                }
                string qualKey = qual + "." + BclMetadataName(n.Name, arity);
                if (BclCatalog.TypeDisplay(qualKey) != null) return BclTypeMention(qualKey, scope.File, n);
            }
            var outerType = ResolveType(n.Qualifier, scope);
            if (outerType.Kind == TypeKind.Dict && (n.Name == "KeyCollection" || n.Name == "ValueCollection"))
            {
                return _c.Interner.Collection(n.Name == "KeyCollection" ? TypeKind.KeyCollection : TypeKind.ValueCollection, outerType.Args!);
            }
            if (outerType.Decl != null)
            {
                foreach (var nested in outerType.Decl.Nested)
                {
                    if (nested.Name == n.Name && nested.TypeParams.Count == arity) return Instantiate(nested, args, scope.File, n);
                }
            }
            _c.Error("CS0246", "The type or namespace name '" + n.Name + "' could not be found", scope.File, n);
            return TypeSym.ErrorType;
        }
        if (n.Rooted)
        {
            if (_c.TypesByFullName.TryGetValue(Compilation.TypeKey(n.Name, arity), out var rootType) && rootType.Outer == null) return Instantiate(rootType, args, scope.File, n);
            var rootBuiltin = BuiltinType(n.Name, args, null);
            if (rootBuiltin != null) return rootBuiltin;
            _c.Error("CS0400", "The type or namespace name '" + n.Name + "' could not be found in the global namespace", scope.File, n);
            return TypeSym.ErrorType;
        }
        var found = LookupTypeByName(n.Name, arity, scope);
        if (found != null)
        {
            if (found.Kind == TypeKind.TypeParam) return found;
            if (found.Decl != null) return Instantiate(found.Decl, args, scope.File, n);
            // A using alias of a type of the library outside the subset
            if (found.IsBcl) return BclTypeMention(found.BclKey, scope.File, n);
            return found;
        }
        // Only TinySystem.Random is mapped. The Random visible with only using System is System.Random
        if (n.Name == "Random" && arity == 0 && !scope.Usings.Contains("TinySystem") && scope.Usings.Contains("System"))
        {
            // Semantic: the sequence of System.Random cannot be reproduced. TinySystem.Random gives the same one on every output
            _c.Refuse(Refusal.Api("System.Random (use TinySystem.Random)", Reason.Semantic), scope.File, n);
            return TypeSym.ErrorType;
        }
        var builtin = BuiltinVisible(n.Name, scope) ? BuiltinType(n.Name, args, null) : null;
        if (builtin != null) return builtin;
        string? bclKey = BclTypeKey(n.Name, arity, scope);
        if (bclKey != null) return BclTypeMention(bclKey, scope.File, n);
        // Runtime: no output binds the members of a value when the program runs
        if (n.Name == "dynamic" && arity == 0)
        {
            _c.Refuse(Refusal.Syntax("DynamicType", Reason.Runtime), scope.File, n);
            return TypeSym.ErrorType;
        }
        _c.Error("CS0246", "The type or namespace name '" + n.Name + "' could not be found (are you missing a using directive or an assembly reference?)", scope.File, n);
        return TypeSym.ErrorType;
    }

    // BCL and TinySystem namespaces (they can qualify built-in types)
    public static bool IsLibraryNamespace(string ns)
    {
        return ns == "System" || ns.StartsWith("System.") || ns == "TinySystem" || ns.StartsWith("TinySystem.");
    }

    // Whether it is a qualified name starting with global::
    private static bool IsRooted(TypeNameSyntax n)
    {
        var cur = n;
        while (cur.Qualifier != null) cur = cur.Qualifier;
        return cur.Rooted;
    }

    private string? QualifiedText(TypeNameSyntax n)
    {
        if (n.Args == null)
        {
            if (n.Qualifier == null) return n.Name;
            var q = QualifiedText(n.Qualifier);
            if (q == null) return null;
            return q + "." + n.Name;
        }
        return null;
    }

    // A dotted qualification whose head is a using alias, with the head replaced by the alias target (a namespace or a type)
    private static string WithAliasTarget(string qual, TypeScope scope)
    {
        if (scope.Aliases == null) return qual;
        var parts = qual.Split('.');
        string? target;
        if (!scope.Aliases.TryGetValue(parts[0], out target)) return qual;
        parts[0] = target;
        return string.Join(".", parts);
    }

    private TypeDeclSym? FindTypeInNamespaceOrType(string qual, string name, int arity, TypeScope scope)
    {
        if (_c.TypesByFullName.TryGetValue(Compilation.TypeKey(qual + "." + name, arity), out var t)) return t;
        // Relative to the current namespace
        string ns = scope.Namespace;
        while (ns != "")
        {
            if (_c.TypesByFullName.TryGetValue(Compilation.TypeKey(ns + "." + qual + "." + name, arity), out var t2)) return t2;
            ns = ParentNamespace(ns);
        }
        return null;
    }

    public static string ParentNamespace(string ns)
    {
        var parts = ns.Split('.');
        if (parts.Length <= 1) return "";
        var keep = new List<string>();
        for (int i = 0; i < parts.Length - 1; i++) keep.Add(parts[i]);
        return string.Join(".", keep);
    }

    // Look up a type by name: in the order type arguments, nested types of enclosing types, namespace, usings
    // Last part of a BCL type's metadata name (`LinkedList`1`)
    public static string BclMetadataName(string name, int arity) => arity == 0 ? name : name + "`" + arity;

    // Metadata name of the BCL type visible through the used namespaces (null if none)
    public string? BclTypeKey(string name, int arity, TypeScope scope)
    {
        string meta = BclMetadataName(name, arity);
        foreach (var u in scope.Usings)
        {
            if (BclCatalog.TypeDisplay(u + "." + meta) != null) return u + "." + meta;
        }
        return null;
    }

    // BCL types that may appear only in type tests (members are TCS1002)
    private static bool IsTypeCheckOnlyBcl(string key)
    {
        switch (key)
        {
            case "System.Attribute":
            case "System.Type":
            case "System.Collections.Generic.IEnumerable`1":
            case "System.Collections.Generic.ICollection`1":
            case "System.Collections.Generic.IList`1":
            case "System.Collections.Generic.IDictionary`2":
            case "System.Collections.Generic.IReadOnlyList`1":
            case "System.Collections.Generic.IReadOnlyCollection`1":
                return true;
        }
        return false;
    }

    // BCL type at the place where the type is written (at, in file). Types not in the subset are TCS1002
    private TypeSym BclTypeMention(string key, SyntaxFile file, Syntax at)
    {
        // The System.ValueTuple name is written with tuple syntax
        if (key.StartsWith("System.ValueTuple"))
        {
            _c.Refuse(Refusal.Syntax("ValueTupleName", Reason.Semantic), file, at);
            return TypeSym.ErrorType;
        }
        if (!IsTypeCheckOnlyBcl(key)) _c.Refuse(Refusal.Api(BclCatalog.TypeDisplay(key) ?? "", Reason.Runtime), file, at);
        return _c.Interner.Bcl(key);
    }

    // Look up by name and type argument count (`Queue` and `Queue<T>` are different types with the same name)
    private TypeDeclSym? TypeByFullName(string full, int arity)
    {
        return _c.TypesByFullName.TryGetValue(Compilation.TypeKey(full, arity), out var t) ? t : null;
    }

    public TypeSym? LookupTypeByName(string name, int arity, TypeScope scope)
    {
        if (scope.MethodTypeParams != null)
        {
            for (int i = 0; i < scope.MethodTypeParams.Count; i++)
            {
                if (scope.MethodTypeParams[i] == name && arity == 0)
                {
                    return _c.Interner.TypeParam(name, i, true, scope.MethodTypeParamStruct != null && i < scope.MethodTypeParamStruct.Count && scope.MethodTypeParamStruct[i]);
                }
            }
        }
        var cur = scope.Type;
        while (cur != null)
        {
            for (int i = 0; i < cur.TypeParams.Count; i++)
            {
                if (cur.TypeParams[i] == name && arity == 0)
                {
                    // A type parameter of a type that the type being resolved is nested in, where that type is refused (NestedTypeInGenericType)
                    if (cur != scope.Type)
                    {
                        if (Refusable(scope.File)) return TypeSym.ErrorType;
                        break;
                    }
                    var written = _c.DeclOf(cur);
                    return _c.Interner.TypeParam(name, i, false, written.TypeParams != null && i < written.TypeParams.Count && (Constraints.Flags(written.TypeParams, written.Constraints, i) & 2) != 0);
                }
            }
            if (cur.Name == name && cur.TypeParams.Count == arity) return _c.Interner.OfDecl(cur, null);
            foreach (var nested in cur.Nested)
            {
                if (nested.Name == name && nested.TypeParams.Count == arity) return _c.Interner.OfDecl(nested, null);
            }
            cur = cur.Outer;
        }
        if (scope.Aliases != null && arity == 0 && scope.Aliases.TryGetValue(name, out var target))
        {
            var at = ResolveAlias(target);
            if (at != null) return at;
        }
        string ns = scope.Namespace;
        while (true)
        {
            string full = ns == "" ? name : ns + "." + name;
            var t = TypeByFullName(full, arity);
            if (t != null && t.Outer == null) return _c.Interner.OfDecl(t, null);
            if (ns == "") break;
            ns = ParentNamespace(ns);
        }
        foreach (var u in scope.Usings)
        {
            var t = TypeByFullName(u + "." + name, arity);
            if (t != null && t.Outer == null) return _c.Interner.OfDecl(t, null);
        }
        // Nested types of using static types
        foreach (var st in StaticUsingTypes(scope))
        {
            foreach (var nested in st.Nested)
            {
                if (nested.Name == name && nested.TypeParams.Count == arity) return _c.Interner.OfDecl(nested, null);
            }
        }
        return null;
    }

    // The type decl with the type arguments args, named at at (in file)
    private TypeSym Instantiate(TypeDeclSym decl, List<TypeSym>? args, SyntaxFile file, Syntax at)
    {
        int arity = args == null ? 0 : args.Count;
        if (arity != decl.TypeParams.Count)
        {
            _c.Error("CS0305", "Using the generic type '" + decl.Name + "' requires " + decl.TypeParams.Count + " type arguments", file, at);
            return TypeSym.ErrorType;
        }
        // Users of a delegate declaration (outside the subset; the declaration is TCS1001) treat it as the delegate type of its signature
        if ((decl.Modifiers & Mods.Delegate) != 0 && _c.DeclOf(decl).DelegateReturn != null) return DelegateOf(decl, args);
        return _c.Interner.OfDecl(decl, args);
    }

    private TypeSym DelegateOf(TypeDeclSym decl, List<TypeSym>? args)
    {
        var written = _c.DeclOf(decl);
        var scope = ScopeOf(decl);
        var ps = new List<TypeSym>();
        if (written.DelegateParams != null && written.DelegateParams.Params != null)
        {
            foreach (var p in written.DelegateParams.Params)
            {
                var pt = p.Type != null ? ResolveParamType(p.Type, scope) : TypeSym.ErrorType;
                ps.Add(args != null ? pt.Subst(args, null) : pt);
            }
        }
        var ret = ResolveReturnType(written.DelegateReturn!, scope);
        return _c.Interner.Delegate(ps, args != null ? ret.Subst(args, null) : ret);
    }

    // Target of a using alias (a user type, or a BCL / TinySystem type)
    public TypeSym? ResolveAlias(string target)
    {
        if (_c.TypesByFullName.TryGetValue(target, out var t)) return _c.Interner.OfDecl(t, null);
        var parts = target.Split('.');
        string last = parts[parts.Length - 1];
        string qual = ParentNamespace(target);
        // TinySystem facade (`using M = TinySystem.Math;`)
        if (qual == "TinySystem" && (last == "Math" || last == "String" || last == "List" || last == "Dict"))
            return _c.Interner.StaticRef(target);
        if (IsLibraryNamespace(qual))
        {
            var st = Builtins.StaticType(_c.Interner, last);
            if (st != null) return st;
            var bt = BuiltinType(last, null, qual);
            if (bt != null) return bt;
        }
        // A type of the library outside the subset, which is refused where the alias names it
        return BclCatalog.TypeDisplay(target) != null ? _c.Interner.Bcl(target) : null;
    }

    // An unqualified built-in type name is visible only when its namespace is used or the code is written inside that namespace
    public static bool BuiltinVisible(string name, TypeScope scope)
    {
        switch (name)
        {
            case "List":
            case "Dictionary":
            case "HashSet":
            case "Queue":
            case "KeyValuePair":
                return NamespaceVisible("System.Collections.Generic", scope);
            case "Utf8Bytes":
            case "Runes":
                return NamespaceVisible("TinySystem.Text", scope);
            case "Rune":
                return NamespaceVisible("System.Text", scope);
            case "Random":
                return NamespaceVisible("TinySystem", scope);
            case "Math":
                return NamespaceVisible("System", scope) || NamespaceVisible("TinySystem", scope);
        }
        return NamespaceVisible("System", scope);
    }

    public static bool NamespaceVisible(string ns, TypeScope scope)
    {
        string cur = scope.Namespace;
        while (cur != "")
        {
            if (cur == ns) return true;
            cur = ParentNamespace(cur);
        }
        foreach (var u in scope.Usings)
        {
            if (u == ns) return true;
        }
        return false;
    }

    // Built-in types (BCL and TinySystem)
    public TypeSym? BuiltinType(string name, List<TypeSym>? args, string? qual)
    {
        int arity = args == null ? 0 : args.Count;
        switch (name)
        {
            case "List":
                if (arity == 1) return _c.Interner.ListOf(args![0]);
                break;
            case "Dictionary":
                if (arity == 2) return _c.Interner.DictOf(args![0], args[1]);
                break;
            case "HashSet":
                if (arity == 1) return _c.Interner.Generic(TypeKind.HashSet, "HashSet", args![0]);
                break;
            case "Queue":
                if (arity == 1) return _c.Interner.Generic(TypeKind.Queue, "Queue", args![0]);
                break;
            case "KeyValuePair":
                if (arity == 2) return _c.Interner.Generic2(TypeKind.KeyValuePair, "KeyValuePair", args![0], args[1]);
                break;
            case "Action":
                return _c.Interner.Delegate(args == null ? new List<TypeSym>() : args, TypeSym.VoidType);
            case "Func":
                if (arity >= 1)
                {
                    var ps = new List<TypeSym>();
                    for (int i = 0; i < arity - 1; i++) ps.Add(args![i]);
                    return _c.Interner.Delegate(ps, args![arity - 1]);
                }
                break;
            case "Comparison":
                if (arity == 1)
                {
                    var ps = new List<TypeSym>();
                    ps.Add(args![0]);
                    ps.Add(args[0]);
                    return _c.Interner.Delegate(ps, TypeSym.IntType);
                }
                break;
            case "Predicate":
                if (arity == 1)
                {
                    var ps = new List<TypeSym>();
                    ps.Add(args![0]);
                    return _c.Interner.Delegate(ps, TypeSym.BoolType);
                }
                break;
            case "Utf8Bytes":
                if (arity == 0) return TypeSym.Utf8BytesType;
                break;
            case "Rune":
                if (arity == 0) return TypeSym.RuneType;
                break;
            case "Random":
                // System.Random is not TinySystem.Random
                if (arity == 0 && qual != "System") return TypeSym.RandomType;
                break;
            case "String":
                if (arity == 0) return TypeSym.StringType;
                break;
            case "Object":
                if (arity == 0) return TypeSym.ObjectType;
                break;
            case "Int32":
                if (arity == 0) return TypeSym.IntType;
                break;
            case "Single":
                if (arity == 0) return TypeSym.FloatType;
                break;
            case "Boolean":
                if (arity == 0) return TypeSym.BoolType;
                break;
            case "Char":
                if (arity == 0) return TypeSym.CharType;
                break;
        }
        return null;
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
            if (m.Kind == SymKind.Field && !m.IsReadonly) _c.Error("CS8340", "Instance fields of readonly structs must be readonly.", m.Decl!.Value);
            else if (m.Kind == SymKind.Property && m.IsAuto && m.HasSetter) _c.Error("CS8341", "Auto-implemented instance properties in readonly structs must be readonly.", m.Decl!.Value);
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
            if (onMember) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, m);
            if (onGet) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, get!);
            if (onSet) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", file, set!);
            return;
        }
        if (m is MethodSyntax)
        {
            if (!onMember || !s.IsStatic) return;
            var types = new List<string>();
            foreach (var p in s.Params!) types.Add(p.Type.Display());
            string typeParams = s.TypeParams != null ? "<" + string.Join(", ", s.TypeParams) + ">" : "";
            _c.Error("CS8657", "Static member '" + t.Name + "." + s.Name + typeParams + "(" + string.Join(", ", types) + ")' cannot be marked 'readonly'.", file, m);
            return;
        }
        string name = t.Name + "." + s.Name;
        if (onMember)
        {
            if (s.IsStatic) _c.Error("CS8657", "Static member '" + name + "' cannot be marked 'readonly'.", file, m);
            else if (s.IsAuto && s.HasSetter) _c.Error("CS8659", "Auto-implemented property '" + name + "' cannot be marked 'readonly' because it has a 'set' accessor.", file, m);
        }
        if (onGet && onSet) _c.Error("CS8661", "Cannot specify 'readonly' modifiers on both accessors of property or indexer '" + name + "'. Instead, put a 'readonly' modifier on the property itself.", file, m);
        else if ((onGet || onSet) && (get == null || set == null)) _c.Error("CS8664", "'" + name + "': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor", file, m);
        if (onGet) CheckReadonlyAccessor(file, s, get!, name);
        if (onSet) CheckReadonlyAccessor(file, s, set!, name);
    }

    // A readonly accessor does not repeat the modifier of its property (CS8660), and it is an accessor that has a `this` it can leave unchanged:
    // a static accessor has no `this` (CS8657), and an init accessor (CS8903) and the set accessor of an auto property (CS8658) exist to write it
    private void CheckReadonlyAccessor(SyntaxFile file, Symbol s, AccessorSyntax acc, string name)
    {
        if ((s.Modifiers & Mods.Readonly) != 0) _c.Error("CS8660", "Cannot specify 'readonly' modifiers on both property or indexer '" + name + "' and its accessor. Remove one of them.", file, acc);
        else if (s.IsStatic) _c.Error("CS8657", "Static member '" + name + "." + acc.Keyword + "' cannot be marked 'readonly'.", file, acc);
        else if (acc.Keyword == "init") _c.Error("CS8903", "'init' accessors cannot be marked 'readonly'. Mark '" + name + "' readonly instead.", file, acc);
        else if (acc.Keyword == "set" && acc.Body == null) _c.Error("CS8658", "Auto-implemented 'set' accessor '" + name + ".set' cannot be marked 'readonly'.", file, acc);
    }

    private void DeclareMembers(TypeDeclSym t)
    {
        var scope = ScopeOf(t);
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
                var pt = ResolveParamType(p.Type!, scope);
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
            DeclarePart(t, part.Decl, (TypeDeclSyntax)_c.Member(part.Decl), part.Scope);
            for (int i = members; i < t.Members.Count; i++) _memberScopes[t.Members[i]] = part.Scope;
            for (int i = ctors; i < t.Ctors.Count; i++) _memberScopes[t.Ctors[i]] = part.Scope;
        }
    }

    // The members written in the declaration n of t, which is at the declaration position decl and whose names scope resolves
    private void DeclarePart(TypeDeclSym t, DeclRef decl, TypeDeclSyntax n, TypeScope scope)
    {
        if (n.Members == null) return;
        var file = scope.File;
        // The declarations inside the type follow it in the file's declarations (SyntaxFile.Decls)
        int ordinal = decl.Ordinal + 1;
        foreach (var m in n.Members)
        {
            var at = new DeclRef(decl.File, ordinal, DeclRef.Whole);
            ordinal = SyntaxFile.After(m, ordinal);
            if (Refusable(file)) RefuseMember(n, m, file);
            switch (m)
            {
                case FieldSyntax field:
                    {
                        TypeSym ft;
                        if (IsVoid(field.Type) && (field.Mods & Mods.Const) == 0)
                        {
                            _c.Error("CS0670", "Field cannot have void type", file, field.Type);
                            ft = TypeSym.ErrorType;
                        }
                        else ft = ResolveType(field.Type, scope);
                        if ((field.Mods & Mods.Const) != 0 && !ft.CanBeConst)
                            _c.Error("CS0283", "The type '" + ft.Display() + "' cannot be declared const", file, field.Type);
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
                            if (s.IsConst && v.Init == null) _c.Error("CS0145", "A const field requires a value to be provided", file, v);
                            CheckDuplicate(t, s, file, v);
                            t.AddMember(s);
                        }
                        break;
                    }
                case PropertySyntax property:
                    {
                        TypeSym pt;
                        if (IsVoid(property.Type))
                        {
                            _c.Error("CS0547", "'" + t.Name + "." + property.Name + "': property or indexer cannot have void type", file, property);
                            pt = TypeSym.ErrorType;
                        }
                        else pt = ResolveType(property.Type, scope);
                        var get = property.Get;
                        var set = property.Set;
                        var s = new Symbol(SymKind.Property, property.Name, pt);
                        s.Id = _c.Ids.Property(t.Id, property.Name);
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
                // An event and an indexer are refused where they are read. Each still declares its member, whose type is an error:
                // what a use of it gives (a delegate of more than one method, an element) is not reported
                case EventSyntax ev:
                    foreach (var name in ev.Names)
                    {
                        var s = new Symbol(SymKind.Field, name, TypeSym.ErrorType);
                        s.Id = _c.Ids.Field(t.Id, name);
                        s.Owner = t;
                        s.IsStatic = (ev.Mods & Mods.Static) != 0;
                        s.Decl = at;
                        s.Modifiers = ev.Mods;
                        CheckDuplicate(t, s, file, ev);
                        t.AddMember(s);
                    }
                    break;
                case IndexerSyntax indexer:
                    {
                        // The indexers of a type, overloaded by their parameters, are one member
                        string name = indexer.Interface == "" ? TypeFacts.IndexerName : indexer.Interface + "." + TypeFacts.IndexerName;
                        if (t.ByName.ContainsKey(name)) break;
                        var s = new Symbol(SymKind.Property, name, TypeSym.ErrorType);
                        s.Id = _c.Ids.Property(t.Id, name);
                        s.Owner = t;
                        s.Decl = at;
                        s.Modifiers = indexer.Mods;
                        t.AddMember(s);
                        break;
                    }
                case MethodSyntax method:
                    {
                        var s = new Symbol(SymKind.Method, method.Name, TypeSym.VoidType);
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
                        s.Type = ResolveReturnType(method.Return, mscope);
                        s.Params = Params(method.Params, mscope, at, true);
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
                                _memberScopes[partial] = scope;
                            }
                            break;
                        }
                        CheckReadonlyPlacement(t, method, s);
                        if (s.Params.Count > 0 && s.Params[0].IsThis)
                        {
                            s.IsExtension = true;
                            if (!_c.Extensions.TryGetValue(s.Name, out var list))
                            {
                                list = new List<Symbol>();
                                _c.Extensions[s.Name] = list;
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
                                    _c.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + s.Name + "' with the same parameter types", file, method);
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
                            _c.Refuse(Refusal.Syntax("StaticConstructor", Reason.Semantic), file, ctor);
                            break;
                        }
                        foreach (var other in t.Ctors)
                        {
                            if (other.Id == s.Id)
                            {
                                _c.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + t.Name + "' with the same parameter types", file, ctor);
                                break;
                            }
                        }
                        t.AddCtor(s);
                        break;
                    }
                case OperatorSyntax op:
                    {
                        var s = new Symbol(SymKind.Method, "op_" + OperatorName(op.Op, op.Params == null ? 0 : op.Params.Count), TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = true;
                        s.Decl = at;
                        s.Modifiers = op.Mods;
                        s.Operator = op.Op;
                        s.HasBody = op.Body != null;
                        s.Type = ResolveReturnType(op.Return, scope);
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
            _c.Error("CS0558", "User-defined operator '" + t.Name + ".operator " + m.Op + "(" + string.Join(", ", types) + ")' must be declared static and public", file, m);
        }
        if (s.Type.Kind == TypeKind.Void) _c.Error("CS0590", "User-defined operators cannot return void", file, m);
        bool takesOwner = false;
        foreach (var p in s.Params!)
        {
            if (p.Type.IsError || TypeFacts.UnwrapNullable(p.Type).Decl == t) takesOwner = true;
        }
        // A conversion converts from or to the containing type (CS0556)
        if (IsConversion(m.Op))
        {
            if (!takesOwner && !s.Type.IsError && TypeFacts.UnwrapNullable(s.Type).Decl != t) _c.Error("CS0556", "User-defined conversion must convert to or from the enclosing type", file, m);
            return;
        }
        if (takesOwner) return;
        if (s.Params!.Count == 1) _c.Error("CS0562", "The parameter of a unary operator must be the containing type", file, m);
        else if (s.Params.Count == 2) _c.Error("CS0563", "One of the parameters of a binary operator must be the containing type", file, m);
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
                foreach (var c in types) list.Add(ResolveType(c, scope));
            }
            result.Add(list);
        }
        var path = new List<int>();
        var done = new HashSet<int>();
        for (int i = 0; i < typeParams.Count; i++) DropCircularConstraints(i, typeParams, result, methodParams, path, done, scope.File);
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
                    _c.Error("CS0454", "Circular constraint dependency involving '" + typeParams[c.Index].Name + "' and '" + typeParams[i].Name + "'", file, typeParams[c.Index]);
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

    public static string OperatorName(string op, int arity)
    {
        switch (op)
        {
            case "+": return arity == 1 ? "UnaryPlus" : "Addition";
            case "-": return arity == 1 ? "UnaryNegation" : "Subtraction";
            case "*": return "Multiply";
            case "/": return "Division";
            case "%": return "Modulus";
            case "==": return "Equality";
            case "!=": return "Inequality";
            case "<": return "LessThan";
            case ">": return "GreaterThan";
            case "<=": return "LessThanOrEqual";
            case ">=": return "GreaterThanOrEqual";
            case "!": return "LogicalNot";
            case "~": return "OnesComplement";
            case "&": return "BitwiseAnd";
            case "|": return "BitwiseOr";
            case "^": return "ExclusiveOr";
            case "<<": return "LeftShift";
            case ">>": return "RightShift";
            case "++": return "Increment";
            case "--": return "Decrement";
            case "true": return "True";
            case "false": return "False";
            case "implicit": return "Implicit";
            case "explicit": return "Explicit";
        }
        return "Unknown";
    }

    // An interface must not inherit itself (CS0529)
    // As in C#, each base of an interface that leads back to it is reported on that interface and dropped, so later passes see an acyclic hierarchy
    // A cycle left in Interfaces would not end walks over the bases (Implements), and monomorphization would expand I<T> : I<I<T>> without end
    private void CheckInterfaceCycles()
    {
        var owners = new List<TypeDeclSym>();
        var cyclic = new List<TypeSym>();
        foreach (var t in _c.Types)
        {
            if (!t.IsInterface) continue;
            foreach (var bt in t.Interfaces)
            {
                if (bt.Decl == null || !DependsOn(bt.Decl, t, new HashSet<TypeDeclSym>())) continue;
                _c.Error("CS0529", "Inherited interface '" + bt.Display() + "' causes a cycle in the interface hierarchy of '" + t.SelfType().Display() + "'", t.Decl);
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
        foreach (var t in _c.Types)
        {
            if (!t.IsStruct) continue;
            foreach (var m in t.Members)
            {
                if (!IsInstanceStorage(m)) continue;
                var ft = StructOf(m.Type);
                if (ft != null && ReachesStruct(ft, t, new HashSet<TypeDeclSym>()))
                {
                    _c.Error("CS0523", "Struct member '" + t.Name + "." + m.Name + "' of type '" + m.Type.Display() + "' causes a cycle in the struct layout", m.Decl!.Value);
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
            _c.Error("CS0102", "The type '" + t.Name + "' already contains a definition for '" + s.Name + "'", file, at);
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
            var pt = ResolveParamType(p.Type!, scope);
            var ps = new ParamSym(p.Name, pt);
            ps.IsOut = (p.Mods & Mods.Out) != 0;
            ps.IsByRef = (p.Mods & Mods.Out) != 0 || (p.Mods & Mods.Ref) != 0 || (p.Mods & Mods.In) != 0;
            ps.IsThis = (p.Mods & Mods.This) != 0;
            ps.IsParams = (p.Mods & Mods.Params) != 0;
            ps.Decl = new DeclRef(decl.File, decl.Ordinal, i);
            ps.HasDefault = p.Default != null;
            // Runtime: IL has no managed references (an out parameter is a value the call returns)
            if ((p.Mods & Mods.Ref) != 0) _c.Refuse(Refusal.Syntax("RefParameter", Reason.Runtime), scope.File, p);
            if ((p.Mods & Mods.In) != 0) _c.Refuse(Refusal.Syntax("InParameter", Reason.Runtime), scope.File, p);
            if ((p.Mods & Mods.Params) != 0) _c.Refuse(Refusal.Syntax("ParamsParameter", Reason.Semantic), scope.File, p);
            if (Refusable(scope.File)) RefuseParameter(p, outAllowed, scope.File);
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
        foreach (var t in _c.Types)
        {
            if (!t.IsRef) continue;
            string path = Names.HostPath(t);
            if (!t.IsEnum)
            {
                TypeDeclSym? same;
                if (paths.TryGetValue(path, out same)) _c.Refuse(HostNameCollision(path, same.SelfType().FullDisplay()), t.Decl);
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
                    if (symbols.TryGetValue(symbol, out other) && Names.HostPath(other.Owner!) != path) _c.Refuse(HostCSymbolCollision(symbol, MemberDisplay(other)), m.Decl!.Value);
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
        if (!(m.Kind == SymKind.Method && other.Kind == SymKind.Method && m.Name == other.Name)) _c.Refuse(HostNameCollision(text, MemberDisplay(other)), m.Decl!.Value);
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
