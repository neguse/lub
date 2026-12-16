using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public enum TypeKind
{
    Error,
    Void,
    Null,
    Int,
    Float,
    Bool,
    String,
    Char,
    Byte,
    UInt,
    Short,
    Object,
    Double,
    Long,
    // User type (has Decl)
    Class,
    Struct,
    Interface,
    Enum,
    // Type argument (Index is the declaration order; a method type argument if IsMethod)
    TypeParam,
    // Built-in generic type (has Args)
    List,
    Dict,
    HashSet,
    Queue,
    KeyValuePair,
    // Dictionary's Keys / Values (Args = K, V). The runtime returns a copy of the elements
    KeyCollection,
    ValueCollection,
    Array,
    Nullable,
    // Delegate (Action / Func / Comparison / Predicate). Args = parameter types, Ret = return type
    Delegate,
    Tuple,
    Utf8Bytes,
    Rune,
    Random,
    // Untyped lambda and method group (a provisional type until the target is known)
    Lambda,
    MethodGroup,
    // A type reference that is not a value, such as a static class name
    StaticRef,
}

// A type. Types are interned: a TypeTable makes each one once, and nothing changes a type after it is made (the caches below are filled on the first use).
// The built-in types that have no parts (int, string, ...) are shared by every compile and have no table; every other type belongs to the table of its compile.
public sealed class TypeSym
{
    // The table that made the type (null for the shared built-in types), and the type's number in it
    public readonly TypeTable? Table;
    public readonly int Serial;
    public readonly TypeKind Kind;
    public readonly string Name;
    public readonly TypeDeclSym? Decl;
    // The type arguments (of a delegate: its parameter types). The list is part of the type and is never changed
    public readonly List<TypeSym>? Args;
    public readonly TypeSym? Ret;
    public readonly int Index;
    public readonly bool IsMethodParam;
    // A type argument with where T : struct (T? is Nullable<T>)
    public readonly bool IsStructParam;
    // Tuple element names
    public readonly List<string>? Names;
    // Nullable annotation of a reference type (`string?`). It does not change meaning and appears only in the type notation for the C backend (TypeFacts.Display).
    // An annotated type holds the type without the annotation (WithoutAnnotation)
    public readonly bool Annotated;
    private readonly TypeSym? _plain;
    // Whether a type parameter or an error type is somewhere in the type
    private readonly bool _hasTypeParam;
    private readonly bool _hasError;
    // The next type of the same key hash in the table
    public TypeSym? NextInBucket;
    // The canonical type (Canon) and its identity (Id), made on the first use
    private TypeSym? _canon;
    private bool _hasId;
    private Hash128 _id;
    // The annotated form of a shared type (the table keeps those of its own types)
    private TypeSym? _annotated;

    // Only TypeTable and the shared types below make a TypeSym
    public TypeSym(TypeTable? table, int serial, TypeKind kind, string name, TypeDeclSym? decl, List<TypeSym>? args, TypeSym? ret, int index, bool isMethodParam,
        bool isStructParam, List<string>? names, TypeSym? plain)
    {
        Table = table;
        Serial = serial;
        Kind = kind;
        Name = name;
        Decl = decl;
        Args = args;
        Ret = ret;
        Index = index;
        IsMethodParam = isMethodParam;
        IsStructParam = isStructParam;
        Names = names;
        Annotated = plain != null;
        _plain = plain;
        bool typeParam = kind == TypeKind.TypeParam;
        bool error = kind == TypeKind.Error;
        if (args != null)
        {
            foreach (var a in args)
            {
                if (a._hasTypeParam) typeParam = true;
                if (a._hasError) error = true;
            }
        }
        if (ret != null)
        {
            if (ret._hasTypeParam) typeParam = true;
            if (ret._hasError) error = true;
        }
        _hasTypeParam = typeParam;
        _hasError = error;
    }

    // The type with the `?` annotation removed
    public TypeSym WithoutAnnotation() => _plain != null ? _plain : this;

    // What the type is, whatever is written of it: two types are the same type exactly when their Canon is the same object (TypeTable.Canonical says which)
    public TypeSym Canon
    {
        get
        {
            if (_canon == null) _canon = Table!.Canonical(this);
            return _canon;
        }
    }

    // The identity of the type, a hash of what it is (TypeTable.IdOf): two types have the same Id exactly when their Canon is the same object.
    // Within a compile, types are compared by Canon; Id is how they are compared across compiles and how an entity's identity names them
    public Hash128 Id
    {
        get
        {
            var c = Canon;
            if (c != this) return c.Id;
            if (!_hasId)
            {
                _id = TypeTable.IdOf(this);
                _hasId = true;
            }
            return _id;
        }
    }

    // The type with the `?` annotation added
    public TypeSym WithAnnotation()
    {
        if (Annotated) return this;
        if (Table == null) return _annotated!;
        return Table.Annotate(this);
    }

    private static int _shared;

    // A built-in type every compile shares, with its annotated form
    private static TypeSym Shared(TypeKind kind, string name)
    {
        _shared++;
        var t = new TypeSym(null, _shared, kind, name, null, null, null, 0, false, false, null, null);
        t._canon = t;
        // Made here, once: compiles on other threads read the shared types
        t._id = TypeTable.IdOf(t);
        t._hasId = true;
        _shared++;
        t._annotated = new TypeSym(null, _shared, kind, name, null, null, null, 0, false, false, null, t);
        t._annotated._canon = t;
        return t;
    }

