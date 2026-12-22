namespace TinySystem;

// Where an entry stands in the search: the hash of its key, and the number + 1 of the next entry with the same head, 0 at the end.
internal record struct Link(int Hash, int Next, bool Gone);

// Pairs stand in the order their keys were first added, and removing one keeps the order of the rest.
partial class Dictionary<K, V>
{
    // By the low bits of the hash, the number + 1 of the first entry. Always a power of two, and never fewer than the entries.
    List<int> heads = [0, 0, 0, 0];
    // Entry number i is links[i], keys[i] and values[i].
    List<Link> links = [];
    List<K> keys = [];
    List<V> values = [];
    int gone = 0;

    public bool ContainsKey(K key) => Find(key) != null;

    public void Remove(K key)
    {
        if (Find(key) is not { } at) return;
        links[at] = links[at] with { Gone = true };
        gone++;
        // Entries that are gone stay in their chains; they leave when they are half of all.
        if (gone * 2 > links.Count) Rebuild(heads.Count);
    }

    public void Clear()
    {
        heads = [0, 0, 0, 0];
        links = [];
        keys = [];
        values = [];
        gone = 0;
    }

    // A list of its own: the dictionary may change while one walks it.
    public List<(K Key, V Value)> Pairs()
    {
        List<(K Key, V Value)> pairs = [];
        for (var i = 0; i < links.Count; i++)
            if (!links[i].Gone) pairs.Add((keys[i], values[i]));
        return pairs;
    }

    // The number of the entry that holds the key, good until the next change.
    internal int? Find(K key)
    {
        var hash = Keys.Hash(key);
        var next = heads[hash & (heads.Count - 1)];
        while (next > 0)
        {
            var link = links[next - 1];
            if (link.Hash == hash && !link.Gone && Keys.Same(keys[next - 1], key)) return next - 1;
            next = link.Next;
        }
        return null;
    }

    internal V At(int entry) => values[entry];

    // map[key], map[key] = value and map.Count. [(key, value), ...] is one Set for each pair.
    V Get(K key) => Find(key) is { } at ? values[at] : throw new Exception("the dictionary has no such key");

    void Set(K key, V value)
    {
        if (Find(key) is { } at) values[at] = value;
        else Append(Keys.Hash(key), key, value);
    }

    int Size() => links.Count - gone;

    void Append(int hash, K key, V value)
    {
        if (links.Count == heads.Count) Rebuild(heads.Count * 2);
        var head = hash & (heads.Count - 1);
        links.Add(new Link(hash, heads[head], false));
        keys.Add(key);
        values.Add(value);
        heads[head] = links.Count;
    }

    void Rebuild(int size)
    {
        var old = links;
        var oldKeys = keys;
        var oldValues = values;
        heads = Lists.Repeat(0, size);
        links = [];
        keys = [];
        values = [];
        gone = 0;
        for (var i = 0; i < old.Count; i++)
            if (!old[i].Gone) Append(old[i].Hash, oldKeys[i], oldValues[i]);
    }
}
