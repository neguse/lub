namespace TinyCs.Backends.Tests;

// A collection that is changed inside its own foreach stops at the next step of the loop, as in .NET (InvalidOperationException),
// and a change that .NET does not count goes on. The same program runs on .NET, C and the tcs VM
public class EnumerationChangeDifferentialTests
{
    private static string Program(string setup, string loop, string body) => $$"""
        using System;
        using System.Collections.Generic;
        public static class P
        {
            public static void Main()
            {
                {{setup}}
                Console.WriteLine("before");
                {{loop}}
                {
                    Console.WriteLine(x);
                    {{body}}
                }
                Console.WriteLine("after");
            }
        }
        """;

    private const string ListSetup = "var c = new List<int> { 1, 2, 3 };";
    private const string QueueSetup = "var c = new Queue<int>(); c.Enqueue(1); c.Enqueue(2); c.Enqueue(3);";
    private const string Loop = "foreach (var x in c)";

    [CTheory]
    [InlineData("c.Add(9);")]
    [InlineData("c[0] = 5;")]
    [InlineData("c[0] = c[0];")]
    [InlineData("c[1] += 2;")]
    [InlineData("c[2]++;")]
    [InlineData("c.Clear();")]
    [InlineData("c.RemoveAt(0);")]
    [InlineData("c.Remove(2);")]
    [InlineData("c.Insert(0, 7);")]
    [InlineData("c.Sort();")]
    [InlineData("c.Sort((a, b) => a - b);")]
    [InlineData("c.RemoveAll(v => v == 3);")]
    [InlineData("if (x == 3) c.Add(4);")]
    [InlineData("c.Clear(); c.Clear();")]
    [InlineData("c.RemoveAt(0); c.Add(9);")]
    [InlineData("c.Add(9); c.RemoveAt(c.Count - 1);")]
    [InlineData("c.Insert(1, 7); c.Remove(7);")]
    public void List_ChangedInsideForeach_Faults(string body)
    {
        Backends.AssertFaultParity(Program(ListSetup, Loop, body), "P");
    }

    [CTheory]
    [InlineData("c.Enqueue(9);")]
    [InlineData("c.Dequeue();")]
    [InlineData("c.Clear();")]
    [InlineData("if (x == 3) c.Enqueue(4);")]
    [InlineData("c.Dequeue(); c.Enqueue(9);")]
    [InlineData("c.Enqueue(9); c.Dequeue();")]
    public void Queue_ChangedInsideForeach_Faults(string body)
    {
        Backends.AssertFaultParity(Program(QueueSetup, Loop, body), "P");
    }

    // What .NET does not count as a change, and a change followed by leaving the loop
    [CTheory]
    [InlineData(ListSetup, "c.Remove(99);")]
    [InlineData(ListSetup, "c.RemoveAll(v => v > 50);")]
    [InlineData(ListSetup, "Console.WriteLine(c.Count + c[0] + c.IndexOf(2)); Console.WriteLine(c.Contains(3));")]
    [InlineData(ListSetup, "c.Add(9); break;")]
    [InlineData(ListSetup, "var other = new List<int>(); other.Add(x); other.Clear();")]
    [InlineData(QueueSetup, "Console.WriteLine(c.Peek() + c.Count); Console.WriteLine(c.Contains(2));")]
    [InlineData(QueueSetup, "c.Enqueue(9); break;")]
    [InlineData(QueueSetup, "var other = new Queue<int>(); other.Enqueue(x); other.Clear();")]
    public void UnchangedOrLeftLoop_GoesOn(string setup, string body)
    {
        Backends.AssertParity(Program(setup, Loop, body), "P");
    }

    // Dictionary.Add of a key that is already there stops (.NET throws ArgumentException), also in an initializer. Storing to the key goes on
    [CTheory]
    [InlineData("var d = new Dictionary<int, int> { { 1, 1 } }; Console.WriteLine(\"before\"); d.Add(1, 2);")]
    [InlineData("var d = new Dictionary<string, int>(); d.Add(\"a\", 1); Console.WriteLine(\"before\"); d.Add(\"a\", 2);")]
    [InlineData("Console.WriteLine(\"before\"); var d = new Dictionary<int, int> { { 1, 1 }, { 1, 2 } };")]
    [InlineData("var d = new Dictionary<int, string>(); d.Add(7, null); d.Remove(7); d.Add(7, \"x\"); Console.WriteLine(\"before\"); d.Add(7, \"y\");")]
    public void DictionaryAdd_OfAKeyAlreadyThere_Faults(string body)
    {
        Assert.Equal("before", Backends.AssertFaultParity($$"""
            using System;
            using System.Collections.Generic;
            public static class P
            {
                public static void Main()
                {
                    {{body}}
                    Console.WriteLine("after");
                }
            }
            """, "P"));
    }

    [CFact]
    public void DictionaryAdd_OfNewKeys_AndStoreToAnExistingKey_GoOn()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public static class P
            {
                public static void Main()
                {
                    var d = new Dictionary<string, int> { { "a", 1 }, { "b", 2 } };
                    d.Add("c", 3);
                    d["a"] = 10;
                    d["d"] = 4;
                    d.Remove("b");
                    d.Add("b", 20);
                    Console.WriteLine(string.Join(",", d.Keys) + "|" + string.Join(",", d.Values) + "|" + d.Count);
                }
            }
            """, "P");
        Assert.Equal("a,c,d,b|10,3,4,20|4", output);
    }
}
