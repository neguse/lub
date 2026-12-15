using System.Collections.Generic;

namespace Tcs;

public enum EntityKind
{
    Namespace,
    Type,
    Field,
    Property,
    // A method, an operator (by its metadata name, op_Addition), an extension method
    Method,
    Constructor,
    // A closed instance of a generic type or method, or a member of a closed type
    Instance,
    // The get and the set (or init) accessor of a property (Owner: the property)
    Getter,
    Setter,
    // A function value (Owner: the function it is written in, Arity: its number there)
    Lambda,
    // The initial value of a field (Owner: the field)
    FieldInit,
}

public enum ParamMode
{
    Value,
    Out,
    // ref and in
    Ref,
}

/// <summary>parameter の型の identity (TypeSym.Id) と渡し方。</summary>
public readonly record struct ParamKey(Hash128 Type, ParamMode Mode);

/// <summary>
/// program の entity (namespace、型、field、property、method、constructor、closed な instance) の identity。
/// Identity だけが作り、session の中で intern するので、compile の中では参照の同一性で比べ、Dictionary の key にできる。compile の間では Hash で比べる。
/// </summary>
public sealed class EntityId
{
    public readonly EntityKind Kind;
    // The declaring namespace or type (null for the global namespace). Instance: the generic entity
    public readonly EntityId? Owner;
    // The declared name ("" for a kind without one). Not the text a backend writes for the entity: that is its label (Labels)
    public readonly string DeclaredName;
    // The generic arity of a type or a method; of a function value, its number in the function it is written in
    public readonly int Arity;
    // Method, Constructor: the parameter types and modes. Instance: the type arguments, the owner's first
    public readonly List<ParamKey> Params;
    // H(Kind, Owner.Hash, Name, Arity, Params)
    public readonly Hash128 Hash;
    // The next identity of the same Hash.A in the table
    public EntityId? NextInBucket;

    public EntityId(EntityKind kind, EntityId? owner, string name, int arity, List<ParamKey> parameters, Hash128 hash)
    {
        Kind = kind;
        Owner = owner;
        DeclaredName = name;
        Arity = arity;
        Params = parameters;
        Hash = hash;
    }
}
