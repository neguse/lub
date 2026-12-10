namespace TinyCs.Backends.Tests;

// List.Sort without a comparison orders int, float and string. On a List of another element type it faults when it runs, on C and on the tcs VM alike
public class SortElementDifferentialTests
{
    [CTheory]
    [InlineData("var l = new List<bool> { true, false };")]
    [InlineData("var l = new List<V> { new V() };")]
    [InlineData("var l = new List<int?> { 1 };")]
    public void SortOfAnotherElementTypeFaults(string declaration)
    {
        Assert.Equal("before", Backends.AssertBackendFaultParity($$"""
            using System;
            using System.Collections.Generic;
            public struct V { public int X; }
            public static class P
            {
                public static void Main()
                {
                    {{declaration}}
                    Console.WriteLine("before");
                    l.Sort();
                    Console.WriteLine("after");
                }
            }
            """, "P"));
    }
}
