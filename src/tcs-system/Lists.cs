namespace TinySystem;

// Work on a whole list. Each function runs at once. One that gives a result leaves its list alone; one that changes its list gives nothing.
static class Lists
{
    public static List<T> Repeat<T>(T item, int count)
    {
        List<T> all = [];
        for (var i = 0; i < count; i++) all.Add(item);
        return all;
    }

    public static List<T> Where<T>(this List<T> list, Func<T, bool> test)
    {
        List<T> found = [];
        foreach (var item in list)
            if (test(item)) found.Add(item);
        return found;
    }

    public static List<R> Select<T, R>(this List<T> list, Func<T, R> make)
    {
        List<R> made = [];
        foreach (var item in list) made.Add(make(item));
        return made;
    }

    public static bool Any<T>(this List<T> list, Func<T, bool> test) => list.IndexOrNull(test) != null;

    public static bool All<T>(this List<T> list, Func<T, bool> test)
    {
        foreach (var item in list)
            if (!test(item)) return false;
        return true;
    }

    public static int Count<T>(this List<T> list, Func<T, bool> test)
    {
        var count = 0;
        foreach (var item in list)
            if (test(item)) count++;
        return count;
    }

    public static int? IndexOrNull<T>(this List<T> list, Func<T, bool> test)
    {
        for (var i = 0; i < list.Count; i++)
            if (test(list[i])) return i;
        return null;
    }

    public static bool Contains<T>(this List<T> list, T wanted)
    {
        foreach (var item in list)
            if (Keys.Same(item, wanted)) return true;
        return false;
    }

    public static List<T> Take<T>(this List<T> list, int count)
    {
        List<T> first = [];
        for (var i = 0; i < list.Count && i < count; i++) first.Add(list[i]);
        return first;
    }

    public static List<T> Skip<T>(this List<T> list, int count)
    {
        List<T> rest = [];
        for (var i = Math.Max(count, 0); i < list.Count; i++) rest.Add(list[i]);
        return rest;
    }

    // Both orders keep items with equal keys as they stood.
    public static List<T> OrderBy<T, K>(this List<T> list, Func<T, K> key) => Merge.Sort(list, list.Select(key), 1);
    public static List<T> OrderByDescending<T, K>(this List<T> list, Func<T, K> key) => Merge.Sort(list, list.Select(key), -1);

    public static int Sum<T>(this List<T> list, Func<T, int> number)
    {
        var sum = 0;
        foreach (var item in list) sum += number(item);
        return sum;
    }

    public static long Sum<T>(this List<T> list, Func<T, long> number)
    {
        var sum = 0L;
        foreach (var item in list) sum += number(item);
        return sum;
    }

    public static float Sum<T>(this List<T> list, Func<T, float> number)
    {
        var sum = 0f;
        foreach (var item in list) sum += number(item);
        return sum;
    }

    public static double Sum<T>(this List<T> list, Func<T, double> number)
    {
        var sum = 0.0;
        foreach (var item in list) sum += number(item);
        return sum;
    }
}
