namespace TinySystem;

/// 順番待ちの列。
/// 先に入れたものから出る。
partial class Queue<T>
{
    // What waits is items[first] and all behind it.
    List<T> items = [];
    int first = 0;

    /// 最後に並べる。
    public void Enqueue(T item)
    {
        items.Add(item);
    }

    /// 先頭のもの。
    /// 列からは取り除かない。
    /// 空の列では bug である。
    public T Peek() => first < items.Count ? items[first] : throw new Exception("the queue is empty");

    /// 先頭のものを取り出す。
    /// 空の列では bug である。
    public T Dequeue()
    {
        var item = Peek();
        first++;
        // What has left goes away when it is half of all.
        if (first * 2 >= items.Count) MoveUp();
        return item;
    }

    /// 全部取り除く。
    public void Clear()
    {
        items.Clear();
        first = 0;
    }

    /// 先頭から順に並べたもの。
    /// 新しい `List` なので、回している間に列を変えてよい。
    public List<T> Items() => items.Skip(first);

    int Size() => items.Count - first;

    void MoveUp()
    {
        var count = Size();
        for (var i = 0; i < count; i++) items[i] = items[first + i];
        while (items.Count > count) items.RemoveAt(items.Count - 1);
        first = 0;
    }
}
