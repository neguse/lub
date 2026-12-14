using System.Collections.Generic;
using TinySystem.Text;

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
    // The declared name ("" for a kind without one)
    public readonly string Name;
    // The generic arity of a type or a method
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
        Name = name;
        Arity = arity;
        Params = parameters;
        Hash = hash;
    }
}

/// <summary>
/// entity の identity を、宣言から 1 つの関数で決める。種類ごとに 1 つの関数を持ち、EntityId を作るのはここだけである。
/// session が 1 つ持ち、同じ符号化には同じ EntityId を返す。足すだけの表で、どの出力も intern した順に依らない。
/// 今は name を declared name から作る。rename しても変わらない tag は、あとで Name の代わりに入る。
/// </summary>
public sealed class Identity
{
    // The format of the encoding that Hash hashes: change it when the encoding changes
    private const int Format = 1;
    private readonly Dictionary<int, EntityId> _buckets = new Dictionary<int, EntityId>();
    private static readonly List<ParamKey> None = new List<ParamKey>();

    /// <summary>namespace outer (global なら null) の中の namespace name。</summary>
    public EntityId Namespace(EntityId? outer, string name) => Intern(EntityKind.Namespace, outer, name, 0, None);

    /// <summary>namespace か型 owner (global なら null) が宣言する、type parameter が arity 個の型 name。</summary>
    public EntityId Type(EntityId? owner, string name, int arity) => Intern(EntityKind.Type, owner, name, arity, None);

    /// <summary>型 owner の field name (static field、const、enum の member も)。</summary>
    public EntityId Field(EntityId owner, string name) => Intern(EntityKind.Field, owner, name, 0, None);

    public EntityId Property(EntityId owner, string name) => Intern(EntityKind.Property, owner, name, 0, None);

    /// <summary>型 owner の method name。type parameter が arity 個で、parameter の型と渡し方が parameters。overload の数に依らない。</summary>
    public EntityId Method(EntityId owner, string name, int arity, List<ParamKey> parameters) => Intern(EntityKind.Method, owner, name, arity, parameters);

    public EntityId Ctor(EntityId owner, List<ParamKey> parameters) => Intern(EntityKind.Constructor, owner, "", 0, parameters);

    /// <summary>generic な entity を typeArgs (型の identity、持ち主の型のものが先) で閉じた instance。closed な型の member も、開いた member の instance である。</summary>
    public EntityId Instance(EntityId generic, List<Hash128> typeArgs)
    {
        var keys = new List<ParamKey>();
        foreach (var a in typeArgs) keys.Add(new ParamKey(a, ParamMode.Value));
        return Intern(EntityKind.Instance, generic, "", 0, keys);
    }

    private EntityId Intern(EntityKind kind, EntityId? owner, string name, int arity, List<ParamKey> parameters)
    {
        var h = new Hasher(Format);
        h.Int((int)kind);
        if (owner != null)
        {
            h.Int(1);
            h.Hash(owner.Hash);
        }
        else h.Int(0);
        var bytes = new Utf8Bytes(name);
        h.Int(bytes.Length);
        h.Bytes(bytes);
        h.Int(arity);
        h.Int(parameters.Count);
        foreach (var p in parameters)
        {
            h.Hash(p.Type);
            h.Int((int)p.Mode);
        }
        var hash = h.Finish();
        EntityId? head;
        _buckets.TryGetValue(hash.A, out head);
        for (var cur = head; cur != null; cur = cur.NextInBucket)
        {
            if (cur.Kind == kind && cur.Owner == owner && cur.Name == name && cur.Arity == arity && SameParams(cur.Params, parameters)) return cur;
        }
        var id = new EntityId(kind, owner, name, arity, parameters.Count == 0 ? None : parameters, hash);
        id.NextInBucket = head;
        _buckets[hash.A] = id;
        return id;
    }

    private static bool SameParams(List<ParamKey> a, List<ParamKey> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!SameHash(a[i].Type, b[i].Type) || a[i].Mode != b[i].Mode) return false;
        }
        return true;
    }

    /// <summary>2 つの hash が同じ値か。</summary>
    public static bool SameHash(Hash128 a, Hash128 b) => a.A == b.A && a.B == b.B && a.C == b.C && a.D == b.D;
}
