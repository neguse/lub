namespace TinyCs.Backends.Tests;

// null in an array (an element created by size, written in an initializer, or stored) and as a Dictionary value: the collection holds it,
// and its length, count, enumeration and lookups are those of .NET. The expected values are the stdout of running the same program on CoreCLR
public class CollectionNullDifferentialTests
{
    [CFact]
    public void ArraysAndDictionaries_HoldNull()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class Foo { public int V; }
            public class Bag<T>
            {
                public T[] Make(T x) => new T[] { x, default, x };
                public T[] Sized(int n) => new T[n];
            }
            public static class P
            {
                static string Show(string s) => s == null ? "null" : s;
                public static void Main()
                {
                    var strings = new string[3];
                    strings[1] = "b";
                    var foos = new Foo[2];
                    var maybe = new int?[2];
                    var jagged = new int[2][];
                    var written = new string[] { "a", null, "c" };
                    var nulls = 0;
                    foreach (var s in strings) if (s == null) nulls++;
                    Console.WriteLine(strings.Length + " " + nulls + " " + Show(strings[0]) + Show(strings[1]) + " " + (foos[1] == null) + " " + maybe[0].HasValue + " " + (jagged[1] == null));
                    written[0] = null;
                    Console.WriteLine(written.Length + " " + Show(written[0]) + Show(written[1]) + written[2] + " " + string.Join(",", written));
                    var bag = new Bag<string>();
                    var made = bag.Make("x");
                    var sized = bag.Sized(2);
                    Console.WriteLine(made.Length + Show(made[1]) + " " + sized.Length + Show(sized[0]) + " " + new Bag<int>().Make(4)[1]);
                    var d = new Dictionary<string, string> { { "a", null }, { "b", "x" } };
                    var indexed = new Dictionary<int, Foo> { [1] = null };
                    d["c"] = null;
                    d.Add("e", default);
                    Console.WriteLine(d.Count + " " + d.ContainsKey("a") + " " + (d["a"] == null) + " " + d.TryGetValue("c", out var c) + " " + (c == null));
                    var pairs = "";
                    foreach (var kv in d) pairs += kv.Key + "=" + Show(kv.Value) + ";";
                    foreach (var v in d.Values) pairs += Show(v) + ";";
                    Console.WriteLine(pairs);
                    d["a"] = "y";
                    d.Remove("c");
                    Console.WriteLine(d.Count + " " + d["a"] + " " + d.ContainsKey("c") + " " + indexed.Count + (indexed[1] == null));
                }
            }
            """, "P");
        Assert.Equal("""
            3 2 nullb True False True
            3 nullnullc ,,c
            3null 2null 0
            4 True True True True
            a=null;b=x;c=null;e=null;null;x;null;null;
            3 y False 1True
            """.ReplaceLineEndings("\n"), output);
    }
}
