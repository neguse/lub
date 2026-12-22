namespace TinySystem;

// Each item once, in the order they were first added.
partial class HashSet<T>
{
    Dictionary<T, bool> items = [];

    public void Add(T item)
    {
        items[item] = true;
    }

    public bool Contains(T item) => items.ContainsKey(item);
    public void Remove(T item) => items.Remove(item);
    public void Clear() => items.Clear();
    public List<T> Items() => items.Pairs().Select(pair => pair.Key);

    int Size() => items.Count;
}
