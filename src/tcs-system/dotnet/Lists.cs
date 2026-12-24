// Not TinyC#: on .NET this file stands for what the tcs runtime does in C.
namespace TinySystem;

static partial class Lists
{
    internal static partial List<T> Filled<T>(T item, int count)
    {
        if (count <= 0) return new List<T> { };
        var items = System.GC.AllocateUninitializedArray<T>(count);
        System.Array.Fill(items, item);
        return List<T>.Of(items);
    }
}
