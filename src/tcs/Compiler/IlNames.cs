using System.Collections.Generic;

namespace Tcs;

// The IL forms of one compile: the IL type of each type, and the identity IL nodes name each entity by, with its label (the text the naming module, Names, gives).
// Each is made once per compile and kept here, not in the symbols: the symbol table is not written after it is declared.
// The labels are those of the symbol table (LowerMemo.Labels): an entity's label is a function of its identity and the declarations, and the first that labels
// an entity labels it for every compile of the symbol table, so the IL a compile keeps finds the labels of what it names
public sealed class IlNames
{
    // The IL type of each type, by TypeSym.Serial (unique among the types of one compile, the shared built-in types included)
    private readonly List<IlType?> _types = new List<IlType?>();
    // The text of each method in its type, which the export entry and the references share
    private readonly Dictionary<Symbol, string> _methodTexts = new Dictionary<Symbol, string>();
    // The types whose equality the IL names, and the identity of the equality of each
    private readonly Dictionary<TypeDeclSym, EntityId> _equalities = new Dictionary<TypeDeclSym, EntityId>();

    // The closed instances of the program (Assemble.cs): a generic type with type arguments is in IL the closed instance it names
    private readonly Instances _instances;
    // The identities of the session, and the labels of the entities IL names
    private readonly Identity _ids;
    public readonly Labels Labels;
    // The namespace the members of the built-in types are named in (`KeyValuePair.Key`, the constructor of a Random)
    private readonly EntityId _builtin;

    // The types whose equality the IL being lowered names, in the order it names them (null: no unit is being lowered): what using that unit again names again
    // (LoweredUnit.Compared)
    public List<EntityId>? Naming;

    public IlNames(Instances instances, Identity ids, Labels labels)
    {
        _instances = instances;
        _ids = ids;
        Labels = labels;
        _builtin = ids.Namespace(null, "<built-in>");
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
        switch (t.Kind)
        {
            case TypeKind.Void: return IlType.Void;
            case TypeKind.Int: return IlType.Int;
            case TypeKind.Float: return IlType.Float;
            case TypeKind.Bool: return IlType.Bool;
            case TypeKind.String: return IlType.String;
            case TypeKind.Object: return IlType.Object;
            case TypeKind.Char: return new IlType(IlTypeKind.Char);
            case TypeKind.Byte: return new IlType(IlTypeKind.Byte);
            case TypeKind.UInt: return new IlType(IlTypeKind.UInt);
            case TypeKind.Short: return new IlType(t == TypeSym.SByteType ? IlTypeKind.SByte : t == TypeSym.UShortType ? IlTypeKind.UShort : IlTypeKind.Short);
            case TypeKind.Utf8Bytes: return new IlType(IlTypeKind.Utf8Bytes);
            case TypeKind.Random: return IlType.Random;
            case TypeKind.Nullable: return IlType.Of1(IlTypeKind.Nullable, Type(t.Elem));
            case TypeKind.Array: return IlType.Of1(IlTypeKind.Array, Type(t.Elem));
            case TypeKind.List: return IlType.Of1(IlTypeKind.List, Type(t.Elem));
            case TypeKind.HashSet: return IlType.Of1(IlTypeKind.HashSet, Type(t.Elem));
            case TypeKind.Queue: return IlType.Of1(IlTypeKind.Queue, Type(t.Elem));
            case TypeKind.Dict:
            case TypeKind.KeyValuePair:
                {
                    var r = new IlType(t.Kind == TypeKind.Dict ? IlTypeKind.Dict : IlTypeKind.KeyValuePair);
                    r.Args.Add(Type(t.Arg(0)));
                    r.Args.Add(Type(t.Arg(1)));
                    return r;
                }
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                {
                    var dict = new IlType(IlTypeKind.Dict);
                    dict.Args.Add(Type(t.Arg(0)));
                    dict.Args.Add(Type(t.Arg(1)));
                    return IlType.Of1(t.Kind == TypeKind.KeyCollection ? IlTypeKind.DictKeys : IlTypeKind.DictValues, dict);
                }
            case TypeKind.Delegate:
                {
                    var r = new IlType(IlTypeKind.Func);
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
                    if (d.IsRef && t.Kind == TypeKind.Interface) return IlType.Declared(IlTypeKind.HostInterface, TypeRef(d));
                    // A generic type is not a type of the IL: it has IL only where it is closed (Assemble.cs)
                    if ((t.Args != null && t.Args.Count > 0) || d.TypeParams.Count > 0) break;
                    var kind = t.Kind == TypeKind.Class ? IlTypeKind.Class : t.Kind == TypeKind.Struct ? IlTypeKind.Struct : t.Kind == TypeKind.Interface ? IlTypeKind.Interface : IlTypeKind.Enum;
                    return IlType.Declared(kind, TypeRef(d));
                }
        }
        // A type no backend has (what is outside the subset, a generic that is not closed, a declaration whose symbol is missing), by how C# shows it.
        // It has no declaration of the program, so its identity is a type of the built-in namespace
        var shown = Names.TypeDisplayPlain(t);
        var outside = _ids.Type(_builtin, shown, 0);
        if (!Labels.Has(outside)) Labels.Type(outside, shown, shown);
        return IlType.Declared(IlTypeKind.Named, outside);
    }

