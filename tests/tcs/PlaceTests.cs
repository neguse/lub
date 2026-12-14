using Tcs;

namespace TinyCs.Tests;

// The places of a bound tree (Compiler/Bound.cs): the binder makes each variable as a node of the Place family, whose kind says what the variable is
public class PlaceTests
{
    private const string Program = """
        using System.Collections.Generic;
        public struct S { public int X; public int Get() { return this.X; } }
        public class C { public int Y; public int Get() { return this.Y; } }
        public static class P
        {
            public static int Elements(int[] a, List<int> l, Dictionary<int, int> d) { a[0] = 1; l[0] = 2; d[0] = 3; return a[0] + l[0] + d[0]; }
            public static void Main() { }
        }
        """;

    private static Compilation Bound(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session.Declarations!;
    }

    private static BoundBlock Body(Compilation c, string type, string name) => c.Bodies.Body(c.Types.Single(t => t.Name == type).Members.Single(m => m.Name == name))!.Block!;

    private static List<object> Nodes(object root)
    {
        var all = new List<object>();
        void Walk(object n)
        {
            all.Add(n);
            BoundNodes.Each(n, Walk);
        }
        Walk(root);
        return all;
    }

    [Fact]
    public void ThisOfAStruct_IsAPlace_AndThisOfAClassIsAValue()
    {
        var c = Bound(Program);
        Assert.Contains(Nodes(Body(c, "S", "Get")), n => n is FieldPlace { Recv: ThisPlace });
        Assert.Contains(Nodes(Body(c, "C", "Get")), n => n is FieldPlace { Recv: ThisValue });
    }

    [Fact]
    public void AnElementOfAnArray_IsAnElementPlace_AndOneOfACollectionAnIndexerPlace()
    {
        var targets = Nodes(Body(Bound(Program), "P", "Elements")).OfType<BoundAssign>().Select(a => a.Target).ToList();
        Assert.Equal(3, targets.Count);
        Assert.IsType<ElementPlace>(targets[0]);
        Assert.IsType<IndexerPlace>(targets[1]);
        Assert.IsType<IndexerPlace>(targets[2]);
    }
}
