namespace TinySystem;

using TinyInside;

// C# cannot write "T or nothing" once for every T, so a function that may find nothing is written twice: for values and for things.
// The two have one name and one meaning; which one a call means follows from the type alone.
static class FindValue
{
    /// `test` に合う最初の要素。
    /// なければ `null`。
    public static T? FirstOrNull<T>(this List<T> list, Func<T, bool> test) where T : struct =>
        list.IndexOrNull(test) is { } at ? list[at] : null;

    /// `key` が最も小さい要素。
    /// いくつもあれば最初のもの。
    /// 空の並びなら `null`。
    public static T? MinByOrNull<T, K>(this List<T> list, Func<T, K> key) where T : struct
    {
        var at = Merge.First(list, key, 1);
        return at < 0 ? null : list[at];
    }

    /// `key` が最も大きい要素。
    /// いくつもあれば最初のもの。
    /// 空の並びなら `null`。
    public static T? MaxByOrNull<T, K>(this List<T> list, Func<T, K> key) where T : struct
    {
        var at = Merge.First(list, key, -1);
        return at < 0 ? null : list[at];
    }

    /// キーの値。
    /// キーがなければ `null`。
    public static V? GetOrNull<K, V>(this Dictionary<K, V> map, K key) where V : struct
    {
        var at = Dictionary<K, V>.Find(map, key);
        return at < 0 ? null : Dictionary<K, V>.At(map, at);
    }
}

static class FindThing
{
    public static T? FirstOrNull<T>(this List<T> list, Func<T, bool> test) where T : class =>
        list.IndexOrNull(test) is { } at ? list[at] : null;

    public static T? MinByOrNull<T, K>(this List<T> list, Func<T, K> key) where T : class
    {
        var at = Merge.First(list, key, 1);
        return at < 0 ? null : list[at];
    }

    public static T? MaxByOrNull<T, K>(this List<T> list, Func<T, K> key) where T : class
    {
        var at = Merge.First(list, key, -1);
        return at < 0 ? null : list[at];
    }

    public static V? GetOrNull<K, V>(this Dictionary<K, V> map, K key) where V : class
    {
        var at = Dictionary<K, V>.Find(map, key);
        return at < 0 ? null : Dictionary<K, V>.At(map, at);
    }
}
