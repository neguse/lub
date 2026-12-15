using System.Collections.Generic;

namespace Tcs;

// The IL forms of one compile: the IL type of each type, and the reference (IlRef) IL nodes hold to each entity, with the text the naming module (Names) gives.
// Each is made once per compile and kept here, not in the symbols: the symbol table is not written after it is declared
public sealed class IlNames
{
    // The IL type of each type, by TypeSym.Serial (unique among the types of one compile, the shared built-in types included)
    private readonly List<IlType?> _types = new List<IlType?>();
    // The reference to each field, method, constructor and property (of a property: its field), and to the accessors of each property
    private readonly Dictionary<Symbol, IlRef> _members = new Dictionary<Symbol, IlRef>();
    private readonly Dictionary<Symbol, IlRef> _getters = new Dictionary<Symbol, IlRef>();
    private readonly Dictionary<Symbol, IlRef> _setters = new Dictionary<Symbol, IlRef>();
    // The text of each method in its type, which the export entry and the references share
    private readonly Dictionary<Symbol, string> _methodTexts = new Dictionary<Symbol, string>();
    // The reference to each type, and to the constructor a type has without declaring one (of a new object, of a struct) and to the equality of a struct
    private readonly Dictionary<TypeDeclSym, IlRef> _typeRefs = new Dictionary<TypeDeclSym, IlRef>();
    private readonly Dictionary<TypeDeclSym, IlRef> _news = new Dictionary<TypeDeclSym, IlRef>();
    private readonly Dictionary<TypeDeclSym, IlRef> _ctors = new Dictionary<TypeDeclSym, IlRef>();
    private readonly Dictionary<TypeDeclSym, IlRef> _equalities = new Dictionary<TypeDeclSym, IlRef>();
    private readonly Dictionary<TypeDeclSym, IlRef> _inequalities = new Dictionary<TypeDeclSym, IlRef>();

    // The closed instances of the program (Assemble.cs): a generic type with type arguments is in IL the closed instance it names
    private readonly Instances _instances;

    public IlNames(Instances instances)
    {
        _instances = instances;
    }

    // The type as IL holds it: of a type that names a generic with type arguments, the closed instance (a signature names the generic as it is declared)
    public IlType Type(TypeSym t)
    {
        int i = t.Serial;
        while (_types.Count <= i) _types.Add(null);
        var made = _types[i];
        if (made != null) return made;
        var closed = _instances.Close(t);
        if (closed != t)
        {
            made = Type(closed);
            _types[i] = made;
            return made;
        }
        var plain = PlainType(t);
        // `string?`: the annotation of a reference type
        made = t.Annotated ? IlType.Annotated(plain) : plain;
        _types[i] = made;
        return made;
    }

    // The type of the value of an expression. A double is computed as f32 and a Rune is its code point (il-spec §3), so they are float and int here
    public IlType ValueType(TypeSym t)
    {
        if (t.Kind == TypeKind.Double) return IlType.Float;
        if (t.Kind == TypeKind.Rune) return IlType.Int;
        return Type(t);
    }

