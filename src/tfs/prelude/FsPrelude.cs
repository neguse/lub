// What a program converted from TinyF# asks of C#: the list, the option and the map of F#, and the functions of their modules.
// A value of these types is never changed after it is made. The empty list, None and the empty map are null.
using System.Collections.Generic;

public sealed class FsList<T>
{
    public readonly T Head;
    public readonly FsList<T> Tail;
    public FsList(T head, FsList<T> tail) { Head = head; Tail = tail; }
}

public sealed class FsOption<T>
{
    public readonly T Value;
    public FsOption(T value) { Value = value; }
}

public static class FsCore
{
    // No arm of a match took the value. TinyC# has no exceptions, so this stops the program the way a wrong index does
    public static T fail<T>(string what)
    {
        System.Console.WriteLine("tfs: no case of the " + what + " takes the value");
        T[] none = new T[0];
        return none[1];
    }
    public static A fst<A, B>((A, B) p) { return p.Item1; }
    public static B snd<A, B>((A, B) p) { return p.Item2; }
}

public static class FsListModule
{
    public static FsList<T> rev<T>(FsList<T> xs)
    {
        FsList<T> r = null;
        while (xs != null) { r = new FsList<T>(xs.Head, r); xs = xs.Tail; }
        return r;
    }
    public static FsList<B> map<A, B>(System.Func<A, B> f, FsList<A> xs)
    {
        FsList<B> r = null;
        while (xs != null) { r = new FsList<B>(f(xs.Head), r); xs = xs.Tail; }
        return rev<B>(r);
    }
    public static void iter<A>(System.Action<A> f, FsList<A> xs)
    {
        while (xs != null) { f(xs.Head); xs = xs.Tail; }
    }
    public static S fold<S, A>(System.Func<S, System.Func<A, S>> f, S s, FsList<A> xs)
    {
        while (xs != null) { s = f(s)(xs.Head); xs = xs.Tail; }
        return s;
    }
    public static FsList<A> filter<A>(System.Func<A, bool> f, FsList<A> xs)
    {
        FsList<A> r = null;
        while (xs != null) { if (f(xs.Head)) r = new FsList<A>(xs.Head, r); xs = xs.Tail; }
        return rev<A>(r);
    }
    public static bool exists<A>(System.Func<A, bool> f, FsList<A> xs)
    {
        while (xs != null) { if (f(xs.Head)) return true; xs = xs.Tail; }
        return false;
    }
    public static bool forall<A>(System.Func<A, bool> f, FsList<A> xs)
    {
        while (xs != null) { if (!f(xs.Head)) return false; xs = xs.Tail; }
        return true;
    }
    public static int length<A>(FsList<A> xs)
    {
        int n = 0;
        while (xs != null) { n++; xs = xs.Tail; }
        return n;
    }
    public static bool isEmpty<A>(FsList<A> xs) { return xs == null; }
    public static A head<A>(FsList<A> xs) { return xs == null ? FsCore.fail<A>("List.head") : xs.Head; }
    public static FsList<A> tail<A>(FsList<A> xs) { return xs == null ? FsCore.fail<FsList<A>>("List.tail") : xs.Tail; }
    public static FsList<A> append<A>(FsList<A> xs, FsList<A> ys)
    {
        if (ys == null) return xs;
        FsList<A> r = rev<A>(xs);
        while (r != null) { ys = new FsList<A>(r.Head, ys); r = r.Tail; }
        return ys;
    }
    public static FsList<B> collect<A, B>(System.Func<A, FsList<B>> f, FsList<A> xs)
    {
        FsList<B> r = null;
        while (xs != null)
        {
            FsList<B> part = f(xs.Head);
            while (part != null) { r = new FsList<B>(part.Head, r); part = part.Tail; }
            xs = xs.Tail;
        }
        return rev<B>(r);
    }
    public static A item<A>(int i, FsList<A> xs)
    {
        while (xs != null && i > 0) { i--; xs = xs.Tail; }
        return xs == null ? FsCore.fail<A>("List.item") : xs.Head;
    }
    public static FsList<A> ofSeq<A>(List<A> xs)
    {
        FsList<A> r = null;
        for (int i = xs.Count - 1; i >= 0; i--) r = new FsList<A>(xs[i], r);
        return r;
    }
    public static FsOption<A> tryFind<A>(System.Func<A, bool> f, FsList<A> xs)
    {
        while (xs != null) { if (f(xs.Head)) return new FsOption<A>(xs.Head); xs = xs.Tail; }
        return null;
    }
}

public static class FsStringModule
{
    public static string concat(string sep, FsList<string> xs)
    {
        var parts = new List<string>();
        while (xs != null) { parts.Add(xs.Head); xs = xs.Tail; }
        return string.Join(sep, parts);
    }
}

// A balanced tree of keys in order (AVL). Adding gives a new tree that shares all but the path to the key
public sealed class FsStrMap<V>
{
    public readonly string Key;
    public readonly V Value;
    public readonly FsStrMap<V> Left;
    public readonly FsStrMap<V> Right;
    public readonly int Height;
    public FsStrMap(FsStrMap<V> left, string key, V value, FsStrMap<V> right)
    {
        Left = left; Key = key; Value = value; Right = right;
        int hl = left == null ? 0 : left.Height;
        int hr = right == null ? 0 : right.Height;
        Height = (hl > hr ? hl : hr) + 1;
    }
}

