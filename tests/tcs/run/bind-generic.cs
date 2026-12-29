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
interface IMark<T> { int Mark(); }
class Marked : IMark<int>, IMark<string> { public int Mark() => 6; }
// They win over those of the library: a ? behind an object makes no other type.
static class Own
{
    public static int Count<T>(this List<T>? all, Func<T, bool> test) => 77;
    public static List<int> Take<T>(this List<List<T>?> all, int count) => [7, 7, 7];
    public static string Shown(this IShown? shown) => shown is { } one ? one.Show() : "nothing";
    public static T Got<T>(this IHolds<T>? holds, T other) => holds is { } one ? one.Get() : other;
    public static T Beside<T>(this IMark<T> mark, T other) => other;
}

// Values that come back to themselves behind something else.
record struct Held<T>(List<T> All);
record struct One<T>(T Of);
union Either<T>(T, string);
record struct Knot(Held<Knot> Next, int N);
record struct Rope(Held<Held<Rope>>? Next, List<Held<Rope?>> All, int N);
record struct Chain(Held<Link> Next, int N);
record struct Link(List<Chain?> Back);
record struct Wrap<T>(Held<Wrap<T>> Next, Held<T> Others, int N);
record struct Fork(Either<Fork> Next, Either<Held<Fork>> Other, Held<Leaf> Leaves, int N);
union Leaf(Fork, int);
record struct Outer(Wrap<Outer>? Next, One<Held<Outer>> Other, int N);

// 1024 numbers in one value.
record struct Four<T>(T A, T B, T C, T D)
{
    public static Four<T> All(T one) => new Four<T>(one, one, one, one);
}

static class Program
{
    static Four<Four<Four<Four<Four<int>>>>> Turned(Four<Four<Four<Four<Four<int>>>>> large, int times) =>
        times == 0 ? large : Turned(large with { A = large.B, B = large.A with { C = large.C.D } }, times - 1);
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
    // A name with type arguments is no local, whatever is called the same.
    static int Kinds<T>() => 1;
    static int KindsOf<T>(T one) => 2;
    static int BesideFunc(Func<int> Kinds) => Kinds<int>() * 100 + Kinds() * 10 + Made(some => Kinds<string>() + Kinds());
    static int BesideFuncs(Func<int, int> KindsOf) => KindsOf<int>(1) * 10 + KindsOf(1);
    static int BesideNumber(int Kinds) => Kinds<int>() * 10 + Kinds;
    static int BesideItself()
    {
        int Kinds = Kinds<int>();
        return Kinds<int>() * 10 + Kinds;
    }
    static int BesideSection(int n)
    {
        switch (n)
        {
            case 0:
                var Kinds = 9;
                return Kinds;
            default: return Kinds<int>();
        }
    }
    static int Made(Func<int, int> make) => make(0);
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
        var knot = new Knot(new Held<Knot>([new Knot(new Held<Knot>([]), 5)]), 6);
        var rope = new Rope(new Held<Held<Rope>>([new Held<Rope>([])]), [new Held<Rope?>([null])], 7);
        var chain = new Chain(new Held<Link>([new Link([null]), new Link([new Chain(new Held<Link>([]), 8)])]), 9);
        var wrap = new Wrap<int>(new Held<Wrap<int>>([]), new Held<int>([1, 2]), 10);
        var fork = new Fork("none", new Held<Fork>([]), new Held<Leaf>([3, new Fork("deep", "deeper", new Held<Leaf>([]), 11)]), 12);
        var outer = new Outer(null, new One<Held<Outer>>(new Held<Outer>([])), 13);
        Console.WriteLine($"{knot.Next.All[0].N} {knot.N} {(rope.Next is { } next ? next.All.Count : 0)} {rope.All[0].All.Count} {chain.Next.All[1].Back[0] is { } back && back.N == 8} {chain.N}");
        Console.WriteLine($"{wrap.Others.All.Count} {wrap.N} {fork.Next is string} {fork.Leaves.All[1] is Fork deep && deep.N == 11} {outer.Next == null} {outer.Other.Of.All.Count} {outer.N}");
        var large = Four<Four<Four<Four<Four<int>>>>>.All(Four<Four<Four<Four<int>>>>.All(Four<Four<Four<int>>>.All(Four<Four<int>>.All(new Four<int>(1, 2, 3, 4)))));
        List<Four<Four<Four<Four<Four<int>>>>>> larger = [large, Turned(large with { D = large.D with { A = large.D.A with { B = Four<Four<int>>.All(new Four<int>(5, 6, 7, 8)) } } }, 3)];
        Console.WriteLine($"{larger[0] == large} {larger[1] == large} {larger[1].D.A.B.C.D} {larger[1].D.B.B.C.D} {larger[1] with { D = large.D } == large}");
        // What a lambda gives counts before its T is fixed, so these are of the type int.
        var small = (byte)1;
        Console.WriteLine($"{Beside(small, [300, 2])} {Beside(small, null)} {Of(new Numbered { })} {Of(new Numbered { }) + 1}");
        var numbered = new Numbered { };
        IShown? unshown = null;
        IHolds<int>? empty = null;
        Console.WriteLine($"{numbered.Shown()} {unshown.Shown()} {Own.Shown(numbered)} {numbered.Got(5)} {empty.Got(5)}");
        var marked = new Marked { };
        Console.WriteLine($"{marked.Beside<int>(5)} {marked.Beside<string>("a")}");
        List<int> some = [1, 2, 3];
        List<List<int>?> pile = [some, [4]];
        Console.WriteLine($"{some.Count(x => x > 1)} {pile.Take(1).Count} {pile.Skip(1).Count}");
        Console.WriteLine($"{Later(small, () => 300)} {After(small, n => n + 300)} {Later(0.5f, () => 0.1)} {Through(small, n => n, n => n)}");
        Console.WriteLine($"{BesideFunc(() => 5)} {BesideFuncs(x => 7)} {BesideNumber(3)} {BesideItself()} {BesideSection(0)} {BesideSection(1)}");
        Console.WriteLine($"{Even(10)} {Odd(10)} {Math.Max(1, 2L)} {Math.Max(1f, 2)} {Math.Min((byte)3, (byte)4)}");
    }
}
