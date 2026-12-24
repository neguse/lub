// Not TinyC#: what the C# compiler asks for before it accepts map[key], map.Count, [(key, value), ...] and grid[x, y]. tcs turns these forms into
// Get, Set and Size by itself.
namespace TinySystem;

partial class Dictionary<K, V> : System.Collections.IEnumerable
{
    public int Count => Size();
    public V this[K key] { get => Get(key); set => Set(key, value); }
    public void Add((K Key, V Value) pair) => Set(pair.Key, pair.Value);
    public System.Collections.Generic.IEnumerator<(K Key, V Value)> GetEnumerator() { foreach (var pair in Pairs()) yield return pair; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

partial class HashSet<T> : System.Collections.Generic.IEnumerable<T>
{
    public int Count => Size();
    System.Collections.Generic.IEnumerator<T> System.Collections.Generic.IEnumerable<T>.GetEnumerator() { foreach (var item in Items()) yield return item; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { foreach (var item in Items()) yield return item; }
}

// A queue has no Add, so [a, b] does not make one.
partial class Queue<T> : System.Collections.IEnumerable
{
    public int Count => Size();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { foreach (var item in Items()) yield return item; }
}

partial class Grid<T>
{
    public T this[int x, int y] { get => Get(x, y); set => Set(x, y, value); }
}