    // The serials of the shared types are below this
    public const int SharedCount = 64;

    public static readonly TypeSym ErrorType = Shared(TypeKind.Error, "?");
    public static readonly TypeSym VoidType = Shared(TypeKind.Void, "void");
    public static readonly TypeSym NullType = Shared(TypeKind.Null, "null");
    public static readonly TypeSym IntType = Shared(TypeKind.Int, "int");
    public static readonly TypeSym FloatType = Shared(TypeKind.Float, "float");
    public static readonly TypeSym BoolType = Shared(TypeKind.Bool, "bool");
    public static readonly TypeSym StringType = Shared(TypeKind.String, "string");
    public static readonly TypeSym CharType = Shared(TypeKind.Char, "char");
    public static readonly TypeSym ByteType = Shared(TypeKind.Byte, "byte");
    public static readonly TypeSym UIntType = Shared(TypeKind.UInt, "uint");
    public static readonly TypeSym ShortType = Shared(TypeKind.Short, "short");
    // sbyte and ushort have the same Kind as short, and the name tells the width and sign apart (IntegerBits, IsUnsignedInteger)
    public static readonly TypeSym SByteType = Shared(TypeKind.Short, "sbyte");
    public static readonly TypeSym UShortType = Shared(TypeKind.Short, "ushort");
    public static readonly TypeSym ObjectType = Shared(TypeKind.Object, "object");
    public static readonly TypeSym DoubleType = Shared(TypeKind.Double, "double");
    public static readonly TypeSym LongType = Shared(TypeKind.Long, "long");
    public static readonly TypeSym Utf8BytesType = Shared(TypeKind.Utf8Bytes, "Utf8Bytes");
    public static readonly TypeSym RuneType = Shared(TypeKind.Rune, "Rune");
    public static readonly TypeSym RandomType = Shared(TypeKind.Random, "Random");
    public static readonly TypeSym LambdaType = Shared(TypeKind.Lambda, "lambda");
    public static readonly TypeSym MethodGroupType = Shared(TypeKind.MethodGroup, "method group");
    // What every type name that is not a value (TypeTable.StaticRef) is as a type
    public static readonly TypeSym StaticRefType = Shared(TypeKind.StaticRef, "static");

    public TypeSym Arg(int i) => Args![i];

    public TypeSym Elem => Args![0];

    public bool IsError => Kind == TypeKind.Error;

    public bool IsBcl => Kind == TypeKind.Error && Name.StartsWith("bcl:");

    public string BclKey => Strings.From(Name, 4);

    public bool IsNumeric => Kind == TypeKind.Int || Kind == TypeKind.Float || Kind == TypeKind.Char || Kind == TypeKind.Byte || Kind == TypeKind.UInt || Kind == TypeKind.Short || Kind == TypeKind.Double || Kind == TypeKind.Long;

    // Integer types
    public bool IsIntegral => Kind == TypeKind.Int || Kind == TypeKind.Char || Kind == TypeKind.Byte || Kind == TypeKind.UInt || Kind == TypeKind.Short || Kind == TypeKind.Long;

    public bool IsValueType
    {
        get
        {
            switch (Kind)
            {
                case TypeKind.Int:
                case TypeKind.Float:
                case TypeKind.Bool:
                case TypeKind.Char:
                case TypeKind.Byte:
                case TypeKind.UInt:
                case TypeKind.Short:
                case TypeKind.Double:
                case TypeKind.Long:
                case TypeKind.Struct:
                case TypeKind.Enum:
                case TypeKind.Nullable:
                case TypeKind.KeyValuePair:
                case TypeKind.Tuple:
                case TypeKind.Utf8Bytes:
                case TypeKind.Rune:
                    return true;
            }
            return false;
        }
    }

    // Types that can hold null
    public bool IsNullable => !IsValueType || Kind == TypeKind.Nullable;

    public bool IsReferenceLike => !IsValueType && Kind != TypeKind.TypeParam;

    // Types a const can have: the simple numeric types, char, bool, string, enums, and reference types (whose only constant is null).
    // Nullable value types, structs, tuples and type parameters cannot be const (CS0283)
    public bool CanBeConst => IsReferenceLike || IsNumeric || Kind == TypeKind.Bool || Kind == TypeKind.Enum;

    public string Display()
    {
        switch (Kind)
        {
            case TypeKind.Nullable: return Elem.Display() + "?";
            case TypeKind.Array: return Elem.Display() + "[]";
            case TypeKind.Delegate:
                {
                    var parts = new List<string>();
                    foreach (var a in Args!) parts.Add(a.Display());
                    if (Ret!.Kind == TypeKind.Void)
                    {
                        if (parts.Count == 0) return "Action";
                        return "Action<" + string.Join(", ", parts) + ">";
                    }
                    parts.Add(Ret.Display());
                    return "Func<" + string.Join(", ", parts) + ">";
                }
            case TypeKind.Tuple:
                {
                    var parts = new List<string>();
                    foreach (var a in Args!) parts.Add(a.Display());
                    return "(" + string.Join(", ", parts) + ")";
                }
        }
        if (Args != null && Args.Count > 0)
        {
            var parts = new List<string>();
            foreach (var a in Args) parts.Add(a.Display());
            return Name + "<" + string.Join(", ", parts) + ">";
        }
        return Name;
    }

