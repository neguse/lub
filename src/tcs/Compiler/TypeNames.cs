using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Context for resolving types (position within a declaration). A scope is made whole and never written: Declare keeps the scopes of the declared types in the symbol table
public sealed class TypeScope
{
    public readonly TypeDeclSym? Type;
    public readonly string Namespace;
    public readonly List<string> Usings;
    // Namespace in which each Usings element was written ("" is the compilation unit). Used to search extension methods from the inner scope outward
    public readonly List<string>? UsingLevels;
    public readonly List<string>? MethodTypeParams;
    // where T : struct of method type arguments (same order as MethodTypeParams)
    public readonly List<bool>? MethodTypeParamStruct;
    // The file the syntax being resolved is written in, by its index among the files of the compile (Compilation.Syntax): a scope is part of what Declare gives,
    // which outlives the parse it was made from
    public readonly int File;
    // using X = A.B;
    public readonly Dictionary<string, string>? Aliases;

    public TypeScope(int file, string ns, List<string> usings, List<string>? usingLevels, TypeDeclSym? type, Dictionary<string, string>? aliases,
        List<string>? methodTypeParams, List<bool>? methodTypeParamStruct)
    {
        File = file;
        Namespace = ns;
        Usings = usings;
        UsingLevels = usingLevels;
        Type = type;
        Aliases = aliases;
        MethodTypeParams = methodTypeParams;
        MethodTypeParamStruct = methodTypeParamStruct;
    }

    public TypeScope WithType(TypeDeclSym t) => new TypeScope(File, Namespace, Usings, UsingLevels, t, Aliases, MethodTypeParams, MethodTypeParamStruct);

    public TypeScope WithMethodTypeParams(List<string>? tps) => new TypeScope(File, Namespace, Usings, UsingLevels, Type, Aliases, tps, null);

    public TypeScope WithMethodTypeParams(List<string>? tps, List<bool>? structs) => new TypeScope(File, Namespace, Usings, UsingLevels, Type, Aliases, tps, structs);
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

// The names of types written in a scope, resolved to the types of the symbol table: what Declare resolves in signatures, and the binder in bodies.
// Declare gives each declared type its scope (Scope) before it resolves any signature
// What resolving a type name tells the bind it is a part of: what it resolved has an error of C# (TypeError) or a row that stops every output (TypeFailed),
// so the construct it is written in has no node
public interface TypeFailures
{
    void TypeFailed();
    void TypeError();
}

public sealed class TypeNames
{
    private readonly Compilation _c;
    // Where resolving reports: Declare's for Declare, the bind's for the bind of a site
    private readonly Reports _out;
    // The bind the names are resolved for (null: Declare)
    private readonly TypeFailures? _failures;
    // How deep the type syntax being resolved is nested in the type syntax around it
    private int _typeDepth;

    /// <summary>compile c の symbol table の scope で名前を解決し、output に報告するもの。scope は Declare が決め (Scope、MemberScope)、その後は誰も書かない。</summary>
    public TypeNames(Compilation c, Reports output, TypeFailures? failures)
    {
        _c = c;
        _out = output;
        _failures = failures;
    }

    // An error where a name is written: what the name is written in fails
    private void Error(string code, string message, SyntaxFile file, Syntax at)
    {
        _out.Error(code, message, file, at);
        if (_failures != null) _failures.TypeError();
    }

    // The row r refuses a name where it is written: a row that stops every output makes what the name is written in fail
    private void RefuseRow(Refusal r, SyntaxFile file, Syntax at)
    {
        _out.Refuse(r, file, at);
        if (_failures != null && r.Blocks == Outputs.Both) _failures.TypeFailed();
    }

    // Whether the forms written in file are refused where the subset has no row for them: --ref declarations and the libraries tcs ships are what they are
    public static bool Refusable(SyntaxFile file) => !file.Source.IsRef && !file.Source.IsLibrary;

    /// <summary>宣言した型 t の名前を解決する scope を決める (Declare)。</summary>
    public void Scope(TypeDeclSym t, TypeScope scope) => _c.Symbols.Scopes[t] = scope;

    /// <summary>partial な型の後の宣言に書いた member m の名前を解決する scope を決める (Declare)。</summary>
    public void MemberScope(Symbol m, TypeScope scope) => _c.Symbols.MemberScopes[m] = scope;

    // The global usings of all files (excluding aliases)
    public List<string> GlobalUsings => _c.Symbols.GlobalUsings;

    // The file a scope is written in, in the parse of the compile
    private SyntaxFile FileOf(TypeScope scope) => _c.Syntax[scope.File];

