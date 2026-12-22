// Not TinyC#: on .NET this file stands for the list that the tcs runtime has in C.
namespace TinySystem;

[System.Runtime.CompilerServices.CollectionBuilder(typeof(ListBuilder), nameof(ListBuilder.Create))]
sealed partial class List<T> : System.Collections.Generic.IEnumerable<T>
{
    T[] items = [];
    int count = 0;

    public int Count => count;

    // For the glue of the engine: the items as they lie in memory, to be pinned and handed to C without a copy.
    internal System.Span<T> Storage() => new System.Span<T>(items, 0, count);

    internal static List<T> Of(T[] items) => new List<T> { items = items, count = items.Length };

    public T this[int index]
    {
        get { if ((uint)index >= (uint)count) Fault.Index(index, count); return items[index]; }
        set { if ((uint)index >= (uint)count) Fault.Index(index, count); items[index] = value; }
    }

    public partial void Add(T item)
    {
        if (count == items.Length) System.Array.Resize(ref items, count == 0 ? 4 : count * 2);
        items[count++] = item;
    }

    public partial void Insert(int at, T item)
    {
        if ((uint)at > (uint)count) Fault.Index(at, count);
        if (count == items.Length) System.Array.Resize(ref items, count == 0 ? 4 : count * 2);
        System.Array.Copy(items, at, items, at + 1, count - at);
        items[at] = item;
        count++;
    }

    public partial void RemoveAt(int at)
    {
        if ((uint)at >= (uint)count) Fault.Index(at, count);
        count--;
        System.Array.Copy(items, at + 1, items, at, count - at);
        items[count] = default!;
    }

    public partial void Clear()
    {
        System.Array.Clear(items, 0, count);
        count = 0;
    }

    public Walk GetEnumerator() => new(this);
    System.Collections.Generic.IEnumerator<T> System.Collections.Generic.IEnumerable<T>.GetEnumerator() => Each();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => Each();
    System.Collections.Generic.IEnumerator<T> Each() { foreach (var item in this) yield return item; }

    // foreach: from the first to the last. A list that grows or shrinks under it is a bug.
    public struct Walk(List<T> list)
    {
        readonly int count = list.count;
        int at = -1;
        public readonly T Current => list.items[at];
        public bool MoveNext()
        {
            if (list.count != count) Fault.Because("the list grew or shrank while foreach walks it");
            return ++at < count;
        }
    }
}

static class ListBuilder
{
    public static List<T> Create<T>(System.ReadOnlySpan<T> items) => List<T>.Of(items.ToArray());
}