    // The name written in diagnostics (C# display: BCL and user types are namespace-qualified, built-in types are keywords)
    public string FullDisplay()
    {
        switch (Kind)
        {
            case TypeKind.Nullable: return Elem.FullDisplay() + "?";
            case TypeKind.Array: return Elem.FullDisplay() + "[]";
            case TypeKind.Delegate:
                {
                    var parts = new List<string>();
                    foreach (var a in Args!) parts.Add(a.FullDisplay());
                    if (Ret!.Kind == TypeKind.Void)
                    {
                        if (parts.Count == 0) return "System.Action";
                        return "System.Action<" + string.Join(", ", parts) + ">";
                    }
                    parts.Add(Ret.FullDisplay());
                    return "System.Func<" + string.Join(", ", parts) + ">";
                }
            case TypeKind.Tuple:
                {
                    var parts = new List<string>();
                    foreach (var a in Args!) parts.Add(a.FullDisplay());
                    return "(" + string.Join(", ", parts) + ")";
                }
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                return "System.Collections.Generic.Dictionary<" + ArgsFullDisplay() + ">." + Name;
        }
        string name = Name;
        switch (Kind)
        {
            case TypeKind.List:
            case TypeKind.Dict:
            case TypeKind.HashSet:
            case TypeKind.Queue:
            case TypeKind.KeyValuePair:
                name = "System.Collections.Generic." + (Kind == TypeKind.Dict ? "Dictionary" : Kind == TypeKind.List ? "List" : Name);
                break;
            case TypeKind.Rune:
                name = "System.Text.Rune";
                break;
            case TypeKind.Utf8Bytes:
                name = "TinySystem.Text.Utf8Bytes";
                break;
        }
        if (Decl != null) name = Decl.FullName;
        if (Args != null && Args.Count > 0) return name + "<" + ArgsFullDisplay() + ">";
        return name;
    }

    private string ArgsFullDisplay()
    {
        var parts = new List<string>();
        if (Args != null)
        {
            foreach (var a in Args) parts.Add(a.FullDisplay());
        }
        return string.Join(", ", parts);
    }

    // The type with type arguments substituted. typeArgs are the type's type arguments, methodArgs the method's.
    // A type with parts loses its own `?` annotation (a type argument keeps the annotation it has)
    public TypeSym Subst(List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        if (Kind == TypeKind.TypeParam)
        {
            if (IsMethodParam)
            {
                if (methodArgs != null && Index < methodArgs.Count) return methodArgs[Index];
                return this;
            }
            if (typeArgs != null && Index < typeArgs.Count) return typeArgs[Index];
            return this;
        }
        if (Args == null && Ret == null) return this;
        var args = Args;
        if (Args != null && _hasTypeParam)
        {
            args = new List<TypeSym>();
            foreach (var a in Args) args.Add(a.Subst(typeArgs, methodArgs));
        }
        var ret = Ret != null && _hasTypeParam ? Ret.Subst(typeArgs, methodArgs) : Ret;
        return Table!.With(this, args, ret);
    }

    public bool ContainsTypeParam() => _hasTypeParam;

    /// <summary>型が error 型か、error 型を引数に持つ (`List<?>`): どこかで決められなかった型。</summary>
    public bool ContainsError() => _hasError;
}

/// <summary>
/// 型の intern の表。compile ごとに 1 つあり、symbol table (Compilation.Interner) が持つ。
/// 同じ形 (kind、名前、宣言、引数、注釈、tuple の要素名) の型には同じ object を返し、作った型を変えない。共有の組み込み型 (TypeSym.IntType など) は表に入らない。
/// </summary>
public sealed class TypeTable
{
    // The types made so far, by the hash of their key; the types of one hash are chained through TypeSym.NextInBucket
    private readonly Dictionary<int, TypeSym> _buckets = new Dictionary<int, TypeSym>();
    // The annotated form of each type that has one
    private readonly Dictionary<TypeSym, TypeSym> _annotated = new Dictionary<TypeSym, TypeSym>();
    // A number for each name that goes into a key hash
    private readonly Dictionary<string, int> _names = new Dictionary<string, int>();
    // A number for each declaration that goes into a key hash
    private readonly Dictionary<TypeDeclSym, int> _decls = new Dictionary<TypeDeclSym, int>();
    private int _serial = TypeSym.SharedCount;
    // The types the program declares, by Compilation.TypeKey and TupleKey (where the library's System.ValueTuple of each arity is)
    private readonly Dictionary<string, TypeDeclSym>? _declared;
    // The members of the built-in types (Builtins.Catalog), made on the first lookup
    public Dictionary<string, List<Symbol>>? Catalog;

    public TypeTable(Dictionary<string, TypeDeclSym>? declared)
    {
        _declared = declared;
    }

