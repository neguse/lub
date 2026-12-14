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
    public SourceFile File;
    // using X = A.B;
    public Dictionary<string, string>? Aliases;

    public TypeScope(SourceFile file, string ns, List<string> usings)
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

// Declarations of the whole program
public sealed class Compilation
{
    public List<SourceFile> Files = new List<SourceFile>();
    public List<Node> Units = new List<Node>();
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

    /// <summary>
    /// library の System.ValueTuple (TinySystem/ValueTuple.cs) の、要素の数 count の型の TypesByFullName の key。program は tuple を tuple の構文で書くので、
    /// この key は名前では引けない (名前で書いた System.ValueTuple は ValueTupleName として断る)。
    /// </summary>
    public static string TupleKey(int count) => "(" + count + ")";
    public HashSet<string> Namespaces = new HashSet<string>();
    // Type resolution context per type declaration
    // Extension methods of static classes (by name)
    public Dictionary<string, List<Symbol>> Extensions = new Dictionary<string, List<Symbol>>();
    // The bodies of the program after binding
    public Bodies Bodies = new Bodies();
    // What the program names of the host (the types and members of --ref declarations), in the order binding found them
    public List<HostUse> HostUses = new List<HostUse>();

    public Compilation(Identity ids)
    {
        Interner = new TypeTable(TypesByFullName);
        Ids = ids;
    }

    public void Error(string code, string message, Node at)
    {
        Diags.Error(code, message, at.File, at.Pos);
    }

    public void Refuse(Refusal r, Node at)
    {
        Diags.Refuse(r, at.File, at.Pos);
    }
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
        foreach (var unit in _c.Units)
        {
            if (unit.List == null) continue;
            foreach (var n in unit.List)
            {
                if (n.Kind == NodeKind.Using && n.Flags == 1 && n.D == null)
                {
                    string u = n.Value == 1 ? StaticUsingPrefix + n.Text : n.Text;
                    if (!GlobalUsings.Contains(u)) GlobalUsings.Add(u);
                }
            }
        }
        for (int i = 0; i < _c.Units.Count; i++)
        {
            var unit = _c.Units[i];
            var usings = new List<string>();
            var levels = new List<string>();
            CollectUsings(unit, usings, levels, "");
            foreach (var g in GlobalUsings)
            {
                if (usings.Contains(g)) continue;
                usings.Add(g);
                levels.Add("");
            }
            _aliases = CollectAliases(unit, null);
            CollectMembers(unit, "", usings, levels, null);
        }
        foreach (var t in _c.Types) DeclareHeader(t);
        CheckInterfaceCycles();
        foreach (var t in _c.Types) DeclareMembers(t);
        foreach (var t in _c.Types) MarkPrivate(t);
        foreach (var t in _c.Types) CheckReadonlyStruct(t);
        foreach (var t in _c.Types) AssignIlNames(t);
        CheckHostNames();
        CheckStructCycles();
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

