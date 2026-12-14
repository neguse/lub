namespace TinyCs.Backends.Tests;

// GC.Collect() in the body of the entry method collects at that point (il-spec §13). The locals of Main keep what they refer to,
// whatever their kind and wherever the call is. The same program runs on .NET, C (normal + GC stress) and the tcs VM (normal + GC stress)
public class GcCollectDifferentialTests
{
    [CFact]
    public void Collect_KeepsEveryKindOfLocalOfMain()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class Node { public int V; public Node Next; public string Name; }
            public struct Pair { public Node A; public int N; public string S; }
            public static class P
            {
                static Node Chain(int n)
                {
                    Node head = null;
                    for (int i = 0; i < n; i++) head = new Node { V = i, Next = head, Name = "n" + i };
                    return head;
                }
                static int Sum(Node n) { int s = 0; while (n != null) { s += n.V; n = n.Next; } return s; }
                static Dictionary<string, Node> MakeDict(int n)
                {
                    var d = new Dictionary<string, Node>();
                    for (int i = 0; i < n; i++) d["k" + i] = new Node { Name = "d" + i };
                    return d;
                }
                static Queue<string> MakeQueue(int n)
                {
                    var q = new Queue<string>();
                    for (int i = 0; i < n; i++) q.Enqueue("mq" + i);
                    return q;
                }
                static void Garbage() { for (int i = 0; i < 200; i++) { var g = new List<string> { "g" + i }; g.Add("x"); } }
                public static void Main()
                {
                    string text = "s" + 1;
                    Node chain = Chain(50);
                    var list = new List<Node> { chain, new Node { V = 7, Name = "seven" } };
                    var dict = new Dictionary<string, Node> { { "a", chain }, { "b", list[1] } };
                    var byNode = new Dictionary<Node, int> { { chain, 1 }, { list[1], 2 } };
                    var queue = new Queue<string>();
                    queue.Enqueue("q1");
                    queue.Enqueue("q2");
                    var set = new HashSet<string> { "h1", "h2" };
                    var array = new Node[] { list[1], chain };
                    Pair pair = new Pair { A = chain, N = 3, S = "p" + 3 };
                    Pair? maybe = new Pair { A = list[1], N = 4, S = "m" };
                    object boxed = 42;
                    int captured = 5;
                    Node capturedNode = list[1];
                    Func<int> f = () => captured + capturedNode.V;
                    Garbage();
                    GC.Collect();
                    Console.WriteLine(text + " " + Sum(chain) + " " + list[0].Name + " " + list[1].Name + " " + dict["a"].V + " " + dict["b"].Name);
                    Console.WriteLine(byNode[chain] + " " + byNode[list[1]] + " " + queue.Peek() + " " + set.Contains("h2") + " " + array[0].Name + " " + array[1].V);
                    Console.WriteLine(pair.A.Name + " " + pair.N + " " + pair.S + " " + maybe.Value.A.Name + " " + maybe.Value.S + " " + (int)boxed + " " + f());
                    foreach (var n in list)
                    {
                        Garbage();
                        GC.Collect();
                        Console.WriteLine(n.Name + " " + n.V);
                    }
                    foreach (var kv in dict)
                    {
                        Garbage();
                        GC.Collect();
                        Console.WriteLine(kv.Key + "=" + kv.Value.Name);
                    }
                    foreach (var q in queue)
                    {
                        GC.Collect();
                        Console.WriteLine(q);
                    }
                    foreach (var r in text.EnumerateRunes())
                    {
                        GC.Collect();
                        Console.WriteLine(r.Value);
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        var fresh = new Node { V = i, Name = "f" + i, Next = chain };
                        captured += i;
                        Garbage();
                        GC.Collect();
                        Console.WriteLine(fresh.Name + " " + fresh.Next.Name + " " + f());
                    }
                    // What a foreach walks is held only by the loop itself
                    foreach (var n in new List<Node> { new Node { Name = "t1" }, new Node { Name = "t2" }, new Node { Name = "t3" } })
                    {
                        GC.Collect();
                        Garbage();
                        Console.WriteLine(n.Name);
                    }
                    foreach (var kv in MakeDict(3))
                    {
                        GC.Collect();
                        Garbage();
                        Console.WriteLine(kv.Key + ":" + kv.Value.Name);
                    }
                    foreach (var q in MakeQueue(3))
                    {
                        GC.Collect();
                        Garbage();
                        Console.WriteLine(q);
                    }
                    foreach (var r in ("r" + captured + "z").EnumerateRunes())
                    {
                        GC.Collect();
                        Garbage();
                        Console.WriteLine(r.Value);
                    }
                    byNode[new Node { V = 9 }] = 3;
                    GC.Collect();
                    GC.Collect();
                    Console.WriteLine(byNode.Count + " " + byNode[chain] + " " + Sum(chain) + " " + pair.A.Next.Name);
                }
            }
            """, "P");
        Assert.Equal("""
            s1 1225 n49 seven 49 seven
            1 2 q1 True seven 49
            n49 3 p3 seven m 42 12
            n49 49
            seven 7
            a=n49
            b=seven
            q1
            q2
            115
            49
            f0 n49 12
            f1 n49 13
            f2 n49 15
            t1
            t2
            t3
            k0:d0
            k1:d1
            k2:d2
            mq0
            mq1
            mq2
            114
            56
            122
            3 1 1225 n48
            """, output);
    }

    // The collection really frees what Main no longer refers to: with the call in the loop the garbage does not pile up, and without it
    // nothing is collected until Main returns
    [CTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Collect_FreesGarbageInsideMain(bool collect)
    {
        var source = """
            public class Blob { public int[] Data; public Blob(int n) { Data = new int[n]; } }
            public class P
            {
                public static void Main()
                {
                    Blob kept = new Blob(8);
                    int acc = 0;
                    for (int i = 0; i < 400; i++)
                    {
                        var b = new Blob(16384);
                        b.Data[100] = i;
                        acc += b.Data[100];
                        kept.Data[1] = acc;
                        COLLECT
                    }
                    System.Console.WriteLine(kept.Data[1]);
                }
            }
            """.Replace("COLLECT", collect ? "System.GC.Collect();" : "");
        var c = Backends.EmitC([source], null, lib: true);
        // The host is added to the same translation unit to call Main without a frame boundary around it and to read the runtime's counters
        c += """
            int main(void)
            {
                tcs_lib_init();
                size_t before = tcs_gc_frames;
                tcs_m_P_Main__();
                printf("boundaries=%zu nursery=%zu\n", tcs_gc_frames - before, tcs_gc_nursery_bytes);
                return 0;
            }
            """;
        var lines = Backends.CompileAndRunC(c).Split('\n');
        Assert.Equal("79800", lines[0]);
        var stats = lines[1].Split(' ').Select(kv => kv.Split('=')).ToDictionary(kv => kv[0], kv => long.Parse(kv[1]));
        if (collect)
        {
            Assert.Equal(400, stats["boundaries"]);
            Assert.InRange(stats["nursery"], 0, 1L << 20);
        }
        else
        {
            Assert.Equal(0, stats["boundaries"]);
            Assert.InRange(stats["nursery"], 400L * 65536, long.MaxValue);
        }
    }

    // In C, GC.Collect() is only for the body of the entry method: elsewhere a caller would hold references the collection does not know
    [Theory]
    [InlineData("static void Work() { GC.Collect(); } public static void Main() { Work(); }", "GcCollectOutsideMain")]
    [InlineData("public static void Main() { Action a = () => GC.Collect(); a(); }", "GcCollectOutsideMain")]
    [InlineData("public void Main() { GC.Collect(); }", "GcCollectOutsideMain")]
    [InlineData("public static void Main() { GC.Collect(); } static void Again() { Main(); }", "CallToCollectingMain")]
    [InlineData("public static void Main() { GC.Collect(); Action a = Main; }", "CallToCollectingMain")]
    public void Collect_OutsideTheEntryMethod_StopsTheCOutputWithDiagnostic(string members, string rule)
    {
        var program = $$"""
            using System;
            public class P
            {
                {{members}}
            }
            """;
        Assert.Contains($"error TCS1001: unsupported syntax: {rule}", Assert.ThrowsAny<Exception>(() => Backends.EmitC([program], "P")).Message);
    }

    // The VM saves its frames before it collects, so their registers are roots: GC.Collect() in a callee, in a lambda (also one that List.Sort calls)
    // and in a Main that is called again keeps what every frame holds. The VM (normal + GC stress) prints what .NET prints
    [Fact]
    public void Collect_OutsideTheEntryMethod_RunsOnTheVmLikeDotnet()
    {
        if (!Backends.VmEnabled) return;
        const string program = """
            using System;
            using System.Collections.Generic;
            public class P
            {
                static int runs = 0;
                static List<string> Make(int n) { var l = new List<string>(); for (int i = 0; i < n; i++) l.Add("s" + i); return l; }
                static int Work(List<string> keep) { var junk = Make(1000); GC.Collect(); return keep.Count + junk.Count; }
                public static void Main()
                {
                    var keep = Make(50);
                    int total = 0;
                    for (int i = 0; i < 20; i++) total += Work(keep);
                    Action a = () => GC.Collect();
                    a();
                    var sorted = Make(30);
                    sorted.Sort((x, y) => { GC.Collect(); var t = Make(3); return string.CompareOrdinal(x, y) < 0 ? -1 : string.CompareOrdinal(x, y) > 0 ? 1 : t.Count * 0; });
                    runs++;
                    GC.Collect();
                    if (runs < 3) Again();
                    Action m = Main;
                    Console.WriteLine(runs + " " + total + " " + keep[49] + " " + sorted[0] + " " + sorted[29]);
                }
                static void Again() { var held = new List<string> { "x" }; Main(); Console.WriteLine(held[0]); }
            }
            """;
        var dotnet = Backends.RunDotnet(program, "P");
        Assert.Equal("3 21000 s49 s0 s9\nx\n3 21000 s49 s0 s9\nx\n3 21000 s49 s0 s9", dotnet);
        Assert.Equal(dotnet, Backends.RunVm([program], "P"));
        Assert.Equal(dotnet, Backends.RunVm([program], "P", stress: true));
    }
}
