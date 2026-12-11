using Tcs;

namespace TinyCs.Tests;

// A body goes bound tree → order → IL when the bound tree has a node for everything in it.
// The order pass is the one place that decides the order of evaluation: these read the order off the IL.
public class BoundTreeTests
{
    private const string Program = """
        using System;
        public class Box
        {
            public int F;
            public float G;
            public bool On;
            public string Name = "";
            public Box Next;
            public static int Count;
            public int Plus(int v) { return F + v; }
            public void Set(int v) { F = v; }
        }
        public static class P
        {
            static int Arg() { return 1; }
            static bool Yes() { return true; }
            public static int Sum(Box b, int n)
            {
                int total = 0;
                int i = 0;
                while (i < n)
                {
                    total += b.Plus(i) * 2;
                    i++;
                }
                if (total > 10 && b.On) total = total - 1;
                else if (total == 3) total = -total;
                else { b.G = total; b.Name = "x"; b.Next = null; }
                return total;
            }
            public static int ReadThenCall(Box b) { return b.F + Arg(); }
            public static int CallThenRead(Box b) { return Arg() + b.F; }
            public static int CallThenLocal(int x) { return Arg() + x; }
            public static int TwoCalls() { return Arg() / Arg(); }
            public static void Compound(Box b) { b.F += Arg(); }
            public static void CompoundOfLocal(Box b) { b.F += 2; }
            public static void CompoundOfChain(Box b) { b.Next.F -= Arg(); }
            public static void StaticCompound() { Box.Count += Arg(); Box.Count++; }
            public static bool Lazy(Box b) { return b.On && b.F + Arg() > 0; }
            public static int Loop(Box b) { int n = 0; while (b.F + Arg() > n) n++; return n; }
            public static void Main() { }
        }
        """;