    // The scope that resolves the names written in a declared type (closed instances, made after binding, resolve no names)
    public TypeScope ScopeOf(TypeDeclSym t) => _c.Symbols.Scopes[t];

    // The scope that resolves the names written in the member m of t (null: in t itself): that of the declaration of t that m is written in
    public TypeScope ScopeOf(TypeDeclSym t, Symbol? m)
    {
        TypeScope? part;
        if (m != null && _c.Symbols.MemberScopes.TryGetValue(m, out part)) return part;
        return _c.Symbols.Scopes[t];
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
            if (_c.Symbols.TypesByFullName.TryGetValue(name, out var t)) result.Add(t);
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

    // ---- Type resolution ----
    // The type syntax is written in scope.File

    public static bool IsVoid(TypeSyntax n) => n is PredefTypeSyntax p && p.Name == "void";

    // void is a type only as a return type: ResolveType rejects it (CS1547), and a parameter has its own diagnostic
    public TypeSym ResolveReturnType(TypeSyntax n, TypeScope scope) => IsVoid(n) ? TypeSym.VoidType : ResolveType(n, scope);

    public TypeSym ResolveParamType(TypeSyntax n, TypeScope scope)
    {
        if (!IsVoid(n)) return ResolveType(n, scope);
        Error("CS1536", "Invalid parameter type 'void'", FileOf(scope), n);
        return TypeSym.ErrorType;
    }

    public TypeSym ResolveType(TypeSyntax n, TypeScope scope)
    {
        _typeDepth++;
        var t = ResolveTypeCore(n, scope);
        _typeDepth--;
        var file = FileOf(scope);
        // A Dictionary or a HashSet is refused where its type is written: no value of it can be made, and no backend has the type
        var key = file.Source.IsRef || file.Source.IsLibrary ? null : Subset.KeyRefusal(t);
        // Runtime: no output has keys of value equality, float or delegate types
        if (key != null) RefuseRow(Refusal.Syntax(key, Reason.Runtime), file, n);
        // A type of the host that is written is a use of it (the type syntax of declarations uses host types too)
        if (n is TypeNameSyntax && t.Decl != null && t.Decl.IsRef) _out.UseOfHost(file, n, _typeDepth, null, t);
        // A type of a library that is written is a use of it, and a tuple type is one of System.ValueTuple
        if (t.Kind == TypeKind.Tuple) _out.UseTuple(file, t.Args!.Count);
        else _out.UseLibrary(file, t.Decl);
        return t;
    }

    public TypeSym ResolveTypeCore(TypeSyntax n, TypeScope scope)
    {
        switch (n)
        {
            case PredefTypeSyntax predef:
                return Predefined(predef.Name, FileOf(scope), predef);
            case ArrayTypeSyntax array:
                {
                    var elem = ResolveType(array.Elem, scope);
                    if (!array.MultiDim) return _c.Interner.ArrayOf(elem);
                    // A refused type is an error type: what uses it was refused with it
                    RefuseRow(Refusal.Syntax("MultiDimensionalArray", Reason.Semantic), FileOf(scope), array);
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
                    if (tuple.Elems.Count <= 7 || FileOf(scope).Source.IsRef || FileOf(scope).Source.IsLibrary) return t;
                    RefuseRow(Refusal.Syntax("TupleArity", Reason.Semantic), FileOf(scope), tuple);
                    return TypeSym.ErrorType;
                }
            case TypeNameSyntax name:
                return ResolveTypeName(name, scope);
            case RefTypeSyntax:
            case ScopedTypeSyntax:
                return ResolveType(Unwrapped(n, FileOf(scope)), scope);
            case PointerTypeSyntax pointer:
                {
                    // Runtime: IL has no pointers
                    ResolveType(pointer.Elem, scope);
                    if (Refusable(FileOf(scope))) RefuseRow(Refusal.Syntax("PointerType", Reason.Runtime), FileOf(scope), pointer);
                    return TypeSym.ErrorType;
                }
        }
        Error("CS0246", "The type or namespace name could not be found", FileOf(scope), n);
        return TypeSym.ErrorType;
    }

    /// <summary>型 n から ref (`ref T`、`ref readonly T`) と scoped (`scoped T`) を除いた型。除いたものはそれぞれ書いた所で断る (file の形を断るとき)。</summary>
    public TypeSyntax Unwrapped(TypeSyntax n, SyntaxFile file)
    {
        while (true)
        {
            // Runtime: IL has no managed references, and no lifetimes
            if (n is RefTypeSyntax reference)
            {
                if (Refusable(file)) RefuseRow(Refusal.Syntax("RefType", Reason.Runtime), file, n);
                n = reference.Elem;
            }
            else if (n is ScopedTypeSyntax scoped)
            {
                if (Refusable(file)) RefuseRow(Refusal.Syntax("ScopedType", Reason.Runtime), file, n);
                n = scoped.Elem;
            }
            else return n;
        }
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
                Error("CS1547", "Keyword 'void' cannot be used in this context", file, at);
                return TypeSym.ErrorType;
            case "object": return TypeSym.ObjectType;
            case "uint": return TypeSym.UIntType;
            case "short": return TypeSym.ShortType;
            case "sbyte": return TypeSym.SByteType;
            case "ushort": return TypeSym.UShortType;
            case "double":
                RefuseRow(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), file, at);
                return TypeSym.DoubleType;
            case "long":
            case "ulong":
                RefuseRow(Refusal.Syntax("LongType (numbers are int and float)", Reason.Runtime), file, at);
                return TypeSym.LongType;
            case "?":
                return TypeSym.ErrorType;
            case "decimal":
                RefuseRow(Refusal.Syntax("DecimalType", Reason.Runtime), file, at);
                return TypeSym.ErrorType;
        }
        RefuseRow(Refusal.Api("type '" + name + "'", Reason.Runtime), file, at);
        return TypeSym.ErrorType;
    }