    /// <summary>
    /// library の System.ValueTuple (TinySystem/ValueTuple.cs) の、要素の数 count の型の TypesByFullName の key。program は tuple を tuple の構文で書くので、
    /// この key は名前では引けない (名前で書いた System.ValueTuple は ValueTupleName として断る)。
    /// </summary>
    public static string TupleKey(int count) => "(" + count + ")";

    /// <summary>要素の数 count の tuple である library の System.ValueTuple の宣言。library が無ければ null。</summary>
    public TypeDeclSym? TupleDecl(int count)
    {
        TypeDeclSym? vt = null;
        if (_declared != null) _declared.TryGetValue(TupleKey(count), out vt);
        return vt;
    }

    // The format of the encoding IdOf hashes: change it when the encoding changes
    private const int IdFormat = 1;

    /// <summary>
    /// canonical な型 t の identity。組み込み型は kind と名前、type parameter は持ち主の method か型か、位置と名前、宣言した型は宣言の EntityId と引数の Id、
    /// delegate は parameter と返り値の型の Id、組み込みの generic な型 (List など) と配列と Nullable は kind と引数の Id で決まる。
    /// </summary>
    public static Hash128 IdOf(TypeSym t)
    {
        var h = new Hasher(IdFormat);
        if (t.Table == null)
        {
            h.Int(1);
            h.Int((int)t.Kind);
            Name(h, t.Name);
            return h.Finish();
        }
        switch (t.Kind)
        {
            case TypeKind.TypeParam:
                {
                    h.Int(2);
                    h.Int(t.IsMethodParam ? 1 : 0);
                    h.Int(t.Index);
                    Name(h, t.Name);
                    return h.Finish();
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                if (t.Decl == null) break;
                h.Int(3);
                h.Hash(t.Decl.Id.Hash);
                ArgIds(h, t.Args);
                return h.Finish();
            case TypeKind.Delegate:
                h.Int(4);
                ArgIds(h, t.Args);
                h.Hash(t.Ret!.Id);
                return h.Finish();
        }
        h.Int(5);
        h.Int((int)t.Kind);
        ArgIds(h, t.Args);
        return h.Finish();
    }

    private static void Name(Hasher h, string name)
    {
        var bytes = new Utf8Bytes(name);
        h.Int(bytes.Length);
        h.Bytes(bytes);
    }

    private static void ArgIds(Hasher h, List<TypeSym>? args)
    {
        h.Int(args == null ? 0 : args.Count);
        if (args == null) return;
        foreach (var a in args) h.Hash(a.Id);
    }

    /// <summary>
    /// この表の型 t の canonical な型 (TypeSym.Canon)。型の同一性はここで決まる: `?` の注釈、tuple の要素名、struct 制約の印は型を変えない。
    /// closed な instance (Assemble.cs) は generic と type argument の型、tuple は library の System.ValueTupleN の instance、error 型はどれも 1 つの error 型、
    /// 値でない型の名前はどれも 1 つの型である。type parameter は位置と名前で決まる。
    /// </summary>
    public TypeSym Canonical(TypeSym t)
    {
        if (t.Annotated) return t.WithoutAnnotation().Canon;
        switch (t.Kind)
        {
            case TypeKind.Error:
                return TypeSym.ErrorType;
            case TypeKind.StaticRef:
                return TypeSym.StaticRefType;
            case TypeKind.TypeParam:
                return t.IsStructParam ? TypeParam(t.Name, t.Index, t.IsMethodParam, false) : t;
            case TypeKind.Tuple:
                {
                    var vt = TupleDecl(t.Args!.Count);
                    if (vt != null) return OfDecl(vt, t.Args).Canon;
                    break;
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                if (t.Decl != null && t.Decl.Open != null) return OfDecl(t.Decl.Open, t.Decl.OpenArgs).Canon;
                if (t.Args != null && t.Args.Count == 0) return Make(t.Kind, t.Name, t.Decl, null, null, 0, false, false, null).Canon;
                break;
        }
        List<TypeSym>? args = t.Args;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (a.Canon != a) args = null;
            }
            if (args == null)
            {
                args = new List<TypeSym>();
                foreach (var a in t.Args) args.Add(a.Canon);
            }
        }
        var ret = t.Ret != null ? t.Ret.Canon : null;
        if (args == t.Args && ret == t.Ret && t.Names == null) return t;
        return Make(t.Kind, t.Name, t.Decl, args, ret, t.Index, t.IsMethodParam, false, null);
    }

    public TypeSym OfDecl(TypeDeclSym decl, List<TypeSym>? args)
    {
        TypeKind kind = TypeKind.Class;
        if (decl.IsStruct) kind = TypeKind.Struct;
        else if (decl.IsInterface) kind = TypeKind.Interface;
        else if (decl.IsEnum) kind = TypeKind.Enum;
        return Make(kind, decl.Name, decl, args, null, 0, false, false, null);
    }

    public TypeSym Generic(TypeKind kind, string name, TypeSym a)
    {
        var args = new List<TypeSym>();
        args.Add(a);
        return Make(kind, name, null, args, null, 0, false, false, null);
    }

    public TypeSym Generic2(TypeKind kind, string name, TypeSym a, TypeSym b)
    {
        var args = new List<TypeSym>();
        args.Add(a);
        args.Add(b);
        return Make(kind, name, null, args, null, 0, false, false, null);
    }