    private static ExportResult Exported(string program)
    {
        var session = new Session("") { ExportOnly = true };
        session.SetSource("p.cs", program);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Export!.InternalErrors);
        return result.Export!;
    }

    private static string Body(string method) => Body(Program, method);

    private static string Body(string program, string method)
    {
        foreach (var c in Exported(program).Classes)
        {
            foreach (var m in c.Methods)
            {
                if (c.Name == "P" && m.Name == method) return IlNodes.Dump(m.Body);
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + method);
    }

    // The reasons the bodies of a class P with these members do not go through the bound tree
    private static List<string> Unbound(string members)
    {
        return Exported("using System; using System.Collections.Generic; public struct V { public int X; } public static class P { " + members + " }").UnboundBodies;
    }

    private static void InOrder(string text, params string[] parts)
    {
        int at = 0;
        foreach (var p in parts)
        {
            int found = text.IndexOf(p, at, StringComparison.Ordinal);
            Assert.True(found >= 0, "`" + p + "` is not after the parts before it in " + text);
            at = found + p.Length;
        }
    }

    private const string Call = "IlStaticCall(\"P\", \"Arg\"";

    [Fact]
    public void EveryBodyOfTheProgram_GoesThroughTheBoundTree()
    {
        var export = Exported(Program);
        Assert.Empty(export.UnboundBodies);
        Assert.Equal(16, export.BoundBodies);
    }

    [Fact]
    public void ABodyWithANodeTheBoundTreeLacks_IsBuiltByIlBuild_AndSaysWhy()
    {
        var export = Exported("""
            public static class P
            {
                public static int F(int a) { return a switch { 0 => 1, _ => 2 }; }
                public static void Main() { }
            }
            """);
        Assert.Equal(1, export.BoundBodies);
        Assert.Equal(["expression SwitchExpr"], export.UnboundBodies);
    }

    // An operand that acts after another operand was read puts the read in a temporary
    [Fact]
    public void AReadBeforeACall_GoesToATemporary()
    {
        var body = Body("ReadThenCall");
        InOrder(body, "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\")", "IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call);
    }

    // The call is the first thing evaluated either way: nothing goes to a temporary
    [Fact]
    public void ACallBeforeAStableOperand_StaysInPlace()
    {
        Assert.DoesNotContain("__tcs_t", Body("CallThenLocal"));
    }

    // The field is read after the call, so the call goes to a temporary
    [Fact]
    public void ACallBeforeARead_GoesToATemporary()
    {
        InOrder(Body("CallThenRead"), "IlLocal(\"__tcs_t0\", " + Call, "IlField(IlNonNull(IlVar(\"b\")), \"F\")");
    }

    [Fact]
    public void TwoCalls_TheFirstGoesToATemporary()
    {
        InOrder(Body("TwoCalls"), "IlLocal(\"__tcs_t0\", " + Call, "IlCall(\"__tcs_idiv\", [IlVar(\"__tcs_t0\"), " + Call);
    }

    // `o.F += v` reads o.F (and finds a null o) before v
    [Fact]
    public void CompoundAssignment_ReadsTheTargetBeforeTheValue()
    {
        InOrder(Body("Compound"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\")", "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call);
        Assert.DoesNotContain("__tcs_t", Body("CompoundOfLocal"));
    }

    // The receiver of the target is evaluated once
    [Fact]
    public void CompoundAssignment_EvaluatesTheReceiverOnce()
    {
        var body = Body("CompoundOfChain");
        Assert.Equal(1, body.Split("\"Next\"").Length - 1);
        InOrder(body, "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Next\")", "IlLocal(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"F\")",
            "IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"F\"), IlBin(Sub, IlVar(\"__tcs_t1\"), " + Call);
    }

    [Fact]
    public void CompoundAssignment_OfAStaticField()
    {
        InOrder(Body("StaticCompound"), "IlLocal(\"__tcs_t0\", IlStaticField(\"Box\", \"Count\")", "IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call,
            "IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlStaticField(\"Box\", \"Count\"), IlLit(Int, 1)))");
    }

    // The statements of the right operand of && run only when the left operand is true
    [Fact]
    public void TheStatementsOfALazyOperand_GoUnderAnIf()
    {
        var body = Body("Lazy");
        InOrder(body, "IlLocal(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"b\")), \"On\")", "IlIf([(IlVar(\"__tcs_t1\")", "IlAssign(IlVar(\"__tcs_t1\")", Call, "IlReturn(IlVar(\"__tcs_t1\"))");
    }

    // The statements of a loop condition run before every test
    [Fact]
    public void TheStatementsOfALoopCondition_RunEveryTime()
    {
        InOrder(Body("Loop"), "IlWhile(IlLit(Bool, true)", "IlLocal(\"__tcs_t0\"", Call, "IlBreak");
    }

    // ---- Arrays, Lists, Dictionaries, HashSets and Queues ----

    private const string Collections = """
        using System;
        using System.Collections.Generic;
        public class Bag
        {
            public int F;
            public int[] Arr;
            public List<int> Items;
            public Dictionary<string, int> Map;
            public Bag(int f, int n) { F = f; Arr = new int[n]; Items = new List<int>(); Map = new Dictionary<string, int>(); }
            public int Plus(int v) { return F + v; }
        }
        public class Plain { public int F; }
        public static class P
        {
            static int Arg() { return 1; }
            public static int ReadThenCall(int[] a, int i) { return a[i] + Arg(); }
            public static int CallThenRead(int[] a, int i) { return Arg() + a[i]; }
            public static int ReadOfCalls(Bag b) { return b.Items[Arg()]; }
            public static void Write(int[] a, int i) { a[i] = Arg(); }
            public static void WriteOfField(Bag b) { b.Arr[Arg()] = Arg(); }
            public static void WriteToDictionary(Bag b, string k) { b.Map[k] = Arg(); }
            public static void Compound(int[] a, int i) { a[i] += Arg(); }
            public static void CompoundOfLocals(List<int> l, int i) { l[i] *= 2; }
            public static void CompoundOfChain(Bag b) { b.Items[Arg()] -= Arg(); }
            public static void Step(Dictionary<string, int> d, string k) { d[k]++; }
            public static int Count(List<int> l) { return l.Count + Arg(); }
            public static int Counts(Bag b, Queue<int> q, HashSet<string> h) { return b.Arr.Length + b.Map.Count + q.Count + h.Count; }
            public static void Add(Bag b) { b.Items.Add(Arg()); }
            public static void AddOfLocal(List<int> l) { l.Add(Arg()); }
            public static bool Calls(List<int> l, Dictionary<string, int> d, HashSet<string> h, Queue<int> q)
            {
                l.Insert(0, 2);
                l.RemoveAt(0);
                l.Sort();
                q.Enqueue(l.IndexOf(3));
                d.Add("a", q.Dequeue());
                h.Add("x");
                List<int> part = l.GetRange(0, 1);
                bool has = l.Contains(1) && d.ContainsKey("a") && h.Contains("x") && q.Contains(1) && part != null;
                h.Remove("x");
                d.Remove("a");
                l.Remove(1);
                l.Clear();
                d.Clear();
                h.Clear();
                q.Clear();
                return has;
            }
            public static Bag Make() { return new Bag(Arg(), Arg()); }
            public static int MakeAndRead() { return new Bag(1, 2).F; }
            public static int MakeAndCall() { return new Bag(1, 2).Plus(3); }
            public static void MakeAndDrop() { new Plain(); }
            public static float[] Empty()
            {
                var l = new List<int>();
                var d = new Dictionary<string, int>();
                var h = new HashSet<int>();
                var q = new Queue<string>();
                List<Bag> none = null;
                if (l != null && d != null && h != null && q != null && none == null) l.Clear();
                return new float[Arg()];
            }
            public static void Main() { }
        }
        """;

    private const string Element = "IlIndex(IlVar(\"a\"), IlVar(\"i\"), True, False)";

    [Fact]
    public void EveryBodyOfTheCollectionsProgram_GoesThroughTheBoundTree()
    {
        Assert.Empty(Exported(Collections).UnboundBodies);
    }

    // An element read can fault (a null collection, an index out of range), so it acts: it goes to a temporary before a call
    [Fact]
    public void AnElementReadBeforeACall_GoesToATemporary()
    {
        InOrder(Body(Collections, "ReadThenCall"), "IlLocal(\"__tcs_t0\", " + Element, "IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call);
        InOrder(Body(Collections, "CallThenRead"), "IlLocal(\"__tcs_t0\", " + Call, "IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Element);
    }

    // The receiver, then the index, then the read
    [Fact]
    public void AnElementRead_EvaluatesTheReceiverBeforeTheIndex()
    {
        InOrder(Body(Collections, "ReadOfCalls"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\")", "IlIndex(IlVar(\"__tcs_t0\"), " + Call);
    }

    // `a[i] = v` finds a null a and a bad i at the write, after v: the value stays in the write
    [Fact]
    public void AnElementWrite_FaultsAfterTheValue()
    {
        var write = Body(Collections, "Write");
        Assert.DoesNotContain("__tcs_t", write);
        Assert.Contains("IlAssign(" + Element + ", " + Call, write);
        InOrder(Body(Collections, "WriteOfField"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\")", "IlLocal(\"__tcs_t1\", " + Call,
            "IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True, False), " + Call);
        InOrder(Body(Collections, "WriteToDictionary"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Map\")", "IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"k\"), False, False), " + Call);
    }

    // `a[i] += v` reads a[i] (and finds a null a, a bad i) before v
    [Fact]
    public void CompoundAssignmentOfAnElement_ReadsTheElementBeforeTheValue()
    {
        InOrder(Body(Collections, "Compound"), "IlLocal(\"__tcs_t0\", " + Element, "IlAssign(" + Element + ", IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call);
        var locals = Body(Collections, "CompoundOfLocals");
        Assert.DoesNotContain("__tcs_t", locals);
        Assert.Contains("IlAssign(IlIndex(IlVar(\"l\"), IlVar(\"i\"), True, False), IlBin(Mul, IlIndex(IlVar(\"l\"), IlVar(\"i\"), True, False), IlLit(Int, 2)))", locals);
        InOrder(Body(Collections, "Step"), "IlAssign(IlIndex(IlVar(\"d\"), IlVar(\"k\"), False, False), IlBin(AddNum, IlIndex(IlVar(\"d\"), IlVar(\"k\"), False, False), IlLit(Int, 1)))");
    }

    // The receiver and the index of the target are evaluated once, in order
    [Fact]
    public void CompoundAssignmentOfAnElement_EvaluatesTheReceiverAndTheIndexOnce()
    {
        var body = Body(Collections, "CompoundOfChain");
        Assert.Equal(1, body.Split("\"Items\"").Length - 1);
        Assert.Equal(2, body.Split(Call).Length - 1);
        InOrder(body, "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\")", "IlLocal(\"__tcs_t1\", " + Call,
            "IlLocal(\"__tcs_t2\", IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True, False)",
            "IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True, False), IlBin(Sub, IlVar(\"__tcs_t2\"), " + Call);
    }

    // Count and Length find a null receiver themselves: they act, and have no IlNonNull
    [Fact]
    public void ABuiltinMember_IsReadByTheRuntime()
    {
        InOrder(Body(Collections, "Count"), "IlLocal(\"__tcs_t0\", IlLen(IlVar(\"l\"))", "IlBin(AddNum, IlVar(\"__tcs_t0\"), " + Call);
        InOrder(Body(Collections, "Counts"), "IlLen(IlField(IlNonNull(IlVar(\"b\")), \"Arr\"))", "IlCall(\"Dict.Count\", [IlField(IlNonNull(IlVar(\"b\")), \"Map\")])",
            "IlCall(\"TcsQueue.Count\", [IlVar(\"q\")])", "IlCall(\"TcsHashSet.Count\", [IlVar(\"h\")])");
    }

    // The receiver of a built-in method is evaluated before its arguments, and the method finds a null receiver after them
    [Fact]
    public void ABuiltinCall_EvaluatesTheReceiverBeforeTheArguments()
    {
        InOrder(Body(Collections, "Add"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\")", "IlCall(\"List.Add\", [IlVar(\"__tcs_t0\"), " + Call);
        var local = Body(Collections, "AddOfLocal");
        Assert.DoesNotContain("__tcs_t", local);
        Assert.Contains("IlCall(\"List.Add\", [IlVar(\"l\"), " + Call, local);
    }

    [Fact]
    public void BuiltinCalls_AreCallsOfTheRuntime()
    {
        var body = Body(Collections, "Calls");
        foreach (var callee in new[] { "List.Insert", "List.RemoveAt", "List.Sort", "TcsQueue.Enqueue", "List.IndexOf", "Dict.Add", "TcsQueue.Dequeue", "TcsHashSet.Add", "List.GetRange", "List.Contains",
            "Dict.ContainsKey", "TcsHashSet.Contains", "TcsQueue.Contains", "TcsHashSet.Remove", "Dict.Remove", "List.Remove", "List.Clear", "Dict.Clear", "TcsHashSet.Clear", "TcsQueue.Clear" })
            Assert.Contains("IlCall(\"" + callee + "\", [", body);
    }

    // The arguments of a constructor are evaluated in order, and a new object is never null
    [Fact]
    public void ANewObject_EvaluatesItsArgumentsInOrder_AndIsNotChecked()
    {
        InOrder(Body(Collections, "Make"), "IlLocal(\"__tcs_t0\", " + Call, "IlNewObj(\"Bag\", [IlVar(\"__tcs_t0\"), " + Call);
        Assert.Contains("IlReturn(IlField(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new\"), \"F\"))", Body(Collections, "MakeAndRead"));
        Assert.Contains("IlReturn(IlInvoke(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new\"), \"Plus\", [IlLit(Int, 3)]))", Body(Collections, "MakeAndCall"));
        Assert.Contains("IlCallStat(IlNewObj(\"Plain\", [], \"new\"))", Body(Collections, "MakeAndDrop"));
    }

    [Fact]
    public void NewCollectionsAndArrays()
    {
        var body = Body(Collections, "Empty");
        InOrder(body, "IlLocal(\"l\", IlTable([], \"int\", null, False, null)", "IlLocal(\"d\", IlTable([], \"int\", \"string\", False, null)", "IlLocal(\"h\", IlNewHashSet(", "IlLocal(\"q\", IlNewQueue(",
            "IlBin(Ne, IlVar(\"l\"), IlLit(Null, null))", "IlBin(Eq, IlVar(\"none\"), IlLit(Null, null))", "IlReturn(IlNewArray(\"float\", " + Call);
    }

    // What stays with IlBuild, and why
    [Theory]
    [InlineData("static List<int> F() { return new List<int> { 1 }; }", "initializer")]
    [InlineData("static int[] F() { return new int[] { 1 }; }", "array initializer")]
    [InlineData("static bool F(Dictionary<string, int> d) { return d.TryGetValue(\"a\", out var v); }", "builtin Dict.TryGetValue")]
    [InlineData("static int F(Queue<int> q) { return q.Peek(); }", "builtin Queue.Peek")]
    [InlineData("static void F(List<int> l) { l.Sort((a, b) => a - b); }", "call argument")]
    [InlineData("static V F(V[] a) { return a[0]; }", "index of Array")]
    [InlineData("static void F(List<V> l, V v) { l.Add(v); }", "builtin List.Add on List")]
    [InlineData("static int F(List<int?> l) { return l.Count; }", "builtin member List.Count")]
    [InlineData("static int F(Dictionary<int, int> d) { return d.Keys.Count; }", "builtin member Array.Length")]
    [InlineData("static int F(int[] a) { int i = 0; return a[i++]; }", "expression PostIncDec")]
    public void WhatTheBoundTreeLacks_SaysWhy(string member, string reason)
    {
        Assert.Equal([reason], Unbound(member + " public static void Main() { }"));
    }
}