    // The identity of a member with its label: of a member of a built-in type (which has no identity of its own), one in the built-in namespace
    private EntityId Member(Symbol member, string owner, string name)
    {
        var id = member.Id != null ? member.Id : _ids.Field(_ids.Type(_builtin, owner, 0), name);
        if (!Labels.Has(id)) Labels.Member(id, owner, name);
        return id;
    }

    /// <summary>field、auto property (その field)、組み込みの型の値の member の identity。</summary>
    public EntityId Field(Symbol field)
    {
        return Member(field, Names.Owner(field), Names.Member(field));
    }

    /// <summary>KeyValuePair の Key (key が true) か Value の identity。組み込みの型の member で、型の中の名前だけを label に持つ。</summary>
    public EntityId PairField(bool key)
    {
        var id = _ids.Field(_ids.Type(_builtin, "KeyValuePair", 2), key ? "Key" : "Value");
        if (!Labels.Has(id)) Labels.Member(id, "", key ? "Key" : "Value");
        return id;
    }

    /// <summary>TinySystem.Random の object を作る constructor の identity (runtime の object、il-spec §13)。</summary>
    public EntityId RandomCtor()
    {
        var id = _ids.Ctor(_ids.Type(_builtin, "TinySystem.Random", 0), new List<ParamKey>());
        if (!Labels.Has(id)) Labels.Member(id, "TinySystem.Random", Names.New);
        return id;
    }

    /// <summary>method の型の中の text (Names.Method)。export の項と label が同じ text を 1 度だけ作る。</summary>
    public string MethodText(Symbol method)
    {
        string? text;
        if (_methodTexts.TryGetValue(method, out text)) return text;
        text = Names.Method(method);
        _methodTexts[method] = text;
        return text;
    }

    /// <summary>method の identity。program が宣言した operator は operator の名前を label に持つ。</summary>
    public EntityId Method(Symbol method)
    {
        var id = Member(method, Names.Owner(method), MethodText(method));
        // An operator is named in C# by its metadata name and its parameter types (`op_Multiply(V,float)`)
        var op = method.Operator != "" ? Names.Operator(method) : null;
        Labels.Short(id, op != null ? op : Names.Short(method));
        return id;
    }

    /// <summary>property の get accessor の identity。</summary>
    public EntityId Getter(Symbol property)
    {
        var id = _ids.Getter(Member(property, Names.Owner(property), Names.Member(property)));
        if (!Labels.Has(id)) Labels.Member(id, Names.Owner(property), Names.Getter(property));
        return id;
    }

    /// <summary>property の set accessor の identity。</summary>
    public EntityId Setter(Symbol property)
    {
        var id = _ids.Setter(Member(property, Names.Owner(property), Names.Member(property)));
        if (!Labels.Has(id)) Labels.Member(id, Names.Owner(property), Names.Setter(property));
        return id;
    }