    public TypeSym ListOf(TypeSym e) => Generic(TypeKind.List, "List", e);

    public TypeSym ArrayOf(TypeSym e) => Generic(TypeKind.Array, "Array", e);

    public TypeSym NullableOf(TypeSym e) => Generic(TypeKind.Nullable, "Nullable", e);

    public TypeSym DictOf(TypeSym k, TypeSym v) => Generic2(TypeKind.Dict, "Dictionary", k, v);

    // Dictionary<K, V>.KeyCollection / ValueCollection
    public TypeSym Collection(TypeKind kind, List<TypeSym> dictArgs) => Make(kind, kind == TypeKind.KeyCollection ? "KeyCollection" : "ValueCollection", null, dictArgs, null, 0, false, false, null);

    public TypeSym Delegate(List<TypeSym> parameters, TypeSym ret) => Make(TypeKind.Delegate, "delegate", null, parameters, ret, 0, false, false, null);

    // A tuple type; names are the element names ("" for an element without one), or null
    public TypeSym Tuple(List<TypeSym> elements, List<string>? names) => Make(TypeKind.Tuple, "tuple", null, elements, null, 0, false, false, names);

    // A type parameter: index is its position among the type parameters of its type, or of its method when ofMethod
    public TypeSym TypeParam(string name, int index, bool ofMethod, bool isStruct) => Make(TypeKind.TypeParam, name, null, null, null, index, ofMethod, isStruct, null);

    // BCL types that exist in .NET but not in the subset (treated as error types; member references are reported as TCS1002)
    public TypeSym Bcl(string metadataName) => Make(TypeKind.Error, "bcl:" + metadataName, null, null, null, 0, false, false, null);

    // A type name that is not a value: a static class of the library (`Math`, `TinySystem.List`), or the static members of a built-in type (`int.static`)
    public TypeSym StaticRef(string name) => Make(TypeKind.StaticRef, name, null, null, null, 0, false, false, null);

    /// <summary>t と同じ型で、引数を args、返り値の型を ret にした型 (注釈は無い)。</summary>
    public TypeSym With(TypeSym t, List<TypeSym>? args, TypeSym? ret) => Make(t.Kind, t.Name, t.Decl, args, ret, t.Index, t.IsMethodParam, t.IsStructParam, t.Names);

    /// <summary>この表の型 t に `?` の注釈を付けた型。</summary>
    public TypeSym Annotate(TypeSym t)
    {
        if (t.Annotated || t.Table != this) return t.WithAnnotation();
        TypeSym? found;
        if (_annotated.TryGetValue(t, out found)) return found;
        _serial++;
        var r = new TypeSym(this, _serial, t.Kind, t.Name, t.Decl, t.Args, t.Ret, t.Index, t.IsMethodParam, t.IsStructParam, t.Names, t);
        _annotated[t] = r;
        return r;
    }

    private TypeSym Make(TypeKind kind, string name, TypeDeclSym? decl, List<TypeSym>? args, TypeSym? ret, int index, bool isMethodParam, bool isStructParam, List<string>? names)
    {
        int h = (int)kind;
        if (decl != null) h = h * 31 + DeclNumber(decl);
        if (kind == TypeKind.TypeParam || kind == TypeKind.Error || kind == TypeKind.StaticRef) h = h * 31 + NameNumber(name);
        if (args != null)
        {
            h = h * 31 + args.Count + 1;
            foreach (var a in args) h = h * 31 + a.Serial;
        }
        if (ret != null) h = h * 31 + ret.Serial;
        h = h * 31 + index;
        h = h * 4 + (isMethodParam ? 1 : 0) + (isStructParam ? 2 : 0);
        if (names != null)
        {
            foreach (var n in names) h = h * 31 + NameNumber(n);
        }
        TypeSym? head;
        _buckets.TryGetValue(h, out head);
        for (var cur = head; cur != null; cur = cur.NextInBucket)
        {
            if (cur.Kind == kind && cur.Decl == decl && cur.Ret == ret && cur.Index == index && cur.IsMethodParam == isMethodParam && cur.IsStructParam == isStructParam
                && cur.Name == name && SameList(cur.Args, args) && SameNames(cur.Names, names)) return cur;
        }
        _serial++;
        var t = new TypeSym(this, _serial, kind, name, decl, args, ret, index, isMethodParam, isStructParam, names, null);
        t.NextInBucket = head;
        _buckets[h] = t;
        return t;
    }

    private int NameNumber(string name)
    {
        int n;
        if (_names.TryGetValue(name, out n)) return n;
        n = _names.Count + 1;
        _names[name] = n;
        return n;
    }

    private int DeclNumber(TypeDeclSym decl)
    {
        int n;
        if (_decls.TryGetValue(decl, out n)) return n;
        n = _decls.Count + 1;
        _decls[decl] = n;
        return n;
    }

