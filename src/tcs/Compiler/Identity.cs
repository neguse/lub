using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>
/// entity の identity を、宣言から 1 つの関数で決める。種類ごとに 1 つの関数を持ち、EntityId を作るのはここだけである。
/// session が 1 つ持ち、同じ符号化には同じ EntityId を返す。足すだけの表で、どの出力も intern した順に依らない。
/// 今は name を declared name から作る。rename しても変わらない tag は、あとで Name の代わりに入る。
/// </summary>
public sealed class Identity
{
    // The format of the encoding that Hash hashes: change it when the encoding changes
    private const int Format = 1;
    // The identities made so far, by the first word of their hash
    private readonly Dictionary<int, List<EntityId>> _buckets = new Dictionary<int, List<EntityId>>();
    private static readonly List<ParamKey> None = new List<ParamKey>();

    /// <summary>namespace outer (global なら null) の中の namespace name。</summary>
    public EntityId Namespace(EntityId? outer, string name) => Intern(EntityKind.Namespace, outer, name, 0, None);

    /// <summary>namespace か型 owner (global なら null) が宣言する、type parameter が arity 個の型 name。</summary>
    public EntityId Type(EntityId? owner, string name, int arity) => Intern(EntityKind.Type, owner, name, arity, None);

    /// <summary>型 owner の field name (static field、const、enum の member も)。</summary>
    public EntityId Field(EntityId owner, string name) => Intern(EntityKind.Field, owner, name, 0, None);

    public EntityId Property(EntityId owner, string name) => Intern(EntityKind.Property, owner, name, 0, None);

    /// <summary>property の get accessor と、set (か init) accessor。</summary>
    public EntityId Getter(EntityId property) => Intern(EntityKind.Getter, property, "", 0, None);

    public EntityId Setter(EntityId property) => Intern(EntityKind.Setter, property, "", 0, None);

    /// <summary>関数 outer (method、accessor、constructor、field の初期値、関数値) の中の ordinal 番目の関数値。外側の identity と、その中の番号だけで決まる。</summary>
    public EntityId Lambda(EntityId outer, int ordinal) => Intern(EntityKind.Lambda, outer, "", ordinal, None);

    /// <summary>field の初期値を返す関数。</summary>
    public EntityId FieldInit(EntityId field) => Intern(EntityKind.FieldInit, field, "", 0, None);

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
        List<EntityId>? bucket;
        if (_buckets.TryGetValue(hash.A, out bucket))
        {
            foreach (var cur in bucket)
            {
                if (cur.Kind == kind && cur.Owner == owner && cur.DeclaredName == name && cur.Arity == arity && SameParams(cur.Params, parameters)) return cur;
            }
        }
        else
        {
            bucket = new List<EntityId>();
            _buckets[hash.A] = bucket;
        }
        var id = new EntityId(kind, owner, name, arity, parameters.Count == 0 ? None : parameters, hash);
        bucket.Add(id);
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
