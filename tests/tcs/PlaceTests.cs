using Tcs;

namespace TinyCs.Tests;

// The places of a bound tree (Compiler/Bound.cs): the binder makes each variable as a node of the Place family, whose kind says what the variable is
public class PlaceTests
{
    private const string Program = """
        using System.Collections.Generic;
        public struct S { public int X; public int Get() { return this.X; } public void Inc() { X++; } }
        public class C { public int Y; public S In; public readonly S Fixed; public int Get() { return this.Y; } }
        public static class P
        {
            public static int Elements(int[] a, List<int> l, Dictionary<int, int> d) { a[0] = 1; l[0] = 2; d[0] = 3; return a[0] + l[0] + d[0]; }
            static S Make() { return new S(); }
            public static void Calls(S s, S[] arr, C c) { s.Inc(); arr[0].Inc(); c.In.Inc(); Make().Inc(); c.Fixed.Inc(); }
            public static void Main() { }
        }
        """;

    private static Session Bound(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session;
    }

    private static BoundBlock Body(Session c, string type, string name) => c.Bodies!.Body(c.Declarations!.Symbols.Types.Single(t => t.Name == type).Members.Single(m => m.Name == name))!.Block!;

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
        Assert.Contains(Nodes(Body(c, "S", "Get")), n => n is StructFieldPlace { Recv: ThisPlace });
        Assert.Contains(Nodes(Body(c, "C", "Get")), n => n is FieldPlace { Recv: ThisValue });
    }

    // A method of a struct called on a variable runs on the variable (PlaceArg); one called on a value (the result of a call, a readonly field outside its constructor) runs on a copy
    [Fact]
    public void AMethodCalledOnAVariableOfAStruct_HasTheVariableAsAPlaceArg()
    {
        var receivers = Nodes(Body(Bound(Program), "P", "Calls")).OfType<BoundCall>().Where(call => call.Method.Name == "Inc").Select(call => call.Recv).ToList();
        Assert.Equal(5, receivers.Count);
        Assert.IsType<LocalPlace>(Assert.IsType<PlaceArg>(receivers[0]).Place);
        Assert.IsType<ElementPlace>(Assert.IsType<PlaceArg>(receivers[1]).Place);
        Assert.IsType<FieldPlace>(Assert.IsType<PlaceArg>(receivers[2]).Place);
        Assert.IsType<BoundCall>(receivers[3]);
        Assert.IsType<FieldPlace>(receivers[4]);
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
