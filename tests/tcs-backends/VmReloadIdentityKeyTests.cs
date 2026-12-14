namespace TinyCs.Backends.Tests;

// A Dictionary and a HashSet keyed by identity hash their keys by address: after a reload recreates the key objects in a new layout,
// every key is still found
public class VmReloadIdentityKeyTests
{
    [Fact]
    public void IdentityKeys_AreFoundAfterAReloadRecreatesTheirObjects()
    {
        if (!Backends.VmEnabled) return;
        const string v1 = """
            using System;
            using System.Collections.Generic;
            public class Node { public int A; }
            public static class Game
            {
                static List<Node> nodes = new List<Node>();
                static Dictionary<Node, int> index = new Dictionary<Node, int>();
                static HashSet<Node> seen = new HashSet<Node>();
                public static void Setup()
                {
                    for (int i = 0; i < 20; i++) { var n = new Node(); n.A = i; nodes.Add(n); index[n] = i; seen.Add(n); }
                }
                public static void Frame() { }
                public static void Report() { }
            }
            """;
        const string v2 = """
            using System;
            using System.Collections.Generic;
            public class Node { public string S = "x"; public float B; public int A; }
            public static class Game
            {
                static List<Node> nodes = new List<Node>();
                static Dictionary<Node, int> index = new Dictionary<Node, int>();
                static HashSet<Node> seen = new HashSet<Node>();
                public static void Setup() { }
                public static void Frame() { }
                public static void Report()
                {
                    int found = 0, inSet = 0;
                    foreach (var n in nodes) { if (index.ContainsKey(n)) found++; if (seen.Contains(n)) inSet++; }
                    Console.WriteLine($"found {found} inSet {inSet}");
                }
            }
            """;
        var (code, stdout, stderr) = Backends.RunVmReload([v1], [v2], "Game");
        Assert.True(code == 0, stderr);
        Assert.Equal("found 20 inSet 20", stdout.Trim());
    }
}
