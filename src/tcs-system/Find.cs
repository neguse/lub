namespace TinySystem;

// C# cannot write "T or nothing" once for every T, so a function that may find nothing is written twice: for values and for things.
// The two have one name and one meaning; which one a call means follows from the type alone.
static class FindValue
{
    public static T? FirstOrNull<T>(this List<T> list, Func<T, bool> test) where T : struct =>
        list.IndexOrNull(test) is { } at ? list[at] : null;

    public static V? GetOrNull<K, V>(this Dictionary<K, V> map, K key) where V : struct =>
        map.Find(key) is { } at ? map.At(at) : null;
}

static class FindThing
{
    public static T? FirstOrNull<T>(this List<T> list, Func<T, bool> test) where T : class =>
        list.IndexOrNull(test) is { } at ? list[at] : null;

    public static V? GetOrNull<K, V>(this Dictionary<K, V> map, K key) where V : class =>
        map.Find(key) is { } at ? map.At(at) : null;
}
