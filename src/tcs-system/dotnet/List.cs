// Not TinyC#: on .NET this file stands for the list that the tcs runtime has in C.

namespace TinySystem;

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[CollectionBuilder(typeof(ListBuilder), nameof(ListBuilder.Create))]
sealed partial class List<T> : System.Collections.Generic.IEnumerable<T>
{
    // items[0 .. count] are the items, and count never passes the length. So one test, against count, is enough for every access.
    T[] items = [];
    int count = 0;

    public int Count => count;

    internal System.Span<T> Storage() => new System.Span<T>(items, 0, count);

    // For the glue of the engine: the items as they lie in memory, to be pinned and handed to C without a copy. What lies behind Count is unused.
    internal T[] Items => items;

    // Keeps the array.
    internal static List<T> Of(T[] items) => new List<T> { items = items, count = items.Length };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ref T At(int index) => ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(items), (nint)(uint)index);

    public T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index >= (uint)count) Fault.Index(index, count);
            return At(index);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            if ((uint)index >= (uint)count) Fault.Index(index, count);
            At(index) = value;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public partial void Add(T item)
    {
        if (count == items.Length) Grow();
        At(count) = item;
        count++;
    }

    public partial void Insert(int at, T item)
    {
        if ((uint)at > (uint)count) Fault.Index(at, count);
        if (count == items.Length) Grow();
        System.Array.Copy(items, at, items, at + 1, count - at);
        items[at] = item;
        count++;
    }

    public partial void RemoveAt(int at)
    {
        if ((uint)at >= (uint)count) Fault.Index(at, count);
        count--;
        if (at < count) System.Array.Copy(items, at + 1, items, at, count - at);
        items[count] = default!;
    }

    public partial void Clear()
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>()) System.Array.Clear(items, 0, count);
        count = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Grow() => System.Array.Resize(ref items, count == 0 ? 4 : count * 2);

    // foreach takes this one. The others are there because the C# compiler asks for them before it accepts [a, b].
    public Walk GetEnumerator() => new(this);
    System.Collections.Generic.IEnumerator<T> System.Collections.Generic.IEnumerable<T>.GetEnumerator() => Each();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => Each();
    System.Collections.Generic.IEnumerator<T> Each()
    {
        foreach (var item in this) yield return item;
    }

    // From the first to the last. A list that grows or shrinks under it is a bug.
    public struct Walk
    {
        readonly List<T> list;
        readonly int count;
        int at;

        internal Walk(List<T> list)
        {
            this.list = list;
            count = list.count;
            at = -1;
        }

        public readonly T Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => list.At(at);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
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

static class Fault
{
    [DoesNotReturn]
    public static void Index(int index, int count) => throw new Exception($"index {index} is outside a list of {count}");
    [DoesNotReturn]
    public static void Because(string why) => throw new Exception(why);
}
