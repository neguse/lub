namespace TinyCs.Backends.Tests;

// An element of a collection initializer written in braces ({ x }) is the argument list of one Add call, so { { x } } adds the same element as { x }.
// The expected values are the stdout of running the same program on CoreCLR
public class ElementInitializerDifferentialTests
{
    [CFact]
    public void BracedElement_AddsTheElement()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class Holder { public List<int> Items = new List<int>(); }
            public static class P
            {
                static int n;
                static int Next() { n++; return n * 10; }
                public static void Main()
                {
                    var one = new List<int> { { 1 } };
                    Console.WriteLine(one.Count + "," + one[0]);
                    var mixed = new List<int> { { 1 }, 2, { 3 }, };
                    Console.WriteLine(mixed.Count + "," + mixed[0] + mixed[1] + mixed[2]);
                    var strings = new List<string> { { "a" }, { "b" + "c" } };
                    Console.WriteLine(strings[0] + strings[1]);
                    var floats = new List<float> { { 1 } };
                    Console.WriteLine(floats[0] / 2);
                    var set = new HashSet<int> { { 1 }, { 1 }, { 2 } };
                    Console.WriteLine(set.Count + "," + set.Contains(2));
                    List<int> target = new() { { 4 } };
                    Console.WriteLine(target[0]);
                    var h = new Holder { Items = { { 5 }, 6 } };
                    Console.WriteLine(h.Items.Count + "," + h.Items[0] + h.Items[1]);
                    var order = new List<int> { { Next() }, Next(), { Next() } };
                    Console.WriteLine(order[0] + "," + order[1] + "," + order[2]);
                    var dict = new Dictionary<int, int> { { 1, 2 } };
                    Console.WriteLine(dict[1]);
                }
            }
            """, "P");
        Assert.Equal("1,1\n3,123\nabc\n0.5\n2,True\n4\n2,56\n10,20,30\n2", output);
    }
}
