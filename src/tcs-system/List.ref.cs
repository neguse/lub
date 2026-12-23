namespace TinySystem;

// Items in a row, numbered from 0. xs[i] reads and writes one, xs.Count says how many there are, [a, b, .. xs] makes a list, and foreach
// walks it. An i outside the list is a bug, and so is a list that grows or shrinks while foreach walks it.
partial class List<T>
{
    /// 最後の要素の後ろに足す。
    public partial void Add(T item);
    /// `at` 番目の要素の前に入れる。
    /// `at` が `Count` なら、最後の要素の後ろに入れる。
    /// 範囲の外は bug である。
    public partial void Insert(int at, T item);
    /// `at` 番目の要素を取り除く。
    /// 後ろの要素は 1 つずつ前に詰まる。
    /// 範囲の外は bug である。
    public partial void RemoveAt(int at);
    /// 要素を全部取り除く。
    public partial void Clear();
}