    public List<TypeSym>? TypeArgs(TypeNameSyntax n, TypeScope scope)
    {
        if (n.Args == null) return null;
        var args = new List<TypeSym>();
        foreach (var a in n.Args) args.Add(ResolveType(a, scope));
        return args;
    }

    public TypeSym ResolveTypeName(TypeNameSyntax n, TypeScope scope)
    {
        // Semantic: a name qualified with a using alias (`S::X`) is not implemented. It is refused at the alias, and resolved as the name in the alias target
        var alias = AliasQualifier(n, FileOf(scope));
        if (alias != null && Refusable(FileOf(scope))) RefuseRow(Refusal.Syntax("AliasQualifiedName", Reason.Semantic), FileOf(scope), alias);
        var args = TypeArgs(n, scope);
        int arity = args == null ? 0 : args.Count;
        if (n.Qualifier != null)
        {
            // Qualified name: the outer part is a namespace or a type
            string? qual = QualifiedText(n.Qualifier);
            if (qual != null)
            {
                TypeDeclSym? decl;
                if (IsRooted(n)) _c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(qual + "." + n.Name, arity), out decl);
                else
                {
                    qual = WithAliasTarget(qual, scope);
                    decl = FindTypeInNamespaceOrType(qual, n.Name, arity, scope);
                }
                if (decl != null) return Instantiate(decl, args, FileOf(scope), n);
                if (IsLibraryNamespace(qual))
                {
                    var bt = BuiltinType(n.Name, args, qual);
                    if (bt != null) return bt;
                }
                string qualKey = qual + "." + BclMetadataName(n.Name, arity);
                if (BclCatalog.TypeDisplay(qualKey) != null) return BclTypeMention(qualKey, FileOf(scope), n);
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
                    if (nested.Name == n.Name && nested.TypeParams.Count == arity) return Instantiate(nested, args, FileOf(scope), n);
                }
            }
            Error("CS0246", "The type or namespace name '" + n.Name + "' could not be found", FileOf(scope), n);
            return TypeSym.ErrorType;
        }
        if (n.Rooted)
        {
            if (_c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(n.Name, arity), out var rootType) && rootType.Outer == null) return Instantiate(rootType, args, FileOf(scope), n);
            var rootBuiltin = BuiltinType(n.Name, args, null);
            if (rootBuiltin != null) return rootBuiltin;
            Error("CS0400", "The type or namespace name '" + n.Name + "' could not be found in the global namespace", FileOf(scope), n);
            return TypeSym.ErrorType;
        }
        var found = LookupTypeByName(n.Name, arity, scope);
        if (found != null)
        {
            if (found.Kind == TypeKind.TypeParam) return found;
            if (found.Decl != null) return Instantiate(found.Decl, args, FileOf(scope), n);
            // A using alias of a type of the library outside the subset
            if (found.IsBcl) return BclTypeMention(found.BclKey, FileOf(scope), n);
            return found;
        }
        // Only TinySystem.Random is mapped. The Random visible with only using System is System.Random
        if (n.Name == "Random" && arity == 0 && !scope.Usings.Contains("TinySystem") && scope.Usings.Contains("System"))
        {
            // Semantic: the sequence of System.Random cannot be reproduced. TinySystem.Random gives the same one on every output
            RefuseRow(Refusal.Api("System.Random (use TinySystem.Random)", Reason.Semantic), FileOf(scope), n);
            return TypeSym.ErrorType;
        }
        var builtin = BuiltinVisible(n.Name, scope) ? BuiltinType(n.Name, args, null) : null;
        if (builtin != null) return builtin;
        string? bclKey = BclTypeKey(n.Name, arity, scope);
        if (bclKey != null) return BclTypeMention(bclKey, FileOf(scope), n);
        // Runtime: no output binds the members of a value when the program runs
        if (n.Name == "dynamic" && arity == 0)
        {
            RefuseRow(Refusal.Syntax("DynamicType", Reason.Runtime), FileOf(scope), n);
            return TypeSym.ErrorType;
        }
        Error("CS0246", "The type or namespace name '" + n.Name + "' could not be found (are you missing a using directive or an assembly reference?)", FileOf(scope), n);
        return TypeSym.ErrorType;
    }

    // BCL and TinySystem namespaces (they can qualify built-in types)
    public static bool IsLibraryNamespace(string ns)
    {
        return ns == "System" || ns.StartsWith("System.") || ns == "TinySystem" || ns.StartsWith("TinySystem.");
    }

    // The alias a qualified name starts with (`S` of `S::A.B`; null when it starts with none, or with `global::`)
    private static TypeNameSyntax? AliasQualifier(TypeNameSyntax n, SyntaxFile file)
    {
        if (n.Qualifier == null) return null;
        var cur = n.Qualifier;
        while (cur.Qualifier != null) cur = cur.Qualifier;
        int next = cur.Last + 1;
        return next < file.Tokens.Count && file.Tokens.Kind[next] == TokenKind.Punct && file.Tokens.Text[next] == "::" ? cur : null;
    }

    // Whether it is a qualified name starting with global::
    public static bool IsRooted(TypeNameSyntax n)
    {
        var cur = n;
        while (cur.Qualifier != null) cur = cur.Qualifier;
        return cur.Rooted;
    }

    public string? QualifiedText(TypeNameSyntax n)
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
    public static string WithAliasTarget(string qual, TypeScope scope)
    {
        if (scope.Aliases == null) return qual;
        var parts = qual.Split('.');
        string? target;
        if (!scope.Aliases.TryGetValue(parts[0], out target)) return qual;
        parts[0] = target;
        return string.Join(".", parts);
    }

    public TypeDeclSym? FindTypeInNamespaceOrType(string qual, string name, int arity, TypeScope scope)
    {
        if (_c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(qual + "." + name, arity), out var t)) return t;
        // Relative to the current namespace
        string ns = scope.Namespace;
        while (ns != "")
        {
            if (_c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(ns + "." + qual + "." + name, arity), out var t2)) return t2;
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
    public static bool IsTypeCheckOnlyBcl(string key)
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
    public TypeSym BclTypeMention(string key, SyntaxFile file, Syntax at)
    {
        // The System.ValueTuple name is written with tuple syntax
        if (key.StartsWith("System.ValueTuple"))
        {
            RefuseRow(Refusal.Syntax("ValueTupleName", Reason.Semantic), file, at);
            return TypeSym.ErrorType;
        }
        if (!IsTypeCheckOnlyBcl(key)) RefuseRow(Refusal.Api(BclCatalog.TypeDisplay(key) ?? "", Reason.Runtime), file, at);
        return _c.Interner.Bcl(key);
    }

    // Look up by name and type argument count (`Queue` and `Queue<T>` are different types with the same name)
    public TypeDeclSym? TypeByFullName(string full, int arity)
    {
        return _c.Symbols.TypesByFullName.TryGetValue(SymbolTable.TypeKey(full, arity), out var t) ? t : null;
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
                        if (Refusable(FileOf(scope))) return TypeSym.ErrorType;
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
    public TypeSym Instantiate(TypeDeclSym decl, List<TypeSym>? args, SyntaxFile file, Syntax at)
    {
        int arity = args == null ? 0 : args.Count;
        if (arity != decl.TypeParams.Count)
        {
            Error("CS0305", "Using the generic type '" + decl.Name + "' requires " + decl.TypeParams.Count + " type arguments", file, at);
            return TypeSym.ErrorType;
        }
        // Users of a delegate declaration (outside the subset; the declaration is TCS1001) treat it as the delegate type of its signature
        if ((decl.Modifiers & Mods.Delegate) != 0 && _c.DeclOf(decl).DelegateReturn != null) return DelegateOf(decl, args);
        return _c.Interner.OfDecl(decl, args);
    }

    public TypeSym DelegateOf(TypeDeclSym decl, List<TypeSym>? args)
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
        if (_c.Symbols.TypesByFullName.TryGetValue(target, out var t)) return _c.Interner.OfDecl(t, null);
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
}
