// Types and methods with type parameters: each set of types gives code of its own, and the questions about a T find their answer.
namespace BindGeneric;

interface IShown { string Show(); }
class Named : IShown { public required string Name; public string Show() => $"<{Name}>"; }
record struct Two<A, B>(A First, B Second)
{
    public Two<B, A> Turn() => new Two<B, A>(Second, First);
    public static Two<A, B> Of(A first, B second) => new Two<A, B>(first, second);
}
union Tree<T>(T, List<Tree<T>>)
{
    public int Count() => this switch { T => 1, List<Tree<T>> all => all.Sum(one => one.Count()) };
    public List<T> Leaves() => this switch { T leaf => [leaf], List<Tree<T>> all => Joined(all) };
    static List<T> Joined(List<Tree<T>> all)
    {
        List<T> leaves = [];
        foreach (var one in all) leaves = [.. leaves, .. one.Leaves()];
        return leaves;
    }
}
class Stack<T>
{
    List<T> items = [];
    int most = 0;
    public void Push(T one)
    {
        items.Add(one);
        most = Math.Max(most, items.Count);
    }
    public T Pop()
    {
        var top = items[items.Count - 1];
        items.RemoveAt(items.Count - 1);
        return top;
    }
    public int Most() => most;
    public List<R> Turned<R>(Func<T, R> turn) => items.Select(one => turn(one));
}
class Cache<K, V>
{
    Dictionary<K, V> known = [];
    public V Get(K key, Func<K, V> make)
    {
        if (!known.ContainsKey(key)) known[key] = make(key);
        return known[key];
    }
    public int Count() => known.Count;
}
enum Kind { Bat, Slime }

interface IHolds<T> { T Get(); }
class Numbered : IHolds<int>, IShown { public int Get() => 41; public string Show() => "numbered"; }
// They win over those of the library: a ? behind an object makes no other type.
static class Own
{
    public static int Count<T>(this List<T>? all, Func<T, bool> test) => 77;
    public static List<int> Take<T>(this List<List<T>?> all, int count) => [7, 7, 7];
}

static class Program
{
    static int Same<T>(List<T> all, T one)
    {
        var count = 0;
        foreach (var item in all)
        {
            List<T> alone = [item];
            if (alone.Contains(one)) count++;
        }
        return count;
    }
    static T Pick<T>(bool isFirst, T first, T second) => isFirst ? first : second;
    static List<T> Repeat<T>(T one, int times) => times == 0 ? [] : [.. Repeat(one, times - 1), one];
    static R Fold<T, R>(List<T> all, R start, Func<R, T, R> step)
    {
        var value = start;
        foreach (var one in all) value = step(value, one);
        return value;
    }
    static T Of<T>(IHolds<T> holds) => holds.Get();
    static T Beside<T>(T one, List<T>? others) => others is { } all ? all[0] : one;
    static T Later<T>(T one, Func<T> other) => other();
    static T After<T>(T one, Func<int, T> other) => other(1);
    static R Through<A, R>(A one, Func<A, R> first, Func<R, R> second) => second(first(one));
    static int Even(int n) => n == 0 ? 1 : Odd(n - 1);
    static int Odd(int n) => n == 0 ? 0 : Even(n - 1);

    static void Main()
    {
        var two = Two<int, string>.Of(3, "a");
        Console.WriteLine($"{two} {two.Turn()} {two.Turn().Turn() == two} {new Two<float, Two<int, bool>>(1.5f, new Two<int, bool>(1, true))}");
        Tree<string> leaf = "x";
        List<Tree<string>> inner = [leaf, "z"];
        List<Tree<string>> branches = [leaf, "y", inner];
        Tree<string> tree = branches;
        Console.WriteLine($"{tree.Count()} {tree.Leaves().Join("")}");
        var stack = new Stack<Two<int, string>> { };
        stack.Push(two);
        stack.Push(two with { First = 4 });
        Console.WriteLine($"{stack.Pop()} {stack.Most()} {stack.Turned(one => one.First).Count} {stack.Turned(one => one.Second)[0]}");
        var cache = new Cache<Two<Kind, int>, string> { };
        var made = 0;
        for (var i = 0; i < 6; i++) _ = cache.Get(new Two<Kind, int>(i % 2 == 0 ? Kind.Bat : Kind.Slime, i % 3), key => $"{key}");
        Console.WriteLine($"{cache.Count()} {cache.Get(new Two<Kind, int>(Kind.Bat, 0), key => "new")} {made}");
        Console.WriteLine($"{Same([1, 2, 1], 1)} {Same(["a", "b"], "c")} {Same([0.0, -0.0, double.NaN], 0.0)} {Same([double.NaN], double.NaN)} {Same([Kind.Bat], Kind.Bat)} {Same([two, two], two)}");
        Console.WriteLine($"{Same<int?>([null, 1, null], null)} {Same<Kind?>([null, Kind.Bat], Kind.Bat)}");
        IShown shown = Pick<IShown>(true, new Named { Name = "n" }, new Named { Name = "m" });
        Console.WriteLine($"{shown.Show()} {Pick(false, 1, 2.5)} {Repeat("a", 3).Join("")} {Fold([1, 2, 3], "", (text, n) => $"{text}{n}")} {Fold([1, 2, 3], 0L, (sum, n) => sum + n)}");
        // What a lambda gives counts before its T is fixed, so these are of the type int.
        var small = (byte)1;
        Console.WriteLine($"{Beside(small, [300, 2])} {Beside(small, null)} {Of(new Numbered { })} {Of(new Numbered { }) + 1}");
        List<int> some = [1, 2, 3];
        List<List<int>?> pile = [some, [4]];
        Console.WriteLine($"{some.Count(x => x > 1)} {pile.Take(1).Count} {pile.Skip(1).Count}");
        Console.WriteLine($"{Later(small, () => 300)} {After(small, n => n + 300)} {Later(0.5f, () => 0.1)} {Through(small, n => n, n => n)}");
        Console.WriteLine($"{Even(10)} {Odd(10)} {Math.Max(1, 2L)} {Math.Max(1f, 2)} {Math.Min((byte)3, (byte)4)}");
    }
}