    private IlType PlainType(TypeSym t)
    {
        string text = Names.TypeDisplayPlain(t);
        switch (t.Kind)
        {
            case TypeKind.Void: return new IlType(IlTypeKind.Void, text);
            case TypeKind.Int: return new IlType(IlTypeKind.Int, text);
            case TypeKind.Float: return new IlType(IlTypeKind.Float, text);
            case TypeKind.Bool: return new IlType(IlTypeKind.Bool, text);
            case TypeKind.String: return new IlType(IlTypeKind.String, text);
            case TypeKind.Object: return new IlType(IlTypeKind.Object, text);
            case TypeKind.Char: return new IlType(IlTypeKind.Char, text);
            case TypeKind.Byte: return new IlType(IlTypeKind.Byte, text);
            case TypeKind.UInt: return new IlType(IlTypeKind.UInt, text);
            case TypeKind.Short: return new IlType(IlTypeKind.Short, text);
            case TypeKind.Utf8Bytes: return new IlType(IlTypeKind.Utf8Bytes, text);
            case TypeKind.Random: return new IlType(IlTypeKind.Random, text);
            case TypeKind.Nullable: return IlType.Of1(IlTypeKind.Nullable, text, Type(t.Elem));
            case TypeKind.Array: return IlType.Of1(IlTypeKind.Array, text, Type(t.Elem));
            case TypeKind.List: return IlType.Of1(IlTypeKind.List, text, Type(t.Elem));
            case TypeKind.HashSet: return IlType.Of1(IlTypeKind.HashSet, text, Type(t.Elem));
            case TypeKind.Queue: return IlType.Of1(IlTypeKind.Queue, text, Type(t.Elem));
            case TypeKind.Dict:
            case TypeKind.KeyValuePair:
                {
                    var r = new IlType(t.Kind == TypeKind.Dict ? IlTypeKind.Dict : IlTypeKind.KeyValuePair, text);
                    r.Args.Add(Type(t.Arg(0)));
                    r.Args.Add(Type(t.Arg(1)));
                    return r;
                }
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                {
                    var dict = new IlType(IlTypeKind.Dict, "System.Collections.Generic.Dictionary<" + Names.TypeDisplay(t.Arg(0)) + ", " + Names.TypeDisplay(t.Arg(1)) + ">");
                    dict.Args.Add(Type(t.Arg(0)));
                    dict.Args.Add(Type(t.Arg(1)));
                    return IlType.Of1(t.Kind == TypeKind.KeyCollection ? IlTypeKind.DictKeys : IlTypeKind.DictValues, text, dict);
                }
            case TypeKind.Delegate:
                {
                    var r = new IlType(IlTypeKind.Func, text);
                    foreach (var a in t.Args!) r.Args.Add(Type(a));
                    if (t.Ret!.Kind != TypeKind.Void) r.Ret = Type(t.Ret);
                    return r;
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                {
                    var d = t.Decl;
                    if (d == null) break;
                    if (d.IsRef && t.Kind == TypeKind.Interface)
                    {
                        var host = new IlType(IlTypeKind.HostInterface, text);
                        host.Name = text;
                        return host;
                    }
                    // A generic type is not a type of the IL: it has IL only where it is closed (Assemble.cs)
                    if ((t.Args != null && t.Args.Count > 0) || d.TypeParams.Count > 0) break;
                    var kind = t.Kind == TypeKind.Class ? IlTypeKind.Class : t.Kind == TypeKind.Struct ? IlTypeKind.Struct : t.Kind == TypeKind.Interface ? IlTypeKind.Interface : IlTypeKind.Enum;
                    var r = new IlType(kind, text);
                    r.Name = Names.Type(d);
                    return r;
                }
        }
        return new IlType(IlTypeKind.Named, text);
    }

    /// <summary>field、auto property (その field)、組み込みの型の値の member への参照。</summary>
    public IlRef Field(Symbol field)
    {
        IlRef? r;
        if (_members.TryGetValue(field, out r)) return r;
        r = new IlRef(IlRefKind.Field, field.Owner, field, Names.Owner(field), Names.Member(field));
        _members[field] = r;
        return r;
    }

    private IlRef? _pairKey;
    private IlRef? _pairValue;

    /// <summary>KeyValuePair の Key (key が true) か Value への参照。組み込みの型の member で、型の中の名前だけを持つ。</summary>
    public IlRef PairField(bool key)
    {
        if (key)
        {
            if (_pairKey == null) _pairKey = new IlRef(IlRefKind.Field, null, null, "", "Key");
            return _pairKey;
        }
        if (_pairValue == null) _pairValue = new IlRef(IlRefKind.Field, null, null, "", "Value");
        return _pairValue;
    }

    /// <summary>method の型の中の text (Names.Method)。export の項と参照が同じ text を 1 度だけ作る。</summary>
    public string MethodText(Symbol method)
    {
        string? text;
        if (_methodTexts.TryGetValue(method, out text)) return text;
        text = Names.Method(method);
        _methodTexts[method] = text;
        return text;
    }

    /// <summary>method への参照。program が宣言した operator は operator の名前を持つ。</summary>
    public IlRef Method(Symbol method)
    {
        IlRef? r;
        if (_members.TryGetValue(method, out r)) return r;
        r = new IlRef(IlRefKind.Method, method.Owner, method, Names.Owner(method), MethodText(method));
        _members[method] = r;
        return r;
    }

    /// <summary>property の get accessor への参照。</summary>
    public IlRef Getter(Symbol property)
    {
        IlRef? r;
        if (_getters.TryGetValue(property, out r)) return r;
        r = new IlRef(IlRefKind.Getter, property.Owner, property, Names.Owner(property), Names.Getter(property));
        _getters[property] = r;
        return r;
    }

    /// <summary>property の set accessor への参照。</summary>
    public IlRef Setter(Symbol property)
    {
        IlRef? r;
        if (_setters.TryGetValue(property, out r)) return r;
        r = new IlRef(IlRefKind.Setter, property.Owner, property, Names.Owner(property), Names.Setter(property));
        _setters[property] = r;
        return r;
    }

    /// <summary>型 t の新しい object を作る constructor への参照 (IlNewObj)。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public IlRef New(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional && !t.IsStruct) return Ctor(t, ctor);
        return Made(_news, t, IlRefKind.Constructor, Names.New);
    }

