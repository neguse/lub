namespace TinyCs.Backends.Tests;

// bool is a key of a Dictionary and an element of a HashSet, the same as the other value keys. The same program runs on .NET, C and the tcs VM
public class BoolKeyDifferentialTests
{
    [CFact]
    public void BoolIsAKey()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public static class P
            {
                public static void Main()
                {
                    var d = new Dictionary<bool, string> { { true, "yes" } };
                    d[false] = "no";
                    Console.WriteLine(d[true] + d[false] + d.Count + d.ContainsKey(true));
                    foreach (var kv in d) Console.WriteLine(kv.Key + "=" + kv.Value);
                    foreach (var k in d.Keys) Console.WriteLine(k);
                    Console.WriteLine(d.TryGetValue(false, out var got) ? got : "?");
                    Console.WriteLine(d.Remove(true) + " " + d.Count);
                    var h = new HashSet<bool>();
                    h.Add(true);
                    h.Add(true);
                    Console.WriteLine(h.Count + " " + h.Contains(false));
                }
            }
            """, "P");
        Assert.Equal("""
            yesno2True
            True=yes
            False=no
            True
            False
            no
            True 1
            1 False
            """.ReplaceLineEndings("\n"), output);
    }
}