    /// <summary>型 t の新しい object を作る constructor の identity (IlNewObj)。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public EntityId New(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional && !t.IsStruct) return Ctor(t, ctor);
        // Of a struct, the zero value: a function apart from the constructor the struct has without declaring one (StructCtor)
        if (t.IsStruct) return Made(_ids.Method(t.Id, Names.ZeroValue, 0, new List<ParamKey>()), Names.Type(t), Names.New);
        return Made(t, ctor, Names.New);
    }

    /// <summary>struct t の値を作る constructor (型の関数) の identity。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public EntityId StructCtor(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional) return Ctor(t, ctor);
        return Made(t, ctor, Names.StructCtor);
    }

    /// <summary>record class か struct の t の、member ごとの等価 (型の関数 op_Equality) の identity。等価を名指された型は、名指された順に Compared に残る。</summary>
    public EntityId Equality(TypeDeclSym t)
    {
        if (Naming != null) Naming.Add(t.Id);
        EntityId? id;
        if (_equalities.TryGetValue(t, out id)) return id;
        Compared.Add(t);
        id = Comparison(t, Names.Equality);
        _equalities[t] = id;
        return id;
    }

    /// <summary>t の、member のどれかが違うか (型の関数 op_Inequality) の identity。</summary>
    public EntityId Inequality(TypeDeclSym t)
    {
        Equality(t);
        return Comparison(t, Names.Inequality);
    }

    // The equality member name of t: a static method that takes two values of t
    private EntityId Comparison(TypeDeclSym t, string name)
    {
        var self = new ParamKey(t.SelfType().Id, ParamMode.Value);
        var parameters = new List<ParamKey>();
        parameters.Add(self);
        parameters.Add(self);
        var id = _ids.Method(t.Id, name, 0, parameters);
        if (!Labels.Has(id)) Labels.Member(id, Names.Type(t), name);
        return id;
    }

    /// <summary>等価の member を名指された型 (record class と struct)、名指された順。export がその member を作る。</summary>
    public readonly List<TypeDeclSym> Compared = new List<TypeDeclSym>();

    /// <summary>型の identity。label は export の項の名前と C# の表示。--ref の interface は項を持たず、host が知る C# の表示を名前にする。</summary>
    public EntityId TypeRef(TypeDeclSym t)
    {
        if (Labels.Has(t.Id)) return t.Id;
        var shown = Names.TypeDisplayPlain(t.SelfType());
        Labels.Type(t.Id, t.IsRef && t.IsInterface ? shown : Names.Type(t), shown);
        return t.Id;
    }

    // A constructor the type t declares
    private EntityId Ctor(TypeDeclSym t, Symbol ctor)
    {
        var id = ctor.Id!;
        if (!Labels.Has(id)) Labels.Member(id, Names.Type(t), Names.Ctor(ctor));
        return id;
    }

    // The constructor the type t has without declaring it (named name in t): the positional one of a record, or the one without parameters
    private EntityId Made(TypeDeclSym t, Symbol? ctor, string name)
    {
        var id = ctor != null && ctor.Id != null ? ctor.Id : _ids.Ctor(t.Id, new List<ParamKey>());
        if (!Labels.Has(id)) Labels.Member(id, Names.Type(t), name);
        return id;
    }

    /// <summary>field の初期値を返す関数の identity。field と同じ型にあり、label は Names.FieldInitMember。</summary>
    public EntityId FieldInit(EntityId field)
    {
        var id = _ids.FieldInit(field);
        if (!Labels.Has(id)) Labels.Member(id, Labels.Owner(field), Names.FieldInitMember(Labels.Name(field)));
        return id;
    }

    /// <summary>関数 outer の中の ordinal 番目の関数値の identity。outer と同じ型にあり、label は outer の label と番号 (Names.Lambda)。</summary>
    public EntityId Lambda(EntityId outer, int ordinal)
    {
        var id = _ids.Lambda(outer, ordinal);
        if (!Labels.Has(id)) Labels.Member(id, Labels.Owner(outer), Names.Lambda(Labels.Name(outer), ordinal));
        return id;
    }

    /// <summary>export が自分で作る項 (top-level の文の型と Main、等価の member) の identity を、label と一緒に作る。</summary>
    public EntityId Made(EntityId id, string owner, string name)
    {
        if (!Labels.Has(id)) Labels.Member(id, owner, name);
        return id;
    }

    public Identity Ids => _ids;
}
