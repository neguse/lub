namespace TinySystem;

using TinyInside;

// Work on a whole list. Each function runs at once. One that gives a result leaves its list alone; one that changes its list gives nothing.
static partial class Lists
{
    /// 同じものを `count` 個並べたもの。
    /// オブジェクトなら、どれも同じ 1 つを指す。
    /// 負の `count` は bug である。
    [Initial]
    public static List<T> Repeat<T>(T item, int count)
    {
        if (count < 0) throw new Exception($"a list of {count} items");
        return Filled(item, count);
    }

    // No items when count is not above 0.
    internal static partial List<T> Filled<T>(T item, int count);

    /// `test` に合うものだけを並べたもの。
    public static List<T> Where<T>(this List<T> list, Func<T, bool> test)
    {
        List<T> found = [];
        foreach (var item in list)
            if (test(item)) found.Add(item);
        return found;
    }

    /// 1 つずつ `make` で作り変えたもの。
    public static List<R> Select<T, R>(this List<T> list, Func<T, R> make)
    {
        List<R> made = [];
        foreach (var item in list) made.Add(make(item));
        return made;
    }

    /// `test` に合うものがあるか。
    public static bool Any<T>(this List<T> list, Func<T, bool> test)
    {
        foreach (var item in list)
            if (test(item)) return true;
        return false;
    }

    /// 全部が `test` に合うか。
    /// 空の並びなら `true`。
    public static bool All<T>(this List<T> list, Func<T, bool> test)
    {
        foreach (var item in list)
            if (!test(item)) return false;
        return true;
    }

    /// `test` に合うものの数。
    public static int Count<T>(this List<T> list, Func<T, bool> test)
    {
        var count = 0;
        foreach (var item in list)
            if (test(item)) count++;
        return count;
    }

    /// `test` に合う最初の要素の番号。
    /// なければ `null`。
    public static int? IndexOrNull<T>(this List<T> list, Func<T, bool> test)
    {
        var at = 0;
        foreach (var item in list)
        {
            if (test(item)) return at;
            at++;
        }
        return null;
    }

    /// `wanted` と等しいものがあるか。
    public static bool Contains<T>(this List<T> list, T wanted)
    {
        foreach (var item in list)
            if (Keys.Same(item, wanted)) return true;
        return false;
    }

    /// `wanted` と等しい最初の要素を取り除く。
    /// なければ何もしない。
    public static void Remove<T>(this List<T> list, T wanted)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (!Keys.Same(list[i], wanted)) continue;
            list.RemoveAt(i);
            return;
        }
    }

    /// 先頭から `count` 個。
    /// 足りなければ、あるだけ。
    /// `count` が負なら空になる。
    public static List<T> Take<T>(this List<T> list, int count)
    {
        List<T> first = [];
        for (var i = 0; i < list.Count && i < count; i++) first.Add(list[i]);
        return first;
    }

    /// 先頭の `count` 個を除いた残り。
    /// `count` が負なら全部になる。
    public static List<T> Skip<T>(this List<T> list, int count)
    {
        List<T> rest = [];
        for (var i = Math.Max(count, 0); i < list.Count; i++) rest.Add(list[i]);
        return rest;
    }

    /// `key` の小さい順に並べたもの。
    /// `key` が等しいものは、元の順のまま並ぶ。
    public static List<T> OrderBy<T, K>(this List<T> list, Func<T, K> key) => Merge.Sort(list, key, 1);
    /// `key` の大きい順に並べたもの。
    /// `key` が等しいものは、元の順のまま並ぶ。
    public static List<T> OrderByDescending<T, K>(this List<T> list, Func<T, K> key) => Merge.Sort(list, key, -1);

    /// `number` の合計。
    /// 空の並びなら 0。
    /// 0 から始めて先頭から足し、途中で 1 度でも `int` か `long` に入らなくなれば bug である。
    /// `float` は `double` で足し、最後に 1 度だけ丸める。
    public static int Sum<T>(this List<T> list, Func<T, int> number)
    {
        var sum = 0L;
        foreach (var item in list)
        {
            sum += number(item);
            if (sum > int.MaxValue || sum < int.MinValue) throw new Exception("the sum does not fit into an int");
        }
        return (int)sum;
    }

    public static long Sum<T>(this List<T> list, Func<T, long> number)
    {
        var sum = 0L;
        foreach (var item in list)
        {
            var one = number(item);
            if (one > 0 ? sum > long.MaxValue - one : sum < long.MinValue - one) throw new Exception("the sum does not fit into a long");
            sum += one;
        }
        return sum;
    }

    // As in C#, the sum is kept in a double and rounded once.
    public static float Sum<T>(this List<T> list, Func<T, float> number)
    {
        var sum = 0.0;
        foreach (var item in list) sum += number(item);
        return (float)sum;
    }

    public static double Sum<T>(this List<T> list, Func<T, double> number)
    {
        var sum = 0.0;
        foreach (var item in list) sum += number(item);
        return sum;
    }
}