    private static bool SameList(List<TypeSym>? a, List<TypeSym>? b)
    {
        if (a == b) return true;
        if (a == null || b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    private static bool SameNames(List<string>? a, List<string>? b)
    {
        if (a == b) return true;
        if (a == null || b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}

// Where a declaration is written: what a symbol holds instead of its syntax, because the symbol table must not keep a parse alive.
// File indexes the files of the compile (Compilation.Files and Compilation.Syntax, in the same order), Ordinal indexes that file's SyntaxFile.Decls,
// and Part is a part of that declaration: Whole for the declaration itself, ParamList for a record's positional parameter list,
// or k >= 0 for a field's k-th declarator, a method's, constructor's or operator's k-th parameter, or a record's k-th positional parameter.
// The Compilation resolves it to syntax (Compilation.Node), so the layers that may read syntax read it there
public readonly record struct DeclRef(int File, int Ordinal, int Part)
{
    public const int Whole = -1;
    public const int ParamList = -2;

    /// <summary>この宣言の位置が報告される所の anchor。</summary>
    public Anchor Where() => new Anchor(AnchorKind.Declared, File, Ordinal, Part);
}

// Where a declaration and an anchor are in the parse of the compile, as the layers after binding report at them without reading syntax (the Compilation answers)
public interface DeclPlaces
{
    SourceFile File(DeclRef d);
    int Pos(DeclRef d);
    // The file of an anchor (null for AnchorKind.None) and its byte offset in that file
    SourceFile? File(Anchor a);
    int Pos(Anchor a);
}

// What a type declaration declares. A delegate is a Class with Mods.Delegate in its modifiers.
// Signatures hashes the number of the kind, so the order is part of every signature hash
public enum TypeDeclKind
{
    Class,
    Struct,
    Interface,
    Enum,
    RecordClass,
    RecordStruct,
}

public enum SymKind
{
    Field,
    Property,
    Method,
    Ctor,
    EnumMember,
    Local,
    Param,
    Type,
    Namespace,
}

public sealed class ParamSym
{
    public string Name;
    public TypeSym Type;
    public bool IsOut;
    // ref / in / out parameter (distinguishes overloads from value parameters)
    public bool IsByRef;
    // The declaration of the parameter (null for a parameter of a built-in member), and whether it is written with a default value (a call in another file binds that value)
    public DeclRef? Decl;
    public bool HasDefault;
    public bool IsThis;
    // A `params` parameter, which the subset refuses: the forms of a call that only its expanded form applies to are not in the symbol table
    public bool IsParams;

    public ParamSym(string name, TypeSym type)
    {
        Name = name;
        Type = type;
    }
}

// Member symbol (field / property / method / ctor / enum member). Built-ins have Builtin
public sealed class Symbol
{
    public SymKind Kind;
    // What the member is (Identity): the declaration, or for a member of a closed type and a closed generic method, the open member and the type arguments.
    // Null for a member of a built-in type (Builtins), which is a row of its catalog
    public EntityId? Id;
    public string Name;
    public TypeDeclSym? Owner;
    // Type of a field / property, return type of a method
    public TypeSym Type;
    public bool IsStatic;
    public List<ParamSym>? Params;
    // The declaration (a field's declarator, a property, a method, a constructor, an operator, an enum member, a record's positional parameter,
    // or for a record's positional constructor its parameter list). Null for a member of a built-in type
    public DeclRef? Decl;
    // Names of the method's type arguments
    public List<string>? TypeParams;
    public bool IsConst;
    // property: which accessors exist, and whether it is auto-implemented without a body
    public bool HasGetter;
    public bool HasSetter;
    public bool IsAuto;
    // init-only setter (can be written in object initializers and with)
    public bool IsInit;
    public bool IsReadonly;
    // ID of a built-in member ("List.Add", etc.). "" for user members
    public string Builtin = "";
    // Owner key of a built-in member (the owner in the Builtins table)
    public string BuiltinOwner = "";
    // The runtime operation a call of a built-in member is (a row of BuiltinTable). Null for any other member
    public BuiltinRow? Row;
    public bool IsExtension;
    // Constraints of the method's type arguments (same order as TypeParams)
    public List<List<TypeSym>>? TypeParamConstraints;
    // where T : class of the method's type arguments (same order as TypeParams)
    public List<bool>? TypeParamClass;
    public TypeDeclSym? TypeRef;
    // The position of the member in Owner.Members (of a constructor: in Owner.Ctors). A member of a closed type is at the position of the member it closes
    public int Slot;
    // The member of a generic type, or the generic method, this symbol is the closed instance of (Assemble.cs). Null for a symbol the program declares
    public readonly Symbol? Open;
    // The type arguments of a closed generic method (closed types). Null for any other symbol
    public readonly List<TypeSym>? MethodArgs;
    // Declared by the program or a library it reads (not a member of a built-in type)
    public bool IsDeclared => Decl != null;
    // What the declaration says, for what comes after binding (which does not read syntax):
    // the modifiers written on it (Mods; for a field, those of its declaration)
    public int Modifiers;
    // An operator declaration: the operator as written ("+"). "" for any other member
    public string Operator = "";
    // A method, an operator or a constructor that is written with a body
    public bool HasBody;
    // A positional member of a record: its property, and the constructor that takes them all
    public bool IsPositional;
    // A member written private, or with no access modifier in a class or a struct (Declarer.MarkPrivate)
    public bool IsPrivate;
    // A property declaration none of whose accessors has a body: it is its field
    public bool IsBodiless;
    // A property reached through its accessors: one of an interface, or one the program declares with an accessor that has a body / expression body
    // (an auto-implemented property, a positional member of a record and a property of a built-in type are their fields)
    public bool IsCustomProperty => Kind == SymKind.Property
        && (Owner != null && Owner.IsInterface || IsDeclared && !IsPositional && !(IsBodiless || !HasGetter && !HasSetter && !IsInit));
    // A property written as `T P => e;`
    public bool IsExpressionBodied;
    // An event (a field it declares), which the declaration table refuses: what adds or removes a handler is an error that is not reported
    public bool IsEvent;
    // The interface an explicit implementation names (`void I.M()`), which the declaration table refuses (null: the member is no explicit implementation)
    public TypeSym? Implements;
    // A property whose set accessor is written before its get accessor
    public bool SetterFirst;

    /// <summary>from を閉じた member の symbol に、from の宣言とそれが言うことを写す。</summary>
    public void DeclaredAs(Symbol from)
    {
        Decl = from.Decl;
        Modifiers = from.Modifiers;
        Operator = from.Operator;
        HasBody = from.HasBody;
        IsPositional = from.IsPositional;
        IsPrivate = from.IsPrivate;
        IsBodiless = from.IsBodiless;
        IsExpressionBodied = from.IsExpressionBodied;
        SetterFirst = from.SetterFirst;
    }

    public Symbol(SymKind kind, string name, TypeSym type)
    {
        Kind = kind;
        Name = name;
        Type = type;
    }

    /// <summary>open を閉じた member の symbol (Assemble.cs が作る)。methodArgs は closed な generic method の type argument (型の member なら null)。</summary>
    public Symbol(SymKind kind, string name, TypeSym type, Symbol open, List<TypeSym>? methodArgs)
    {
        Kind = kind;
        Name = name;
        Type = type;
        Open = open;
        MethodArgs = methodArgs;
    }

    public int ParamCount => Params == null ? 0 : Params.Count;

    public int RequiredParamCount
    {
        get
        {
            if (Params == null) return 0;
            int n = 0;
            foreach (var p in Params)
            {
                if (!p.HasDefault) n++;
            }
            return n;
        }
    }

    public bool HasOut
    {
        get
        {
            if (Params == null) return false;
            foreach (var p in Params)
            {
                if (p.IsOut) return true;
            }
            return false;
        }
    }
}

// User type declaration
public sealed class TypeDeclSym
{
    // The table of the types of its compile
    public readonly TypeTable Table;
    // What the declaration is (Identity.Type), or for a closed instance what it closes (Identity.Instance)
    public readonly EntityId Id;
    public string Name;
    // Name with the namespace and outer types joined by .
    public string FullName;
    public string Namespace;
    // Whether a part of FullName is spelled like a C# keyword, so that the display path writes it with @ (Names.Type): almost no name has one
    public readonly bool PathHasKeyword;
    public readonly TypeDeclKind DeclKind;
    // The declaration, and the modifiers written on it (Mods)
    public readonly DeclRef Decl;
    public readonly int Modifiers;
    public TypeDeclSym? Outer;
    public bool IsStatic;
    // A readonly struct: its value is never written in place
    public bool IsReadonly;
    public bool IsRef;
    // Base class of a --ref type (inheritance of host data classes). User types have no inheritance
    public TypeDeclSym? BaseClass;
    // A --ref attribute declaration (inherits System.Attribute). Used only for name resolution
    public bool IsAttribute;
    // A base type written on the declaration was refused (a base class, a type of the library outside the subset): what C# finds through it
    // (members, conversions, operators, an indexer, an enumerator, the implementations of interface members) is not in the symbol table
    public bool RefusedBase;
    public List<Symbol> Members = new List<Symbol>();
    // The members of refused declarations that nothing can name (a static constructor, a destructor): only their bodies are bound, for what they report
    public List<Symbol> RefusedMembers = new List<Symbol>();
    public Dictionary<string, List<Symbol>> ByName = new Dictionary<string, List<Symbol>>();
    public List<TypeSym> Interfaces = new List<TypeSym>();
    public List<string> TypeParams = new List<string>();
    // Type argument constraints (same order as TypeParams)
    public List<List<TypeSym>> TypeParamConstraints = new List<List<TypeSym>>();
    // where T : class of the type arguments (same order as TypeParams)
    public List<bool> TypeParamClass = new List<bool>();
    public List<TypeDeclSym> Nested = new List<TypeDeclSym>();
    // Underlying type of an enum
    public TypeSym? EnumBase;
    public bool IsFlags;
    // Positional parameters of a record
    public List<ParamSym>? RecordParams;
    public int Order;
    public List<Symbol> Ctors = new List<Symbol>();
    // The struct instance state cannot be modified (all fields are readonly, and there is no auto-implemented property with set). Copies can be skipped
    public bool IsImmutable;
    // A closed instance of a generic type (Assemble.cs): the generic type, its type arguments (closed types), and the one TypeSym that names the instance. Null for a declared type
    public readonly TypeDeclSym? Open;
    public readonly List<TypeSym>? OpenArgs;
    public readonly TypeSym? Closed;

    public TypeDeclSym(TypeTable table, EntityId id, string name, string fullName, string ns, TypeDeclKind declKind, int modifiers, DeclRef decl)
    {
        Table = table;
        Id = id;
        Name = name;
        FullName = fullName;
        Namespace = ns;
        PathHasKeyword = Names.TypePath(fullName) != fullName;
        DeclKind = declKind;
        Modifiers = modifiers;
        Decl = decl;
    }

    /// <summary>
    /// この generic な型を args (closed な型) で閉じた型の symbol を作る (Assemble.cs)。宣言と、宣言が言うこと (外側の型、static、順、immutable) はこの型のもので、
    /// member と interface は作った後に assemble が閉じて入れる。
    /// </summary>
    public TypeDeclSym Close(EntityId id, string name, string fullName, List<TypeSym> args)
    {
        return new TypeDeclSym(this, id, name, fullName, args);
    }

    private TypeDeclSym(TypeDeclSym open, EntityId id, string name, string fullName, List<TypeSym> args)
    {
        Table = open.Table;
        Id = id;
        Name = name;
        FullName = fullName;
        Namespace = open.Namespace;
        DeclKind = open.DeclKind;
        Modifiers = open.Modifiers;
        Decl = open.Decl;
        Outer = open.Outer;
        IsStatic = open.IsStatic;
        IsReadonly = open.IsReadonly;
        Order = open.Order;
        IsImmutable = open.IsImmutable;
        Open = open;
        OpenArgs = args;
        Closed = Table.OfDecl(this, null);
    }

    public bool IsRecord => DeclKind == TypeDeclKind.RecordClass || DeclKind == TypeDeclKind.RecordStruct;

    public bool IsStruct => DeclKind == TypeDeclKind.Struct || DeclKind == TypeDeclKind.RecordStruct;

    public bool IsClass => DeclKind == TypeDeclKind.Class || DeclKind == TypeDeclKind.RecordClass;

    public bool IsInterface => DeclKind == TypeDeclKind.Interface;

    public bool IsEnum => DeclKind == TypeDeclKind.Enum;

    public void AddCtor(Symbol s)
    {
        s.Slot = Ctors.Count;
        Ctors.Add(s);
    }

    public void AddMember(Symbol s)
    {
        s.Slot = Members.Count;
        Members.Add(s);
        if (!ByName.TryGetValue(s.Name, out var list))
        {
            list = new List<Symbol>();
            ByName[s.Name] = list;
        }
        list.Add(s);
    }

    /// <summary>この型が実装する interface の全部 (継承した interface を含む)。Roslyn の AllInterfaces と同じ順: base の型から、各型の interface を宣言の逆順に後順で集め、最後に逆にする。</summary>
    public List<TypeSym> AllInterfaces()
    {
        var result = new List<TypeSym>();
        var visited = new List<TypeDeclSym>();
        TypeDeclSym? cur = this;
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

    public List<Symbol>? Lookup(string name)
    {
        if (ByName.TryGetValue(name, out var list)) return list;
        // A --ref host data class also has the base members
        if (BaseClass != null) return BaseClass.Lookup(name);
        return null;
    }

    // Whether this type or a base is other (inheritance of --ref host classes)
    public bool DerivesFrom(TypeDeclSym other)
    {
        TypeDeclSym? cur = this;
        while (cur != null)
        {
            if (cur == other) return true;
            cur = cur.BaseClass;
        }
        return false;
    }

    public TypeSym SelfType()
    {
        List<TypeSym>? args = null;
        if (TypeParams.Count > 0)
        {
            args = new List<TypeSym>();
            for (int i = 0; i < TypeParams.Count; i++) args.Add(Table.TypeParam(TypeParams[i], i, false, false));
        }
        return Table.OfDecl(this, args);
    }

    public bool Implements(TypeDeclSym iface)
    {
        foreach (var i in Interfaces)
        {
            if (i.Decl == iface) return true;
            if (i.Decl != null && i.Decl.Implements(iface)) return true;
        }
        return false;
    }
}


public enum ConstKind
{
    Int,
    Float,
    Bool,
    String,
    Null,
}

public sealed class ConstValue
{
    public ConstKind Kind;
    public int I;
    public float F;
    public bool B;
    public string S = "";

    public ConstValue(ConstKind kind)
    {
        Kind = kind;
    }

    public static ConstValue OfInt(int v)
    {
        var c = new ConstValue(ConstKind.Int);
        c.I = v;
        return c;
    }

    public static ConstValue OfFloat(float v)
    {
        var c = new ConstValue(ConstKind.Float);
        c.F = v;
        return c;
    }

    // A float NaN (only NaN is not equal to itself; TinyC# has no float.IsNaN)
    public bool IsNaN()
    {
        var f = F;
#pragma warning disable CS1718
        return Kind == ConstKind.Float && f != f;
#pragma warning restore CS1718
    }

    public static ConstValue OfBool(bool v)
    {
        var c = new ConstValue(ConstKind.Bool);
        c.B = v;
        return c;
    }

    public static ConstValue OfString(string v)
    {
        var c = new ConstValue(ConstKind.String);
        c.S = v;
        return c;
    }
}
