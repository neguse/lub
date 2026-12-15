using Tcs;

namespace TinyCs.Tests;

// A body goes bound tree → order → IL.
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

    // A session that builds the IL of one source, with the libraries tcs ships (a tuple is the library's ValueTuple)
    private static Session SessionOf(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        return TcsCompile.IlSession(inputs);
    }

    private static ExportResult Exported(string program)
    {
        var session = SessionOf(program);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Export!.InternalErrors);
        return result.Export!;
    }

    private static string Body(string method) => Body(Program, method);

    private static string Body(string program, string method)
    {
        var export = Exported(program);
        foreach (var c in export.Classes)
        {
            foreach (var m in c.Methods)
            {
                if (export.Labels.Name(c.Id) == "P" && export.Labels.ShortName(m.Id) == method) return IlShape.InPlace(export, IlNodes.Dump(m.Body, export.Labels));
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + method);
    }

    private static string WithMembers(string members) => "using System; using System.Collections.Generic; public struct V { public int X; } public static class P { " + members + " }";

    // What the compile of a class P with these members reports as refused by the bound tree
    private static List<string> Refused(string members)
    {
        var session = SessionOf(WithMembers(members));
        var refused = new List<string>();
        foreach (var d in session.Compile().Diagnostics)
        {
            Assert.Equal("TCS1001", d.Code);
            refused.Add(d.Message);
        }
        return refused;
    }

    // Every method, constructor and accessor that is not abstract has a body, and every field with an initial value has it
    private static void AssertEveryBodyHasIl(ExportResult export)
    {
        foreach (var c in export.Classes)
        {
            if (c.IsInterface) continue;
            foreach (var m in c.Methods) Assert.True(m.Body != null || m.IsAbstract, export.Labels.Name(c.Id) + "." + export.Labels.Name(m.Id));
            foreach (var k in c.Ctors) Assert.True(k.Body != null, export.Labels.Name(c.Id) + "." + export.Labels.Name(k.Id));
        }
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

    private const string Call = "IlStaticCall(\"P\", \"Arg()\"";

    [Fact]
    public void EveryBodyOfTheProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Program));
    }

    // What the builder refuses is a form no backend runs: the body has no IL, and the compile reports what was refused where it is written
    [Fact]
    public void ABodyTheBoundTreeRefuses_HasNoIl_AndTheCompileSaysWhy()
    {
        var session = SessionOf("""
            public static class P
            {
                public static int F(System.Collections.Generic.Dictionary<int, int> d) { int n = 0; foreach (var (k, v) in d) n += k; return n; }
                public static void Main() { }
            }
            """);
        var result = session.Compile();
        Assert.False(result.Ok);
        Assert.Equal(["p.cs(3,89): error TCS1001: unsupported syntax: foreach deconstruction over Dictionary"], result.Diagnostics.Select(d => d.ToString()));
        Assert.Null(MethodOf(result.Export!, "P", "F").Body);
        Assert.NotNull(MethodOf(result.Export!, "P", "Main").Body);
    }

    // An operand that acts after another operand was read puts the read in a temporary
    [Fact]
    public void AReadBeforeACall_GoesToATemporary()
    {
        var body = Body("ReadThenCall");
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", body);
    }

    // The call is the first thing evaluated either way: nothing goes to a temporary
    [Fact]
    public void ACallBeforeAStableOperand_StaysInPlace()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"x\"))) }", Body("CallThenLocal"));
    }

    // The field is read after the call, so the call goes to a temporary
    [Fact]
    public void ACallBeforeARead_GoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body("CallThenRead"));
    }

    [Fact]
    public void TwoCalls_TheFirstGoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlCall(\"IntDiv\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")])) }", Body("TwoCalls"));
    }

    // `o.F += v` reads o.F (and finds a null o) before v
    [Fact]
    public void CompoundAssignment_ReadsTheTargetBeforeTheValue()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body("Compound"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 2))) }", Body("CompoundOfLocal"));
    }

    // The receiver of the target is evaluated once
    [Fact]
    public void CompoundAssignment_EvaluatesTheReceiverOnce()
    {
        var body = Body("CompoundOfChain");
        Assert.Equal(1, body.Split("\"Next\"").Length - 1);
        Assert.Equal("{ IlLocal(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Next\"), \"Box\"); IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"<t0>\")), \"F\"), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<t0>\")), \"F\"), IlBin(Sub, IlVar(\"<t1>\"), IlVar(\"<t2>\"))) }", body);
    }

    [Fact]
    public void CompoundAssignment_OfAStaticField()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticField(\"Box\", \"Count\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))); IlTemp(\"<t2>\", IlStaticField(\"Box\", \"Count\"), \"int\"); IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlVar(\"<t2>\"), IlLit(Int, 1))) }", Body("StaticCompound"));
    }

    // The statements of the right operand of && run only when the left operand is true
    [Fact]
    public void TheStatementsOfALazyOperand_GoUnderAnIf()
    {
        var body = Body("Lazy");
        Assert.Equal("{ IlLocal(\"<t2>\", IlField(IlNonNull(IlVar(\"b\")), \"On\"), \"bool\"); IlIf([(IlVar(\"<t2>\"), { IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"<t2>\"), IlBin(Gt, IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlLit(Int, 0))) })], null); IlReturn(IlVar(\"<t2>\")) }", body);
    }

    // The statements of a loop condition run before every test
    [Fact]
    public void TheStatementsOfALoopCondition_RunEveryTime()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlVar(\"n\"))), { IlLeave(L0) })], null); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlLit(Int, 1))) }); IlReturn(IlVar(\"n\")) }", Body("Loop"));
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

    private const string Element = "IlIndex(IlVar(\"a\"), IlVar(\"i\"))";

    [Fact]
    public void EveryBodyOfTheCollectionsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Collections));
    }

    // An element read can fault (a null collection, an index out of range), so it acts: it goes to a temporary before a call
    [Fact]
    public void AnElementReadBeforeACall_GoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlIndex(IlVar(\"a\"), IlVar(\"i\")), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Collections, "ReadThenCall"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlIndex(IlVar(\"a\"), IlVar(\"i\")), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Collections, "CallThenRead"));
    }

    // The receiver, then the index, then the read
    [Fact]
    public void AnElementRead_EvaluatesTheReceiverBeforeTheIndex()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")])) }", Body(Collections, "ReadOfCalls"));
    }

    // `a[i] = v` finds a null a and a bad i at the write, after v: the value stays in the write
    [Fact]
    public void AnElementWrite_FaultsAfterTheValue()
    {
        var write = Body(Collections, "Write");
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\")), IlVar(\"<t0>\")) }", write);
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\")), IlVar(\"<t0>\")) }", write);
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\"), \"int[]\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlVar(\"<t2>\")) }", Body(Collections, "WriteOfField"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Map\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"DictSet\", [IlVar(\"<t0>\"), IlVar(\"k\"), IlVar(\"<t1>\")])) }", Body(Collections, "WriteToDictionary"));
    }

    // `a[i] += v` reads a[i] (and finds a null a, a bad i) before v
    [Fact]
    public void CompoundAssignmentOfAnElement_ReadsTheElementBeforeTheValue()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlIndex(IlVar(\"a\"), IlVar(\"i\")), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\")), IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Collections, "Compound"));
        var locals = Body(Collections, "CompoundOfLocals");
        Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"ListGet\", [IlVar(\"l\"), IlVar(\"i\")]), \"int\"); IlCallStat(IlCall(\"ListSet\", [IlVar(\"l\"), IlVar(\"i\"), IlBin(Mul, IlVar(\"<t0>\"), IlLit(Int, 2))])) }", locals);
        Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"ListGet\", [IlVar(\"l\"), IlVar(\"i\")]), \"int\"); IlCallStat(IlCall(\"ListSet\", [IlVar(\"l\"), IlVar(\"i\"), IlBin(Mul, IlVar(\"<t0>\"), IlLit(Int, 2))])) }", locals);
        Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"DictGet\", [IlVar(\"d\"), IlVar(\"k\")]), \"int\"); IlCallStat(IlCall(\"DictSet\", [IlVar(\"d\"), IlVar(\"k\"), IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))])) }", Body(Collections, "Step"));
    }

    // The receiver and the index of the target are evaluated once, in order
    [Fact]
    public void CompoundAssignmentOfAnElement_EvaluatesTheReceiverAndTheIndexOnce()
    {
        var body = Body(Collections, "CompoundOfChain");
        Assert.Equal(1, body.Split("\"Items\"").Length - 1);
        Assert.Equal(2, body.Split(Call).Length - 1);
        Assert.Equal("{ IlLocal(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlLocal(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t2>\", IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")]), \"int\"); IlTemp(\"<t3>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"ListSet\", [IlVar(\"<t0>\"), IlVar(\"<t1>\"), IlBin(Sub, IlVar(\"<t2>\"), IlVar(\"<t3>\"))])) }", body);
    }

    // Count and Length find a null receiver themselves: they act, and have no IlNonNull
    [Fact]
    public void ABuiltinMember_IsReadByTheRuntime()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlLen(IlVar(\"l\")), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Collections, "Count"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\"), \"int[]\"); IlTemp(\"<t2>\", IlLen(IlVar(\"<t0>\")), \"int\"); IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"b\")), \"Map\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlTemp(\"<t3>\", IlCall(\"DictCount\", [IlVar(\"<t1>\")]), \"int\"); IlTemp(\"<t4>\", IlCall(\"QueueCount\", [IlVar(\"q\")]), \"int\"); IlTemp(\"<t5>\", IlCall(\"HashSetCount\", [IlVar(\"h\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t2>\"), IlVar(\"<t3>\")), IlVar(\"<t4>\")), IlVar(\"<t5>\"))) }", Body(Collections, "Counts"));
    }

    // The receiver of a built-in method is evaluated before its arguments, and the method finds a null receiver after them
    [Fact]
    public void ABuiltinCall_EvaluatesTheReceiverBeforeTheArguments()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")])) }", Body(Collections, "Add"));
        var local = Body(Collections, "AddOfLocal");
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"l\"), IlVar(\"<t0>\")])) }", local);
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"l\"), IlVar(\"<t0>\")])) }", local);
    }

    [Fact]
    public void BuiltinCalls_AreCallsOfTheRuntime()
    {
        var body = Body(Collections, "Calls");
        foreach (var callee in new[] { "ListInsert", "ListRemoveAt", "ListSort", "QueueEnqueue", "ListIndexOf", "DictAdd", "QueueDequeue", "HashSetAdd", "ListGetRange", "ListContains",
            "DictContainsKey", "HashSetContains", "QueueContains", "HashSetRemove", "DictRemove", "ListRemove", "ListClear", "DictClear", "HashSetClear", "QueueClear" })
            Assert.Contains("IlCall(\"" + callee + "\", [", body);
    }

    // The arguments of a constructor are evaluated in order, and a new object is never null
    [Fact]
    public void ANewObject_EvaluatesItsArgumentsInOrder_AndIsNotChecked()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewObj(\"Bag\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")], \"new(int,int)\")) }", Body(Collections, "Make"));
        Assert.Equal("{ IlReturn(IlField(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new(int,int)\"), \"F\")) }", Body(Collections, "MakeAndRead"));
        Assert.Equal("{ IlReturn(IlInvoke(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new(int,int)\"), \"Plus(int)\", [IlLit(Int, 3)])) }", Body(Collections, "MakeAndCall"));
        Assert.Contains("IlCallStat(IlNewObj(\"Plain\", [], \"new\"))", Body(Collections, "MakeAndDrop"));
    }

    [Fact]
    public void NewCollectionsAndArrays()
    {
        var body = Body(Collections, "Empty");
        Assert.Equal("{ IlLocal(\"l\", IlNewList(\"int\"), \"System.Collections.Generic.List<int>\"); IlLocal(\"d\", IlNewDict(\"string\", \"int\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlLocal(\"h\", IlNewHashSet(\"System.Collections.Generic.HashSet<int>\"), \"System.Collections.Generic.HashSet<int>\"); IlLocal(\"q\", IlNewQueue(\"System.Collections.Generic.Queue<string>\"), \"System.Collections.Generic.Queue<string>\"); IlLocal(\"none\", IlLit(Null, null), \"System.Collections.Generic.List<Bag>\"); IlIf([(IlBin(And, IlBin(And, IlBin(And, IlBin(And, IlBin(Ne, IlVar(\"l\"), IlLit(Null, null)), IlBin(Ne, IlVar(\"d\"), IlLit(Null, null))), IlBin(Ne, IlVar(\"h\"), IlLit(Null, null))), IlBin(Ne, IlVar(\"q\"), IlLit(Null, null))), IlBin(Eq, IlVar(\"none\"), IlLit(Null, null))), { IlCallStat(IlCall(\"ListClear\", [IlVar(\"l\")])) })], null); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewArray(\"float\", IlVar(\"<t0>\"))) }", body);
    }

    // ---- foreach, const, properties, conversions to an interface ----

    private const string Members = """
        using System;
        using System.Collections.Generic;
        public interface IShape { int Sides { get; } }
        public class Shape : IShape
        {
            public const int Max = 8;
            public const float Half = 0.5f;
            public const float Whole = 1;
            public const string Label = "shape";
            int _sides;
            public int Sides { get { return _sides; } set { _sides = value; } }
            public int Twice => Sides * 2;
            public static int Made { get { return 1; } set { } }
            public Shape Next;
            public int Own() { return Sides + Twice + Max; }
            public void Grow() { Sides += Max; }
        }
        public class Options
        {
            public int Size;
            public Options(int size = 4, string name = "none") { Size = size; }
        }
        public static class P
        {
            static int Arg() { return 1; }
            static Shape S(Shape s) { return s; }
            static int Use(IShape s) { return s.Sides; }
            static int Opt(int a, int b = 2, string s = null, float f = 1.5f, bool on = true, Shape shape = null) { return a + b; }
            public static int Omitted() { return Opt(Arg()) + Opt(1, 3, "x") + new Options().Size + new Options(Arg()).Size; }
            public static int Least() { return -2147483648; }
            public static int Each(List<int> l) { int n = 0; foreach (var x in l) { if (x == 0) continue; if (x > Shape.Max) break; n += x; } return n; }
            static Shape[] Pair(int a, int b) { return new Shape[a + b]; }
            public static int EachOfCall() { int n = 0; foreach (Shape s in Pair(Arg(), Arg())) n += s.Sides; return n; }
            public static int EachOfQueue(Queue<string> q) { int n = 0; foreach (string s in q) n++; return n; }
            public static float Constants() { const int local = 3; string label = Shape.Label; if (label == "shape") return Shape.Half + Shape.Whole + Shape.Max + local + int.MaxValue; return 0f; }
            public static int Remainder() { return (0 - 2147483647 - 1) % (0 - 1); }
            public static int Get(Shape s) { return s.Sides + Arg(); }
            public static int GetOfInterface(IShape s) { return s.Sides; }
            public static void Set(Shape s) { s.Sides = Arg(); }
            public static void Compound(Shape s) { S(s).Sides += Arg(); }
            public static void Static() { Shape.Made = Shape.Made + 1; Shape.Made++; }
            public static int Upcast(Shape s) { IShape wide = s; return Use(s) + Use(wide); }
            public static string Concat(string a, int n, float f, bool on) { return a + n + f + on + "!" + (a + "x"); }
            public static string Append(string a) { string t = "t"; t += a; t += Arg(); return t; }
            public static int Count(int n) { int s = 0; for (int i = 0; i < n; i++) s += i; return s; }
            public static int CountFromCalls(List<int> l) { int s = 0; for (int i = Arg() + Arg(); i <= 3; i += 1) s += l[i]; return s; }
            public static int Down(List<int> l) { int s = 0; for (int i = l.Count - 1; i >= 0; i--) { if (l[i] == 0) continue; s += l[i]; } return s; }
            public static int LimitWritten(int n) { int s = 0; for (int i = 0; i < n; i++) { n--; s++; } return s; }
            public static int ForOfCalls(Shape sh) { int s = 0; for (s = Arg(); S(sh).Sides + Arg() > s; s++, s += 2) { } return s; }
            public static int Forever() { int s = 0; for (;;) { s++; if (s > 3) break; } return s; }
            public static int Bits(int a, int b) { int x = a & b | a ^ b; x <<= 2; x >>= 1; x &= 7; x |= 8; x ^= 1; return ~x + (a << b) + (a >> 1); }
            public static bool Strings(string s) { return s.Trim().StartsWith("a") && s.EndsWith("b") || s.Contains("c") || s.Replace("a", "b").ToUpper() == s.ToLower() || s.Split(",").Length + s.Split().Length > 2; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheMembersProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Members));
    }

    // A foreach over a List, an array or a Queue: the collection is evaluated once into a temporary, the count read before the loop, and the element read by its index
    // into the variable, a new one each time round. A List and a Queue check their version and count at each step. A continue leaves the body, a break the loop
    [Fact]
    public void Foreach_EvaluatesTheCollectionOnce()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlVar(\"l\"), \"System.Collections.Generic.List<int>\"); IlLocal(\"<p1>\", IlLen(IlVar(\"<p0>\")), \"int\"); IlLocal(\"<p2>\", IlCall(\"ListVersion\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p3>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p3>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLabeled(L1, { IlLocal(\"x\", IlCall(\"ListGet\", [IlVar(\"<p0>\"), IlVar(\"<p3>\")]), \"int\"); IlIf([(IlBin(Eq, IlVar(\"x\"), IlLit(Int, 0)), { IlLeave(L1) })], null); IlIf([(IlBin(Gt, IlVar(\"x\"), IlLit(Int, 8)), { IlLeave(L0) })], null); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"x\"))) }); IlAssign(IlVar(\"<p3>\"), IlBin(AddNum, IlVar(\"<p3>\"), IlLit(Int, 1))); IlCallStat(IlCall(\"ListCheck\", [IlVar(\"<p0>\"), IlVar(\"<p2>\"), IlVar(\"<p1>\")])) }) }); IlReturn(IlVar(\"n\")) }", Body(Members, "Each"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlLocal(\"<p0>\", IlStaticCall(\"P\", \"Pair(int,int)\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")]), \"Shape[]\"); IlLocal(\"<p1>\", IlLen(IlVar(\"<p0>\")), \"int\"); IlLocal(\"<p2>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p2>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLocal(\"s\", IlIndex(IlVar(\"<p0>\"), IlVar(\"<p2>\")), \"Shape\"); IlTemp(\"<t2>\", IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"<t2>\"))); IlAssign(IlVar(\"<p2>\"), IlBin(AddNum, IlVar(\"<p2>\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"n\")) }", Body(Members, "EachOfCall"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlVar(\"q\"), \"System.Collections.Generic.Queue<string>\"); IlLocal(\"<p1>\", IlCall(\"QueueCount\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p2>\", IlCall(\"QueueVersion\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p3>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p3>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLocal(\"s\", IlCall(\"QueueAt\", [IlVar(\"<p0>\"), IlVar(\"<p3>\")]), \"string\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlLit(Int, 1))); IlAssign(IlVar(\"<p3>\"), IlBin(AddNum, IlVar(\"<p3>\"), IlLit(Int, 1))); IlCallStat(IlCall(\"QueueCheck\", [IlVar(\"<p0>\"), IlVar(\"<p2>\"), IlVar(\"<p1>\")])) }) }); IlReturn(IlVar(\"n\")) }", Body(Members, "EachOfQueue"));
    }

    // A const is its value
    [Fact]
    public void AConst_IsALiteral()
    {
        var body = Body(Members, "Constants");
        InOrder(body, "IlLocal(\"local\", IlLit(Int, 3)", "IlLocal(\"label\", IlLit(String, \"shape\")", "IlLit(Float, 0.5)", "IlLit(Float, 1.0)", "IlLit(Float, 8.0)", "IlLit(Float, 3.0)", "IlLit(Float, 2147483648.0)");
        Assert.DoesNotContain("IlStaticField", body);
    }

    // C# folds the remainder of two constants, and int.MinValue % -1 folds to 0 (at run time it faults)
    [Fact]
    public void ARemainderOfConstants_IsTheFoldedValue()
    {
        Assert.Contains("IlReturn(IlLit(Int, 0))", Body(Members, "Remainder"));
    }

    // Reading a property calls get on a checked receiver; the call acts
    [Fact]
    public void APropertyRead_IsACallOfGet()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Members, "Get"));
        Assert.Contains("IlReturn(IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []))", Body(Members, "GetOfInterface"));
        var export = Exported(Members);
        foreach (var c in export.Classes)
        {
            foreach (var m in c.Methods)
            {
                if (export.Labels.Name(c.Id) == "Shape" && export.Labels.ShortName(m.Id) == "Own") InOrder(IlNodes.Dump(m.Body, export.Labels), "IlInvoke(IlVar(\"<this>\"), \"get_Sides\", [])", "IlInvoke(IlVar(\"<this>\"), \"get_Twice\", [])", "IlLit(Int, 8)");
            }
        }
    }

    // `o.P = v` calls set after v, and finds a null o at the call. `o.P += v` calls get (and finds a null o) before v, and evaluates o once.
    // The check of the receiver is the call's own, so the argument of set does nothing: a value that acts is in a temporary
    [Fact]
    public void APropertyWrite_IsACallOfSet_AfterTheValue()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"s\")), \"set_Sides\", [IlVar(\"<t0>\")])) }", Body(Members, "Set"));
        var compound = Body(Members, "Compound");
        Assert.Equal(1, compound.Split("IlStaticCall(\"P\", \"S(Shape)\"").Length - 1);
        Assert.Equal("{ IlLocal(\"<t0>\", IlStaticCall(\"P\", \"S(Shape)\", [IlVar(\"s\")]), \"Shape\"); IlTemp(\"<t1>\", IlInvoke(IlNonNull(IlVar(\"<t0>\")), \"get_Sides\", []), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"<t0>\")), \"set_Sides\", [IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\"))])) }", compound);
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"Shape\", \"get_Made\", []), \"int\"); IlCallStat(IlStaticCall(\"Shape\", \"set_Made\", [IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))])); IlTemp(\"<t1>\", IlStaticCall(\"Shape\", \"get_Made\", []), \"int\"); IlCallStat(IlStaticCall(\"Shape\", \"set_Made\", [IlBin(AddNum, IlVar(\"<t1>\"), IlLit(Int, 1))])) }", Body(Members, "Static"));
    }

    // A class where an interface is expected is the same object, seen as the interface
    [Fact]
    public void AClassAsAnInterface_IsAnUpcast()
    {
        InOrder(Body(Members, "Upcast"), "IlLocal(\"wide\", IlUpcast(IlVar(\"s\"))", "IlStaticCall(\"P\", \"Use(IShape)\", [IlUpcast(IlVar(\"s\"))])", "IlStaticCall(\"P\", \"Use(IShape)\", [IlVar(\"wide\")])");
    }

    // A concatenation takes a null string as the empty string itself, and a number and a bool are written as text
    [Fact]
    public void AConcatenation_WritesItsOperandsAsText()
    {
        Assert.Equal("{ IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlVar(\"a\"), IlCall(\"IntToString\", [IlVar(\"n\")])), IlCall(\"FloatToString\", [IlVar(\"f\")])), IlCall(\"BoolToString\", [IlVar(\"on\")])), IlLit(String, \"!\")), IlBin(Concat, IlVar(\"a\"), IlLit(String, \"x\")))) }", Body(Members, "Concat"));
        Assert.Equal("{ IlLocal(\"t\", IlLit(String, \"t\"), \"string\"); IlAssign(IlVar(\"t\"), IlBin(Concat, IlVar(\"t\"), IlVar(\"a\"))); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"t\"), IlBin(Concat, IlVar(\"t\"), IlCall(\"IntToString\", [IlVar(\"<t0>\")]))); IlReturn(IlVar(\"t\")) }", Body(Members, "Append"));
    }

    // A for is its init, then a loop that leaves unless the condition holds, runs the body and then the step, in a scope when the init declares.
    // The start is evaluated once, before the loop, and the condition each time round
    [Fact]
    public void AFor_IsALoopWithItsTestFirstAndItsStepLast()
    {
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"i\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"i\"), IlVar(\"n\"))), { IlLeave(L0) })], null); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"i\"))); IlAssign(IlVar(\"i\"), IlBin(AddNum, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"s\")) }", Body(Members, "Count"));
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlScope({ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlLocal(\"i\", IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\")), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Le, IlVar(\"i\"), IlLit(Int, 3))), { IlLeave(L0) })], null); IlTemp(\"<t2>\", IlCall(\"ListGet\", [IlVar(\"l\"), IlVar(\"i\")]), \"int\"); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"<t2>\"))); IlAssign(IlVar(\"i\"), IlBin(AddNum, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"s\")) }", Body(Members, "CountFromCalls"));
    }

    // A continue leaves the body, so the step runs after it as after the end of the body. A for with no condition only leaves by a break
    [Fact]
    public void AContinue_LeavesTheBody_AndABreakTheLoop()
    {
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlScope({ IlTemp(\"<t0>\", IlLen(IlVar(\"l\")), \"int\"); IlLocal(\"i\", IlBin(Sub, IlVar(\"<t0>\"), IlLit(Int, 1)), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Ge, IlVar(\"i\"), IlLit(Int, 0))), { IlLeave(L0) })], null); IlLabeled(L1, { IlTemp(\"<t1>\", IlCall(\"ListGet\", [IlVar(\"l\"), IlVar(\"i\")]), \"int\"); IlIf([(IlBin(Eq, IlVar(\"<t1>\"), IlLit(Int, 0)), { IlLeave(L1) })], null); IlTemp(\"<t2>\", IlCall(\"ListGet\", [IlVar(\"l\"), IlVar(\"i\")]), \"int\"); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"<t2>\"))) }); IlAssign(IlVar(\"i\"), IlBin(Sub, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"s\")) }", Body(Members, "Down"));
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"i\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"i\"), IlVar(\"n\"))), { IlLeave(L0) })], null); IlAssign(IlVar(\"n\"), IlBin(Sub, IlVar(\"n\"), IlLit(Int, 1))); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1))); IlAssign(IlVar(\"i\"), IlBin(AddNum, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"s\")) }", Body(Members, "LimitWritten"));
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1))); IlIf([(IlBin(Gt, IlVar(\"s\"), IlLit(Int, 3)), { IlLeave(L0) })], null) }); IlReturn(IlVar(\"s\")) }", Body(Members, "Forever"));
    }

    // The statements of the condition run before every test, and the step after the body
    [Fact]
    public void TheConditionOfAFor_IsEvaluatedEveryTime()
    {
        var body = Body(Members, "ForOfCalls");
        Assert.DoesNotContain("IlScope", body);
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlAssign(IlVar(\"s\"), IlStaticCall(\"P\", \"Arg()\", [])); IlLoop(L0, { IlTemp(\"<t0>\", IlStaticCall(\"P\", \"S(Shape)\", [IlVar(\"sh\")]), \"Shape\"); IlTemp(\"<t1>\", IlInvoke(IlNonNull(IlVar(\"<t0>\")), \"get_Sides\", []), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\")), IlVar(\"s\"))), { IlLeave(L0) })], null); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1))); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 2))) }); IlReturn(IlVar(\"s\")) }", body);
    }

    [Fact]
    public void TheBitsOfAnInt()
    {
        InOrder(Body(Members, "Bits"), "IlLocal(\"x\", IlBin(BitOr, IlBin(BitAnd, IlVar(\"a\"), IlVar(\"b\")), IlBin(BitXor, IlVar(\"a\"), IlVar(\"b\")))",
            "IlAssign(IlVar(\"x\"), IlBin(Shl, IlVar(\"x\"), IlLit(Int, 2)))", "IlAssign(IlVar(\"x\"), IlBin(Shr, IlVar(\"x\"), IlLit(Int, 1)))", "IlAssign(IlVar(\"x\"), IlBin(BitAnd, IlVar(\"x\"), IlLit(Int, 7)))",
            "IlAssign(IlVar(\"x\"), IlBin(BitOr, IlVar(\"x\"), IlLit(Int, 8)))", "IlAssign(IlVar(\"x\"), IlBin(BitXor, IlVar(\"x\"), IlLit(Int, 1)))", "IlUn(BitNot, IlVar(\"x\"))", "IlBin(Shl, IlVar(\"a\"), IlVar(\"b\"))", "IlBin(Shr, IlVar(\"a\"), IlLit(Int, 1))");
    }

    [Fact]
    public void StringMethods_AreCallsOfTheRuntime()
    {
        var body = Body(Members, "Strings");
        foreach (var call in new[] { "IlCall(\"StringStartsWith\", [", "IlCall(\"StringTrim\", [IlVar(\"s\")])", "IlCall(\"StringEndsWith\", [IlVar(\"s\"), IlLit(String, \"b\")])", "IlCall(\"StringContains\", [IlVar(\"s\"), IlLit(String, \"c\")])",
            "IlCall(\"StringToUpper\", [IlCall(\"StringReplace\", [IlVar(\"s\"), IlLit(String, \"a\"), IlLit(String, \"b\")])])", "IlCall(\"StringToLower\", [IlVar(\"s\")])", "IlCall(\"StringSplit\", [IlVar(\"s\"), IlLit(String, \",\")])", "IlCall(\"StringSplitWhite\", [IlVar(\"s\")])" })
            Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"StringTrim\", [IlVar(\"s\")]), \"string\"); IlLocal(\"<t1>\", IlCall(\"StringStartsWith\", [IlVar(\"<t0>\"), IlLit(String, \"a\")]), \"bool\"); IlIf([(IlVar(\"<t1>\"), { IlAssign(IlVar(\"<t1>\"), IlCall(\"StringEndsWith\", [IlVar(\"s\"), IlLit(String, \"b\")])) })], null); IlLocal(\"<t2>\", IlVar(\"<t1>\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t2>\")), { IlAssign(IlVar(\"<t2>\"), IlCall(\"StringContains\", [IlVar(\"s\"), IlLit(String, \"c\")])) })], null); IlLocal(\"<t6>\", IlVar(\"<t2>\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t6>\")), { IlTemp(\"<t3>\", IlCall(\"StringReplace\", [IlVar(\"s\"), IlLit(String, \"a\"), IlLit(String, \"b\")]), \"string\"); IlTemp(\"<t4>\", IlCall(\"StringToUpper\", [IlVar(\"<t3>\")]), \"string\"); IlTemp(\"<t5>\", IlCall(\"StringToLower\", [IlVar(\"s\")]), \"string\"); IlAssign(IlVar(\"<t6>\"), IlBin(Eq, IlVar(\"<t4>\"), IlVar(\"<t5>\"))) })], null); IlLocal(\"<t11>\", IlVar(\"<t6>\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t11>\")), { IlTemp(\"<t7>\", IlCall(\"StringSplit\", [IlVar(\"s\"), IlLit(String, \",\")]), \"string[]\"); IlTemp(\"<t9>\", IlLen(IlVar(\"<t7>\")), \"int\"); IlTemp(\"<t8>\", IlCall(\"StringSplitWhite\", [IlVar(\"s\")]), \"string[]\"); IlTemp(\"<t10>\", IlLen(IlVar(\"<t8>\")), \"int\"); IlAssign(IlVar(\"<t11>\"), IlBin(Gt, IlBin(AddNum, IlVar(\"<t9>\"), IlVar(\"<t10>\")), IlLit(Int, 2))) })], null); IlReturn(IlVar(\"<t11>\")) }", body);
    }

    // An omitted argument is the default value of the parameter, a constant
    [Fact]
    public void AnOmittedArgument_IsTheDefaultValue()
    {
        var body = Body(Members, "Omitted");
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Opt(int,int,string,float,bool,Shape)\", [IlVar(\"<t0>\"), IlLit(Int, 2), IlLit(Null, null), IlLit(Float, 1.5), IlLit(Bool, true), IlLit(Null, null)]), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Opt(int,int,string,float,bool,Shape)\", [IlLit(Int, 1), IlLit(Int, 3), IlLit(String, \"x\"), IlLit(Float, 1.5), IlLit(Bool, true), IlLit(Null, null)]), \"int\"); IlTemp(\"<t3>\", IlField(IlNewObj(\"Options\", [IlLit(Int, 4), IlLit(String, \"none\")], \"new(int,string)\"), \"Size\"), \"int\"); IlTemp(\"<t4>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t5>\", IlField(IlNewObj(\"Options\", [IlVar(\"<t4>\"), IlLit(String, \"none\")], \"new(int,string)\"), \"Size\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\")), IlVar(\"<t3>\")), IlVar(\"<t5>\"))) }", body);
        Assert.Contains("IlReturn(IlLit(Int, -2147483648))", Body(Members, "Least"));
    }

    // A form the IL has no node for is reported
    [Theory]
    [InlineData("static int F(Dictionary<int, int> d) { int n = 0; foreach (var (k, v) in d) n += k; return n; }", "foreach deconstruction over Dictionary")]
    public void WhatTheBoundTreeLacksOfMembers_SaysWhy(string member, string reason)
    {
        Assert.Equal(["unsupported syntax: " + reason], Refused(member + " public static void Main() { }"));
    }

    // ---- Assignments in the position of a value ----

    private const string Values = """
        using System;
        public class Box { public int F; int _p; public int P { get { return _p; } set { _p = value; } } }
        public static class P
        {
            static int Arg() { return 1; }
            static int G(int a, int b) { return a + b; }
            public static int ReadThenWrite(int x) { return x + (x = 5); }
            public static int WriteThenRead(int x) { return (x = 5) + x; }
            public static int IndexThenWrite(int[] a, int i) { a[i] = i = 2; return i; }
            public static int ArgThenStep(int x) { return G(x, x++); }
            public static int Chain(Box b, int y) { int z; z = y = b.F = Arg(); return z; }
            public static int StepOfField(Box b) { return b.F++; }
            public static int PreStepOfField(Box b) { return ++b.F; }
            public static int CompoundOfProperty(Box b) { return b.P += Arg(); }
            public static int WrittenByAStatement(int x, int y) { x = y; x++; return x + Arg(); }
            public static int Loop(int x) { while ((x -= 1) > 0) { } return x; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheValuesProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Values));
    }

    // A local an expression writes is unstable: its read goes to a temporary before the write. The value of the assignment is the value assigned
    [Fact]
    public void AReadBeforeAWriteOfTheSameLocal_GoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlVar(\"x\"), \"int\"); IlAssign(IlVar(\"x\"), IlLit(Int, 5)); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 5))) }", Body(Values, "ReadThenWrite"));
        var after = Body(Values, "WriteThenRead");
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlLit(Int, 5)); IlReturn(IlBin(AddNum, IlLit(Int, 5), IlVar(\"x\"))) }", after);
        InOrder(after, "IlAssign(IlVar(\"x\"), IlLit(Int, 5))", "IlReturn(IlBin(AddNum, IlLit(Int, 5), IlVar(\"x\")))");
        Assert.Equal("{ IlTemp(\"<t0>\", IlVar(\"i\"), \"int\"); IlAssign(IlVar(\"i\"), IlLit(Int, 2)); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"<t0>\")), IlLit(Int, 2)); IlReturn(IlVar(\"i\")) }", Body(Values, "IndexThenWrite"));
    }

    private const string Writes = """
        public class P
        {
            int F;
            static int Arg() { return 1; }
            public int AcrossAnElement(int[] a, int i) { return F + a[i]; }
            public int AcrossACall() { return F + Arg(); }
            public static int WrittenElsewhere(int x, int y) { x = y; return x + (y = Arg()); }
            public static int WrittenHere(int x, int y) { x = y; return x + (x = Arg()); }
            public static void Main() { }
        }
        """;

    // A local written after its declaration goes to a temporary only before an operation that writes it, and a field of `this` only before one that runs code or writes
    [Fact]
    public void AnOperandGoesToATemporary_OnlyBeforeAnOperationThatCanChangeIt()
    {
        // x is written after its declaration, but not by the assignment to y
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlVar(\"y\")); IlLocal(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"y\"), IlVar(\"<t0>\")); IlReturn(IlBin(AddNum, IlVar(\"x\"), IlVar(\"<t0>\"))) }", Body(Writes, "WrittenElsewhere"));
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlVar(\"y\")); IlTemp(\"<t1>\", IlVar(\"x\"), \"int\"); IlLocal(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"x\"), IlVar(\"<t0>\")); IlReturn(IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t0>\"))) }", Body(Writes, "WrittenHere"));
        // The read of an element faults and writes nothing; a call may write F
        Assert.Equal("{ IlTemp(\"<t0>\", IlIndex(IlVar(\"a\"), IlVar(\"i\")), \"int\"); IlReturn(IlBin(AddNum, IlField(IlVar(\"<this>\"), \"F\"), IlVar(\"<t0>\"))) }", Body(Writes, "AcrossAnElement"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlVar(\"<this>\"), \"F\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Writes, "AcrossACall"));
    }

    // The value of `x++` is x before the write, and the argument before it is x before the write too
    [Fact]
    public void AStepInTheValuePosition_GivesTheOldValue()
    {
        Assert.Equal("{ IlTemp(\"<t1>\", IlVar(\"x\"), \"int\"); IlLocal(\"<t0>\", IlVar(\"x\"), \"int\"); IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))); IlReturn(IlStaticCall(\"P\", \"G(int,int)\", [IlVar(\"<t1>\"), IlVar(\"<t0>\")])) }", Body(Values, "ArgThenStep"));
        Assert.Equal("{ IlLocal(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))); IlReturn(IlVar(\"<t0>\")) }", Body(Values, "StepOfField"));
        Assert.Equal("{ IlLocal(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlLit(Int, 1))) }", Body(Values, "PreStepOfField"));
    }

    // The value of an assignment is the value assigned, evaluated once: the target is not read again (a property would call get)
    [Fact]
    public void TheValueOfAnAssignment_IsTheValueAssigned()
    {
        InOrder(Body(Values, "Chain"), "IlLocal(\"<t0>\", " + Call, "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlVar(\"<t0>\"))", "IlAssign(IlVar(\"y\"), IlVar(\"<t0>\"))", "IlAssign(IlVar(\"z\"), IlVar(\"<t0>\"))");
        var property = Body(Values, "CompoundOfProperty");
        Assert.Equal(1, property.Split("get_P").Length - 1);
        Assert.Equal("{ IlLocal(\"<t0>\", IlInvoke(IlNonNull(IlVar(\"b\")), \"get_P\", []), \"int\"); IlLocal(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"b\")), \"set_P\", [IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))])); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", property);
    }

    // A statement writes between expressions, so a local only statements write is stable
    [Fact]
    public void ALocalOnlyStatementsWrite_IsStable()
    {
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlVar(\"y\")); IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"x\"), IlVar(\"<t0>\"))) }", Body(Values, "WrittenByAStatement"));
    }

    [Fact]
    public void AnAssignmentInALoopCondition_RunsBeforeEveryTest()
    {
        Assert.Equal("{ IlLoop(L0, { IlLocal(\"<t0>\", IlBin(Sub, IlVar(\"x\"), IlLit(Int, 1)), \"int\"); IlAssign(IlVar(\"x\"), IlVar(\"<t0>\")); IlIf([(IlUn(Not, IlBin(Gt, IlVar(\"<t0>\"), IlLit(Int, 0))), { IlLeave(L0) })], null) }); IlReturn(IlVar(\"x\")) }", Body(Values, "Loop"));
    }

    // ---- is, switch statements, switch expressions ----

    private const string Patterns = """
        using System;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape { public int Sides { get { return 4; } } public int W; public string Name; }
        public class Tri : IShape { public int Sides { get { return 3; } } public K Kind; }
        public static class P
        {
            static int Arg() { return 1; }
            static IShape Make() { return new Sq(); }
            public static int Declared(IShape s) { if (s is Sq q) return q.W; return 0; }
            public static bool Lazy(IShape s, bool on) { return on && s is Sq q && q.W > 0; }
            public static bool Combined(K k, int n) { return k is K.A or K.C && n is > 0 and < 10; }
            public static bool OfCall() { return Make() is Sq or Tri; }
            public static bool Nulls(string t, IShape s) { return t is not null && s is null; }
            public static bool Members(IShape s) { return s is Sq { W: 0, Name: "a" or "b" }; }
            public static int Sections(K k, int x) { switch (k) { case K.A: x = 1; break; case K.B: case K.C: if (x > 5) break; x = Arg(); break; default: x = 3; break; } return x; }
            public static int NoBreak(K k) { switch (k) { case K.A: return 1; default: return 2; } }
            public static int Cases(IShape s) { switch (s) { case Sq q when q.W > Arg(): return q.W; case Tri: return 3; case null: return -1; } return 0; }
            public static string Arms(int n) { return n switch { 0 => "zero", > 0 and < 5 => "few", _ => "many" }; }
            public static int NoArmForAll(K k) { return k switch { K.A => Arg(), K.B => 2 }; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfThePatternsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Patterns));
    }

    // The variable of a pattern takes the input as an object of its type (null when it is not one), which is the one test of the type, and the test reads the variable.
    // It is declared before the statement
    [Fact]
    public void APatternVariable_TakesTheInputAsItsTypeOnce()
    {
        Assert.Equal("{ IlLocal(\"q\", null, \"Sq\"); IlAssign(IlVar(\"q\"), IlAs(IlVar(\"s\"))); IlIf([(IlBin(Ne, IlVar(\"q\"), IlLit(Null, null)), { IlReturn(IlField(IlNonNull(IlVar(\"q\")), \"W\")) })], null); IlReturn(IlLit(Int, 0)) }", Body(Patterns, "Declared"));
        // Under &&, the write is under the if of the left operand
        Assert.Equal("{ IlLocal(\"q\", null, \"Sq\"); IlLocal(\"<t0>\", IlVar(\"on\"), \"bool\"); IlIf([(IlVar(\"<t0>\"), { IlAssign(IlVar(\"q\"), IlAs(IlVar(\"s\"))); IlAssign(IlVar(\"<t0>\"), IlBin(Ne, IlVar(\"q\"), IlLit(Null, null))) })], null); IlLocal(\"<t2>\", IlVar(\"<t0>\"), \"bool\"); IlIf([(IlVar(\"<t2>\"), { IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"q\")), \"W\"), \"int\"); IlAssign(IlVar(\"<t2>\"), IlBin(Gt, IlVar(\"<t1>\"), IlLit(Int, 0))) })], null); IlReturn(IlVar(\"<t2>\")) }", Body(Patterns, "Lazy"));
    }

    // A pattern is a test: ==, <, a type test, && and ||. A local is read in place, and any other input goes to a temporary when the test reads it more than once
    [Fact]
    public void APattern_IsATestOnTheInput()
    {
        Assert.Contains("IlReturn(IlBin(And, IlBin(Or, IlBin(Eq, IlVar(\"k\"), IlLit(Int, 0)), IlBin(Eq, IlVar(\"k\"), IlLit(Int, 2))), IlBin(And, IlBin(Gt, IlVar(\"n\"), IlLit(Int, 0)), IlBin(Lt, IlVar(\"n\"), IlLit(Int, 10)))))", Body(Patterns, "Combined"));
        InOrder(Body(Patterns, "OfCall"), "IlLocal(\"<p0>\", IlStaticCall(\"P\", \"Make()\", [])", "IlReturn(IlBin(Or, IlIsType(IlVar(\"<p0>\"), \"Sq\"), IlIsType(IlVar(\"<p0>\"), \"Tri\")))");
        Assert.Contains("IlReturn(IlBin(And, IlUn(Not, IlBin(Eq, IlVar(\"t\"), IlLit(Null, null))), IlBin(Eq, IlVar(\"s\"), IlLit(Null, null))))", Body(Patterns, "Nulls"));
    }

    // A property pattern with another type takes the input once as an object of that type (the test of the type), then reads each member once, a later member only when the ones before it matched
    [Fact]
    public void APropertyPattern_ReadsEachMemberOnce()
    {
        var body = Body(Patterns, "Members");
        Assert.Equal(1, body.Split("\"Name\"").Length - 1);
        Assert.Equal("{ IlLocal(\"<p0>\", IlAs(IlVar(\"s\")), \"Sq\"); IlLocal(\"<t2>\", IlBin(Ne, IlVar(\"<p0>\"), IlLit(Null, null)), \"bool\"); IlIf([(IlVar(\"<t2>\"), { IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"<p0>\")), \"W\"), \"int\"); IlLocal(\"<t1>\", IlBin(Eq, IlVar(\"<t0>\"), IlLit(Int, 0)), \"bool\"); IlIf([(IlVar(\"<t1>\"), { IlLocal(\"<p1>\", IlField(IlNonNull(IlVar(\"<p0>\")), \"Name\"), \"string\"); IlAssign(IlVar(\"<t1>\"), IlBin(Or, IlBin(Eq, IlVar(\"<p1>\"), IlLit(String, \"a\")), IlBin(Eq, IlVar(\"<p1>\"), IlLit(String, \"b\")))) })], null); IlAssign(IlVar(\"<t2>\"), IlVar(\"<t1>\")) })], null); IlReturn(IlVar(\"<t2>\")) }", body);
    }

    // A switch statement is the input in a temporary and one if for each section, the default as the else. Only a break that is not the end of its section needs a scope to leave
    [Fact]
    public void ASwitchStatement_IsAChainOfIfs()
    {
        var sections = Body(Patterns, "Sections");
        Assert.Equal("{ IlLabeled(L0, { IlScope({ IlLocal(\"<p0>\", IlVar(\"k\"), \"K\"); IlIf([(IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 0)), { IlAssign(IlVar(\"x\"), IlLit(Int, 1)) }), (IlBin(Or, IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 1)), IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 2))), { IlIf([(IlBin(Gt, IlVar(\"x\"), IlLit(Int, 5)), { IlLeave(L0) })], null); IlAssign(IlVar(\"x\"), IlStaticCall(\"P\", \"Arg()\", [])) })], { IlAssign(IlVar(\"x\"), IlLit(Int, 3)) }) }) }); IlReturn(IlVar(\"x\")) }", sections);
        Assert.Equal(1, sections.Split("IlLeave(L0)").Length - 1);
        var plain = Body(Patterns, "NoBreak");
        Assert.DoesNotContain("IlLabeled", plain);
        InOrder(plain, "IlLocal(\"<p0>\", IlVar(\"k\"), \"K\")", "IlIf([(IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 0)), { IlReturn(IlLit(Int, 1)) })], { IlReturn(IlLit(Int, 2)) })");
    }

    // The variable of a case is declared before the first test and takes the input as its type when the cases ahead of it failed, and a `when` is evaluated only when its pattern matched
    [Fact]
    public void ACase_TakesItsVariableWhenTheDecisionReachesIt()
    {
        Assert.Equal("{ IlScope({ IlLocal(\"<p0>\", IlVar(\"s\"), \"IShape\"); IlLocal(\"q\", null, \"Sq\"); IlLabeled(L0, { IlLabeled(L1, { IlAssign(IlVar(\"q\"), IlAs(IlVar(\"<p0>\"))); IlIf([(IlUn(Not, IlBin(Ne, IlVar(\"q\"), IlLit(Null, null))), { IlLeave(L1) })], null); IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"q\")), \"W\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlVar(\"<t0>\"), IlVar(\"<t1>\"))), { IlLeave(L1) })], null); IlScope({ IlReturn(IlField(IlNonNull(IlVar(\"q\")), \"W\")) }) }); IlScope({ IlIf([(IlIsType(IlVar(\"<p0>\"), \"Tri\"), { IlReturn(IlLit(Int, 3)) }), (IlBin(Eq, IlVar(\"<p0>\"), IlLit(Null, null)), { IlReturn(IlUn(Neg, IlLit(Int, 1))) })], null) }) }) }); IlReturn(IlLit(Int, 0)) }", Body(Patterns, "Cases"));
    }

    // A switch expression writes the value of the arm it chooses to a temporary. Without an arm for everything, the else is the fault
    [Fact]
    public void ASwitchExpression_IsAChainOfIfsThatWriteATemporary()
    {
        InOrder(Body(Patterns, "Arms"), "IlLocal(\"<p0>\", IlVar(\"n\"), \"int\")", "IlLocal(\"<p1>\", null, \"string\")", "IlIf([(IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 0)), { IlAssign(IlVar(\"<p1>\"), IlLit(String, \"zero\")) })",
            "{ IlAssign(IlVar(\"<p1>\"), IlLit(String, \"few\")) })], { IlAssign(IlVar(\"<p1>\"), IlLit(String, \"many\")) })", "IlReturn(IlVar(\"<p1>\"))");
        InOrder(Body(Patterns, "NoArmForAll"), "{ IlAssign(IlVar(\"<p1>\"), " + Call, "{ IlAssign(IlVar(\"<p1>\"), IlLit(Int, 2)) })], { IlCallStat(IlCall(\"NoMatch\", [])) })", "IlReturn(IlVar(\"<p1>\"))");
    }

    // ---- Text, static built-ins, char and byte, Utf8Bytes ----

    private const string Texts = """
        using System;
        using System.Collections.Generic;
        using TinySystem.Text;
        public enum K { A, B, C }
        public static class P
        {
            static int Arg() { return 1; }
            public static string Interpolated(string s, int n, float f, bool b, char c, K k) { return $"a{s}b{n}{f}{b}{c}{k}"; }
            public static string OneHole(string s, int n) { return $"{s}" + $"{n}" + $""; }
            public static void Printed(string s, K k, char c, float f) { Console.WriteLine(); Console.WriteLine(s); Console.WriteLine(3); Console.WriteLine(f); Console.WriteLine(k); Console.WriteLine(c); Console.Write(true); }
            public static string Joined(List<int> l, string[] a, List<K> ks) { return string.Join(",", l) + string.Join("-", a) + string.Join(" ", ks) + string.Join("+", "a", "b"); }
            public static int Bytes(string s) { var u = new Utf8Bytes(s); int n = 0; for (int i = 0; i < u.Length; i++) { if (u[i] >= '0' && u[i] <= '9') n += u[i] - '0'; } return n + u.Slice(1, 2).ToString().Split(',').Length + new Utf8Bytes().Length; }
            public static string ToStrings(int n, float f, bool b, K k, char c, string s) { return n.ToString() + f.ToString() + b.ToString() + k.ToString() + c.ToString() + s.ToString(); }
            public static bool Chars(string s, char c) { char d = c; byte e = 7; return d == 'x' || d < 'a' || e > d || s.StartsWith('a') || s.Replace('a', d).Contains(d) || char.IsDigit(d); }
            public static int Statics(string s, Queue<int> q) { return int.Parse(s) + Math.Abs(Arg()) + Math.Max(Arg(), 2) + q.Peek() + (string.IsNullOrEmpty(s) ? 1 : 0) + (string.CompareOrdinal(s, "a") < 0 ? 1 : 0); }
            public static int OfChar(char c) { switch (c) { case 'a': return 1; case >= '0' and <= '9': return c - '0'; } return c; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheTextsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Texts));
    }

    // An interpolation is the concatenation of its parts: a hole is the text of its value, and a null string the empty text (the concatenation takes it so)
    [Fact]
    public void AnInterpolation_IsAConcatenationOfTexts()
    {
        Assert.Equal("{ IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"a\"), IlVar(\"s\")), IlLit(String, \"b\")), IlCall(\"IntToString\", [IlVar(\"n\")])), IlCall(\"FloatToString\", [IlVar(\"f\")])), IlCall(\"BoolToString\", [IlVar(\"b\")])), IlCall(\"CharToString\", [IlVar(\"c\")])), IlCall(\"FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")]))) }", Body(Texts, "Interpolated"));
        Assert.Equal("{ IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"\"), IlVar(\"s\")), IlCall(\"IntToString\", [IlVar(\"n\")])), IlLit(String, \"\"))) }", Body(Texts, "OneHole"));
    }

    // Console.WriteLine writes an integer and a string as they are, and any other value as its text
    [Fact]
    public void WhatIsPrinted_IsTheValueOrItsText()
    {
        InOrder(Body(Texts, "Printed"), "IlCallStat(IlCall(\"WriteLineEmpty\", []))", "IlCallStat(IlCall(\"WriteLine\", [IlVar(\"s\")]))", "IlCallStat(IlCall(\"WriteLine\", [IlLit(Int, 3)]))",
            "IlCallStat(IlCall(\"WriteLine\", [IlCall(\"FloatToString\", [IlVar(\"f\")])]))", "IlCallStat(IlCall(\"WriteLine\", [IlCall(\"FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")])]))",
            "IlCallStat(IlCall(\"WriteLine\", [IlCall(\"CharToString\", [IlVar(\"c\")])]))", "IlCallStat(IlCall(\"Write\", [IlCall(\"BoolToString\", [IlLit(Bool, true)])]))");
    }

    // string.Join names the kind of the elements in the function it calls
    [Fact]
    public void AJoin_NamesTheKindOfItsElements()
    {
        InOrder(Body(Texts, "Joined"), "IlCall(\"JoinInt\", [IlLit(String, \",\"), IlVar(\"l\")])", "IlCall(\"JoinString\", [IlLit(String, \"-\"), IlVar(\"a\")])",
            "IlCall(\"JoinEnum\", [IlLit(String, \" \"), IlVar(\"ks\"), IlLit(String, \"K\")])", "IlCall(\"JoinArgs\", [IlLit(String, \"+\"), IlLit(String, \"a\"), IlLit(String, \"b\")])");
    }

    // A Utf8Bytes is a value: its Length is a field, a byte is read by the runtime (which finds an index out of range), and a byte compares and subtracts as its int
    [Fact]
    public void Utf8Bytes_AreReadByTheRuntime()
    {
        Assert.Equal("{ IlLocal(\"u\", IlCall(\"Utf8New\", [IlVar(\"s\")]), \"TinySystem.Text.Utf8Bytes\"); IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"i\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlTemp(\"<t0>\", IlField(IlVar(\"u\"), \"Length\"), \"int\"); IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"i\"), IlVar(\"<t0>\"))), { IlLeave(L0) })], null); IlLabeled(L1, { IlTemp(\"<t1>\", IlCall(\"Utf8At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlIf([(IlUn(Not, IlBin(Ge, IlVar(\"<t1>\"), IlLit(Int, 48))), { IlLeave(L1) })], null); IlTemp(\"<t2>\", IlCall(\"Utf8At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlIf([(IlUn(Not, IlBin(Le, IlVar(\"<t2>\"), IlLit(Int, 57))), { IlLeave(L1) })], null); IlScope({ IlTemp(\"<t3>\", IlCall(\"Utf8At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlBin(Sub, IlVar(\"<t3>\"), IlLit(Int, 48)))) }) }); IlAssign(IlVar(\"i\"), IlBin(AddNum, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlTemp(\"<t4>\", IlCall(\"Utf8Slice\", [IlByRef(IlVar(\"u\")), IlLit(Int, 1), IlLit(Int, 2)]), \"TinySystem.Text.Utf8Bytes\"); IlTemp(\"<t5>\", IlCall(\"Utf8ToString\", [IlVar(\"<t4>\")]), \"string\"); IlTemp(\"<t6>\", IlCall(\"StringSplit\", [IlVar(\"<t5>\"), IlCall(\"CharToString\", [IlLit(Int, 44)])]), \"string[]\"); IlTemp(\"<t7>\", IlLen(IlVar(\"<t6>\")), \"int\"); IlTemp(\"<t8>\", IlCall(\"Utf8Default\", []), \"TinySystem.Text.Utf8Bytes\"); IlTemp(\"<t9>\", IlField(IlVar(\"<t8>\"), \"Length\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"n\"), IlVar(\"<t7>\")), IlVar(\"<t9>\"))) }", Body(Texts, "Bytes"));
    }

    // ToString() of a value is its text. Of a string it is the string, which faults when it is null
    [Fact]
    public void ToString_IsTheTextOfTheValue()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlNonNull(IlVar(\"s\")), \"string\"); IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlCall(\"IntToString\", [IlVar(\"n\")]), IlCall(\"FloatToString\", [IlVar(\"f\")])), IlCall(\"BoolToString\", [IlVar(\"b\")])), IlCall(\"FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")])), IlCall(\"CharToString\", [IlVar(\"c\")])), IlVar(\"<t0>\"))) }", Body(Texts, "ToStrings"));
    }

    // A char is an integer: it compares as one, and a string method takes it as the string of that one character
    [Fact]
    public void AChar_IsAnInteger()
    {
        var body = Body(Texts, "Chars");
        Assert.Equal("{ IlLocal(\"d\", IlVar(\"c\"), \"char\"); IlLocal(\"e\", IlLit(Int, 7), \"byte\"); IlLocal(\"<t0>\", IlBin(Or, IlBin(Or, IlBin(Eq, IlVar(\"d\"), IlLit(Int, 120)), IlBin(Lt, IlVar(\"d\"), IlLit(Int, 97))), IlBin(Gt, IlVar(\"e\"), IlVar(\"d\"))), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t0>\")), { IlAssign(IlVar(\"<t0>\"), IlCall(\"StringStartsWith\", [IlVar(\"s\"), IlCall(\"CharToString\", [IlLit(Int, 97)])])) })], null); IlLocal(\"<t2>\", IlVar(\"<t0>\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t2>\")), { IlTemp(\"<t1>\", IlCall(\"StringReplace\", [IlVar(\"s\"), IlCall(\"CharToString\", [IlLit(Int, 97)]), IlCall(\"CharToString\", [IlVar(\"d\")])]), \"string\"); IlAssign(IlVar(\"<t2>\"), IlCall(\"StringContains\", [IlVar(\"<t1>\"), IlCall(\"CharToString\", [IlVar(\"d\")])])) })], null); IlLocal(\"<t3>\", IlVar(\"<t2>\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t3>\")), { IlAssign(IlVar(\"<t3>\"), IlCall(\"CharIsDigit\", [IlVar(\"d\")])) })], null); IlReturn(IlVar(\"<t3>\")) }", body);
        InOrder(Body(Texts, "OfChar"), "IlLocal(\"<p0>\", IlVar(\"c\"), \"char\")", "IlBin(Eq, IlVar(\"<p0>\"), IlLit(Int, 97))", "IlBin(And, IlBin(Ge, IlVar(\"<p0>\"), IlLit(Int, 48)), IlBin(Le, IlVar(\"<p0>\"), IlLit(Int, 57)))", "IlReturn(IlBin(Sub, IlVar(\"c\"), IlLit(Int, 48)))", "IlReturn(IlVar(\"c\"))");
    }

    [Fact]
    public void StaticBuiltins_AreCallsOfTheRuntime()
    {
        var body = Body(Texts, "Statics");
        foreach (var call in new[] { "IlCall(\"IntParse\", [IlVar(\"s\")])", "IlCall(\"MathAbsInt\", [" + Call, "IlCall(\"MathMaxInt\", [", "IlCall(\"QueuePeek\", [IlVar(\"q\")])", "IlCall(\"StringIsNullOrEmpty\", [IlVar(\"s\")])", "IlCall(\"StringCompareOrdinal\", [IlVar(\"s\"), IlLit(String, \"a\")])" })
            Assert.Equal("{ IlTemp(\"<t1>\", IlCall(\"IntParse\", [IlVar(\"s\")]), \"int\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t2>\", IlCall(\"MathAbsInt\", [IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t3>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t4>\", IlCall(\"MathMaxInt\", [IlVar(\"<t3>\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"<t5>\", IlCall(\"QueuePeek\", [IlVar(\"q\")]), \"int\"); IlTemp(\"<t6>\", IlCall(\"StringIsNullOrEmpty\", [IlVar(\"s\")]), \"bool\"); IlTemp(\"<t7>\", IlCall(\"StringCompareOrdinal\", [IlVar(\"s\"), IlLit(String, \"a\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\")), IlVar(\"<t4>\")), IlVar(\"<t5>\")), IlTernary(IlVar(\"<t6>\"), IlLit(Int, 1), IlLit(Int, 0))), IlTernary(IlBin(Lt, IlVar(\"<t7>\"), IlLit(Int, 0)), IlLit(Int, 1), IlLit(Int, 0)))) }", body);
    }

    // ---- A char, a byte and an enum where an int is expected ----

    private const string Widenings = """
        using System;
        public enum K { A, B, C }
        public static class P
        {
            static char Ch(char c) { return c; }
            static byte By(byte b) { return b; }
            static K Ke(K k) { return k; }
            public static int OfChar(bool shift, int key, char c) { return (shift ? 'A' : 'a') + key + c + Ch(c) + (shift ? c : Ch(c)); }
            public static int OfByte(bool shift, byte b) { int v = shift ? b : By(b); return v + b + By(b); }
            public static int OfEnum(bool shift, K k) { return (int)k + (int)Ke(k) + (int)(shift ? k : K.C); }
            public static int Nested(bool shift, int key, char c) { int v = key > 6 ? (shift ? 'p' : c) : Ch(c); return v; }
            public static K ToEnum(bool shift, int n) { return (K)(shift ? n : 2); }
            public static void Main() { }
        }
        """;

    // The export of the program has no internal error (Exported): the IL of every body passes the check of the types of its places
    [Fact]
    public void EveryBodyOfTheWideningsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Widenings));
    }

    // The same integer as an int has the type int on its IL node. A conditional gives the value of an arm, so the type goes on the arms too, at any depth
    [Fact]
    public void AConditionalOfAnotherIntegerType_AsAnInt_HasItsArmsAsInts()
    {
        var export = Exported(Widenings);
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != "P") continue;
            foreach (var m in c.Methods)
            {
                var name = export.Labels.ShortName(m.Id);
                if (name == "Main" || name == "Ch" || name == "By" || name == "Ke") continue;
                foreach (var choice in Ternaries(m.Body!))
                {
                    // The inner conditional of Nested is the value of an arm that has an operation beside it: it goes to a temporary of its own type
                    string type = name == "ToEnum" ? "K" : name == "Nested" ? "char" : "int";
                    Assert.Equal(type, IlType.Text(choice.Ty!, export.Labels));
                    Assert.Equal(type, IlType.Text(choice.T.Ty!, export.Labels));
                    Assert.Equal(type, IlType.Text(choice.F.Ty!, export.Labels));
                }
            }
        }
        Assert.Contains("IlTernary(IlVar(\"shift\"), IlLit(Int, 65), IlLit(Int, 97))", Body(Widenings, "OfChar"));
    }

    private static List<IlTernary> Ternaries(object node)
    {
        var found = new List<IlTernary>();
        if (node is IlTernary choice) found.Add(choice);
        foreach (var child in IlNodes.Children(node)) found.AddRange(Ternaries(child));
        return found;
    }

    // ---- The identity of a function value ----

    // The number of each function value a node makes, then of those the function it makes makes, in the order they are written
    private static List<int> Ordinals(ExportResult export, object node)
    {
        var found = new List<int>();
        if (node is IlMakeClosure closure)
        {
            found.Add(closure.Fn.Arity);
            found.AddRange(Ordinals(export, export.Lambdas.Single(f => f.Id == closure.Fn).Body));
        }
        foreach (var child in IlNodes.Children(node)) found.AddRange(Ordinals(export, child));
        return found;
    }

    // A function value is the n-th one written in its body: one written inside another counts in the body of that one.
    // What is written in another body, before or after, does not change the number
    [Fact]
    public void AFunctionValue_IsNumberedInTheBodyItIsWrittenIn()
    {
        const string run = "public static int Run(List<int> l) { Func<int, Func<int, int>> add = a => b => a + b; l.Sort((x, y) => x - y); Func<int, int> one = v => v + 1; return add(1)(2) + one(3); }";
        var alone = Exported(WithMembers(run + " public static void Main() { }"));
        var aloneRun = MethodOf(alone, "P", "Run");
        // The two closures of `add` (the outer one, then the one written inside it, which is the first of its own body), the comparison, `one`
        Assert.Equal([0, 0, 1, 2], Ordinals(alone, aloneRun.Body!));
        // Each is a function value of the function it is written in: the three of Run, and the one written inside the first
        var made = Closures(aloneRun.Body!);
        Assert.All(made, c => Assert.Same(aloneRun.Id, c.Fn.Owner));
        var inner = Closures(alone.Lambdas.Single(f => f.Id == made[0].Fn).Body).Single();
        Assert.Same(made[0].Fn, inner.Fn.Owner);
        var among = Exported(WithMembers("static Func<int, int> Before = v => v * 2; public static int Other() { Func<int> f = () => 1; Func<int> g = () => 2; return f() + g(); } " + run
            + " public static int After() { Func<int> h = () => 3; return h(); } public static void Main() { }"));
        Assert.Equal([0, 0, 1, 2], Ordinals(among, MethodOf(among, "P", "Run").Body!));
        Assert.Equal(IlShape.InPlace(alone, IlNodes.Dump(aloneRun.Body, alone.Labels)), IlShape.InPlace(among, IlNodes.Dump(MethodOf(among, "P", "Run").Body, among.Labels)));
        Assert.Equal([0, 1], Ordinals(among, MethodOf(among, "P", "Other").Body!));
    }

    private static List<IlMakeClosure> Closures(object node)
    {
        var found = new List<IlMakeClosure>();
        if (node is IlMakeClosure closure) found.Add(closure);
        foreach (var child in IlNodes.Children(node)) found.AddRange(Closures(child));
        return found;
    }

    // ---- References to entities ----

    // A node names an entity by its identity, not by a name: a method is its owner, its name and the types of its parameters,
    // whatever other methods of that name the type has. Its identity and the names the outputs give it (the export entry and the C function)
    // are the same whether the type has other methods of that name or not
    [Fact]
    public void ACall_NamesItsMethodByItsSymbol_WhateverOverloadsThereAre()
    {
        const string run = "static int F(int v) { return v; } public static int Run() { return F(1); } public static void Main() { }";
        var aloneExport = Exported(WithMembers(run));
        var amongExport = Exported(WithMembers("static float F(float v) { return v; } static int F(int a, int b) { return a; } " + run));
        var alone = Assert.IsType<IlStaticCall>(IlShape.Returned(MethodOf(aloneExport, "P", "Run").Body!)).Callee;
        var among = Assert.IsType<IlStaticCall>(IlShape.Returned(MethodOf(amongExport, "P", "Run").Body!)).Callee;
        foreach (var callee in new[] { alone, among })
        {
            Assert.Equal(EntityKind.Method, callee.Kind);
            Assert.Equal("P", callee.Owner!.DeclaredName);
            Assert.Equal("F", callee.DeclaredName);
            Assert.Single(callee.Params);
        }
        Assert.Equal(alone.Hash, among.Hash);
        Assert.Equal(aloneExport.Labels.Full(alone), amongExport.Labels.Full(among));
        Assert.Equal(Names.CMethod(aloneExport.Labels.Owner(alone), aloneExport.Labels.Name(alone)), Names.CMethod(amongExport.Labels.Owner(among), amongExport.Labels.Name(among)));
        // The other methods of the name have names of their own
        var otherExport = Exported(WithMembers("static int F(float v) { return 2; } static int F(int v) { return v; } public static int Run() { return F(1f); } public static void Main() { }"));
        var other = Assert.IsType<IlStaticCall>(IlShape.Returned(MethodOf(otherExport, "P", "Run").Body!)).Callee;
        Assert.NotEqual(aloneExport.Labels.Full(alone), otherExport.Labels.Full(other));
        Assert.NotEqual(alone.Hash, other.Hash);
    }

    // A field, an accessor and a constructor are named by the identity of the member and its role, and the export names them the same
    [Fact]
    public void AMemberOfAType_IsNamedByItsSymbolAndItsRole()
    {
        var program = "public class Box { public int F; int v; public int Value { get { return v; } set { v = value; } } public Box(int f) { F = f; } public Box() { } }"
            + " public static class P { public static int Read(Box b) { return b.F; } public static int ReadAgain(Box b) { return b.F; } public static int Get(Box b) { return b.Value; } public static void Set(Box b) { b.Value = 1; }"
            + " public static Box Make() { return new Box(2); } public static void Main() { } }";
        var export = Exported(program);
        var box = export.Classes.Single(c => export.Labels.Name(c.Id) == "Box");
        var field = Assert.IsType<IlField>(IlShape.Returned(MethodOf(export, "P", "Read").Body!)).Field;
        Assert.Equal(EntityKind.Field, field.Kind);
        Assert.Same(box.Fields.Single(f => export.Labels.Name(f.Id) == "F").Id, field);
        var getter = Assert.IsType<IlInvoke>(IlShape.Returned(MethodOf(export, "P", "Get").Body!)).Method;
        Assert.Equal(EntityKind.Getter, getter.Kind);
        Assert.Equal("Value", getter.Owner!.DeclaredName);
        Assert.Contains(box.Methods, m => m.Id == getter);
        var setter = Assert.IsType<IlInvoke>(Assert.IsType<IlCallStat>(MethodOf(export, "P", "Set").Body!.Stats.Single()).Call).Method;
        Assert.Equal(EntityKind.Setter, setter.Kind);
        Assert.Same(getter.Owner, setter.Owner);
        var ctor = Assert.IsType<IlNewObj>(IlShape.Returned(MethodOf(export, "P", "Make").Body!)).Ctor;
        Assert.Equal(EntityKind.Constructor, ctor.Kind);
        Assert.Single(ctor.Params);
        Assert.Contains(box.Ctors, k => k.Id == ctor);
        // An entity has one identity, wherever it is named, and its label is the text a backend writes
        Assert.Same(field, Assert.IsType<IlField>(IlShape.Returned(MethodOf(export, "P", "ReadAgain").Body!)).Field);
        Assert.Equal("Box", export.Labels.Owner(field));
        Assert.Equal("get_Value", export.Labels.Name(getter));
    }

    // A tuple is a value of the library's ValueTuple: a program compiled without the library is refused where the tuple is written
    [Fact]
    public void ATupleWithoutTheLibrary_IsRefused()
    {
        var session = new Session("") { ExportOnly = true };
        session.SetSource("p.cs", "public static class P { public static int F() { var t = (1, 2); return t.Item1; } public static void Main() { } }");
        var result = session.Compile();
        Assert.Contains(result.Diagnostics, d => d.Code == "TCS1001" && d.Message.Contains("tuple without System.ValueTuple"));
        Assert.True(result.Export == null || result.Export.InternalErrors.Count == 0);
    }

    // ---- Casts, as, object, ??, with, the methods of the host ----

    private const string Casts = """
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public interface IShape { int Sides { get; } }
        public class Sq : IShape { public int Sides { get { return 4; } } public int W; }
        public record Pt(int X, int Y, string Tag, Pt Next);
        public static class P
        {
            static int Arg() { return 1; }
            static object O(object o) { return o; }
            public static int Numbers(float f, K k, char c, int n, byte b) { return (int)f + (int)k + (int)c + (int)b + (int)'a' + (char)n + (char)b; }
            public static float ToFloat(int n) { K j = (K)n; return (float)n + (float)3 + (j == K.B ? 1f : 0f); }
            public static int References(IShape s, object o) { var q = (Sq)s; var t = (Sq)o; IShape u = (IShape)o; object p = (object)s; string str = (string)o; return q.W + t.W + u.Sides + (p == o ? 1 : 0) + (str == null ? 0 : 1); }
            public static int As(object o, IShape s) { var i = o as IShape; if (o is string str && o is not Sq) return 1; return (i ?? s).Sides; }
            public static object Boxes(int n, string s, Sq q) { object a = n; object b = s; object c = q; O(1.5f); O(true); if (a == b || c != null) return c; return O(n > 0 ? a : null); }
            public static string Coalesce(string a, string b) { return (a ?? b) + (a ?? Arg().ToString()) + nameof(Coalesce); }
            public static string CoalesceOfStatements(string a, int n) { return a ?? (n++ > 0 ? "p" : "q"); }
            public static Pt Copy(Pt p) { return p with { X = Arg(), Tag = "t" }; }
            public static Pt CopyInOrder(Pt p) { return p with { X = Arg(), Y = Arg() }; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheCastsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Casts));
    }

    // A float to an int goes toward zero and can fault; an enum, a char and a byte are their int; an int to a char is checked, and a byte to a char is not
    [Fact]
    public void ACastOfANumber()
    {
        var body = Body(Casts, "Numbers");
        Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"FloatToInt\", [IlVar(\"f\")]), \"int\"); IlTemp(\"<t1>\", IlCall(\"IntToChar\", [IlVar(\"n\")]), \"char\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"k\")), IlVar(\"c\")), IlVar(\"b\")), IlLit(Int, 97)), IlVar(\"<t1>\")), IlVar(\"b\"))) }", body);
        Assert.Equal(1, body.Split("IntToChar").Length - 1);
        InOrder(Body(Casts, "ToFloat"), "IlLocal(\"j\", IlVar(\"n\"), \"K\")", "IlNumericConvert(IlVar(\"n\"), \"float\", False)", "IlLit(Float, 3.0)");
    }

    // A cast to a class is checked at run time, as is a cast to an interface, to object and to string
    [Fact]
    public void ACastOfAReference()
    {
        InOrder(Body(Casts, "References"), "IlLocal(\"q\", IlCast(IlVar(\"s\"), \"Sq\"), \"Sq\")", "IlLocal(\"t\", IlCast(IlVar(\"o\"), \"Sq\"), \"Sq\")", "IlLocal(\"u\", IlRefCast(IlVar(\"o\"), \"IShape\"), \"IShape\")",
            "IlLocal(\"p\", IlRefCast(IlVar(\"s\"), \"object\"), \"object\")", "IlLocal(\"str\", IlRefCast(IlVar(\"o\"), \"string\"), \"string\")", "IlCall(\"RefEq\", [IlVar(\"p\"), IlVar(\"o\")])");
    }

    // `as` gives the object or null, and a type pattern on an object tests a class, an interface or a string: as the type when it reads the object so, and else with a type test
    [Fact]
    public void AsAndThePatternsOfAnObject()
    {
        Assert.Equal("{ IlLocal(\"i\", IlAs(IlVar(\"o\")), \"IShape\"); IlLocal(\"str\", null, \"string\"); IlAssign(IlVar(\"str\"), IlAs(IlVar(\"o\"))); IlIf([(IlBin(And, IlBin(Ne, IlVar(\"str\"), IlLit(Null, null)), IlUn(Not, IlIsType(IlVar(\"o\"), \"Sq\"))), { IlReturn(IlLit(Int, 1)) })], null); IlReturn(IlInvoke(IlNonNull(IlTernary(IlBin(Ne, IlVar(\"i\"), IlLit(Null, null)), IlVar(\"i\"), IlVar(\"s\"))), \"get_Sides\", [])) }", Body(Casts, "As"));
    }

    // A value where an object is expected: a reference is the same object, and a number and a bool go to a box
    [Fact]
    public void AValueAsAnObject_IsAnUpcast()
    {
        InOrder(Body(Casts, "Boxes"), "IlLocal(\"a\", IlUpcast(IlVar(\"n\")), \"object\")", "IlLocal(\"b\", IlUpcast(IlVar(\"s\")), \"object\")", "IlLocal(\"c\", IlUpcast(IlVar(\"q\")), \"object\")",
            "IlStaticCall(\"P\", \"O(object)\", [IlUpcast(IlLit(Float, 1.5))])", "IlStaticCall(\"P\", \"O(object)\", [IlUpcast(IlLit(Bool, true))])", "IlCall(\"RefEq\", [IlVar(\"a\"), IlVar(\"b\")])", "IlBin(Ne, IlVar(\"c\"), IlLit(Null, null))");
    }

    // `l ?? r` is a conditional on l, which is evaluated once: r is evaluated only when l is null. When r needs statements, they go under an if
    [Fact]
    public void ACoalescence_IsLazy()
    {
        Assert.Equal("{ IlLocal(\"<t0>\", null, \"string\"); IlIf([(IlBin(Ne, IlVar(\"a\"), IlLit(Null, null)), { IlAssign(IlVar(\"<t0>\"), IlVar(\"a\")) })], { IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"<t0>\"), IlCall(\"IntToString\", [IlVar(\"<t1>\")])) }); IlReturn(IlBin(Concat, IlBin(Concat, IlTernary(IlBin(Ne, IlVar(\"a\"), IlLit(Null, null)), IlVar(\"a\"), IlVar(\"b\")), IlVar(\"<t0>\")), IlLit(String, \"Coalesce\"))) }", Body(Casts, "Coalesce"));
        Assert.Equal("{ IlLocal(\"<t0>\", null, \"string\"); IlIf([(IlBin(Ne, IlVar(\"a\"), IlLit(Null, null)), { IlAssign(IlVar(\"<t0>\"), IlVar(\"a\")) })], { IlLocal(\"<t1>\", IlVar(\"n\"), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"<t1>\"), IlLit(Int, 1))); IlAssign(IlVar(\"<t0>\"), IlTernary(IlBin(Gt, IlVar(\"<t1>\"), IlLit(Int, 0)), IlLit(String, \"p\"), IlLit(String, \"q\"))) }); IlReturn(IlVar(\"<t0>\")) }", Body(Casts, "CoalesceOfStatements"));
    }

    // `with` copies its source (and finds a null one) before the values. The node stays whole unless the values depend on their order: then the copy is first, in a temporary
    [Fact]
    public void AWith_CopiesBeforeTheValues()
    {
        Assert.Equal("{ IlLocal(\"<p0>\", IlClone(IlNonNull(IlVar(\"p\"))), \"Pt\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<p0>\")), \"X\"), IlVar(\"<t0>\")); IlAssign(IlField(IlNonNull(IlVar(\"<p0>\")), \"Tag\"), IlLit(String, \"t\")); IlReturn(IlVar(\"<p0>\")) }", Body(Casts, "Copy"));
        Assert.Equal("{ IlLocal(\"<p0>\", IlClone(IlNonNull(IlVar(\"p\"))), \"Pt\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<p0>\")), \"X\"), IlVar(\"<t0>\")); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<p0>\")), \"Y\"), IlVar(\"<t1>\")); IlReturn(IlVar(\"<p0>\")) }", Body(Casts, "CopyInOrder"));
    }

    // A value of a type of the host: its members are read and written as fields, its methods are called on it (checked after the arguments),
    // a static member is a value of the host, a method that gives values through out arguments is a call that writes places, and an operator is computed by the host
    [Fact]
    public void ValuesOfHostTypes_AreReadAndCalledOnTheHost()
    {
        var export = IlExport.Export(["""
            public static class P
            {
                static int Arg() { return 1; }
                public static int F(Tex t, Vec a, Vec b) { t.Width = Arg(); var c = a + b; int n; Host.Size(t, out n); return t.Width + t.Area(Arg()) + Host.Count + c.X + n; }
                public static Tex Made() { return new Tex { Width = Arg() }; }
                public static void Main() { }
            }
            """],
            referenceSources: ["""
                public class Tex { public int Width; public int Area(int scale) { return 0; } }
                public struct Vec { public int X; public static Vec operator +(Vec a, Vec b) { return a; } }
                public static class Host { public static int Count; public static void Size(Tex t, out int n) { n = 0; } }
                """]);
        Assert.Empty(export.Diagnostics);
        var body = IlNodes.Dump(MethodOf(export, "P", "F").Body, export.Labels);
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"t\")), \"width\"), IlVar(\"<t0>\")); IlLocal(\"c\", IlStructCopy(IlBin(AddNum, IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)), False), \"Vec\"); IlLocal(\"n\", null, \"int\"); IlCallOut([IlVar(\"n\")], IlHostCall(\"host.size\", [IlVar(\"t\")])); IlTemp(\"<t2>\", IlField(IlNonNull(IlVar(\"t\")), \"width\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t3>\", IlInvoke(IlNonNull(IlVar(\"t\")), \"area\", [IlVar(\"<t1>\")]), \"int\"); IlTemp(\"<t4>\", IlHostValue(\"host.count\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t2>\"), IlVar(\"<t3>\")), IlVar(\"<t4>\")), IlField(IlVar(\"c\"), \"x\")), IlVar(\"n\"))) }", body);
        Assert.Equal("{ IlLocal(\"<p0>\", IlNewObj(\"Tex\", [], \"new\"), \"Tex\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<p0>\")), \"width\"), IlVar(\"<t0>\")); IlReturn(IlVar(\"<p0>\")) }", IlNodes.Dump(MethodOf(export, "P", "Made").Body, export.Labels));
    }

    // A static method the host declares is called by its name on the host
    [Fact]
    public void ACallOfAStaticMethodOfTheHost_IsAHostCall()
    {
        var export = IlExport.Export(["public static class P { static int Arg() { return 1; } public static string F(string p) { Host.Say(p); return Host.Read(p) + Host.Count(Arg(), Arg()); } public static void Main() { } }"],
            referenceSources: ["public static class Host { public static string Read(string path) { return \"\"; } public static int Count(int a, int b) { return 0; } public static void Say(string text) { } }"]);
        Assert.Empty(export.Diagnostics);
        foreach (var c in export.Classes)
        {
            foreach (var m in c.Methods)
            {
                if (export.Labels.Name(c.Id) != "P" || export.Labels.Name(m.Id) != "F") continue;
                Assert.Equal("{ IlCallStat(IlHostCall(\"host.say\", [IlVar(\"p\")])); IlTemp(\"<t3>\", IlHostCall(\"host.read\", [IlVar(\"p\")]), \"string\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg\", []), \"int\"); IlTemp(\"<t2>\", IlHostCall(\"host.count\", [IlVar(\"<t0>\"), IlVar(\"<t1>\")]), \"int\"); IlReturn(IlBin(Concat, IlBin(Coalesce, IlVar(\"<t3>\"), IlLit(String, \"\")), IlCall(\"IntToString\", [IlVar(\"<t2>\")]))) }", IlNodes.Dump(m.Body, export.Labels));
            }
        }
    }

    // ---- out arguments ----

    private const string Outs = """
        using System;
        using System.Collections.Generic;
        public class Box
        {
            public int F;
            public bool Get(int k, out int v) { v = F + k; return v > 0; }
            public void Two(out int a, out string b) { a = 1; b = "x"; }
        }
        public static class P
        {
            static int Arg() { return 1; }
            static bool Div(int a, int b, out int q, out int r) { q = 0; r = 0; if (b == 0) return false; q = a / b; r = a % b; if (q > r) q += r; return true; }
            public static int TryGet(Dictionary<string, int> d, string k) { if (d.TryGetValue(k, out var v) && v > 0) return v; return 0; }
            public static int Parse(string s) { int n; if (!int.TryParse(s, out n)) n = -1; float.TryParse(s, out float f); return n; }
            public static int OfObject(Box b) { if (b.Get(Arg(), out int v)) return v; return 0; }
            public static string Dropped(Box b) { b.Two(out _, out var s); return s; }
            public static int ReadThenOut(int y) { int x = y; return x + (Div(x, 2, out x, out var r) ? x : r); }
            public static int InALoop(int y) { int x = y; while (Div(x, 2, out x, out _)) { } return x; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheOutsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Outs));
    }

    // A call with out arguments is one statement that writes the value of the call and the out values. `out var` declares its local before the statement
    [Fact]
    public void ACallWithOutArguments_IsAMultipleAssignment()
    {
        Assert.Equal("{ IlLocal(\"v\", null, \"int\"); IlLocal(\"<t0>\", null, \"bool\"); IlCallOut([IlVar(\"<t0>\"), IlVar(\"v\")], IlCall(\"DictTryGet\", [IlVar(\"d\"), IlVar(\"k\"), IlLit(Int, 0)])); IlIf([(IlBin(And, IlVar(\"<t0>\"), IlBin(Gt, IlVar(\"v\"), IlLit(Int, 0))), { IlReturn(IlVar(\"v\")) })], null); IlReturn(IlLit(Int, 0)) }", Body(Outs, "TryGet"));
        Assert.Equal("{ IlLocal(\"n\", null, \"int\"); IlLocal(\"<t0>\", null, \"bool\"); IlCallOut([IlVar(\"<t0>\"), IlVar(\"n\")], IlCall(\"IntTryParse\", [IlVar(\"s\"), IlLit(Int, 0)])); IlIf([(IlUn(Not, IlVar(\"<t0>\")), { IlAssign(IlVar(\"n\"), IlUn(Neg, IlLit(Int, 1))) })], null); IlLocal(\"f\", null, \"float\"); IlLocal(\"<t1>\", null, \"bool\"); IlCallOut([IlVar(\"<t1>\"), IlVar(\"f\")], IlCall(\"FloatTryParse\", [IlVar(\"s\"), IlLit(Float, 0.0)])); IlReturn(IlVar(\"n\")) }", Body(Outs, "Parse"));
    }

    // The receiver is checked at the call, after the arguments. A discard is a temporary nothing reads, and a call that gives no value has no target for it
    [Fact]
    public void ACallWithOutArguments_OfAMethodOfTheProgram()
    {
        Assert.Equal("{ IlLocal(\"v\", null, \"int\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlLocal(\"<t1>\", null, \"bool\"); IlCallOut([IlVar(\"<t1>\"), IlVar(\"v\")], IlInvoke(IlNonNull(IlVar(\"b\")), \"Get(int,out int)\", [IlVar(\"<t0>\")])); IlIf([(IlVar(\"<t1>\"), { IlReturn(IlVar(\"v\")) })], null); IlReturn(IlLit(Int, 0)) }", Body(Outs, "OfObject"));
        Assert.Equal("{ IlLocal(\"s\", null, \"string\"); IlLocal(\"<t0>\", null, \"int\"); IlCallOut([IlVar(\"<t0>\"), IlVar(\"s\")], IlInvoke(IlNonNull(IlVar(\"b\")), \"Two(out int,out string)\", [])); IlReturn(IlVar(\"s\")) }", Body(Outs, "Dropped"));
    }

    // A local an out argument writes inside an expression is unstable: a read before the call goes to a temporary
    [Fact]
    public void AReadBeforeAnOutArgumentWritesTheLocal_GoesToATemporary()
    {
        Assert.Equal("{ IlLocal(\"x\", IlVar(\"y\"), \"int\"); IlLocal(\"r\", null, \"int\"); IlTemp(\"<t1>\", IlVar(\"x\"), \"int\"); IlLocal(\"<t0>\", null, \"bool\"); IlCallOut([IlVar(\"<t0>\"), IlVar(\"x\"), IlVar(\"r\")], IlStaticCall(\"P\", \"Div(int,int,out int,out int)\", [IlVar(\"x\"), IlLit(Int, 2)])); IlReturn(IlBin(AddNum, IlVar(\"<t1>\"), IlTernary(IlVar(\"<t0>\"), IlVar(\"x\"), IlVar(\"r\")))) }", Body(Outs, "ReadThenOut"));
        Assert.Equal("{ IlLocal(\"x\", IlVar(\"y\"), \"int\"); IlLoop(L0, { IlLocal(\"<t0>\", null, \"int\"); IlLocal(\"<t1>\", null, \"bool\"); IlCallOut([IlVar(\"<t1>\"), IlVar(\"x\"), IlVar(\"<t0>\")], IlStaticCall(\"P\", \"Div(int,int,out int,out int)\", [IlVar(\"x\"), IlLit(Int, 2)])); IlIf([(IlUn(Not, IlVar(\"<t1>\")), { IlLeave(L0) })], null) }); IlReturn(IlVar(\"x\")) }", Body(Outs, "InALoop"));
    }

    // An out argument that is not a local is a form the compile stops
    [Theory]
    [InlineData("class C { public int X; } static bool F(Dictionary<string, int> d, C c) { return d.TryGetValue(\"a\", out c.X); }", "out argument that is not a local")]
    public void WhatTheBoundTreeLacksOfOutArguments_SaysWhy(string member, string reason)
    {
        Assert.Equal(["unsupported syntax: " + reason], Refused(member + " public static void Main() { }"));
    }

    // ---- Function values ----

    private const string Functions = """
        using System;
        using System.Collections.Generic;
        public class Box
        {
            public Func<int, int> Fn;
        }
        public static class P
        {
            static int Arg() { return 1; }
            static int Twice(int v) { return v * 2; }
            static int Apply(Func<int, int> f, int v) { return f(v); }
            public static Func<int, int> Made(int n) { return v => v + n; }
            public static Func<int, int> Group() { return Twice; }
            public static Action<int> Dropped(List<int> l) { return v => l.Add(v); }
            public static Action Stats(Box b) { return () => { int k = Arg(); b.Fn = null; }; }
            public static int Called(Box b, Func<int, int> f) { return f(Arg()) + b.Fn(Arg()); }
            public static int WrittenInside(int x) { return x + Apply(v => { x = x + 1; return v; }, 1) + x; }
            public static int OnlyRead(int x) { x = x + 1; return x + Apply(v => v + x, 1); }
            public static int WrittenByAnother(int x) { Action up = () => { x++; }; Func<int, int> f = v => x + Arg() + v; up(); return f(1); }
            public static int Inside(Func<int, int> f) { Func<int, int> g = v => v + f(Arg()) / v; return g(2); }
            public static int Given(List<int> l, Comparison<int> order, Predicate<int> small) { l.Sort((a, b) => b - a); l.Sort(order); return l.FindIndex(small) + l.RemoveAll(v => v > Arg()); }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheFunctionsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Functions));
    }

    // A function value is a closure whose body is a body of its own, and a static method is a method group. Making one is not ordered against the other operands
    [Fact]
    public void AFunctionValue_IsAClosureOrAMethodGroup()
    {
        Assert.Contains("IlReturn(IlMakeClosure(IlLifted([\"v\"], { IlReturn(IlBin(AddNum, IlVar(\"v\"), IlCellVar(\"n\"))) })))", Body(Functions, "Made"));
        Assert.Contains("IlReturn(IlMethodGroup(\"P\", \"Twice(int)\"))", Body(Functions, "Group"));
        Assert.Contains("IlReturn(IlMakeClosure(IlLifted([\"v\"], { IlCallStat(IlCall(\"ListAdd\", [IlCellVar(\"l\"), IlVar(\"v\")])) })))", Body(Functions, "Dropped"));
        InOrder(Body(Functions, "Stats"), "IlMakeClosure(IlLifted([], { IlLocal(\"k\", " + Call, "IlAssign(IlField(IlNonNull(IlCellVar(\"b\")), \"Fn\"), IlLit(Null, null)) }))");
    }

    // The value called, then the arguments, then the call, which checks the value
    [Fact]
    public void ACallOfAFunctionValue_ChecksTheValueAfterTheArguments()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t3>\", IlDynCall(IlNonNull(IlVar(\"f\")), [IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"b\")), \"Fn\"), \"System.Func<int, int>\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t4>\", IlDynCall(IlNonNull(IlVar(\"<t1>\")), [IlVar(\"<t2>\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\"))) }", Body(Functions, "Called"));
    }

    // A local a function value writes can change at any call: a read before a call goes to a temporary, in the body that declares it and in a function value that reads it
    [Fact]
    public void ALocalAFunctionValueWrites_IsUnstable()
    {
        Assert.Equal("{ IlCellLocal(\"x\", IlVar(\"x\"), \"int\"); IlTemp(\"<t0>\", IlCellVar(\"x\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Apply(Func<int,int>,int)\", [IlMakeClosure(IlLifted([\"v\"], { IlAssign(IlCellVar(\"x\"), IlBin(AddNum, IlCellVar(\"x\"), IlLit(Int, 1))); IlReturn(IlVar(\"v\")) })), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlCellVar(\"x\"))) }", Body(Functions, "WrittenInside"));
        Assert.Equal("{ IlCellLocal(\"x\", IlVar(\"x\"), \"int\"); IlLocal(\"up\", IlMakeClosure(IlLifted([], { IlAssign(IlCellVar(\"x\"), IlBin(AddNum, IlCellVar(\"x\"), IlLit(Int, 1))) })), \"System.Action\"); IlLocal(\"f\", IlMakeClosure(IlLifted([\"v\"], { IlTemp(\"<t0>\", IlCellVar(\"x\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlVar(\"v\"))) })), \"System.Func<int, int>\"); IlCallStat(IlDynCall(IlNonNull(IlVar(\"up\")), [])); IlReturn(IlDynCall(IlNonNull(IlVar(\"f\")), [IlLit(Int, 1)])) }", Body(Functions, "WrittenByAnother"));
    }

    // A local that function values only read does not change while an expression of its body is evaluated
    [Fact]
    public void ALocalFunctionValuesOnlyRead_IsStable()
    {
        Assert.Equal("{ IlCellLocal(\"x\", IlVar(\"x\"), \"int\"); IlAssign(IlCellVar(\"x\"), IlBin(AddNum, IlCellVar(\"x\"), IlLit(Int, 1))); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Apply(Func<int,int>,int)\", [IlMakeClosure(IlLifted([\"v\"], { IlReturn(IlBin(AddNum, IlVar(\"v\"), IlCellVar(\"x\"))) })), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlCellVar(\"x\"), IlVar(\"<t0>\"))) }", Body(Functions, "OnlyRead"));
    }

    // The body of a function value is ordered as a body: its temporaries are its own statements, numbered on from those of the body around it
    [Fact]
    public void TheBodyOfAFunctionValue_IsOrderedAsABody()
    {
        Assert.Equal("{ IlCellLocal(\"f\", IlVar(\"f\"), \"System.Func<int, int>\"); IlLocal(\"g\", IlMakeClosure(IlLifted([\"v\"], { IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlDynCall(IlNonNull(IlCellVar(\"f\")), [IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t2>\", IlCall(\"IntDiv\", [IlVar(\"<t1>\"), IlVar(\"v\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"v\"), IlVar(\"<t2>\"))) })), \"System.Func<int, int>\"); IlReturn(IlDynCall(IlNonNull(IlVar(\"g\")), [IlLit(Int, 2)])) }", Body(Functions, "Inside"));
    }

    // A built-in that calls a function it is given checks the function where it is given. A function made in place is never null
    [Fact]
    public void AFunctionGivenToABuiltin_IsCheckedWhereItIsGiven()
    {
        InOrder(Body(Functions, "Given"), "IlCallStat(IlCall(\"ListSortBy\", [IlVar(\"l\"), IlMakeClosure(IlLifted([\"a\", \"b\"], { IlReturn(IlBin(Sub, IlVar(\"b\"), IlVar(\"a\"))) }))]))",
            "IlCallStat(IlCall(\"ListSortBy\", [IlVar(\"l\"), IlNonNull(IlVar(\"order\"))]))", "IlCall(\"ListFindIndex\", [IlVar(\"l\"), IlNonNull(IlVar(\"small\"))])", "IlCall(\"ListRemoveAll\", [IlVar(\"l\"), IlMakeClosure(IlLifted([\"v\"]");
    }

    // ---- Copies and elements of collections, foreach over sets and dictionaries, records, checked, do while, T? ----

    private const string More = """
        using System;
        using System.Collections.Generic;
        public enum K { A, B, C }
        public record Pt(int X, int Y);
        public class Bag { public K? Kind; public Bag Next; }
        public static class P
        {
            static int Arg() { return 1; }
            public static List<int> Copy(List<int> l, int[] a, Dictionary<string, int> d) { var c = new List<int>(l); c = new List<int>(a); return new List<int>(d.Values); }
            public static List<int> Elements(int x) { var a = new int[] { x, Arg() }; return new List<int> { x, Arg(), a[0] }; }
            public static int OverASet(HashSet<int> h) { int n = 0; foreach (var v in h) n += v; return n; }
            public static int OverPairs(Dictionary<string, int> d) { int n = 0; foreach (var kv in d) n += kv.Value + Arg() + kv.Key.Split(' ').Length; return n; }
            public static int OverKeys(Dictionary<string, int> d) { int n = 0; foreach (var k in d.Keys) n += d[k]; return n; }
            public static bool Same(Pt p, Pt q, List<int> l, List<int> m) { return p == q || p != q && l == m || l != m; }
            public static int Checked(int a, int b) { return checked(a + b * -a) + unchecked(a + b) - checked(a - b); }
            public static int Repeat(int x) { do { x++; } while (x < 10); return x; }
            public static int RepeatWithStatements(Bag b, int x) { do { x++; } while (x / Arg() + Arg() < 20); return x; }
            public static K? Wrapped(int v) { if (v > 2) return null; return v > 0 ? K.B : K.C; }
            public static int Held(Bag b, K? k) { if (k == null || !b.Kind.HasValue) return 0; b.Kind = K.A; return (int)k.Value + Arg(); }
            public static Bag Null() { return (Bag)null; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheMoreProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(More));
    }

    [Fact]
    public void ANewListOfTheElementsOfACollection_IsACopy()
    {
        Assert.Equal("{ IlLocal(\"c\", IlCall(\"ListCopy\", [IlVar(\"l\")]), \"System.Collections.Generic.List<int>\"); IlAssign(IlVar(\"c\"), IlCall(\"ListCopy\", [IlVar(\"a\")])); IlTemp(\"<t0>\", IlCall(\"DictValues\", [IlVar(\"d\")]), \"System.Collections.Generic.Dictionary<string, int>.ValueCollection\"); IlReturn(IlCall(\"ListCopy\", [IlVar(\"<t0>\")])) }", Body(More, "Copy"));
    }

    // The elements are operands in order: one read before a call goes to a temporary
    [Fact]
    public void TheElementsOfANewListOrArray_AreInOrder()
    {
        Assert.Equal("{ IlLocal(\"<p0>\", IlNewArray(\"int\", IlLit(Int, 2)), \"int[]\"); IlAssign(IlIndex(IlVar(\"<p0>\"), IlLit(Int, 0)), IlVar(\"x\")); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"<p0>\"), IlLit(Int, 1)), IlVar(\"<t0>\")); IlLocal(\"a\", IlVar(\"<p0>\"), \"int[]\"); IlLocal(\"<p1>\", IlNewList(\"int\"), \"System.Collections.Generic.List<int>\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<p1>\"), IlVar(\"x\")])); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<p1>\"), IlVar(\"<t1>\")])); IlTemp(\"<t2>\", IlIndex(IlVar(\"a\"), IlLit(Int, 0)), \"int\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<p1>\"), IlVar(\"<t2>\")])); IlReturn(IlVar(\"<p1>\")) }", Body(More, "Elements"));
    }

    // A HashSet is walked over the List of the elements it has when the loop starts, the keys of a Dictionary over the copy the runtime gives,
    // and a Dictionary by the slots of its keys in the order they were added, skipping a removed one and checking its version at each step
    [Fact]
    public void Foreach_OverASetAndADictionary()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlCall(\"HashSetToList\", [IlVar(\"h\")]), \"System.Collections.Generic.List<int>\"); IlLocal(\"<p1>\", IlLen(IlVar(\"<p0>\")), \"int\"); IlLocal(\"<p2>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p2>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLocal(\"v\", IlCall(\"ListGet\", [IlVar(\"<p0>\"), IlVar(\"<p2>\")]), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"v\"))); IlAssign(IlVar(\"<p2>\"), IlBin(AddNum, IlVar(\"<p2>\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverASet"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlVar(\"d\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlLocal(\"<p1>\", IlCall(\"DictVersion\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p2>\", IlCall(\"DictUsed\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p3>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p3>\"), IlVar(\"<p2>\"))), { IlLeave(L0) })], null); IlLabeled(L1, { IlTemp(\"<t0>\", IlCall(\"DictLive\", [IlVar(\"<p0>\"), IlVar(\"<p3>\")]), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t0>\")), { IlLeave(L1) })], null); IlLocal(\"kv\", IlStructCopy(IlCall(\"DictPair\", [IlVar(\"<p0>\"), IlVar(\"<p3>\")]), False), \"System.Collections.Generic.KeyValuePair<string, int>\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t2>\", IlCall(\"StringSplit\", [IlField(IlVar(\"kv\"), \"Key\"), IlCall(\"CharToString\", [IlLit(Int, 32)])]), \"string[]\"); IlTemp(\"<t3>\", IlLen(IlVar(\"<t2>\")), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlBin(AddNum, IlBin(AddNum, IlField(IlVar(\"kv\"), \"Value\"), IlVar(\"<t1>\")), IlVar(\"<t3>\")))) }); IlAssign(IlVar(\"<p3>\"), IlBin(AddNum, IlVar(\"<p3>\"), IlLit(Int, 1))); IlCallStat(IlCall(\"DictCheck\", [IlVar(\"<p0>\"), IlVar(\"<p1>\")])) }) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverPairs"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlCall(\"DictKeys\", [IlVar(\"d\")]), \"System.Collections.Generic.Dictionary<string, int>.KeyCollection\"); IlLocal(\"<p1>\", IlLen(IlVar(\"<p0>\")), \"int\"); IlLocal(\"<p2>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p2>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLocal(\"k\", IlCall(\"ListGet\", [IlVar(\"<p0>\"), IlVar(\"<p2>\")]), \"string\"); IlTemp(\"<t0>\", IlCall(\"DictGet\", [IlVar(\"d\"), IlVar(\"k\")]), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"<t0>\"))); IlAssign(IlVar(\"<p2>\"), IlBin(AddNum, IlVar(\"<p2>\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverKeys"));
    }

    // == of two records is a call of the equality member of their class (!= of its inequality member), and == of two collections compares their identity
    [Fact]
    public void RecordsAndCollections_AreCompared()
    {
        InOrder(Body(More, "Same"), "IlStaticCall(\"Pt\", \"op_Equality\", [IlVar(\"p\"), IlVar(\"q\")])", "IlStaticCall(\"Pt\", \"op_Inequality\", [IlVar(\"p\"), IlVar(\"q\")])", "IlBin(Eq, IlVar(\"l\"), IlVar(\"m\"))", "IlBin(Ne, IlVar(\"l\"), IlVar(\"m\"))");
    }

    // + - * and the negation of ints fault on overflow in a checked context. One that can fault is ordered as an operand that acts
    [Fact]
    public void CheckedArithmetic_IsACallThatFaults()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlCall(\"CheckedNeg\", [IlVar(\"a\")]), \"int\"); IlTemp(\"<t1>\", IlCall(\"CheckedMul\", [IlVar(\"b\"), IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t2>\", IlCall(\"CheckedAdd\", [IlVar(\"a\"), IlVar(\"<t1>\")]), \"int\"); IlTemp(\"<t3>\", IlCall(\"CheckedSub\", [IlVar(\"a\"), IlVar(\"b\")]), \"int\"); IlReturn(IlBin(Sub, IlBin(AddNum, IlVar(\"<t2>\"), IlBin(AddNum, IlVar(\"a\"), IlVar(\"b\"))), IlVar(\"<t3>\"))) }", Body(More, "Checked"));
    }

    // A do is a loop whose test is last, where a continue goes. A condition that needs statements runs them there
    [Fact]
    public void DoWhile_IsALoopWithItsTestLast()
    {
        Assert.Equal("{ IlLoop(L0, { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"x\"), IlLit(Int, 10))), { IlLeave(L0) })], null) }); IlReturn(IlVar(\"x\")) }", Body(More, "Repeat"));
        Assert.Equal("{ IlLoop(L0, { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlCall(\"IntDiv\", [IlVar(\"x\"), IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Lt, IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\")), IlLit(Int, 20))), { IlLeave(L0) })], null) }); IlReturn(IlVar(\"x\")) }", Body(More, "RepeatWithStatements"));
    }

    // A T? is a value in a wrap or null. Its value faults when it has none, so it is an operand that acts
    [Fact]
    public void ANullableValue_IsWrappedTestedAndRead()
    {
        InOrder(Body(More, "Wrapped"), "IlReturn(IlLit(Null, null))", "IlReturn(IlNullableWrap(IlTernary(IlBin(Gt, IlVar(\"v\"), IlLit(Int, 0)), IlLit(Int, 1), IlLit(Int, 2)), \"K\"))");
        Assert.Equal("{ IlLabeled(L0, { IlLabeled(L1, { IlIf([(IlUn(Not, IlNullableHasValue(IlVar(\"k\"))), { IlLeave(L1) })], null); IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Kind\"), \"K?\"); IlIf([(IlUn(Not, IlUn(Not, IlNullableHasValue(IlVar(\"<t0>\")))), { IlLeave(L0) })], null) }); IlScope({ IlReturn(IlLit(Int, 0)) }) }); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Kind\"), IlNullableWrap(IlLit(Int, 0), \"K\")); IlTemp(\"<t1>\", IlNullableValue(IlVar(\"k\")), \"K\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t1>\"), IlVar(\"<t2>\"))) }", Body(More, "Held"));
        Assert.Contains("IlReturn(IlRefCast(IlLit(Null, null), \"Bag\"))", Body(More, "Null"));
    }

    // ---- Every kind of body: expression bodies, initial values, default values, top-level statements ----

    private const string Kinds = """
        using System;
        using System.Collections.Generic;
        public class C
        {
            public int A;
            public static int Count = P.Arg() + P.Arg();
            public List<int> Items = new List<int> { 1, 2 };
            public Func<int, int> Inc = v => v + 1;
            public string Name { get; set; } = "n" + 1;
            public C Next = null;
            public int Twice => A * 2;
            public int Prop { get => A + P.Arg(); set => A = value; }
            public C(int x) => A = x;
            public int Sum(int k = 5, string s = null, C c = null) => A + k;
            public void Bump() => A++;
            public void Call() => Bump();
            public bool Try(string s, out int n) => int.TryParse(s, out n) && n > A;
            public void Give(out int n) => n = A;
            public static C operator +(C a, C b) => new C(a.A + b.A);
        }
        public static class P
        {
            public static int Arg() { return 1; }
            public static void Main() { }
        }
        """;

    // 12 bodies (2 accessors of Prop, Twice, the constructor, 5 methods, the operator, Arg, Main), 5 initial values and 3 default values
    [Fact]
    public void EveryKindOfBody_HasIl()
    {
        var export = Exported(Kinds);
        AssertEveryBodyHasIl(export);
        var c = export.Classes.Single(x => export.Labels.Name(x.Id) == "C");
        // The initial values of Count, Items, Inc, Name and Next
        Assert.Equal(5, c.Fields.Count(f => f.Init != null));
        // The default values of k, s and c
        Assert.Equal(3, c.Methods.Single(m => export.Labels.ShortName(m.Id) == "Sum").ParameterDefaults.Count(d => d != null));
    }

    private static ExMethod MethodOf(ExportResult export, string type, string name)
    {
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != type) continue;
            foreach (var m in c.Methods)
            {
                if (export.Labels.ShortName(m.Id) == name || export.Labels.Name(m.Id) == name) return m;
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + name);
    }

    // A body that is one expression returns its value, or for a member that gives none is the expression as a statement. It is ordered as any body
    [Fact]
    public void ABodyThatIsOneExpression_IsAReturnOrAStatement()
    {
        var export = Exported(Kinds);
        Assert.Equal("{ IlReturn(IlBin(Mul, IlField(IlVar(\"<this>\"), \"A\"), IlLit(Int, 2))) }", IlNodes.Dump(MethodOf(export, "C", "get_Twice").Body, export.Labels));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlVar(\"<this>\"), \"A\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", IlNodes.Dump(MethodOf(export, "C", "get_Prop").Body, export.Labels));
        Assert.Equal("{ IlAssign(IlField(IlVar(\"<this>\"), \"A\"), IlVar(\"value\")) }", IlNodes.Dump(MethodOf(export, "C", "set_Prop").Body, export.Labels));
        Assert.Equal("{ IlAssign(IlField(IlVar(\"<this>\"), \"A\"), IlBin(AddNum, IlField(IlVar(\"<this>\"), \"A\"), IlLit(Int, 1))) }", IlNodes.Dump(MethodOf(export, "C", "Bump").Body, export.Labels));
        Assert.Equal("{ IlCallStat(IlInvoke(IlVar(\"<this>\"), \"Bump()\", [])) }", IlNodes.Dump(MethodOf(export, "C", "Call").Body, export.Labels));
        Assert.Equal("{ IlLocal(\"<t0>\", null, \"bool\"); IlCallOut([IlVar(\"<t0>\"), IlVar(\"n\")], IlCall(\"IntTryParse\", [IlVar(\"s\"), IlLit(Int, 0)])); IlReturn(IlBin(And, IlVar(\"<t0>\"), IlBin(Gt, IlVar(\"n\"), IlField(IlVar(\"<this>\"), \"A\")))) }", IlNodes.Dump(MethodOf(export, "C", "Try").Body, export.Labels));
        Assert.Equal("{ IlAssign(IlVar(\"n\"), IlField(IlVar(\"<this>\"), \"A\")) }", IlNodes.Dump(MethodOf(export, "C", "Give").Body, export.Labels));
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) == "C") Assert.Equal("{ IlAssign(IlField(IlVar(\"<this>\"), \"A\"), IlVar(\"x\")) }", IlNodes.Dump(c.Ctors[0].Body, export.Labels));
        }
    }

    // An initial value is the body that returns it: one the order pass needs statements for has them before the return. A default value is one expression
    [Fact]
    public void AnInitialValue_IsABody_AndADefaultValue_IsAnExpression()
    {
        var export = Exported(Kinds);
        var inits = new Dictionary<string, string>();
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != "C") continue;
            foreach (var f in c.Fields) inits[export.Labels.Name(f.Id)] = f.Init != null ? IlShape.InPlace(export, IlNodes.Dump(f.Init, export.Labels)) : "";
        }
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", inits["Count"]);
        Assert.Equal("{ IlLocal(\"<p0>\", IlNewList(\"int\"), \"System.Collections.Generic.List<int>\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<p0>\"), IlLit(Int, 1)])); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<p0>\"), IlLit(Int, 2)])); IlReturn(IlVar(\"<p0>\")) }", inits["Items"]);
        Assert.Equal("{ IlReturn(IlMakeClosure(IlLifted([\"v\"], { IlReturn(IlBin(AddNum, IlVar(\"v\"), IlLit(Int, 1))) }))) }", inits["Inc"]);
        Assert.Equal("{ IlReturn(IlBin(Concat, IlLit(String, \"n\"), IlCall(\"IntToString\", [IlLit(Int, 1)]))) }", inits["Name"]);
        Assert.Equal("{ IlReturn(IlLit(Null, null)) }", inits["Next"]);
        Assert.Equal("", inits["A"]);
        var defaults = MethodOf(export, "C", "Sum").ParameterDefaults;
        Assert.Equal(["IlLit(Int, 5)", "IlLit(Null, null)", "IlLit(Null, null)"], defaults.Select(d => IlNodes.Dump(d!, export.Labels)).ToList());
    }

    // The top-level statements are one body
    [Fact]
    public void TheTopLevelStatements_AreOneBody()
    {
        var export = Exported("""
            using System;
            int x = Q.Arg();
            Func<int, int> twice = v => v * 2 + x;
            Console.WriteLine(x + twice(Q.Arg()));
            public static class Q { public static int Arg() { return 1; } }
            """);
        InOrder(IlShape.InPlace(export, IlNodes.Dump(MethodOf(export, "TopLevel", "Main").Body, export.Labels)), "IlCellLocal(\"x\", IlStaticCall(\"Q\", \"Arg()\", [])", "IlLocal(\"twice\", IlMakeClosure(IlLifted([\"v\"]", "IlDynCall(IlNonNull(IlVar(\"twice\"))");
    }

    // ---- Structs: places, copies, and the order of the operands of a place ----

    private const string Structs = """
        using System;
        using System.Collections.Generic;
        public struct V
        {
            public int X;
            public V(int x) { X = x; }
            public int Bump(int d) { X += d; return X; }
            public readonly int Twice() { return X * 2; }
            public int P { get { return X; } set { X = value; } }
        }
        public struct Seg { public V A; public V B; }
        public record struct RP(int A, int B);
        public class Holder { public V Val; public Seg S; public readonly V Fixed; public V Auto { get; set; } public V[] Arr = new V[2]; public List<V> Items = new List<V>(); }
        public static class P
        {
            static int Arg() { return 1; }
            static V Echo(V v) { return v; }
            public static V Copies(Holder h, V a) { var b = a; h.Val = b; h.Arr[0] = h.Val; var c = Echo(a); return h.Val; }
            public static int Fresh(Holder h) { var a = new V(1); h.Val = default(V); var t = (a, 2); return t.Item2; }
            public static int Places(Holder h, V a) { a.X = 1; h.Val.X = Arg(); h.S.A.X += 2; h.Arr[0].X = Arg(); return a.X; }
            public static int Calls(Holder h, V a) { return a.Bump(Arg()) + h.Val.Bump(Arg()) + h.Arr[1].Bump(Arg()); }
            public static int OnValues(Holder h) { return h.Items[0].Bump(1) + h.Auto.Bump(2) + h.Fixed.Bump(3) + Echo(h.Val).Bump(4); }
            public static int Props(Holder h, V a) { a.P = 3; h.Val.P = Arg(); return a.P + h.Val.P; }
            public static int Unstable(V a) { return a.X + a.Bump(1); }
            public static int Stable(V a) { return a.X + a.Twice() + Arg(); }
            public static bool Same(RP p, RP q) { return p == q || p != (q with { A = 3 }); }
            public static int Loop(List<V> l) { int n = 0; foreach (var v in l) n += v.X; return n; }
            public static Func<V, int> Fn() { return v => v.X; }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheStructsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Structs));
    }

    // A value that goes into a place, to a parameter or out of a function is copied; the result of a call too
    [Fact]
    public void AStructIsCopied_AtACopyPoint()
    {
        var body = Body(Structs, "Copies");
        Assert.Equal("{ IlLocal(\"b\", IlStructCopy(IlVar(\"a\"), False), \"V\"); IlAssign(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), IlStructCopy(IlVar(\"b\"), False)); IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlTemp(\"<t1>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlAssign(IlIndex(IlVar(\"<t0>\"), IlLit(Int, 0)), IlStructCopy(IlVar(\"<t1>\"), False)); IlLocal(\"c\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"a\"), False)]), False), \"V\"); IlReturn(IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False)) }", body);
        Assert.Contains("IlReturn(IlStructCopy(IlVar(\"v\"), False))", Body(Structs, "Echo"));
    }

    // A new value is not copied: a constructor, a default value, a tuple. An element of a tuple is a copy point
    [Fact]
    public void ANewStruct_IsNotCopied()
    {
        var body = Body(Structs, "Fresh");
        Assert.Contains("IlLocal(\"a\", IlStaticCall(\"V\", \"new(int)\", [IlLit(Int, 1)]), \"V\")", body);
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), IlNewObj(\"V\", [], \"new\"))", body);
        Assert.Contains("IlStaticCall(\"System.ValueTuple<V,int>\", \"new(V,int)\", [IlStructCopy(IlVar(\"a\"), False), IlLit(Int, 2)])", body);
    }

    // A field of a struct in a variable is a place. The object the struct is in is checked before the value, and an element of an array it is in is read before the value
    [Fact]
    public void AFieldOfAStruct_IsAPlace_FoundBeforeTheValue()
    {
        var body = Body(Structs, "Places");
        Assert.Contains("IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1))", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"<t0>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"<t0>\")), \"Val\"), \"X\"), IlVar(\"<t1>\")); IlLocal(\"<t2>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t3>\", IlStructCopy(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"<t3>\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"<t4>\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), null); IlTemp(\"<t5>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), \"X\"), IlVar(\"<t5>\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"<t0>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"<t0>\")), \"Val\"), \"X\"), IlVar(\"<t1>\")); IlLocal(\"<t2>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t3>\", IlStructCopy(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"<t3>\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"<t4>\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), null); IlTemp(\"<t5>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), \"X\"), IlVar(\"<t5>\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"<t0>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"<t0>\")), \"Val\"), \"X\"), IlVar(\"<t1>\")); IlLocal(\"<t2>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t3>\", IlStructCopy(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"<t2>\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"<t3>\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"<t4>\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), null); IlTemp(\"<t5>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"<t4>\"), IlLit(Int, 0)), \"X\"), IlVar(\"<t5>\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
    }

    // A method called on a variable takes the variable: the operands of the place, then the arguments
    [Fact]
    public void AMethodOfAStruct_IsCalledOnTheVariable()
    {
        var body = Body(Structs, "Calls");
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"a\")), IlVar(\"<t0>\")]), \"int\"); IlTemp(\"<t1>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t2>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t4>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlField(IlNonNull(IlVar(\"<t1>\")), \"Val\")), IlVar(\"<t2>\")]), \"int\"); IlLocal(\"<t5>\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"<t5>\"), IlLit(Int, 1)), null); IlTemp(\"<t6>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"<t7>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlIndex(IlVar(\"<t5>\"), IlLit(Int, 1))), IlVar(\"<t6>\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\")), IlVar(\"<t7>\"))) }", body);
        var props = Body(Structs, "Props");
        Assert.Equal("{ IlCallStat(IlStaticCall(\"V\", \"set_P\", [IlByRef(IlVar(\"a\")), IlLit(Int, 3)])); IlTemp(\"<t0>\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlStaticCall(\"V\", \"set_P\", [IlByRef(IlField(IlNonNull(IlVar(\"<t0>\")), \"Val\")), IlVar(\"<t1>\")])); IlTemp(\"<t2>\", IlStaticCall(\"V\", \"get_P\", [IlByRef(IlVar(\"a\"))]), \"int\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"get_P\", [IlByRef(IlField(IlNonNull(IlVar(\"h\")), \"Val\"))]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t2>\"), IlVar(\"<t3>\"))) }", props);
    }

    // Called on a value (an element of a List, an auto property, a readonly field, the result of a call) it takes a copy
    [Fact]
    public void AMethodOfAStruct_IsCalledOnACopyOfAValue()
    {
        var body = Body(Structs, "OnValues");
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"<t1>\", IlStructCopy(IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlLit(Int, 0)]), False), \"V\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t1>\")), IlLit(Int, 1)]), \"int\"); IlTemp(\"<t2>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"<t4>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t2>\")), IlLit(Int, 2)]), \"int\"); IlTemp(\"<t5>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"<t6>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t5>\")), IlLit(Int, 3)]), \"int\"); IlTemp(\"<t7>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"<t8>\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"<t7>\"), False)]), False), \"V\"); IlTemp(\"<t9>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t8>\")), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\")), IlVar(\"<t6>\")), IlVar(\"<t9>\"))) }", body);
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"<t1>\", IlStructCopy(IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlLit(Int, 0)]), False), \"V\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t1>\")), IlLit(Int, 1)]), \"int\"); IlTemp(\"<t2>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"<t4>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t2>\")), IlLit(Int, 2)]), \"int\"); IlTemp(\"<t5>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"<t6>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t5>\")), IlLit(Int, 3)]), \"int\"); IlTemp(\"<t7>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"<t8>\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"<t7>\"), False)]), False), \"V\"); IlTemp(\"<t9>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t8>\")), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\")), IlVar(\"<t6>\")), IlVar(\"<t9>\"))) }", body);
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"<t1>\", IlStructCopy(IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlLit(Int, 0)]), False), \"V\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t1>\")), IlLit(Int, 1)]), \"int\"); IlTemp(\"<t2>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"<t4>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t2>\")), IlLit(Int, 2)]), \"int\"); IlTemp(\"<t5>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"<t6>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t5>\")), IlLit(Int, 3)]), \"int\"); IlTemp(\"<t7>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"<t8>\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"<t7>\"), False)]), False), \"V\"); IlTemp(\"<t9>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t8>\")), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\")), IlVar(\"<t6>\")), IlVar(\"<t9>\"))) }", body);
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"<t1>\", IlStructCopy(IlCall(\"ListGet\", [IlVar(\"<t0>\"), IlLit(Int, 0)]), False), \"V\"); IlTemp(\"<t3>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t1>\")), IlLit(Int, 1)]), \"int\"); IlTemp(\"<t2>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"<t4>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t2>\")), IlLit(Int, 2)]), \"int\"); IlTemp(\"<t5>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"<t6>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t5>\")), IlLit(Int, 3)]), \"int\"); IlTemp(\"<t7>\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"<t8>\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"<t7>\"), False)]), False), \"V\"); IlTemp(\"<t9>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"<t8>\")), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"<t3>\"), IlVar(\"<t4>\")), IlVar(\"<t6>\")), IlVar(\"<t9>\"))) }", body);
    }

    // A local is not stable when a method that can change it is called on it inside an expression. A readonly method changes nothing
    [Fact]
    public void AStructLocalAMethodCanChange_IsUnstable()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlVar(\"a\"), \"X\"), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"V\", \"Bump(int)\", [IlByRef(IlVar(\"a\")), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", Body(Structs, "Unstable"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"V\", \"Twice()\", [IlByRef(IlVar(\"a\"))]), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlField(IlVar(\"a\"), \"X\"), IlVar(\"<t0>\")), IlVar(\"<t1>\"))) }", Body(Structs, "Stable"));
    }

    // The equality of a record struct is a function of the type (and != one of its own), and a with copies its source
    [Fact]
    public void ARecordStruct_IsComparedByItsMembers()
    {
        Assert.Equal("{ IlLocal(\"<t0>\", IlStaticCall(\"RP\", \"op_Equality\", [IlVar(\"p\"), IlVar(\"q\")]), \"bool\"); IlIf([(IlUn(Not, IlVar(\"<t0>\")), { IlLocal(\"<p0>\", IlStructCopy(IlVar(\"q\"), False), \"RP\"); IlAssign(IlField(IlVar(\"<p0>\"), \"A\"), IlLit(Int, 3)); IlAssign(IlVar(\"<t0>\"), IlStaticCall(\"RP\", \"op_Inequality\", [IlVar(\"p\"), IlVar(\"<p0>\")])) })], null); IlReturn(IlVar(\"<t0>\")) }", Body(Structs, "Same"));
    }

    // The variable of a foreach takes a copy of the element where the body starts, and the parameter of a function value takes the value as the caller passed it, which the body copies first
    [Fact]
    public void AnElementTheRuntimePasses_IsCopiedWhereTheBodyStarts()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlScope({ IlLocal(\"<p0>\", IlVar(\"l\"), \"System.Collections.Generic.List<V>\"); IlLocal(\"<p1>\", IlLen(IlVar(\"<p0>\")), \"int\"); IlLocal(\"<p2>\", IlCall(\"ListVersion\", [IlVar(\"<p0>\")]), \"int\"); IlLocal(\"<p3>\", IlLit(Int, 0), \"int\"); IlLoop(L0, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"<p3>\"), IlVar(\"<p1>\"))), { IlLeave(L0) })], null); IlLocal(\"v\", IlStructCopy(IlCall(\"ListGet\", [IlVar(\"<p0>\"), IlVar(\"<p3>\")]), False), \"V\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlField(IlVar(\"v\"), \"X\"))); IlAssign(IlVar(\"<p3>\"), IlBin(AddNum, IlVar(\"<p3>\"), IlLit(Int, 1))); IlCallStat(IlCall(\"ListCheck\", [IlVar(\"<p0>\"), IlVar(\"<p2>\"), IlVar(\"<p1>\")])) }) }); IlReturn(IlVar(\"n\")) }", Body(Structs, "Loop"));
        Assert.Contains("IlMakeClosure(IlLifted([\"v\"], { IlAssign(IlVar(\"v\"), IlStructCopy(IlVar(\"v\"), False)); IlReturn(IlField(IlVar(\"v\"), \"X\")) }))", Body(Structs, "Fn"));
    }

    // ---- Generic bodies: type parameters, type arguments, default values ----

    private const string Generics = """
        using System;
        using System.Collections.Generic;
        public class Box<T> { public T Value; public Box(T v) { Value = v; } public static Box<T> Of(T v) { return new Box<T>(v); } public string Show() { return "" + Value; } }
        public static class P
        {
            public static T Id<T>(T x) { return x; }
            public static T Pick<T>(List<T> l, T d = default!) { return l.Count > 0 ? l[0] : d; }
            public static int Closed(List<int> l) { var b = Box<int>.Of(Id<int>(2)); b.Value = Pick(l); return b.Value + new Box<int>(3).Value; }
            public static T Make<T>() where T : new() { return new T(); }
            public static void Store<T>(Box<T> b, T[] a, T v) { b.Value = v; a[0] = v; b.Value = default!; }
            public static int Twice(this int x) { return x * 2; }
            public static int Extended(int n) { return n.Twice() + P.Twice(n); }
            public static void Main() { }
        }
        """;

    private static string GenericBody(string type, string method)
    {
        var export = Exported(Generics);
        return IlNodes.Dump(MethodOf(export, type, method).Body, export.Labels);
    }

    [Fact]
    public void EveryBodyOfTheGenericsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Generics));
    }

    // A call that names a generic method or a member of a generic type is a call of the closed instance. An omitted argument of the type of a type parameter
    // is the default value of the type argument
    [Fact]
    public void ACallOfAGeneric_IsACallOfItsClosedInstance()
    {
        var body = GenericBody("P", "Closed");
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Id<int>(int)\", [IlLit(Int, 2)]), \"int\"); IlLocal(\"b\", IlStaticCall(\"Box<int>\", \"Of(int:!0)\", [IlVar(\"<t0>\")]), \"Box<int>\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Pick<int>(List<int>,int)\", [IlVar(\"l\"), IlLit(Int, 0)]), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlVar(\"<t1>\")); IlTemp(\"<t2>\", IlField(IlNonNull(IlVar(\"b\")), \"Value\"), \"int\"); IlTemp(\"<t3>\", IlField(IlNewObj(\"Box<int>\", [IlLit(Int, 3)], \"new(int)\"), \"Value\"), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t2>\"), IlVar(\"<t3>\"))) }", body);
        Assert.Contains("IlStaticCall(\"P\", \"Pick<int>(List<int>,int)\", [IlVar(\"l\"), IlLit(Int, 0)])", body);
        Assert.Contains("IlNewObj(\"Box<int>\", [IlLit(Int, 3)], \"new(int)\")", body);
    }

    // In a closed body a default value, a new value and the text of a value of a type parameter are those of the type argument
    [Fact]
    public void AValueOfATypeParameter_IsAValueOfTheTypeArgument()
    {
        var export = Exported(Generics + """
            public class Thing { }
            public static class Q
            {
                public static void Use(Box<int> b, int[] a, Box<string> s, string[] t) { P.Store(b, a, 1); P.Store(s, t, "x"); P.Make<Thing>(); b.Show(); s.Show(); }
            }
            """);
        Assert.Contains("IlReturn(IlNewObj(\"Thing\", [], \"new\"))", IlNodes.Dump(MethodOf(export, "P", "Make").Body, export.Labels));
        InOrder(IlNodes.Dump(MethodOf(export, "P", "Store<int>(Box<int>,int[],int)").Body, export.Labels), "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlVar(\"v\"))",
            "IlAssign(IlIndex(IlVar(\"a\"), IlLit(Int, 0)), IlVar(\"v\"))",
            "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlLit(Int, 0))");
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlLit(Null, null))", IlNodes.Dump(MethodOf(export, "P", "Store<string>(Box<string>,string[],string)").Body, export.Labels));
        Assert.Contains("IlCall(\"IntToString\", [IlField(IlVar(\"<this>\"), \"Value\")])", IlNodes.Dump(MethodOf(export, "Box<int>", "Show").Body, export.Labels));
        // A string is its own text, and the concatenation takes a null one as the empty text
        Assert.Contains("IlReturn(IlBin(Concat, IlLit(String, \"\"), IlField(IlVar(\"<this>\"), \"Value\")))", IlNodes.Dump(MethodOf(export, "Box<string>", "Show").Body, export.Labels));
    }

    // The same closed type is one type however the program names it, and a generic that nothing closes has no IL
    [Fact]
    public void AClosedInstance_IsMadeOnce_AndOnlyWhenNamed()
    {
        var export = Exported("""
            using System.Collections.Generic;
            public class Box<T> { public T Value = default!; public Box<T>? Next; }
            public class Unused<T> { public T Value = default!; }
            public static class P
            {
                public static Box<int> A() { return new Box<int>(); }
                public static List<Box<int>> B() { var l = new List<Box<int>>(); l.Add(A()); return l; }
                public static (int, Box<int>) C() { return (1, A()); }
                public static void Main() { }
            }
            """);
        var names = new List<string>();
        foreach (var c in export.Classes) names.Add(export.Labels.Name(c.Id));
        foreach (var st in export.Structs) names.Add(export.Labels.Name(st.Id));
        Assert.Equal(1, names.Count(n => n == "Box<int>"));
        Assert.Contains("System.ValueTuple<int,Box<int>>", names);
        Assert.DoesNotContain(names, n => n.StartsWith("Unused") || n == "Box");
    }

    // An extension method called on its first argument is the static call
    [Fact]
    public void AnExtensionMethod_IsAStaticCallWithTheReceiverFirst()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Twice(int)\", [IlVar(\"n\")]), \"int\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Twice(int)\", [IlVar(\"n\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"<t0>\"), IlVar(\"<t1>\"))) }", GenericBody("P", "Extended"));
    }

    // ---- `T?`, enums, text of any value, operators of the program, initializers, `?.`, patterns on values, deconstruction ----

    private const string Rest = """
        using System;
        using System.Collections.Generic;
        public enum Color { Red, Green, Blue }
        public enum Small : byte { A = 1, B = 2 }
        public struct V { public int X; public static V operator +(V a, V b) { return a; } public override string ToString() { return "v"; } }
        public class Box { public int F; public int? Opt; public Box Next; public int[] Arr = new int[2]; public V P; public List<int> Tags = new List<int>(); public int Get() { return F; } public override string ToString() { return "box"; } }
        public static class P
        {
            static int Arg() { return 1; }
            public static int? Lifted(int? a, int b) { return a + b; }
            public static bool Compared(int? a, int? b) { return a < b || a == b; }
            public static int Coalesced(int? a) { return a ?? Arg(); }
            public static int Fallback(int? a) { return a.GetValueOrDefault(Arg()); }
            public static void CoalesceAssign(Box b) { b.Opt ??= Arg(); }
            public static int Compare(Box b) { return b.F.CompareTo(Arg()); }
            public static Small Wrapped(Small s, int n) { s += 1; return (Small)n; }
            public static string Texts(V v, Box b, object o, int? n, Color c) { return "" + v + b + o + n + $"{c:D}{n,3}"; }
            public static V Added(V a, V b) { a += b; return a + b; }
            public static Box Made() { return new Box { F = Arg(), Tags = { 1 }, P = { X = 2 } }; }
            public static Dictionary<string, int> Pairs() { return new Dictionary<string, int> { { "a", Arg() } }; }
            public static HashSet<int> Set() { return new HashSet<int> { 1, Arg() }; }
            public static int? Linked(Box b) { return b?.Next?.F; }
            public static void LinkedCall(Box b) { b?.Next.Get(); }
            public static bool OnNullable(int? n) { return n is > 2 and not 5; }
            public static int Taken(int? n, V? v) { return n is int k && v is V w ? k + w.X : 0; }
            public static void Swap(Box b, int x) { (b.F, b.Arr[Arg()]) = (x, b.F); }
            public static void Main() { }
        }
        """;

    [Fact]
    public void EveryBodyOfTheRestProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Rest));
    }

    // An operator on a `T?` is the lifted operator on two `T?`; ?? reads its right side only when there is no value, and GetValueOrDefault evaluates its argument first
    [Fact]
    public void AnOperatorOnANullable_IsLifted()
    {
        Assert.Contains("IlReturn(IlLiftedBin(Add, IlVar(\"a\"), IlNullableWrap(IlVar(\"b\"), \"int\")))", Body(Rest, "Lifted"));
        Assert.Contains("IlBin(Or, IlLiftedBin(Lt, IlVar(\"a\"), IlVar(\"b\")), IlLiftedBin(Eq, IlVar(\"a\"), IlVar(\"b\")))", Body(Rest, "Compared"));
        Assert.Equal("{ IlLocal(\"<t0>\", null, \"int\"); IlIf([(IlNullableHasValue(IlVar(\"a\")), { IlAssign(IlVar(\"<t0>\"), IlNullableValue(IlVar(\"a\"))) })], { IlAssign(IlVar(\"<t0>\"), IlStaticCall(\"P\", \"Arg()\", [])) }); IlReturn(IlVar(\"<t0>\")) }", Body(Rest, "Coalesced"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNullableGetOrDefault(IlByRef(IlVar(\"a\")), IlVar(\"<t0>\"))) }", Body(Rest, "Fallback"));
    }

    // `x ??= v` evaluates and writes v only when x has no value
    [Fact]
    public void ACoalescingAssignment_WritesOnlyWhenThereIsNoValue()
    {
        var body = Body(Rest, "CoalesceAssign");
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Opt\"), \"int?\"); IlIf([(IlUn(Not, IlNullableHasValue(IlVar(\"<t0>\"))), { IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Opt\"), IlNullableWrap(IlVar(\"<t1>\"), \"int\")) })], null) }", body);
    }

    // A built-in method on a variable of a value type reads the variable after its argument
    [Fact]
    public void ABuiltinMethodOnAVariable_ReadsItAfterTheArgument()
    {
        Assert.Equal("{ IlTemp(\"<t0>\", IlNonNull(IlVar(\"b\")), \"Box\"); IlTemp(\"<t1>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlCall(\"CompareInt\", [IlByRef(IlField(IlNonNull(IlVar(\"<t0>\")), \"F\")), IlVar(\"<t1>\")])) }", Body(Rest, "Compare"));
    }

    // The numbers of an enum of a narrow type are wrapped to its range
    [Fact]
    public void AnEnumOfANarrowType_IsWrapped()
    {
        var body = Body(Rest, "Wrapped");
        Assert.Contains("IlAssign(IlVar(\"s\"), IlBin(BitAnd, IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1)), IlLit(Int, 255)))", body);
        Assert.Contains("IlReturn(IlBin(BitAnd, IlVar(\"n\"), IlLit(Int, 255)))", body);
    }

    // The text of a struct that declares ToString() is made on a copy, the text of an object that declares it is empty for null, and a `T?` and an object have the text of what they hold
    [Fact]
    public void TheTextOfAnyValue()
    {
        var body = Body(Rest, "Texts");
        Assert.Equal("{ IlLocal(\"<p0>\", IlStaticCall(\"V\", \"ToString()\", [IlStructCopy(IlVar(\"v\"), False)]), \"string\"); IlLocal(\"<b0>\", IlVar(\"b\"), \"Box\"); IlLocal(\"<t0>\", null, \"string\"); IlIf([(IlBin(Ne, IlVar(\"<b0>\"), IlLit(Null, null)), { IlAssign(IlVar(\"<t0>\"), IlInvoke(IlNonNull(IlVar(\"<b0>\")), \"ToString()\", [])) })], { IlAssign(IlVar(\"<t0>\"), IlLit(String, \"\")) }); IlLocal(\"<p1>\", IlVar(\"<t0>\"), \"string\"); IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"\"), IlTernary(IlBin(Ne, IlVar(\"<p0>\"), IlLit(Null, null)), IlVar(\"<p0>\"), IlLit(String, \"\"))), IlTernary(IlBin(Ne, IlVar(\"<p1>\"), IlLit(Null, null)), IlVar(\"<p1>\"), IlLit(String, \"\"))), IlCall(\"ValueToString\", [IlVar(\"o\")])), IlCall(\"ValueToString\", [IlVar(\"n\")])), IlBin(Concat, IlCall(\"FormatEnum\", [IlVar(\"c\"), IlLit(String, \"Color\"), IlLit(String, \"D\")]), IlCall(\"StringAlign\", [IlCall(\"ValueToString\", [IlVar(\"n\")]), IlLit(Int, 3)])))) }", body);
        InOrder(body, "IlCall(\"ValueToString\", [IlVar(\"o\")])", "IlCall(\"ValueToString\", [IlVar(\"n\")])", "IlCall(\"FormatEnum\", [IlVar(\"c\"), IlLit(String, \"Color\"), IlLit(String, \"D\")])",
            "IlCall(\"StringAlign\", [IlCall(\"ValueToString\", [IlVar(\"n\")]), IlLit(Int, 3)])");
    }

    // An operator the program declares is a call of its method, with the operands as arguments
    [Fact]
    public void AnOperatorOfTheProgram_IsACallOfItsMethod()
    {
        var body = Body(Rest, "Added");
        Assert.Contains("IlAssign(IlVar(\"a\"), IlStructCopy(IlStaticCall(\"V\", \"op_Addition(V,V)\", [IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)]), False))", body);
        Assert.Contains("IlReturn(IlStructCopy(IlStaticCall(\"V\", \"op_Addition(V,V)\", [IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)]), False))", body);
    }

    // An object with an initializer is the object in a temporary and one statement for each member, in order
    [Fact]
    public void AnInitializer_SetsTheMembersInOrder()
    {
        Assert.Equal("{ IlLocal(\"<b0>\", IlNewObj(\"Box\", [], \"new\"), \"Box\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"<b0>\")), \"F\"), IlVar(\"<t0>\")); IlTemp(\"<t1>\", IlField(IlNonNull(IlVar(\"<b0>\")), \"Tags\"), \"System.Collections.Generic.List<int>\"); IlCallStat(IlCall(\"ListAdd\", [IlVar(\"<t1>\"), IlLit(Int, 1)])); IlAssign(IlField(IlField(IlNonNull(IlVar(\"<b0>\")), \"P\"), \"X\"), IlLit(Int, 2)); IlReturn(IlVar(\"<b0>\")) }", Body(Rest, "Made"));
        Assert.Equal("{ IlLocal(\"<p0>\", IlNewDict(\"string\", \"int\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"DictAdd\", [IlVar(\"<p0>\"), IlLit(String, \"a\"), IlVar(\"<t0>\")])); IlReturn(IlVar(\"<p0>\")) }", Body(Rest, "Pairs"));
        Assert.Equal("{ IlLocal(\"<p0>\", IlNewHashSet(\"System.Collections.Generic.HashSet<int>\"), \"System.Collections.Generic.HashSet<int>\"); IlCallStat(IlCall(\"HashSetAdd\", [IlVar(\"<p0>\"), IlLit(Int, 1)])); IlTemp(\"<t0>\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"HashSetAdd\", [IlVar(\"<p0>\"), IlVar(\"<t0>\")])); IlReturn(IlVar(\"<p0>\")) }", Body(Rest, "Set"));
    }

    // `a?.b` evaluates a once and reads b under the test that a is not null. As a statement, a is held in a scope of its own
    [Fact]
    public void AConditionalAccess_IsATestOnTheReceiverHeldOnce()
    {
        Assert.Equal("{ IlLocal(\"<b0>\", IlVar(\"b\"), \"Box\"); IlLocal(\"<t0>\", null, \"int?\"); IlIf([(IlBin(Ne, IlVar(\"<b0>\"), IlLit(Null, null)), { IlLocal(\"<b1>\", IlField(IlNonNull(IlVar(\"<b0>\")), \"Next\"), \"Box\"); IlLocal(\"<t1>\", null, \"int?\"); IlIf([(IlBin(Ne, IlVar(\"<b1>\"), IlLit(Null, null)), { IlTemp(\"<t2>\", IlField(IlNonNull(IlVar(\"<b1>\")), \"F\"), \"int\"); IlAssign(IlVar(\"<t1>\"), IlNullableWrap(IlVar(\"<t2>\"), \"int\")) })], { IlAssign(IlVar(\"<t1>\"), IlLit(Null, null)) }); IlAssign(IlVar(\"<t0>\"), IlVar(\"<t1>\")) })], { IlAssign(IlVar(\"<t0>\"), IlLit(Null, null)) }); IlReturn(IlVar(\"<t0>\")) }", Body(Rest, "Linked"));
        Assert.Equal("{ IlScope({ IlLocal(\"<b0>\", IlVar(\"b\"), \"Box\"); IlIf([(IlBin(Ne, IlVar(\"<b0>\"), IlLit(Null, null)), { IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"<b0>\")), \"Next\"), \"Box\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"<t0>\")), \"Get()\", [])) })], null) }) }", Body(Rest, "LinkedCall"));
    }

    // A pattern on a `T?` is a lifted test, and a variable of a value type takes the value when the pattern matches
    [Fact]
    public void APatternOnANullable_IsALiftedTest()
    {
        Assert.Contains("IlReturn(IlBin(And, IlLiftedBin(Gt, IlVar(\"n\"), IlNullableWrap(IlLit(Int, 2), \"int\")), IlUn(Not, IlLiftedBin(Eq, IlVar(\"n\"), IlNullableWrap(IlLit(Int, 5), \"int\")))))", Body(Rest, "OnNullable"));
        var body = Body(Rest, "Taken");
        InOrder(body, "IlNullableHasValue(IlVar(\"n\"))", "IlAssign(IlVar(\"k\"), IlNullableValue(IlVar(\"n\")))", "IlNullableHasValue(IlVar(\"v\"))", "IlAssign(IlVar(\"w\"), IlStructCopy(IlNullableValue(IlVar(\"v\")), False))");
    }

    // A deconstruction evaluates the operands of its targets, then the right side into temporaries, then writes in order
    [Fact]
    public void ADeconstruction_EvaluatesTheTargetsThenTheValuesThenWrites()
    {
        InOrder(Body(Rest, "Swap"), "IlLocal(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\")", "IlLocal(\"<t1>\", " + Call, "IlLocal(\"<b0>\", IlVar(\"x\"), \"int\")",
            "IlLocal(\"<b1>\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\")", "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlVar(\"<b0>\"))",
            "IlAssign(IlIndex(IlVar(\"<t0>\"), IlVar(\"<t1>\")), IlVar(\"<b1>\"))");
    }

    // Forms that have a bound tree
    [Theory]
    [InlineData("static void G(Func<V, int> f) { } static void F() { G(v => v.X); }")]
    [InlineData("static V F(V[] a) { return a[0]; }")]
    [InlineData("static void F(List<V> l, V v) { l.Add(v); }")]
    [InlineData("static int F(Dictionary<int, int> d) { return d.Keys.Count; }")]
    [InlineData("static int F(List<V> l) { int n = 0; foreach (var v in l) n++; return n; }")]
    [InlineData("static int F(V v) { return v.X; }")]
    [InlineData("static bool F(Dictionary<string, V> d) { return d.TryGetValue(\"a\", out var v); }")]
    [InlineData("static string S() { return \"\"; } static Func<object> F() { return S; }")]
    [InlineData("static Func<V, int> F() { return v => v.X; }")]
    [InlineData("static V? F(V? v) { return v; }")]
    [InlineData("static List<V> F(List<V> l) { return new List<V>(l); }")]
    [InlineData("static string F(string s, int? n) { return s + n; }")]
    [InlineData("static string F(string s, int n) { return $\"{s}{n:D3}\"; }")]
    [InlineData("static string F(string s, int n) { return $\"{s,4}{n}\"; }")]
    [InlineData("static float F(float x) { return TinySystem.Math.Sqrt(x); }")]
    [InlineData("static float F(float x) { return (float)Math.Sqrt(x); }")]
    [InlineData("static void F(object o) { Console.WriteLine(o); }")]
    [InlineData("static string F(object o) { return \"\" + o; }")]
    [InlineData("static int F(int? a, int? b) { return (a + b).Value; }")]
    [InlineData("static bool F(int? a) { return a == 1; }")]
    [InlineData("static int F(int? a) { return a ?? 1; }")]
    [InlineData("static HashSet<int> F() { return new HashSet<int> { 1 }; }")]
    [InlineData("static char[] F() { return new char[] { 'a' }; }")]
    [InlineData("static bool F(object o) { return o is \"a\"; }")]
    [InlineData("static bool F(int n) { return n is var m && m > 0; }")]
    [InlineData("static bool F(int? n) { return n is 1; }")]
    [InlineData("class C { public int X; } interface I { } static bool F(I i) { return i is C and { X: 1 }; }")]
    [InlineData("static int F(string s) { switch (s) { case var t: return 1; } return 0; }")]
    [InlineData("static bool F(V v) { return v is { X: 1 }; }")]
    [InlineData("class C { public int X; } static C F() { return new C { X = 1 }; }")]
    [InlineData("static int F(List<int?> l) { return l.Count; }")]
    [InlineData("static int F(string s) { int n = 0; for (char c = 'a'; c < 'd'; c++) n++; return n; }")]
    [InlineData("static float F(List<int> l) { float n = 0f; foreach (float x in l) n += x; return n; }")]
    [InlineData("static bool F(List<int> l) { return l is { Count: 0 }; }")]
    public void AMember_HasIl(string member)
    {
        AssertEveryBodyHasIl(Exported(WithMembers(member + " public static void Main() { }")));
    }
}
