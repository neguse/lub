namespace TinySystem;

// Where an entry stands in the search: the hash of its key, and the number + 1 of the next entry under the same head.
// 0 ends the chain, and -1 marks an entry that was removed and is in no chain.
internal record struct Link(int Hash, int Next);

// A class that keeps its keys by their hash. A hot reload calls it once everything has been moved into the new types, when the hash of a key can
// be another one now. The result says how many keys had to go, because another one has become the same.
internal interface IRehash
{
    int Rehash();
}

/// キーから値を引く。
/// 並びは、キーを最初に足した順である。
/// ほかのキーを取り除いても、残りの順は変わらない。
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
    public bool ContainsKey(K key) => Find(key) >= 0;

    /// キーと値を取り除く。
    /// なければ何もしない。
    public void Remove(K key)
    {
        var at = Find(key);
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

    internal List<K> AllKeys()
    {
        List<K> all = [];
        for (var i = 0; i < links.Count; i++)
            if (links[i].Next >= 0) all.Add(keys[i]);
        return all;
    }

    // The number of the entry that holds the key, good until the next change. -1 without one.
    internal int Find(K key) => Search(key, Keys.Hash(key));

    internal V At(int entry) => values[entry];

    // map[key], map[key] = value and map.Count. [(key, value), ...] is one Set for each pair.
    V Get(K key)
    {
        var at = Find(key);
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
