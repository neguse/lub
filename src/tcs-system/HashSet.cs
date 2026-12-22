namespace TinySystem;

/// 同じものを 1 つだけ持つ集まり。
/// 並びは、最初に足した順である。
partial class HashSet<T>
{
    Dictionary<T, bool> items = [];

    /// 足す。
    /// もうあれば何もしない。
    public void Add(T item)
    {
        items[item] = true;
    }

    /// あるか。
    public bool Contains(T item) => items.ContainsKey(item);

    /// 取り除く。
    /// なければ何もしない。
    public void Remove(T item) => items.Remove(item);

    /// 全部取り除く。
    public void Clear() => items.Clear();

    /// 足した順に並べたもの。
    /// 新しい `List` なので、回している間に元を変えてよい。
    public List<T> Items() => Dictionary<T, bool>.AllKeys(items);

    int Size() => items.Count;
}
