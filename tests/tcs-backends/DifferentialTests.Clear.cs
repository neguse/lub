namespace TinyCs.Backends.Tests;

// List.Clear and Dictionary.Clear are calls of the runtime's clear wherever they are written (a statement, an expression body, a lambda).
// The expected value is the stdout of the same program run on CoreCLR
public class ClearDifferentialTests
{
    [CFact]
    public void Clear_InEveryPosition()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class Bag
            {
                public List<int> Items = new List<int> { 1, 2 };
                public Dictionary<string, int> Map = new Dictionary<string, int> { ["a"] = 1 };
                public void ResetItems() => Items.Clear();
                public void ResetMap() => Map.Clear();
            }
            public static class P
            {
                static int calls;
                static Bag Next(Bag b) { calls++; return b; }
                public static void Main()
                {
                    var b = new Bag();
                    b.ResetItems();
                    b.ResetMap();
                    Console.WriteLine(b.Items.Count + " " + b.Map.Count);
                    b.Items.Add(3);
                    b.Map["k"] = 2;
                    Action clearItems = () => b.Items.Clear();
                    Action clearMap = () => b.Map.Clear();
                    clearItems();
                    clearMap();
                    Console.WriteLine(b.Items.Count + " " + b.Map.Count);
                    b.Items.Add(4);
                    b.Map["m"] = 5;
                    Next(b).Items.Clear();
                    Next(b).Map.Clear();
                    Console.WriteLine(b.Items.Count + " " + b.Map.Count + " " + calls);
                    b.Items.Add(6);
                    Console.WriteLine(b.Items[0] + " " + b.Items.Count);
                }
            }
            """, "P");
        Assert.Equal("0 0\n0 0\n0 0 2\n6 1", output);
    }

    [CTheory]
    [InlineData("List<int> c = null; c.Clear();")]
    [InlineData("Dictionary<string, int> c = null; c.Clear();")]
    public void Clear_OfNullFaults(string statements)
    {
        Backends.AssertFaultParity("""
            using System;
            using System.Collections.Generic;
            public static class P
            {
                public static void Main()
                {
                    STATEMENTS
                }
            }
            """.Replace("STATEMENTS", statements), "P");
    }

    // The IL is one call: no loop over the keys for the backends to recognize
    [Fact]
    public void Clear_IsACallInIl()
    {
        var session = new Tcs.Session("") { ExportOnly = true };
        session.SetSource("p.cs", """
            using System.Collections.Generic;
            public static class P
            {
                public static void F(List<int> list, Dictionary<string, int> map)
                {
                    list.Clear();
                    map.Clear();
                }
            }
            """);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        var il = Tcs.TcsToVm.IlText(result.Export!);
        Assert.Contains("IlCallStat(IlCall(\"List.Clear\", [IlVar(\"list\")]))", il);
        Assert.Contains("IlCallStat(IlCall(\"Dict.Clear\", [IlVar(\"map\")]))", il);
    }
}
