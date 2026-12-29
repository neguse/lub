namespace TinySystem;

using TinyInside;

/// キーから値を引く。
/// 並びは、キーを最初に足した順である。
/// ほかのキーを取り除いても、残りの順は変わらない。
/// 取り除いてから足し直したキーは、最後になる。
/// 等しいキーに入れれば値だけが変わり、キーは前のものが残る (`0` に続けて `-0` に入れても `0`)。
partial class Dictionary<K, V> : IRehash
{
    // By the low bits of the hash, the number + 1 of the first entry. Always a power of two, and never fewer than the entries.
    List<int> heads = [0, 0, 0, 0];
    // Entry number i is links[i], keys[i] and values[i].
    List<Link> links = [];
    List<K> keys = [];
    List<V> values = [];
    int removed = 0;

    /// キーがあるか。
    public bool ContainsKey(K key) => Find(this, key) >= 0;

    /// キーと値を取り除く。
    /// なければ何もしない。
    public void Remove(K key)
    {
        var at = Find(this, key);
        if (at < 0) return;
        var link = links[at];
        var head = link.Hash & (heads.Count - 1);
        if (heads[head] == at + 1)
        {
            heads[head] = link.Next;
        }
        else
        {
            var before = heads[head] - 1;
            while (links[before].Next != at + 1) before = links[before].Next - 1;
            links[before] = links[before] with { Next = link.Next };
        }
        links[at] = new Link(link.Hash, -1);
        removed++;
        // A removed entry keeps its place, so that the others stay where they are, until half of all are such.
        if (removed * 2 > links.Count) Arrange(heads.Count);
    }

    /// 全部取り除く。
    public void Clear()
    {
        EmptyHeads();
        links.Clear();
        keys.Clear();
        values.Clear();
        removed = 0;
    }

    /// キーと値の組を、足した順に並べたもの。
    /// 新しい `List` なので、回している間に元を変えてよい。
    public List<(K Key, V Value)> Pairs()
    {
        List<(K Key, V Value)> pairs = [];
        for (var i = 0; i < links.Count; i++)
            if (links[i].Next >= 0) pairs.Add((keys[i], values[i]));
        return pairs;
    }

    // What is for the library itself is static, and takes the dictionary. On .NET a game stands in the same assembly, and there C# would take a
    // method of the dictionary before an extension method of the game that has its name.
    internal static List<K> AllKeys(Dictionary<K, V> map)
    {
        List<K> all = [];
        for (var i = 0; i < map.links.Count; i++)
            if (map.links[i].Next >= 0) all.Add(map.keys[i]);
        return all;
    }

    // The number of the entry that holds the key, good until the next change. -1 without one.
    internal static int Find(Dictionary<K, V> map, K key) => map.Search(key, Keys.Hash(key));

    internal static V At(Dictionary<K, V> map, int entry) => map.values[entry];

    // map[key], map[key] = value and map.Count
    V Get(K key)
    {
        var at = Find(this, key);
        return at >= 0 ? values[at] : throw new Exception("the dictionary has no such key");
    }

    void Set(K key, V value)
    {
        var hash = Keys.Hash(key);
        var at = Search(key, hash);
        if (at >= 0)
        {
            values[at] = value;
            return;
        }
        // A few removed entries make room again only when they are worth the walk.
        if (links.Count == heads.Count) Arrange(removed * 4 > links.Count ? heads.Count : heads.Count * 2);
        var head = hash & (heads.Count - 1);
        links.Add(new Link(hash, heads[head]));
        keys.Add(key);
        values.Add(value);
        heads[head] = links.Count;
    }

    // [(key, value), ...] is one Put for each pair. Whoever watches a program is told of each Set that a game makes (is_store in src/tcs-vm/vm_code.c),
    // and a listing is told of as a whole.
    void Put(K key, V value) => Set(key, value);

    int Size() => links.Count - removed;

    // Of two keys that have become the same, the one that was added first stays.
    public int Rehash()
    {
        var (oldLinks, oldKeys, oldValues) = (links, keys, values);
        heads = [0, 0, 0, 0];
        links = [];
        keys = [];
        values = [];
        removed = 0;
        var gone = 0;
        for (var i = 0; i < oldLinks.Count; i++)
        {
            if (oldLinks[i].Next < 0) continue;
            if (ContainsKey(oldKeys[i])) gone++;
            else Set(oldKeys[i], oldValues[i]);
        }
        return gone;
    }

    int Search(K key, int hash)
    {
        var next = heads[hash & (heads.Count - 1)];
        while (next > 0)
        {
            var link = links[next - 1];
            if (link.Hash == hash && Keys.Same(keys[next - 1], key)) return next - 1;
            next = link.Next;
        }
        return -1;
    }

    // By way of the entries: a dictionary that was large once has many more heads than that.
    void EmptyHeads()
    {
        foreach (var link in links) heads[link.Hash & (heads.Count - 1)] = 0;
    }

    // Closes the gaps of the removed entries, and puts every entry under one of `size` heads.
    void Arrange(int size)
    {
        if (size == heads.Count) EmptyHeads();
        else heads = Lists.Repeat(0, size);
        var count = 0;
        for (var i = 0; i < links.Count; i++)
        {
            var link = links[i];
            if (link.Next < 0) continue;
            var head = link.Hash & (size - 1);
            links[count] = new Link(link.Hash, heads[head]);
            if (count < i)
            {
                keys[count] = keys[i];
                values[count] = values[i];
            }
            count++;
            heads[head] = count;
        }
        while (links.Count > count)
        {
            links.RemoveAt(links.Count - 1);
            keys.RemoveAt(keys.Count - 1);
            values.RemoveAt(values.Count - 1);
        }
        removed = 0;
    }
}