    /// <summary>struct t の値を作る constructor (型の関数) への参照。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public IlRef StructCtor(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional) return Ctor(t, ctor);
        return Made(_ctors, t, IlRefKind.Constructor, Names.StructCtor);
    }

    /// <summary>record class か struct の t の、member ごとの等価 (型の関数 op_Equality) への参照。等価を名指された型は、名指された順に Compared に残る。</summary>
    public IlRef Equality(TypeDeclSym t)
    {
        if (!_equalities.ContainsKey(t)) Compared.Add(t);
        return Made(_equalities, t, IlRefKind.Equality, Names.Equality);
    }

    /// <summary>t の、member のどれかが違うか (型の関数 op_Inequality) への参照。</summary>
    public IlRef Inequality(TypeDeclSym t)
    {
        if (!_equalities.ContainsKey(t)) Equality(t);
        return Made(_inequalities, t, IlRefKind.Inequality, Names.Inequality);
    }

    /// <summary>等価の member を名指された型 (record class と struct)、名指された順。export がその member を作る。</summary>
    public readonly List<TypeDeclSym> Compared = new List<TypeDeclSym>();

    /// <summary>型への参照。名前は export の項の名前。</summary>
    public IlRef TypeRef(TypeDeclSym t)
    {
        IlRef? r;
        if (_typeRefs.TryGetValue(t, out r)) return r;
        var name = Names.Type(t);
        r = new IlRef(IlRefKind.Type, t, null, name, name);
        _typeRefs[t] = r;
        return r;
    }

    // A constructor the type t declares
    private IlRef Ctor(TypeDeclSym t, Symbol ctor)
    {
        IlRef? r;
        if (_members.TryGetValue(ctor, out r)) return r;
        r = new IlRef(IlRefKind.Constructor, t, ctor, Names.Type(t), Names.Ctor(ctor));
        _members[ctor] = r;
        return r;
    }

    // A function the type t has without declaring it, named name in t
    private static IlRef Made(Dictionary<TypeDeclSym, IlRef> made, TypeDeclSym t, IlRefKind kind, string name)
    {
        IlRef? r;
        if (made.TryGetValue(t, out r)) return r;
        r = new IlRef(kind, t, null, Names.Type(t), name);
        made[t] = r;
        return r;
    }

    /// <summary>symbol を持たない参照: export の項の名前から backend が組み立てる node と、symbol table なしに IL を組み立てるテストのためのもの。</summary>
    public static IlRef Named(IlRefKind kind, string owner, string name)
    {
        return new IlRef(kind, null, null, owner, name);
    }
}