public static class FsStrMapModule
{
    static int height<V>(FsStrMap<V> m) { return m == null ? 0 : m.Height; }
    static FsStrMap<V> balance<V>(FsStrMap<V> l, string k, V v, FsStrMap<V> r)
    {
        int hl = height<V>(l);
        int hr = height<V>(r);
        if (hl > hr + 1)
        {
            if (height<V>(l.Left) >= height<V>(l.Right)) return new FsStrMap<V>(l.Left, l.Key, l.Value, new FsStrMap<V>(l.Right, k, v, r));
            FsStrMap<V> lr = l.Right;
            return new FsStrMap<V>(new FsStrMap<V>(l.Left, l.Key, l.Value, lr.Left), lr.Key, lr.Value, new FsStrMap<V>(lr.Right, k, v, r));
        }
        if (hr > hl + 1)
        {
            if (height<V>(r.Right) >= height<V>(r.Left)) return new FsStrMap<V>(new FsStrMap<V>(l, k, v, r.Left), r.Key, r.Value, r.Right);
            FsStrMap<V> rl = r.Left;
            return new FsStrMap<V>(new FsStrMap<V>(l, k, v, rl.Left), rl.Key, rl.Value, new FsStrMap<V>(rl.Right, r.Key, r.Value, r.Right));
        }
        return new FsStrMap<V>(l, k, v, r);
    }
    public static FsStrMap<V> add<V>(string k, V v, FsStrMap<V> m)
    {
        if (m == null) return new FsStrMap<V>(null, k, v, null);
        if (k == m.Key) return new FsStrMap<V>(m.Left, k, v, m.Right);
        if (string.CompareOrdinal(k, m.Key) < 0) return balance<V>(add<V>(k, v, m.Left), m.Key, m.Value, m.Right);
        return balance<V>(m.Left, m.Key, m.Value, add<V>(k, v, m.Right));
    }
    public static FsOption<V> tryFind<V>(string k, FsStrMap<V> m)
    {
        while (m != null)
        {
            if (k == m.Key) return new FsOption<V>(m.Value);
            m = string.CompareOrdinal(k, m.Key) < 0 ? m.Left : m.Right;
        }
        return null;
    }
    public static bool containsKey<V>(string k, FsStrMap<V> m)
    {
        while (m != null)
        {
            if (k == m.Key) return true;
            m = string.CompareOrdinal(k, m.Key) < 0 ? m.Left : m.Right;
        }
        return false;
    }
}

public sealed class FsIntMap<V>
{
    public readonly int Key;
    public readonly V Value;
    public readonly FsIntMap<V> Left;
    public readonly FsIntMap<V> Right;
    public readonly int Height;
    public FsIntMap(FsIntMap<V> left, int key, V value, FsIntMap<V> right)
    {
        Left = left; Key = key; Value = value; Right = right;
        int hl = left == null ? 0 : left.Height;
        int hr = right == null ? 0 : right.Height;
        Height = (hl > hr ? hl : hr) + 1;
    }
}

public static class FsIntMapModule
{
    static int height<V>(FsIntMap<V> m) { return m == null ? 0 : m.Height; }
    static FsIntMap<V> balance<V>(FsIntMap<V> l, int k, V v, FsIntMap<V> r)
    {
        int hl = height<V>(l);
        int hr = height<V>(r);
        if (hl > hr + 1)
        {
            if (height<V>(l.Left) >= height<V>(l.Right)) return new FsIntMap<V>(l.Left, l.Key, l.Value, new FsIntMap<V>(l.Right, k, v, r));
            FsIntMap<V> lr = l.Right;
            return new FsIntMap<V>(new FsIntMap<V>(l.Left, l.Key, l.Value, lr.Left), lr.Key, lr.Value, new FsIntMap<V>(lr.Right, k, v, r));
        }
        if (hr > hl + 1)
        {
            if (height<V>(r.Right) >= height<V>(r.Left)) return new FsIntMap<V>(new FsIntMap<V>(l, k, v, r.Left), r.Key, r.Value, r.Right);
            FsIntMap<V> rl = r.Left;
            return new FsIntMap<V>(new FsIntMap<V>(l, k, v, rl.Left), rl.Key, rl.Value, new FsIntMap<V>(rl.Right, r.Key, r.Value, r.Right));
        }
        return new FsIntMap<V>(l, k, v, r);
    }
    public static FsIntMap<V> add<V>(int k, V v, FsIntMap<V> m)
    {
        if (m == null) return new FsIntMap<V>(null, k, v, null);
        if (k == m.Key) return new FsIntMap<V>(m.Left, k, v, m.Right);
        if (k < m.Key) return balance<V>(add<V>(k, v, m.Left), m.Key, m.Value, m.Right);
        return balance<V>(m.Left, m.Key, m.Value, add<V>(k, v, m.Right));
    }
    public static FsOption<V> tryFind<V>(int k, FsIntMap<V> m)
    {
        while (m != null)
        {
            if (k == m.Key) return new FsOption<V>(m.Value);
            m = k < m.Key ? m.Left : m.Right;
        }
        return null;
    }
    public static bool containsKey<V>(int k, FsIntMap<V> m)
    {
        while (m != null)
        {
            if (k == m.Key) return true;
            m = k < m.Key ? m.Left : m.Right;
        }
        return false;
    }
}