    public static void CollectUsings(Node container, List<string> usings, List<string> levels, string level)
    {
        if (container.List == null) return;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Using && n.D == null)
            {
                // using static entries go in the same list with a "static:" prefix (so they do not match namespace usings)
                usings.Add(n.Value == 1 ? StaticUsingPrefix + n.Text : n.Text);
                levels.Add(level);
            }
        }
    }

    // Alias of using X = A.B; (the alias Name in the Using's D)
    public Dictionary<string, string>? CollectAliases(Node container, Dictionary<string, string>? outer)
    {
        Dictionary<string, string>? result = outer;
        if (container.List == null) return result;
        bool copied = false;
        foreach (var n in container.List)
        {
            if (n.Kind != NodeKind.Using || n.D == null) continue;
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
            result![n.D.Text] = n.Text;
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

    private void CollectMembers(Node container, string ns, List<string> usings, List<string> levels, TypeDeclSym? outer)
    {
        if (container.List == null) return;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Namespace)
            {
                string inner = ns == "" ? n.Text : ns + "." + n.Text;
                AddNamespace(inner);
                var innerUsings = new List<string>();
                foreach (var u in usings) innerUsings.Add(u);
                var innerLevels = new List<string>();
                foreach (var l in levels) innerLevels.Add(l);
                CollectUsings(n, innerUsings, innerLevels, inner);
                var saveAliases = _aliases;
                _aliases = CollectAliases(n, _aliases);
                CollectMembers(n, inner, innerUsings, innerLevels, null);
                _aliases = saveAliases;
            }
            else if (n.Kind == NodeKind.TypeDecl && n.Text != "")
            {
                DeclareType(n, ns, usings, levels, outer);
            }
        }
    }

    private void DeclareType(Node n, string ns, List<string> usings, List<string> levels, TypeDeclSym? outer)
    {
        string full;
        if (outer != null) full = outer.FullName + "." + n.Text;
        else full = ns == "" ? n.Text : ns + "." + n.Text;
        var t = new TypeDeclSym(_c.Interner, _c.Ids.Type(outer != null ? outer.Id : NamespaceId(ns), n.Text, n.List2 != null ? n.List2.Count : 0), n.Text, full, ns, n.Value, n);
        t.Outer = outer;
        t.IsStatic = n.Has(Mods.Static);
        if (n.Has(Mods.Abstract) && (n.Has(Mods.Static) || n.Has(Mods.Sealed))) _c.Error("CS0418", "'" + n.Text + "': an abstract type cannot be sealed or static", n);
        t.IsRef = n.File.IsRef;
        t.Order = _c.Types.Count;
        if (n.List2 != null)
        {
            foreach (var tp in n.List2) t.TypeParams.Add(tp.Text);
        }
        string key = n.File.IsLibrary && full == "System.ValueTuple" ? Compilation.TupleKey(t.TypeParams.Count) : Compilation.TypeKey(full, t.TypeParams.Count);
        if (_c.TypesByFullName.ContainsKey(key))
        {
            if (n.Has(Mods.Partial)) _c.Refuse(Refusal.Declaration("PartialTypeDeclaration", Reason.Semantic), n);
            else _c.Error("CS0101", "The namespace '" + ns + "' already contains a definition for '" + n.Text + "'", n);
            return;
        }
        if (n.Has(Mods.Partial)) _c.Refuse(Refusal.Declaration("PartialTypeDeclaration", Reason.Semantic), n);
        _c.TypesByFullName[key] = t;
        _c.Types.Add(t);
        if (outer != null) outer.Nested.Add(t);
        var scope = new TypeScope(n.File, ns, usings);
        scope.UsingLevels = levels;
        scope.Type = t;
        scope.Aliases = _aliases;
        t.Scope = scope;
        if (n.D != null && n.D.List != null)
        {
            foreach (var a in n.D.List)
            {
                if (a.Text == "Flags" || a.Text == "System.Flags" || a.Text == "FlagsAttribute") t.IsFlags = true;
            }
        }
        // Nested types
        if (n.List != null)
        {
            foreach (var m in n.List)
            {
                if (m.Kind == NodeKind.TypeDecl && m.Text != "") DeclareType(m, ns, usings, levels, t);
            }
        }
    }

    public TypeScope ScopeOf(TypeDeclSym t) => t.Scope!;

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
        var n = t.Decl;
        t.TypeParamConstraints = ResolveConstraints(n.List2, scope, false);
        t.TypeParamClass = ClassFlags(n.List2);
        if (t.IsEnum)
        {
            t.EnumBase = TypeSym.IntType;
            if (n.List3 != null && n.List3.Count > 0)
            {
                // The base of an enum is an integral type other than char (CS1008)
                var bt = ResolveType(n.List3[0], scope);
                if (bt.IsIntegral && bt.Kind != TypeKind.Char) t.EnumBase = bt;
                else if (!bt.IsError) _c.Error("CS1008", "Type byte, sbyte, short, ushort, int, uint, long, or ulong expected", n.List3[0]);
            }
            return;
        }
        if (n.List3 != null)
        {
            foreach (var b in n.List3)
            {
                // Attribute declarations from --ref (: Attribute). Attributes are used only for name resolution and emit no IL
                if (t.IsRef && b.Kind == NodeKind.TypeName && b.Text == "Attribute" && (b.A == null || b.A.Text == "System"))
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
                // User attribute classes (inheriting System.Attribute)
                else if (bt.IsBcl && bt.BclKey == "System.Attribute" && !t.IsInterface)
                    _c.Refuse(Refusal.Declaration("ClassInheritance(System.Attribute)", Reason.Semantic), b);
                else if (!bt.IsError)
                {
                    if (t.IsInterface) _c.Error("CS0527", "Type '" + bt.Display() + "' in interface list is not an interface", b);
                    else _c.Refuse(Refusal.Declaration("ClassInheritance(" + bt.FullDisplay() + ")", Reason.Semantic), b);
                }
            }
        }
    }

    // ---- Type resolution ----

    private static bool IsVoid(Node n) => n.Kind == NodeKind.PredefType && n.Text == "void";

    // void is a type only as a return type: ResolveType rejects it (CS1547), and a parameter has its own diagnostic
    public TypeSym ResolveReturnType(Node n, TypeScope scope) => IsVoid(n) ? TypeSym.VoidType : ResolveType(n, scope);

    public TypeSym ResolveParamType(Node n, TypeScope scope)
    {
        if (!IsVoid(n)) return ResolveType(n, scope);
        _c.Error("CS1536", "Invalid parameter type 'void'", n);
        return TypeSym.ErrorType;
    }

    public TypeSym ResolveType(Node n, TypeScope scope)
    {
        _typeDepth++;
        var t = ResolveTypeCore(n, scope);
        _typeDepth--;
        // A Dictionary or a HashSet is refused where its type is written: no value of it can be made, and no backend has the type
        var key = n.File.IsRef || n.File.IsLibrary ? null : Subset.KeyRefusal(t);
        // Runtime: no output has keys of value equality, float or delegate types
        if (key != null) _c.Refuse(Refusal.Syntax(key, Reason.Runtime), n);
        // A type of the host that is written is a use of it (the type syntax of declarations uses host types too)
        if (n.Kind == NodeKind.TypeName && t.Decl != null && t.Decl.IsRef) _c.HostUses.Add(new HostUse(n.File, n.Pos, _typeDepth, null, t));
        return t;
    }

    private TypeSym ResolveTypeCore(Node n, TypeScope scope)
    {
        switch (n.Kind)
        {
            case NodeKind.PredefType:
                return Predefined(n.Text, n);
            case NodeKind.ArrayType:
                {
                    var elem = ResolveType(n.A!, scope);
                    if (n.Value != 2) return _c.Interner.ArrayOf(elem);
                    // A refused type is an error type: what uses it was refused with it
                    _c.Refuse(Refusal.Syntax("MultiDimensionalArray", Reason.Semantic), n);
                    return TypeSym.ErrorType;
                }
            case NodeKind.NullableType:
                {
                    var inner = ResolveType(n.A!, scope);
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
            case NodeKind.TupleType:
                {
                    var elements = new List<TypeSym>();
                    var names = new List<string>();
                    foreach (var e in n.List!)
                    {
                        elements.Add(ResolveType(e.A!, scope));
                        names.Add(e.Text);
                    }
                    var t = _c.Interner.Tuple(elements, names);
                    // Reject tuples with 8 or more elements. A refused type is an error type: what uses it was refused with it
                    if (n.Count <= 7 || n.File.IsRef || n.File.IsLibrary) return t;
                    _c.Refuse(Refusal.Syntax("TupleArity", Reason.Semantic), n);
                    return TypeSym.ErrorType;
                }
            case NodeKind.TypeName:
                return ResolveTypeName(n, scope);
        }
        _c.Error("CS0246", "The type or namespace name could not be found", n);
        return TypeSym.ErrorType;
    }

    public TypeSym Predefined(string name, Node at)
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
                _c.Error("CS1547", "Keyword 'void' cannot be used in this context", at);
                return TypeSym.ErrorType;
            case "object": return TypeSym.ObjectType;
            case "uint": return TypeSym.UIntType;
            case "short": return TypeSym.ShortType;
            case "sbyte": return TypeSym.SByteType;
            case "ushort": return TypeSym.UShortType;
            case "double":
                _c.Refuse(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), at);
                return TypeSym.DoubleType;
            case "long":
            case "ulong":
                _c.Refuse(Refusal.Syntax("LongType (numbers are int and float)", Reason.Runtime), at);
                return TypeSym.LongType;
            case "?":
                return TypeSym.ErrorType;
            case "decimal":
                _c.Refuse(Refusal.Syntax("DecimalType", Reason.Runtime), at);
                return TypeSym.ErrorType;
        }
        _c.Refuse(Refusal.Api("type '" + name + "'", Reason.Runtime), at);
        return TypeSym.ErrorType;
    }

    private List<TypeSym>? TypeArgs(Node n, TypeScope scope)
    {
        if (n.List == null) return null;
        var args = new List<TypeSym>();
        foreach (var a in n.List) args.Add(ResolveType(a, scope));
        return args;
    }

    private TypeSym ResolveTypeName(Node n, TypeScope scope)
    {
        var args = TypeArgs(n, scope);
        int arity = args == null ? 0 : args.Count;
        if (n.A != null)
        {
            // Qualified name: the outer part is a namespace or a type
            string? qual = QualifiedText(n.A);
            if (qual != null)
            {
                TypeDeclSym? decl;
                if (IsRooted(n)) _c.TypesByFullName.TryGetValue(Compilation.TypeKey(qual + "." + n.Text, arity), out decl);
                else decl = FindTypeInNamespaceOrType(qual, n.Text, arity, scope);
                if (decl != null) return Instantiate(decl, args, n);
                if (IsLibraryNamespace(qual))
                {
                    var bt = BuiltinType(n.Text, args, n, qual);
                    if (bt != null) return bt;
                }
                string qualKey = qual + "." + BclMetadataName(n.Text, arity);
                if (BclCatalog.TypeDisplay(qualKey) != null) return BclTypeMention(qualKey, n);
            }
            var outerType = ResolveType(n.A, scope);
            if (outerType.Kind == TypeKind.Dict && (n.Text == "KeyCollection" || n.Text == "ValueCollection"))
            {
                return _c.Interner.Collection(n.Text == "KeyCollection" ? TypeKind.KeyCollection : TypeKind.ValueCollection, outerType.Args!);
            }
            if (outerType.Decl != null)
            {
                foreach (var nested in outerType.Decl.Nested)
                {
                    if (nested.Name == n.Text && nested.TypeParams.Count == arity) return Instantiate(nested, args, n);
                }
            }
            _c.Error("CS0246", "The type or namespace name '" + n.Text + "' could not be found", n);
            return TypeSym.ErrorType;
        }
        if (n.Value == 1)
        {
            if (_c.TypesByFullName.TryGetValue(Compilation.TypeKey(n.Text, arity), out var rootType) && rootType.Outer == null) return Instantiate(rootType, args, n);
            var rootBuiltin = BuiltinType(n.Text, args, n, null);
            if (rootBuiltin != null) return rootBuiltin;
            _c.Error("CS0400", "The type or namespace name '" + n.Text + "' could not be found in the global namespace", n);
            return TypeSym.ErrorType;
        }
        var found = LookupTypeByName(n.Text, arity, scope);
        if (found != null)
        {
            if (found.Kind == TypeKind.TypeParam) return found;
            if (found.Decl != null) return Instantiate(found.Decl, args, n);
            return found;
        }
        // Only TinySystem.Random is mapped. The Random visible with only using System is System.Random
        if (n.Text == "Random" && arity == 0 && !scope.Usings.Contains("TinySystem") && scope.Usings.Contains("System"))
        {
            // Semantic: the sequence of System.Random cannot be reproduced. TinySystem.Random gives the same one on every output
            _c.Refuse(Refusal.Api("System.Random (use TinySystem.Random)", Reason.Semantic), n);
            return TypeSym.ErrorType;
        }
        var builtin = BuiltinVisible(n.Text, scope) ? BuiltinType(n.Text, args, n, null) : null;
        if (builtin != null) return builtin;
        string? bclKey = BclTypeKey(n.Text, arity, scope);
        if (bclKey != null) return BclTypeMention(bclKey, n);
        _c.Error("CS0246", "The type or namespace name '" + n.Text + "' could not be found (are you missing a using directive or an assembly reference?)", n);
        return TypeSym.ErrorType;
    }

    // BCL and TinySystem namespaces (they can qualify built-in types)
    public static bool IsLibraryNamespace(string ns)
    {
        return ns == "System" || ns.StartsWith("System.") || ns == "TinySystem" || ns.StartsWith("TinySystem.");
    }

    // Whether it is a qualified name starting with global::
    private static bool IsRooted(Node n)
    {
        var cur = n;
        while (cur.A != null) cur = cur.A;
        return cur.Value == 1;
    }

    private string? QualifiedText(Node n)
    {
        if (n.Kind == NodeKind.TypeName && n.List == null)
        {
            if (n.A == null) return n.Text;
            var q = QualifiedText(n.A);
            if (q == null) return null;
            return q + "." + n.Text;
        }
        return null;
    }

    private TypeDeclSym? FindTypeInNamespaceOrType(string qual, string name, int arity, TypeScope scope)
    {
        // If the head of the qualification is a using alias, replace it with the alias target (namespace or type)
        if (scope.Aliases != null)
        {
            var parts = qual.Split('.');
            if (scope.Aliases.TryGetValue(parts[0], out var target))
            {
                parts[0] = target;
                qual = string.Join(".", parts);
            }
        }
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

    // BCL type at the place where the type is written. Types not in the subset are TCS1002
    private TypeSym BclTypeMention(string key, Node at)
    {
        // The System.ValueTuple name is written with tuple syntax
        if (key.StartsWith("System.ValueTuple"))
        {
            _c.Refuse(Refusal.Syntax("ValueTupleName", Reason.Semantic), at);
            return TypeSym.ErrorType;
        }
        if (!IsTypeCheckOnlyBcl(key)) _c.Refuse(Refusal.Api(BclCatalog.TypeDisplay(key) ?? "", Reason.Runtime), at);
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
                    if (cur != scope.Type) break;
                    return _c.Interner.TypeParam(name, i, false, cur.Decl.List2 != null && i < cur.Decl.List2.Count && (cur.Decl.List2[i].Value & 2) != 0);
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

    private TypeSym Instantiate(TypeDeclSym decl, List<TypeSym>? args, Node at)
    {
        int arity = args == null ? 0 : args.Count;
        if (arity != decl.TypeParams.Count)
        {
            _c.Error("CS0305", "Using the generic type '" + decl.Name + "' requires " + decl.TypeParams.Count + " type arguments", at);
            return TypeSym.ErrorType;
        }
        // Users of a delegate declaration (outside the subset; the declaration is TCS1001) treat it as the delegate type of its signature
        if (decl.Decl.Has(Mods.Delegate) && decl.Decl.C != null && decl.Scope != null) return DelegateOf(decl, args);
        return _c.Interner.OfDecl(decl, args);
    }

    private TypeSym DelegateOf(TypeDeclSym decl, List<TypeSym>? args)
    {
        var ps = new List<TypeSym>();
        if (decl.Decl.B != null && decl.Decl.B.List != null)
        {
            foreach (var p in decl.Decl.B.List)
            {
                var pt = p.A != null ? ResolveParamType(p.A, decl.Scope!) : TypeSym.ErrorType;
                ps.Add(args != null ? pt.Subst(args, null) : pt);
            }
        }
        var ret = ResolveReturnType(decl.Decl.C!, decl.Scope!);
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
            var dummy = new Node(NodeKind.Name, _c.Files[0], 0);
            return BuiltinType(last, null, dummy, qual);
        }
        return null;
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
    public TypeSym? BuiltinType(string name, List<TypeSym>? args, Node at, string? qual)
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
        if (!t.IsStruct || t.IsRef || !t.Decl.Has(Mods.Readonly)) return;
        foreach (var m in t.Members)
        {
            if (m.IsStatic) continue;
            if (m.Kind == SymKind.Field && !m.IsReadonly) _c.Error("CS8340", "Instance fields of readonly structs must be readonly.", m.Decl!);
            else if (m.Kind == SymKind.Property && m.IsAuto && m.HasSetter) _c.Error("CS8341", "Auto-implemented instance properties in readonly structs must be readonly.", m.Decl!);
        }
    }

    // `readonly` on a method, a property or an accessor says that the member does not change `this`, so C# takes it once, on an instance member of a struct that could change it:
    // a constructor, an operator and a member outside a struct do not take the modifier (CS0106) and a static member has no `this` (CS8657).
    // Binder and the order pass read these modifiers as that promise, so a misplaced one must not get past here.
    // Host declarations from --ref are not checked
    private void CheckReadonlyPlacement(TypeDeclSym t, Node m, Symbol s)
    {
        if (t.IsRef) return;
        Node? get = m.Kind == NodeKind.Property ? m.B : null;
        Node? set = m.Kind == NodeKind.Property ? m.C : null;
        bool onGet = get != null && get.Has(Mods.Readonly);
        bool onSet = set != null && set.Has(Mods.Readonly);
        if (!t.IsStruct || m.Kind == NodeKind.Ctor || m.Kind == NodeKind.OperatorDecl)
        {
            if (m.Has(Mods.Readonly)) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", m);
            if (onGet) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", get!);
            if (onSet) _c.Error("CS0106", "The modifier 'readonly' is not valid for this item", set!);
            return;
        }
        if (m.Kind == NodeKind.Method)
        {
            if (!m.Has(Mods.Readonly) || !s.IsStatic) return;
            var types = new List<string>();
            foreach (var p in s.Params!) types.Add(p.Type.Display());
            string typeParams = s.TypeParams != null ? "<" + string.Join(", ", s.TypeParams) + ">" : "";
            _c.Error("CS8657", "Static member '" + t.Name + "." + s.Name + typeParams + "(" + string.Join(", ", types) + ")' cannot be marked 'readonly'.", m);
            return;
        }
        string name = t.Name + "." + s.Name;
        if (m.Has(Mods.Readonly))
        {
            if (s.IsStatic) _c.Error("CS8657", "Static member '" + name + "' cannot be marked 'readonly'.", m);
            else if (s.IsAuto && s.HasSetter) _c.Error("CS8659", "Auto-implemented property '" + name + "' cannot be marked 'readonly' because it has a 'set' accessor.", m);
        }
        if (onGet && onSet) _c.Error("CS8661", "Cannot specify 'readonly' modifiers on both accessors of property or indexer '" + name + "'. Instead, put a 'readonly' modifier on the property itself.", m);
        else if ((onGet || onSet) && (get == null || set == null)) _c.Error("CS8664", "'" + name + "': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor", m);
        if (onGet) CheckReadonlyAccessor(m, s, get!, name);
        if (onSet) CheckReadonlyAccessor(m, s, set!, name);
    }

    // A readonly accessor does not repeat the modifier of its property (CS8660), and it is an accessor that has a `this` it can leave unchanged:
    // a static accessor has no `this` (CS8657), and an init accessor (CS8903) and the set accessor of an auto property (CS8658) exist to write it
    private void CheckReadonlyAccessor(Node m, Symbol s, Node acc, string name)
    {
        if (m.Has(Mods.Readonly)) _c.Error("CS8660", "Cannot specify 'readonly' modifiers on both property or indexer '" + name + "' and its accessor. Remove one of them.", acc);
        else if (s.IsStatic) _c.Error("CS8657", "Static member '" + name + "." + acc.Text + "' cannot be marked 'readonly'.", acc);
        else if (acc.Text == "init") _c.Error("CS8903", "'init' accessors cannot be marked 'readonly'. Mark '" + name + "' readonly instead.", acc);
        else if (acc.Text == "set" && acc.A == null && acc.B == null) _c.Error("CS8658", "Auto-implemented 'set' accessor '" + name + ".set' cannot be marked 'readonly'.", acc);
    }

    private void DeclareMembers(TypeDeclSym t)
    {
        var scope = ScopeOf(t);
        var n = t.Decl;
        if (t.IsEnum)
        {
            if (n.List != null)
            {
                foreach (var em in n.List)
                {
                    var s = new Symbol(SymKind.EnumMember, em.Text, _c.Interner.OfDecl(t, null));
                    s.Id = _c.Ids.Field(t.Id, em.Text);
                    s.Owner = t;
                    s.IsStatic = true;
                    s.IsConst = true;
                    s.Decl = em;
                    // Binder folds the value as a constant. Without an initializer, it is the previous value + 1
                    s.ConstState = em.A == null ? 0 : -1;
                    if (em.A == null) s.ConstVal = null;
                    CheckDuplicate(t, s, em);
                    t.AddMember(s);
                }
            }
            return;
        }
        if (t.IsRecord && n.A != null)
        {
            t.RecordParams = new List<ParamSym>();
            var positional = n.A.List != null ? n.A.List : new List<Node>();
            foreach (var p in positional)
            {
                var pt = ResolveParamType(p.A!, scope);
                var ps = new ParamSym(p.Text, pt);
                ps.Default = p.B;
                t.RecordParams.Add(ps);
                var prop = new Symbol(SymKind.Property, p.Text, pt);
                prop.Id = _c.Ids.Property(t.Id, p.Text);
                prop.Owner = t;
                prop.HasGetter = true;
                // Positional properties of a (non-readonly) record struct are writable
                prop.HasSetter = t.DeclKind == DeclKinds.RecordStruct && !n.Has(Mods.Readonly);
                prop.IsInit = true;
                prop.IsAuto = true;
                prop.IsPositional = true;
                prop.Decl = p;
                t.AddMember(prop);
            }
            var ctor = new Symbol(SymKind.Ctor, ".ctor", TypeSym.VoidType);
            ctor.Owner = t;
            ctor.Params = t.RecordParams;
            ctor.Id = _c.Ids.Ctor(t.Id, ParamKeys(ctor.Params));
            ctor.IsPositional = true;
            ctor.Decl = n.A;
            t.AddCtor(ctor);
        }
        if (n.List == null) return;
        foreach (var m in n.List)
        {
            switch (m.Kind)
            {
                case NodeKind.Field:
                    {
                        TypeSym ft;
                        if (IsVoid(m.A!) && !m.Has(Mods.Const))
                        {
                            _c.Error("CS0670", "Field cannot have void type", m.A!);
                            ft = TypeSym.ErrorType;
                        }
                        else ft = ResolveType(m.A!, scope);
                        if (m.Has(Mods.Const) && !ft.CanBeConst)
                            _c.Error("CS0283", "The type '" + ft.Display() + "' cannot be declared const", m.A!);
                        foreach (var v in m.List!)
                        {
                            var s = new Symbol(SymKind.Field, v.Text, ft);
                            s.Id = _c.Ids.Field(t.Id, v.Text);
                            s.Owner = t;
                            s.IsStatic = m.Has(Mods.Static) || m.Has(Mods.Const);
                            s.IsConst = m.Has(Mods.Const);
                            s.IsReadonly = m.Has(Mods.Readonly) || s.IsConst;
                            s.Decl = v;
                            s.Modifiers = m.Flags;
                            if (v.A != null)
                            {
                                s.InitPos = v.A.Pos;
                                s.InitEnd = v.A.End;
                            }
                            if (s.IsConst) s.ConstState = -1;
                            if (s.IsConst && v.A == null) _c.Error("CS0145", "A const field requires a value to be provided", v);
                            CheckDuplicate(t, s, v);
                            t.AddMember(s);
                        }
                        break;
                    }
                case NodeKind.Property:
                    {
                        TypeSym pt;
                        if (IsVoid(m.A!))
                        {
                            _c.Error("CS0547", "'" + t.Name + "." + m.Text + "': property or indexer cannot have void type", m);
                            pt = TypeSym.ErrorType;
                        }
                        else pt = ResolveType(m.A!, scope);
                        var s = new Symbol(SymKind.Property, m.Text, pt);
                        s.Id = _c.Ids.Property(t.Id, m.Text);
                        s.Owner = t;
                        s.IsStatic = m.Has(Mods.Static);
                        s.Decl = m;
                        s.Modifiers = m.Flags;
                        s.IsExpressionBodied = m.Value == 1;
                        s.IsBodiless = m.Value != 1 && (m.B != null || m.C != null) && (m.B == null || m.B.A == null && m.B.B == null) && (m.C == null || m.C.A == null && m.C.B == null);
                        s.SetterFirst = m.B != null && m.C != null && m.C.Pos < m.B.Pos;
                        if (m.D != null)
                        {
                            s.InitPos = m.D.Pos;
                            s.InitEnd = m.D.End;
                        }
                        s.HasGetter = m.B != null;
                        s.HasSetter = m.C != null && m.C.Text != "init";
                        s.IsInit = m.C != null && m.C.Text == "init";
                        bool getAuto = m.B != null && m.B.A == null && m.B.B == null;
                        bool setAuto = m.C == null || m.C.A == null && m.C.B == null;
                        s.IsAuto = getAuto && setAuto && !t.IsInterface;
                        if (t.IsInterface) s.IsAuto = false;
                        CheckReadonlyPlacement(t, m, s);
                        CheckDuplicate(t, s, m);
                        t.AddMember(s);
                        break;
                    }
                case NodeKind.Method:
                    {
                        var s = new Symbol(SymKind.Method, m.Text, TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = m.Has(Mods.Static);
                        s.Decl = m;
                        s.Modifiers = m.Flags;
                        s.HasBody = m.B != null || m.C != null;
                        if (m.List2 != null)
                        {
                            s.TypeParams = new List<string>();
                            foreach (var tp in m.List2) s.TypeParams.Add(tp.Text);
                        }
                        List<bool>? structFlags = null;
                        if (m.List2 != null)
                        {
                            structFlags = new List<bool>();
                            foreach (var tpn in m.List2) structFlags.Add((tpn.Value & 2) != 0);
                        }
                        var mscope = scope.WithMethodTypeParams(s.TypeParams, structFlags);
                        if (s.TypeParams != null)
                        {
                            s.TypeParamConstraints = ResolveConstraints(m.List2, mscope, true);
                            s.TypeParamClass = ClassFlags(m.List2);
                        }
                        s.Type = ResolveReturnType(m.A!, mscope);
                        s.Params = Params(m, mscope);
                        s.Id = _c.Ids.Method(t.Id, s.Name, s.TypeParams != null ? s.TypeParams.Count : 0, ParamKeys(s.Params));
                        CheckReadonlyPlacement(t, m, s);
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
                        // override / virtual / abstract are reported by the syntax compliance check (Compliance)
                        var sameName = t.Lookup(s.Name);
                        if (sameName != null)
                        {
                            foreach (var other in sameName)
                            {
                                // An override inherits the base signature (including type argument constraints), so it is not compared here (override is outside the subset)
                                if (other.Kind == SymKind.Method && other.Id == s.Id && !m.Has(Mods.Override) && !(other.Decl != null && other.Decl.Has(Mods.Override)))
                                {
                                    _c.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + s.Name + "' with the same parameter types", m);
                                    break;
                                }
                            }
                        }
                        t.AddMember(s);
                        break;
                    }
                case NodeKind.Ctor:
                    {
                        var s = new Symbol(SymKind.Ctor, ".ctor", TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = m.Has(Mods.Static);
                        s.Decl = m;
                        s.Modifiers = m.Flags;
                        s.HasBody = m.B != null || m.C != null;
                        s.Params = Params(m, scope);
                        s.Id = _c.Ids.Ctor(t.Id, ParamKeys(s.Params));
                        CheckReadonlyPlacement(t, m, s);
                        if (s.IsStatic)
                        {
                            _c.Refuse(Refusal.Syntax("StaticConstructor", Reason.Semantic), m);
                            break;
                        }
                        foreach (var other in t.Ctors)
                        {
                            if (other.Id == s.Id)
                            {
                                _c.Error("CS0111", "Type '" + t.Name + "' already defines a member called '" + t.Name + "' with the same parameter types", m);
                                break;
                            }
                        }
                        t.AddCtor(s);
                        break;
                    }
                case NodeKind.OperatorDecl:
                    {
                        var s = new Symbol(SymKind.Method, "op_" + OperatorName(m.Text, m.Count), TypeSym.VoidType);
                        s.Owner = t;
                        s.IsStatic = true;
                        s.Decl = m;
                        s.Modifiers = m.Flags;
                        s.Operator = m.Text;
                        s.HasBody = m.B != null || m.C != null;
                        s.Type = ResolveReturnType(m.A!, scope);
                        s.Params = Params(m, scope);
                        // An operator is the method of its metadata name (op_Addition), as in C#
                        s.Id = _c.Ids.Method(t.Id, s.Name, 0, ParamKeys(s.Params));
                        CheckReadonlyPlacement(t, m, s);
                        if (!t.IsInterface) CheckOperator(t, m, s);
                        t.AddMember(s);
                        break;
                    }
            }
        }
    }

    // A user-defined operator of a class or struct is public and static (CS0558), returns a value (CS0590),
    // and takes the containing type (or its T?): as its parameter when unary (CS0562), as one of its parameters when binary (CS0563).
    // An interface operator is a static abstract member, which tcs does not support
    private void CheckOperator(TypeDeclSym t, Node m, Symbol s)
    {
        if (!m.Has(Mods.Public) || !m.Has(Mods.Static))
        {
            var types = new List<string>();
            foreach (var p in s.Params!) types.Add(p.Type.Display());
            _c.Error("CS0558", "User-defined operator '" + t.Name + ".operator " + m.Text + "(" + string.Join(", ", types) + ")' must be declared static and public", m);
        }
        if (s.Type.Kind == TypeKind.Void) _c.Error("CS0590", "User-defined operators cannot return void", m);
        bool takesOwner = false;
        foreach (var p in s.Params!)
        {
            if (p.Type.IsError || IlTypes.UnwrapNullable(p.Type).Decl == t) takesOwner = true;
        }
        if (takesOwner) return;
        if (s.Params!.Count == 1) _c.Error("CS0562", "The parameter of a unary operator must be the containing type", m);
        else if (s.Params.Count == 2) _c.Error("CS0563", "One of the parameters of a binary operator must be the containing type", m);
    }

    // Marker for where T : class (the parser puts it in bit 1 of the type argument's Value)
    private static List<bool> ClassFlags(List<Node>? typeParams)
    {
        var result = new List<bool>();
        if (typeParams == null) return result;
        foreach (var tp in typeParams) result.Add((tp.Value & 1) != 0);
        return result;
    }

    // methodParams: typeParams are the type parameters of a method (a constraint can also name the containing type's)
    private List<List<TypeSym>> ResolveConstraints(List<Node>? typeParams, TypeScope scope, bool methodParams)
    {
        var result = new List<List<TypeSym>>();
        if (typeParams == null) return result;
        foreach (var tp in typeParams)
        {
            var list = new List<TypeSym>();
            if (tp.List != null)
            {
                foreach (var c in tp.List) list.Add(ResolveType(c, scope));
            }
            result.Add(list);
        }
        var path = new List<int>();
        var done = new HashSet<int>();
        for (int i = 0; i < typeParams.Count; i++) DropCircularConstraints(i, typeParams, result, methodParams, path, done);
        return result;
    }

    // A constraint that leads back to a type parameter on the current path through the type parameters of the same declaration is CS0454.
    // Like C#, the walk follows declaration order, reports such a constraint at the type parameter it names, and drops it,
    // so walks over the constraints in binding (conversions, member lookup) end
    private void DropCircularConstraints(int i, List<Node> typeParams, List<List<TypeSym>> constraints, bool methodParams, List<int> path, HashSet<int> done)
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
                    _c.Error("CS0454", "Circular constraint dependency involving '" + typeParams[c.Index].Text + "' and '" + typeParams[i].Text + "'", typeParams[c.Index]);
                    continue;
                }
                DropCircularConstraints(c.Index, typeParams, constraints, methodParams, path, done);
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
                    _c.Error("CS0523", "Struct member '" + t.Name + "." + m.Name + "' of type '" + m.Type.Display() + "' causes a cycle in the struct layout", m.Decl!);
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

    private void CheckDuplicate(TypeDeclSym t, Symbol s, Node at)
    {
        var existing = t.Lookup(s.Name);
        if (existing != null)
            _c.Error("CS0102", "The type '" + t.Name + "' already contains a definition for '" + s.Name + "'", at);
    }

    private List<ParamSym> Params(Node m, TypeScope scope)
    {
        var result = new List<ParamSym>();
        if (m.List == null) return result;
        foreach (var p in m.List)
        {
            var pt = ResolveParamType(p.A!, scope);
            var ps = new ParamSym(p.Text, pt);
            ps.IsOut = p.Has(Mods.Out);
            ps.IsByRef = p.Has(Mods.Out) || p.Has(Mods.Ref) || p.Has(Mods.In);
            ps.IsThis = p.Has(Mods.This);
            ps.Default = p.B;
            // Runtime: IL has no managed references (an out parameter is a value the call returns)
            if (p.Has(Mods.Ref)) _c.Refuse(Refusal.Syntax("RefParameter", Reason.Runtime), p);
            if (p.Has(Mods.In)) _c.Refuse(Refusal.Syntax("InParameter", Reason.Runtime), p);
            if (p.Has(Mods.Params)) _c.Refuse(Refusal.Declaration("ParamsParameter", Reason.Semantic), p);
            result.Add(ps);
        }
        return result;
    }

    // ---- IL names (IlName) ----

    private void AssignIlNames(TypeDeclSym t)
    {
        if (t.IsStruct)
        {
            bool immutable = t.Decl.Has(Mods.Readonly);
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
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Field || m.Kind == SymKind.Property || m.Kind == SymKind.EnumMember) m.IlName = m.Name;
        }
        if (t.IsRef) AssignHostNames(t);
    }

    // The members of --ref types (host) have their host names (Names.HostMember, Names.HostConst)
    private static void AssignHostNames(TypeDeclSym t)
    {
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.EnumMember) m.IlName = Names.HostConst(m.Name);
            else m.IlName = Names.HostMember(m.Name);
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
                    if (symbols.TryGetValue(symbol, out other) && Names.HostPath(other.Owner!) != path) _c.Refuse(HostCSymbolCollision(symbol, MemberDisplay(other)), m.Decl!);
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
        if (!(m.Kind == SymKind.Method && other.Kind == SymKind.Method && m.Name == other.Name)) _c.Refuse(HostNameCollision(text, MemberDisplay(other)), m.Decl!);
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
