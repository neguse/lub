namespace TinySystem;

// Items in a row, numbered from 0. xs[i] reads and writes one, xs.Count says how many there are, [a, b, .. xs] makes a list, and foreach
// walks it. An i outside the list is a bug, and so is a list that grows or shrinks while foreach walks it.
partial class List<T>
{
    /// Behind the last item.
    public partial void Add(T item);
    /// Before the item number `at`; `Count` puts it behind the last one.
    public partial void Insert(int at, T item);
    /// The items behind it move one place down.
    public partial void RemoveAt(int at);
    public partial void Clear();
}
