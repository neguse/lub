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
        foreach (var c in Exported(program).Classes)
        {
            foreach (var m in c.Methods)
            {
                if (c.Name == "P" && m.CsName == method) return IlNodes.Dump(m.Body);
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
            foreach (var m in c.Methods) Assert.True(m.Body != null || m.IsAbstract, c.Name + "." + m.Name);
            foreach (var k in c.Ctors) Assert.True(k.Body != null, c.Name + "." + k.Name);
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", body);
    }

    // The call is the first thing evaluated either way: nothing goes to a temporary
    [Fact]
    public void ACallBeforeAStableOperand_StaysInPlace()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"x\"))) }", Body("CallThenLocal"));
    }

    // The field is read after the call, so the call goes to a temporary
    [Fact]
    public void ACallBeforeARead_GoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body("CallThenRead"));
    }

    [Fact]
    public void TwoCalls_TheFirstGoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlCall(\"__tcs_idiv\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")])) }", Body("TwoCalls"));
    }

    // `o.F += v` reads o.F (and finds a null o) before v
    [Fact]
    public void CompoundAssignment_ReadsTheTargetBeforeTheValue()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body("Compound"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 2))) }", Body("CompoundOfLocal"));
    }

    // The receiver of the target is evaluated once
    [Fact]
    public void CompoundAssignment_EvaluatesTheReceiverOnce()
    {
        var body = Body("CompoundOfChain");
        Assert.Equal(1, body.Split("\"Next\"").Length - 1);
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Next\"), \"Box\"); IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"F\"), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"F\"), IlBin(Sub, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\"))) }", body);
    }

    [Fact]
    public void CompoundAssignment_OfAStaticField()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticField(\"Box\", \"Count\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))); IlTemp(\"__tcs_t2\", IlStaticField(\"Box\", \"Count\"), \"int\"); IlAssign(IlStaticField(\"Box\", \"Count\"), IlBin(AddNum, IlVar(\"__tcs_t2\"), IlLit(Int, 1))) }", Body("StaticCompound"));
    }

    // The statements of the right operand of && run only when the left operand is true
    [Fact]
    public void TheStatementsOfALazyOperand_GoUnderAnIf()
    {
        var body = Body("Lazy");
        Assert.Equal("{ IlLocal(\"__tcs_t2\", IlField(IlNonNull(IlVar(\"b\")), \"On\"), \"bool\"); IlIf([(IlVar(\"__tcs_t2\"), { IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"__tcs_t2\"), IlBin(Gt, IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")), IlLit(Int, 0))) })], null); IlReturn(IlVar(\"__tcs_t2\")) }", body);
    }

    // The statements of a loop condition run before every test
    [Fact]
    public void TheStatementsOfALoopCondition_RunEveryTime()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlWhile(IlLit(Bool, true), { IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")), IlVar(\"n\"))), { IlBreak() })], null); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlLit(Int, 1))) }, null); IlReturn(IlVar(\"n\")) }", Body("Loop"));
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

    private const string Element = "IlIndex(IlVar(\"a\"), IlVar(\"i\"), True)";

    [Fact]
    public void EveryBodyOfTheCollectionsProgram_HasIl()
    {
        AssertEveryBodyHasIl(Exported(Collections));
    }

    // An element read can fault (a null collection, an index out of range), so it acts: it goes to a temporary before a call
    [Fact]
    public void AnElementReadBeforeACall_GoesToATemporary()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Collections, "ReadThenCall"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Collections, "CallThenRead"));
    }

    // The receiver, then the index, then the read
    [Fact]
    public void AnElementRead_EvaluatesTheReceiverBeforeTheIndex()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True)) }", Body(Collections, "ReadOfCalls"));
    }

    // `a[i] = v` finds a null a and a bad i at the write, after v: the value stays in the write
    [Fact]
    public void AnElementWrite_FaultsAfterTheValue()
    {
        var write = Body(Collections, "Write");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), IlVar(\"__tcs_t0\")) }", write);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), IlVar(\"__tcs_t0\")) }", write);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\"), \"int[]\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True), IlVar(\"__tcs_t2\")) }", Body(Collections, "WriteOfField"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Map\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"k\"), False), IlVar(\"__tcs_t1\")) }", Body(Collections, "WriteToDictionary"));
    }

    // `a[i] += v` reads a[i] (and finds a null a, a bad i) before v
    [Fact]
    public void CompoundAssignmentOfAnElement_ReadsTheElementBeforeTheValue()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"i\"), True), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Collections, "Compound"));
        var locals = Body(Collections, "CompoundOfLocals");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), \"int\"); IlAssign(IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), IlBin(Mul, IlVar(\"__tcs_t0\"), IlLit(Int, 2))) }", locals);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), \"int\"); IlAssign(IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), IlBin(Mul, IlVar(\"__tcs_t0\"), IlLit(Int, 2))) }", locals);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlIndex(IlVar(\"d\"), IlVar(\"k\"), False), \"int\"); IlAssign(IlIndex(IlVar(\"d\"), IlVar(\"k\"), False), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))) }", Body(Collections, "Step"));
    }

    // The receiver and the index of the target are evaluated once, in order
    [Fact]
    public void CompoundAssignmentOfAnElement_EvaluatesTheReceiverAndTheIndexOnce()
    {
        var body = Body(Collections, "CompoundOfChain");
        Assert.Equal(1, body.Split("\"Items\"").Length - 1);
        Assert.Equal(2, body.Split(Call).Length - 1);
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlLocal(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t2\", IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True), \"int\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True), IlBin(Sub, IlVar(\"__tcs_t2\"), IlVar(\"__tcs_t3\"))) }", body);
    }

    // Count and Length find a null receiver themselves: they act, and have no IlNonNull
    [Fact]
    public void ABuiltinMember_IsReadByTheRuntime()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlLen(IlVar(\"l\")), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Collections, "Count"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\"), \"int[]\"); IlTemp(\"__tcs_t2\", IlLen(IlVar(\"__tcs_t0\")), \"int\"); IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"b\")), \"Map\"), \"System.Collections.Generic.Dictionary<string, int>\"); IlTemp(\"__tcs_t3\", IlCall(\"Dict.Count\", [IlVar(\"__tcs_t1\")]), \"int\"); IlTemp(\"__tcs_t4\", IlCall(\"TcsQueue.Count\", [IlVar(\"q\")]), \"int\"); IlTemp(\"__tcs_t5\", IlCall(\"TcsHashSet.Count\", [IlVar(\"h\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t2\"), IlVar(\"__tcs_t3\")), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t5\"))) }", Body(Collections, "Counts"));
    }

    // The receiver of a built-in method is evaluated before its arguments, and the method finds a null receiver after them
    [Fact]
    public void ABuiltinCall_EvaluatesTheReceiverBeforeTheArguments()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Items\"), \"System.Collections.Generic.List<int>\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"List.Add\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")])) }", Body(Collections, "Add"));
        var local = Body(Collections, "AddOfLocal");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"List.Add\", [IlVar(\"l\"), IlVar(\"__tcs_t0\")])) }", local);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"List.Add\", [IlVar(\"l\"), IlVar(\"__tcs_t0\")])) }", local);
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewObj(\"Bag\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")], \"new(int,int)\")) }", Body(Collections, "Make"));
        Assert.Equal("{ IlReturn(IlField(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new(int,int)\"), \"F\")) }", Body(Collections, "MakeAndRead"));
        Assert.Equal("{ IlReturn(IlInvoke(IlNewObj(\"Bag\", [IlLit(Int, 1), IlLit(Int, 2)], \"new(int,int)\"), \"Plus(int)\", [IlLit(Int, 3)])) }", Body(Collections, "MakeAndCall"));
        Assert.Contains("IlCallStat(IlNewObj(\"Plain\", [], \"new\"))", Body(Collections, "MakeAndDrop"));
    }

    [Fact]
    public void NewCollectionsAndArrays()
    {
        var body = Body(Collections, "Empty");
        Assert.Equal("{ IlLocal(\"l\", IlNewList(\"int\", []), \"System.Collections.Generic.List<int>\"); IlLocal(\"d\", IlNewDict(\"string\", \"int\", []), \"System.Collections.Generic.Dictionary<string, int>\"); IlLocal(\"h\", IlNewHashSet(\"System.Collections.Generic.HashSet<int>\"), \"System.Collections.Generic.HashSet<int>\"); IlLocal(\"q\", IlNewQueue(\"System.Collections.Generic.Queue<string>\"), \"System.Collections.Generic.Queue<string>\"); IlLocal(\"none\", IlLit(Null, null), \"System.Collections.Generic.List<Bag>\"); IlIf([(IlBin(And, IlBin(And, IlBin(And, IlBin(And, IlBin(Ne, IlVar(\"l\"), IlLit(Null, null)), IlBin(Ne, IlVar(\"d\"), IlLit(Null, null))), IlBin(Ne, IlVar(\"h\"), IlLit(Null, null))), IlBin(Ne, IlVar(\"q\"), IlLit(Null, null))), IlBin(Eq, IlVar(\"none\"), IlLit(Null, null))), { IlCallStat(IlCall(\"List.Clear\", [IlVar(\"l\")])) })], null); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewArray(\"float\", IlVar(\"__tcs_t0\"), IlLit(Float, 0.0))) }", body);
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

    // The collection is evaluated once, before the loop
    [Fact]
    public void Foreach_EvaluatesTheCollectionOnce()
    {
        var each = Body(Members, "Each");
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlForeachList(\"x\", IlVar(\"l\"), { IlIf([(IlBin(Eq, IlVar(\"x\"), IlLit(Int, 0)), { IlContinue() })], null); IlIf([(IlBin(Gt, IlVar(\"x\"), IlLit(Int, 8)), { IlBreak() })], null); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"x\"))) }); IlReturn(IlVar(\"n\")) }", each);
        InOrder(each, "IlForeachList(\"x\", IlVar(\"l\"), {", "IlContinue", "IlBreak", "IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"x\")))");
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Pair(int,int)\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")]), \"Shape[]\"); IlForeachList(\"s\", IlVar(\"__tcs_t2\"), { IlTemp(\"__tcs_t3\", IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"__tcs_t3\"))) }); IlReturn(IlVar(\"n\")) }", Body(Members, "EachOfCall"));
        Assert.Contains("IlForeachList(\"s\", IlVar(\"q\"), {", Body(Members, "EachOfQueue"));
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Members, "Get"));
        Assert.Contains("IlReturn(IlInvoke(IlNonNull(IlVar(\"s\")), \"get_Sides\", []))", Body(Members, "GetOfInterface"));
        foreach (var c in Exported(Members).Classes)
        {
            foreach (var m in c.Methods)
            {
                if (c.Name == "Shape" && m.CsName == "Own") InOrder(IlNodes.Dump(m.Body), "IlInvoke(IlVar(\"self\"), \"get_Sides\", [])", "IlInvoke(IlVar(\"self\"), \"get_Twice\", [])", "IlLit(Int, 8)");
            }
        }
    }

    // `o.P = v` calls set after v, and finds a null o at the call. `o.P += v` calls get (and finds a null o) before v, and evaluates o once.
    // The check of the receiver is the call's own, so the argument of set does nothing: a value that acts is in a temporary
    [Fact]
    public void APropertyWrite_IsACallOfSet_AfterTheValue()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"s\")), \"set_Sides\", [IlVar(\"__tcs_t0\")])) }", Body(Members, "Set"));
        var compound = Body(Members, "Compound");
        Assert.Equal(1, compound.Split("IlStaticCall(\"P\", \"S(Shape)\"").Length - 1);
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlStaticCall(\"P\", \"S(Shape)\", [IlVar(\"s\")]), \"Shape\"); IlTemp(\"__tcs_t1\", IlInvoke(IlNonNull(IlVar(\"__tcs_t0\")), \"get_Sides\", []), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"__tcs_t0\")), \"set_Sides\", [IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\"))])) }", compound);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"Shape\", \"get_Made\", []), \"int\"); IlCallStat(IlStaticCall(\"Shape\", \"set_Made\", [IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))])); IlTemp(\"__tcs_t1\", IlStaticCall(\"Shape\", \"get_Made\", []), \"int\"); IlCallStat(IlStaticCall(\"Shape\", \"set_Made\", [IlBin(AddNum, IlVar(\"__tcs_t1\"), IlLit(Int, 1))])) }", Body(Members, "Static"));
    }

    // A class where an interface is expected is the same object, seen as the interface
    [Fact]
    public void AClassAsAnInterface_IsAnUpcast()
    {
        InOrder(Body(Members, "Upcast"), "IlLocal(\"wide\", IlUpcast(IlVar(\"s\"))", "IlStaticCall(\"P\", \"Use(IShape)\", [IlUpcast(IlVar(\"s\"))])", "IlStaticCall(\"P\", \"Use(IShape)\", [IlVar(\"wide\")])");
    }

    // A null string is the empty string in a concatenation, and a number and a bool are written as text
    [Fact]
    public void AConcatenation_WritesItsOperandsAsText()
    {
        const string a = "IlParen(IlBin(Coalesce, IlVar(\"a\"), IlLit(String, \"\")))";
        Assert.Contains("IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, " + a + ", IlCall(\"__tcs_str\", [IlVar(\"n\")])), IlCall(\"__tcs_fstr\", [IlVar(\"f\")])), IlCall(\"__tcs_bstr\", [IlVar(\"on\")])), IlLit(String, \"!\")), IlBin(Concat, " + a + ", IlLit(String, \"x\"))))",
            Body(Members, "Concat"));
        Assert.Equal("{ IlLocal(\"t\", IlLit(String, \"t\"), \"string\"); IlAssign(IlVar(\"t\"), IlBin(Concat, IlParen(IlBin(Coalesce, IlVar(\"t\"), IlLit(String, \"\"))), IlParen(IlBin(Coalesce, IlVar(\"a\"), IlLit(String, \"\"))))); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"t\"), IlBin(Concat, IlParen(IlBin(Coalesce, IlVar(\"t\"), IlLit(String, \"\"))), IlCall(\"__tcs_str\", [IlVar(\"__tcs_t0\")]))); IlReturn(IlVar(\"t\")) }", Body(Members, "Append"));
    }

    // `for (int i = a; i < n; i++)` whose n nothing writes and whose body does not write i is a counting loop. The start is evaluated once, before it
    [Fact]
    public void AForThatCounts_IsANumericFor()
    {
        var count = Body(Members, "Count");
        Assert.DoesNotContain("IlWhile", count);
        Assert.Contains("IlNumericFor(\"i\", IlLit(Int, 0), IlVar(\"n\"), False, { IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"i\"))) })", count);
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlNumericFor(\"i\", IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")), IlLit(Int, 3), True, { IlTemp(\"__tcs_t2\", IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), \"int\"); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"__tcs_t2\"))) }); IlReturn(IlVar(\"s\")) }", Body(Members, "CountFromCalls"));
    }

    // Any other for is its init, then a while whose step runs after the body and on continue, in a scope when the init declares
    [Fact]
    public void AnyOtherFor_IsAWhileWithAStep()
    {
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlDo({ IlTemp(\"__tcs_t0\", IlLen(IlVar(\"l\")), \"int\"); IlLocal(\"i\", IlBin(Sub, IlVar(\"__tcs_t0\"), IlLit(Int, 1)), \"int\"); IlWhile(IlBin(Ge, IlVar(\"i\"), IlLit(Int, 0)), { IlTemp(\"__tcs_t1\", IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), \"int\"); IlIf([(IlBin(Eq, IlVar(\"__tcs_t1\"), IlLit(Int, 0)), { IlContinue() })], null); IlTemp(\"__tcs_t2\", IlIndex(IlVar(\"l\"), IlVar(\"i\"), True), \"int\"); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlVar(\"__tcs_t2\"))) }, { IlAssign(IlVar(\"i\"), IlBin(Sub, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlReturn(IlVar(\"s\")) }", Body(Members, "Down"));
        var written = Body(Members, "LimitWritten");
        Assert.DoesNotContain("IlNumericFor", written);
        Assert.Contains("IlWhile(IlBin(Lt, IlVar(\"i\"), IlVar(\"n\")), {", written);
        InOrder(Body(Members, "Forever"), "IlWhile(IlLit(Bool, true), {", "IlBreak", "}, {  })");
    }

    // The statements of the condition run before every test, and the step after the body
    [Fact]
    public void TheConditionOfAFor_IsEvaluatedEveryTime()
    {
        var body = Body(Members, "ForOfCalls");
        Assert.DoesNotContain("IlDo", body);
        Assert.Equal("{ IlLocal(\"s\", IlLit(Int, 0), \"int\"); IlAssign(IlVar(\"s\"), IlStaticCall(\"P\", \"Arg()\", [])); IlWhile(IlLit(Bool, true), { IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"S(Shape)\", [IlVar(\"sh\")]), \"Shape\"); IlTemp(\"__tcs_t1\", IlInvoke(IlNonNull(IlVar(\"__tcs_t0\")), \"get_Sides\", []), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\")), IlVar(\"s\"))), { IlBreak() })], null) }, { IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1))); IlAssign(IlVar(\"s\"), IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 2))) }); IlReturn(IlVar(\"s\")) }", body);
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
        foreach (var call in new[] { "IlCall(\"String.StartsWith\", [", "IlCall(\"String.Trim\", [IlVar(\"s\")])", "IlCall(\"String.EndsWith\", [IlVar(\"s\"), IlLit(String, \"b\")])", "IlCall(\"String.Contains\", [IlVar(\"s\"), IlLit(String, \"c\")])",
            "IlCall(\"__tcs_upper\", [IlCall(\"String.Replace\", [IlVar(\"s\"), IlLit(String, \"a\"), IlLit(String, \"b\")])])", "IlCall(\"__tcs_lower\", [IlVar(\"s\")])", "IlCall(\"String.Split\", [IlVar(\"s\"), IlLit(String, \",\")])", "IlCall(\"String.Split\", [IlVar(\"s\")])" })
            Assert.Equal("{ IlTemp(\"__tcs_t0\", IlCall(\"String.Trim\", [IlVar(\"s\")]), \"string\"); IlLocal(\"__tcs_t1\", IlCall(\"String.StartsWith\", [IlVar(\"__tcs_t0\"), IlLit(String, \"a\")]), \"bool\"); IlIf([(IlVar(\"__tcs_t1\"), { IlAssign(IlVar(\"__tcs_t1\"), IlCall(\"String.EndsWith\", [IlVar(\"s\"), IlLit(String, \"b\")])) })], null); IlLocal(\"__tcs_t2\", IlVar(\"__tcs_t1\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t2\")), { IlAssign(IlVar(\"__tcs_t2\"), IlCall(\"String.Contains\", [IlVar(\"s\"), IlLit(String, \"c\")])) })], null); IlLocal(\"__tcs_t6\", IlVar(\"__tcs_t2\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t6\")), { IlTemp(\"__tcs_t3\", IlCall(\"String.Replace\", [IlVar(\"s\"), IlLit(String, \"a\"), IlLit(String, \"b\")]), \"string\"); IlTemp(\"__tcs_t4\", IlCall(\"__tcs_upper\", [IlVar(\"__tcs_t3\")]), \"string\"); IlTemp(\"__tcs_t5\", IlCall(\"__tcs_lower\", [IlVar(\"s\")]), \"string\"); IlAssign(IlVar(\"__tcs_t6\"), IlBin(Eq, IlVar(\"__tcs_t4\"), IlVar(\"__tcs_t5\"))) })], null); IlLocal(\"__tcs_t11\", IlVar(\"__tcs_t6\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t11\")), { IlTemp(\"__tcs_t7\", IlCall(\"String.Split\", [IlVar(\"s\"), IlLit(String, \",\")]), \"string[]\"); IlTemp(\"__tcs_t9\", IlLen(IlVar(\"__tcs_t7\")), \"int\"); IlTemp(\"__tcs_t8\", IlCall(\"String.Split\", [IlVar(\"s\")]), \"string[]\"); IlTemp(\"__tcs_t10\", IlLen(IlVar(\"__tcs_t8\")), \"int\"); IlAssign(IlVar(\"__tcs_t11\"), IlBin(Gt, IlBin(AddNum, IlVar(\"__tcs_t9\"), IlVar(\"__tcs_t10\")), IlLit(Int, 2))) })], null); IlReturn(IlVar(\"__tcs_t11\")) }", body);
    }

    // An omitted argument is the default value of the parameter, a constant
    [Fact]
    public void AnOmittedArgument_IsTheDefaultValue()
    {
        var body = Body(Members, "Omitted");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Opt(int,int,string,float,bool,Shape)\", [IlVar(\"__tcs_t0\"), IlLit(Int, 2), IlLit(Null, null), IlLit(Float, 1.5), IlLit(Bool, true), IlLit(Null, null)]), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Opt(int,int,string,float,bool,Shape)\", [IlLit(Int, 1), IlLit(Int, 3), IlLit(String, \"x\"), IlLit(Float, 1.5), IlLit(Bool, true), IlLit(Null, null)]), \"int\"); IlTemp(\"__tcs_t3\", IlField(IlNewObj(\"Options\", [IlLit(Int, 4), IlLit(String, \"none\")], \"new(int,string)\"), \"Size\"), \"int\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t5\", IlField(IlNewObj(\"Options\", [IlVar(\"__tcs_t4\"), IlLit(String, \"none\")], \"new(int,string)\"), \"Size\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\")), IlVar(\"__tcs_t3\")), IlVar(\"__tcs_t5\"))) }", body);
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlVar(\"x\"), \"int\"); IlAssign(IlVar(\"x\"), IlLit(Int, 5)); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 5))) }", Body(Values, "ReadThenWrite"));
        var after = Body(Values, "WriteThenRead");
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlLit(Int, 5)); IlReturn(IlBin(AddNum, IlLit(Int, 5), IlVar(\"x\"))) }", after);
        InOrder(after, "IlAssign(IlVar(\"x\"), IlLit(Int, 5))", "IlReturn(IlBin(AddNum, IlLit(Int, 5), IlVar(\"x\")))");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlVar(\"i\"), \"int\"); IlAssign(IlVar(\"i\"), IlLit(Int, 2)); IlAssign(IlIndex(IlVar(\"a\"), IlVar(\"__tcs_t0\"), True), IlLit(Int, 2)); IlReturn(IlVar(\"i\")) }", Body(Values, "IndexThenWrite"));
    }

    // The value of `x++` is x before the write, and the argument before it is x before the write too
    [Fact]
    public void AStepInTheValuePosition_GivesTheOldValue()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t1\", IlVar(\"x\"), \"int\"); IlLocal(\"__tcs_t0\", IlVar(\"x\"), \"int\"); IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))); IlReturn(IlStaticCall(\"P\", \"G(int,int)\", [IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t0\")])) }", Body(Values, "ArgThenStep"));
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Values, "StepOfField"));
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlLit(Int, 1))) }", Body(Values, "PreStepOfField"));
    }

    // The value of an assignment is the value assigned, evaluated once: the target is not read again (a property would call get)
    [Fact]
    public void TheValueOfAnAssignment_IsTheValueAssigned()
    {
        InOrder(Body(Values, "Chain"), "IlLocal(\"__tcs_t0\", " + Call, "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlVar(\"__tcs_t0\"))", "IlAssign(IlVar(\"y\"), IlVar(\"__tcs_t0\"))", "IlAssign(IlVar(\"z\"), IlVar(\"__tcs_t0\"))");
        var property = Body(Values, "CompoundOfProperty");
        Assert.Equal(1, property.Split("get_P").Length - 1);
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlInvoke(IlNonNull(IlVar(\"b\")), \"get_P\", []), \"int\"); IlLocal(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"b\")), \"set_P\", [IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))])); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", property);
    }

    // A statement writes between expressions, so a local only statements write is stable
    [Fact]
    public void ALocalOnlyStatementsWrite_IsStable()
    {
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlVar(\"y\")); IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"x\"), IlVar(\"__tcs_t0\"))) }", Body(Values, "WrittenByAStatement"));
    }

    [Fact]
    public void AnAssignmentInALoopCondition_RunsBeforeEveryTest()
    {
        InOrder(Body(Values, "Loop"), "IlWhile(IlLit(Bool, true), { IlLocal(\"__tcs_t0\", IlBin(Sub, IlVar(\"x\"), IlLit(Int, 1))", "IlAssign(IlVar(\"x\"), IlVar(\"__tcs_t0\"))", "IlBreak");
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

    // The variable of a pattern takes the input as an object of its type (null when it is not one), and the test reads the variable. It is declared before the statement
    [Fact]
    public void APatternVariable_TakesTheInputBeforeTheTest()
    {
        InOrder(Body(Patterns, "Declared"), "IlLocal(\"q\", null, \"Sq\")", "IlAssign(IlVar(\"q\"), IlAs(IlVar(\"s\")))", "IlIf([(IlIsType(IlVar(\"q\"), \"Sq\"), { IlReturn(IlField(IlNonNull(IlVar(\"q\")), \"W\")) })], null)");
        // Under &&, the write is under the if of the left operand
        Assert.Equal("{ IlLocal(\"q\", null, \"Sq\"); IlLocal(\"__tcs_t0\", IlVar(\"on\"), \"bool\"); IlIf([(IlVar(\"__tcs_t0\"), { IlAssign(IlVar(\"q\"), IlAs(IlVar(\"s\"))); IlAssign(IlVar(\"__tcs_t0\"), IlIsType(IlVar(\"q\"), \"Sq\")) })], null); IlLocal(\"__tcs_t2\", IlVar(\"__tcs_t0\"), \"bool\"); IlIf([(IlVar(\"__tcs_t2\"), { IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"q\")), \"W\"), \"int\"); IlAssign(IlVar(\"__tcs_t2\"), IlBin(Gt, IlVar(\"__tcs_t1\"), IlLit(Int, 0))) })], null); IlReturn(IlVar(\"__tcs_t2\")) }", Body(Patterns, "Lazy"));
    }

    // A pattern is a test: ==, <, a type test, && and ||. A local is read in place, and any other input goes to a temporary when the test reads it more than once
    [Fact]
    public void APattern_IsATestOnTheInput()
    {
        Assert.Contains("IlReturn(IlBin(And, IlBin(Or, IlBin(Eq, IlVar(\"k\"), IlLit(Int, 0)), IlBin(Eq, IlVar(\"k\"), IlLit(Int, 2))), IlBin(And, IlBin(Gt, IlVar(\"n\"), IlLit(Int, 0)), IlBin(Lt, IlVar(\"n\"), IlLit(Int, 10)))))", Body(Patterns, "Combined"));
        InOrder(Body(Patterns, "OfCall"), "IlLocal(\"__tcs_p0\", IlStaticCall(\"P\", \"Make()\", [])", "IlReturn(IlBin(Or, IlIsType(IlVar(\"__tcs_p0\"), \"Sq\"), IlIsType(IlVar(\"__tcs_p0\"), \"Tri\")))");
        Assert.Contains("IlReturn(IlBin(And, IlUn(Not, IlBin(Eq, IlVar(\"t\"), IlLit(Null, null))), IlBin(Eq, IlVar(\"s\"), IlLit(Null, null))))", Body(Patterns, "Nulls"));
    }

    // A property pattern with a type tests the input taken as that type, then reads each member once, a later member only when the ones before it matched
    [Fact]
    public void APropertyPattern_ReadsEachMemberOnce()
    {
        var body = Body(Patterns, "Members");
        Assert.Equal(1, body.Split("\"Name\"").Length - 1);
        Assert.Equal("{ IlLocal(\"__tcs_p0\", IlAs(IlVar(\"s\")), \"Sq\"); IlLocal(\"__tcs_t1\", IlIsType(IlVar(\"__tcs_p0\"), \"Sq\"), \"bool\"); IlIf([(IlVar(\"__tcs_t1\"), { IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"__tcs_p0\")), \"W\"), \"int\"); IlAssign(IlVar(\"__tcs_t1\"), IlBin(Eq, IlVar(\"__tcs_t0\"), IlLit(Int, 0))) })], null); IlLocal(\"__tcs_t2\", IlVar(\"__tcs_t1\"), \"bool\"); IlIf([(IlVar(\"__tcs_t2\"), { IlLocal(\"__tcs_p1\", IlField(IlNonNull(IlVar(\"__tcs_p0\")), \"Name\"), \"string\"); IlAssign(IlVar(\"__tcs_t2\"), IlBin(Or, IlBin(Eq, IlVar(\"__tcs_p1\"), IlLit(String, \"a\")), IlBin(Eq, IlVar(\"__tcs_p1\"), IlLit(String, \"b\")))) })], null); IlReturn(IlVar(\"__tcs_t2\")) }", body);
    }

    // A switch statement is the input in a temporary and one if for each section, the default as the else. Only a break that is not the end of its section needs a scope to leave
    [Fact]
    public void ASwitchStatement_IsAChainOfIfs()
    {
        var sections = Body(Patterns, "Sections");
        Assert.Equal("{ IlLabeled(L0, { IlDo({ IlLocal(\"__tcs_p0\", IlVar(\"k\"), \"K\"); IlIf([(IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 0)), { IlAssign(IlVar(\"x\"), IlLit(Int, 1)) }), (IlBin(Or, IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 1)), IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 2))), { IlIf([(IlBin(Gt, IlVar(\"x\"), IlLit(Int, 5)), { IlLeave(L0) })], null); IlAssign(IlVar(\"x\"), IlStaticCall(\"P\", \"Arg()\", [])) })], { IlAssign(IlVar(\"x\"), IlLit(Int, 3)) }) }) }); IlReturn(IlVar(\"x\")) }", sections);
        Assert.Equal(1, sections.Split("IlLeave(L0)").Length - 1);
        var plain = Body(Patterns, "NoBreak");
        Assert.DoesNotContain("IlLabeled", plain);
        InOrder(plain, "IlLocal(\"__tcs_p0\", IlVar(\"k\"), \"K\")", "IlIf([(IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 0)), { IlReturn(IlLit(Int, 1)) })], { IlReturn(IlLit(Int, 2)) })");
    }

    // The variable of a case has its value before the first test, and a `when` is evaluated only when its pattern matched
    [Fact]
    public void ACase_BindsItsVariableBeforeTheFirstTest()
    {
        Assert.Equal("{ IlLocal(\"__tcs_p0\", IlVar(\"s\"), \"IShape\"); IlLocal(\"q\", IlAs(IlVar(\"__tcs_p0\")), \"Sq\"); IlLabeled(L0, { IlLabeled(L1, { IlIf([(IlUn(Not, IlIsType(IlVar(\"q\"), \"Sq\")), { IlLeave(L1) })], null); IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"q\")), \"W\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Gt, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))), { IlLeave(L1) })], null); IlDo({ IlReturn(IlField(IlNonNull(IlVar(\"q\")), \"W\")) }) }); IlDo({ IlIf([(IlIsType(IlVar(\"__tcs_p0\"), \"Tri\"), { IlReturn(IlLit(Int, 3)) }), (IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Null, null)), { IlReturn(IlUn(Neg, IlLit(Int, 1))) })], null) }) }); IlReturn(IlLit(Int, 0)) }", Body(Patterns, "Cases"));
    }

    // A switch expression writes the value of the arm it chooses to a temporary. Without an arm for everything, the else is the fault
    [Fact]
    public void ASwitchExpression_IsAChainOfIfsThatWriteATemporary()
    {
        InOrder(Body(Patterns, "Arms"), "IlLocal(\"__tcs_p0\", IlVar(\"n\"), \"int\")", "IlLocal(\"__tcs_p1\", null, \"string\")", "IlIf([(IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 0)), { IlAssign(IlVar(\"__tcs_p1\"), IlLit(String, \"zero\")) })",
            "{ IlAssign(IlVar(\"__tcs_p1\"), IlLit(String, \"few\")) })], { IlAssign(IlVar(\"__tcs_p1\"), IlLit(String, \"many\")) })", "IlReturn(IlVar(\"__tcs_p1\"))");
        InOrder(Body(Patterns, "NoArmForAll"), "{ IlAssign(IlVar(\"__tcs_p1\"), " + Call, "{ IlAssign(IlVar(\"__tcs_p1\"), IlLit(Int, 2)) })], { IlCallStat(IlCall(\"__tcs_nomatch\", [])) })", "IlReturn(IlVar(\"__tcs_p1\"))");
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

    // An interpolation is the concatenation of its parts: a hole is the text of its value, and a null string the empty text
    [Fact]
    public void AnInterpolation_IsAConcatenationOfTexts()
    {
        const string s = "IlParen(IlBin(Coalesce, IlVar(\"s\"), IlLit(String, \"\")))";
        Assert.Contains("IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"a\"), " + s + "), IlLit(String, \"b\")), IlCall(\"__tcs_str\", [IlVar(\"n\")])), IlCall(\"__tcs_fstr\", [IlVar(\"f\")])), IlCall(\"__tcs_bstr\", [IlVar(\"b\")])), IlCall(\"__tcs_cstr\", [IlVar(\"c\")])), IlCall(\"String.FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")])))",
            Body(Texts, "Interpolated"));
        InOrder(Body(Texts, "OneHole"), "IlBin(Concat, IlLit(String, \"\"), " + s + ")", "IlCall(\"__tcs_str\", [IlVar(\"n\")])", "IlLit(String, \"\")");
    }

    // Console.WriteLine writes an integer and a string as they are, and any other value as its text
    [Fact]
    public void WhatIsPrinted_IsTheValueOrItsText()
    {
        InOrder(Body(Texts, "Printed"), "IlCallStat(IlCall(\"__tcs_writeline\", []))", "IlCallStat(IlCall(\"__tcs_writeline\", [IlVar(\"s\")]))", "IlCallStat(IlCall(\"__tcs_writeline\", [IlLit(Int, 3)]))",
            "IlCallStat(IlCall(\"__tcs_writeline\", [IlCall(\"__tcs_fstr\", [IlVar(\"f\")])]))", "IlCallStat(IlCall(\"__tcs_writeline\", [IlCall(\"String.FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")])]))",
            "IlCallStat(IlCall(\"__tcs_writeline\", [IlCall(\"__tcs_cstr\", [IlVar(\"c\")])]))", "IlCallStat(IlCall(\"__tcs_write\", [IlCall(\"__tcs_bstr\", [IlLit(Bool, true)])]))");
    }

    // string.Join names the kind of the elements in the function it calls
    [Fact]
    public void AJoin_NamesTheKindOfItsElements()
    {
        InOrder(Body(Texts, "Joined"), "IlCall(\"String.JoinInt\", [IlLit(String, \",\"), IlVar(\"l\")])", "IlCall(\"String.JoinString\", [IlLit(String, \"-\"), IlVar(\"a\")])",
            "IlCall(\"String.JoinEnum\", [IlLit(String, \" \"), IlVar(\"ks\"), IlLit(String, \"K\")])", "IlCall(\"String.JoinArgs\", [IlLit(String, \"+\"), IlLit(String, \"a\"), IlLit(String, \"b\")])");
    }

    // A Utf8Bytes is a value: its Length is a field, a byte is read by the runtime (which finds an index out of range), and a byte compares and subtracts as its int
    [Fact]
    public void Utf8Bytes_AreReadByTheRuntime()
    {
        Assert.Equal("{ IlLocal(\"u\", IlCall(\"TinySystem.Utf8.New\", [IlVar(\"s\")]), \"TinySystem.Text.Utf8Bytes\"); IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlDo({ IlLocal(\"i\", IlLit(Int, 0), \"int\"); IlWhile(IlLit(Bool, true), { IlTemp(\"__tcs_t0\", IlField(IlVar(\"u\"), \"Length\"), \"int\"); IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"i\"), IlVar(\"__tcs_t0\"))), { IlBreak() })], null); IlLabeled(L0, { IlTemp(\"__tcs_t1\", IlCall(\"TinySystem.Utf8.At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlIf([(IlUn(Not, IlBin(Ge, IlVar(\"__tcs_t1\"), IlLit(Int, 48))), { IlLeave(L0) })], null); IlTemp(\"__tcs_t2\", IlCall(\"TinySystem.Utf8.At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlIf([(IlUn(Not, IlBin(Le, IlVar(\"__tcs_t2\"), IlLit(Int, 57))), { IlLeave(L0) })], null); IlDo({ IlTemp(\"__tcs_t3\", IlCall(\"TinySystem.Utf8.At\", [IlVar(\"u\"), IlVar(\"i\")]), \"byte\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlBin(Sub, IlVar(\"__tcs_t3\"), IlLit(Int, 48)))) }) }) }, { IlAssign(IlVar(\"i\"), IlBin(AddNum, IlVar(\"i\"), IlLit(Int, 1))) }) }); IlTemp(\"__tcs_t4\", IlCall(\"TinySystem.Utf8.Slice\", [IlVar(\"u\"), IlLit(Int, 1), IlLit(Int, 2)]), \"TinySystem.Text.Utf8Bytes\"); IlTemp(\"__tcs_t5\", IlCall(\"TinySystem.Utf8.ToString\", [IlVar(\"__tcs_t4\")]), \"string\"); IlTemp(\"__tcs_t6\", IlCall(\"String.Split\", [IlVar(\"__tcs_t5\"), IlCall(\"__tcs_cstr\", [IlLit(Int, 44)])]), \"string[]\"); IlTemp(\"__tcs_t7\", IlLen(IlVar(\"__tcs_t6\")), \"int\"); IlTemp(\"__tcs_t8\", IlCall(\"TinySystem.Utf8.Default\", []), \"TinySystem.Text.Utf8Bytes\"); IlTemp(\"__tcs_t9\", IlField(IlVar(\"__tcs_t8\"), \"Length\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"n\"), IlVar(\"__tcs_t7\")), IlVar(\"__tcs_t9\"))) }", Body(Texts, "Bytes"));
    }

    // ToString() of a value is its text. Of a string it is the string, which faults when it is null
    [Fact]
    public void ToString_IsTheTextOfTheValue()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"s\")), \"string\"); IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlCall(\"__tcs_str\", [IlVar(\"n\")]), IlCall(\"__tcs_fstr\", [IlVar(\"f\")])), IlCall(\"__tcs_bstr\", [IlVar(\"b\")])), IlCall(\"String.FormatEnum\", [IlVar(\"k\"), IlLit(String, \"K\"), IlLit(String, \"G\")])), IlCall(\"__tcs_cstr\", [IlVar(\"c\")])), IlParen(IlBin(Coalesce, IlVar(\"__tcs_t0\"), IlLit(String, \"\"))))) }", Body(Texts, "ToStrings"));
    }

    // A char is an integer: it compares as one, and a string method takes it as the string of that one character
    [Fact]
    public void AChar_IsAnInteger()
    {
        var body = Body(Texts, "Chars");
        Assert.Equal("{ IlLocal(\"d\", IlVar(\"c\"), \"char\"); IlLocal(\"e\", IlLit(Int, 7), \"byte\"); IlLocal(\"__tcs_t0\", IlBin(Or, IlBin(Or, IlBin(Eq, IlVar(\"d\"), IlLit(Int, 120)), IlBin(Lt, IlVar(\"d\"), IlLit(Int, 97))), IlBin(Gt, IlVar(\"e\"), IlVar(\"d\"))), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t0\")), { IlAssign(IlVar(\"__tcs_t0\"), IlCall(\"String.StartsWith\", [IlVar(\"s\"), IlCall(\"__tcs_cstr\", [IlLit(Int, 97)])])) })], null); IlLocal(\"__tcs_t2\", IlVar(\"__tcs_t0\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t2\")), { IlTemp(\"__tcs_t1\", IlCall(\"String.Replace\", [IlVar(\"s\"), IlCall(\"__tcs_cstr\", [IlLit(Int, 97)]), IlCall(\"__tcs_cstr\", [IlVar(\"d\")])]), \"string\"); IlAssign(IlVar(\"__tcs_t2\"), IlCall(\"String.Contains\", [IlVar(\"__tcs_t1\"), IlCall(\"__tcs_cstr\", [IlVar(\"d\")])])) })], null); IlLocal(\"__tcs_t3\", IlVar(\"__tcs_t2\"), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t3\")), { IlAssign(IlVar(\"__tcs_t3\"), IlCall(\"Char.IsDigit\", [IlVar(\"d\")])) })], null); IlReturn(IlVar(\"__tcs_t3\")) }", body);
        InOrder(Body(Texts, "OfChar"), "IlLocal(\"__tcs_p0\", IlVar(\"c\"), \"char\")", "IlBin(Eq, IlVar(\"__tcs_p0\"), IlLit(Int, 97))", "IlBin(And, IlBin(Ge, IlVar(\"__tcs_p0\"), IlLit(Int, 48)), IlBin(Le, IlVar(\"__tcs_p0\"), IlLit(Int, 57)))", "IlReturn(IlBin(Sub, IlVar(\"c\"), IlLit(Int, 48)))", "IlReturn(IlVar(\"c\"))");
    }

    [Fact]
    public void StaticBuiltins_AreCallsOfTheRuntime()
    {
        var body = Body(Texts, "Statics");
        foreach (var call in new[] { "IlCall(\"__tcs_iparse\", [IlVar(\"s\")])", "IlCall(\"Math.Abs\", [" + Call, "IlCall(\"Math.Max\", [", "IlCall(\"TcsQueue.Peek\", [IlVar(\"q\")])", "IlCall(\"String.IsNullOrEmpty\", [IlVar(\"s\")])", "IlCall(\"String.CompareOrdinal\", [IlVar(\"s\"), IlLit(String, \"a\")])" })
            Assert.Equal("{ IlTemp(\"__tcs_t1\", IlCall(\"__tcs_iparse\", [IlVar(\"s\")]), \"int\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t2\", IlCall(\"Math.Abs\", [IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t4\", IlCall(\"Math.Max\", [IlVar(\"__tcs_t3\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"__tcs_t5\", IlCall(\"TcsQueue.Peek\", [IlVar(\"q\")]), \"int\"); IlTemp(\"__tcs_t6\", IlCall(\"String.IsNullOrEmpty\", [IlVar(\"s\")]), \"bool\"); IlTemp(\"__tcs_t7\", IlCall(\"String.CompareOrdinal\", [IlVar(\"s\"), IlLit(String, \"a\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\")), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t5\")), IlTernary(IlVar(\"__tcs_t6\"), IlLit(Int, 1), IlLit(Int, 0))), IlTernary(IlBin(Lt, IlVar(\"__tcs_t7\"), IlLit(Int, 0)), IlLit(Int, 1), IlLit(Int, 0)))) }", body);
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
            if (c.Name != "P") continue;
            foreach (var m in c.Methods)
            {
                if (m.CsName == "Main" || m.CsName == "Ch" || m.CsName == "By" || m.CsName == "Ke") continue;
                foreach (var choice in Ternaries(m.Body!))
                {
                    // The inner conditional of Nested is the value of an arm that has an operation beside it: it goes to a temporary of its own type
                    string type = m.CsName == "ToEnum" ? "K" : m.CsName == "Nested" ? "char" : "int";
                    Assert.Equal(type, choice.Ty!.Text);
                    Assert.Equal(type, choice.T.Ty!.Text);
                    Assert.Equal(type, choice.F.Ty!.Text);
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

    private static List<int> Ordinals(object node)
    {
        var found = new List<int>();
        if (node is IlClosure closure) found.Add(closure.Ordinal);
        foreach (var child in IlNodes.Children(node)) found.AddRange(Ordinals(child));
        return found;
    }

    private static IlBlock BodyOf(string program, string method)
    {
        return MethodOf(Exported(program), "P", method).Body!;
    }

    // A function value is the n-th one written in its body: one written inside another counts in the body of that one.
    // What is written in another body, before or after, does not change the number
    [Fact]
    public void AFunctionValue_IsNumberedInTheBodyItIsWrittenIn()
    {
        const string run = "public static int Run(List<int> l) { Func<int, Func<int, int>> add = a => b => a + b; l.Sort((x, y) => x - y); Func<int, int> one = v => v + 1; return add(1)(2) + one(3); }";
        var alone = WithMembers(run + " public static void Main() { }");
        // The two closures of `add` (the outer one, then the one written inside it, which is the first of its own body), the comparison, `one`
        Assert.Equal([0, 0, 1, 2], Ordinals(BodyOf(alone, "Run")));
        var among = WithMembers("static Func<int, int> Before = v => v * 2; public static int Other() { Func<int> f = () => 1; Func<int> g = () => 2; return f() + g(); } " + run
            + " public static int After() { Func<int> h = () => 3; return h(); } public static void Main() { }");
        Assert.Equal([0, 0, 1, 2], Ordinals(BodyOf(among, "Run")));
        Assert.Equal(IlNodes.Dump(BodyOf(alone, "Run")), IlNodes.Dump(BodyOf(among, "Run")));
        Assert.Equal([0, 1], Ordinals(BodyOf(among, "Other")));
    }

    // ---- References to entities ----

    // A node names an entity by its symbols, not by a name: a method is its owner, its name and the types of its parameters,
    // whatever other methods of that name the type has
    [Fact]
    public void ACall_NamesItsMethodByItsSymbol_WhateverOverloadsThereAre()
    {
        const string run = "static int F(int v) { return v; } public static int Run() { return F(1); } public static void Main() { }";
        var alone = Assert.IsType<IlStaticCall>(IlShape.Returned(BodyOf(WithMembers(run), "Run"))).Callee;
        var among = Assert.IsType<IlStaticCall>(IlShape.Returned(BodyOf(WithMembers("static float F(float v) { return v; } static int F(int a, int b) { return a; } " + run), "Run"))).Callee;
        foreach (var callee in new[] { alone, among })
        {
            Assert.Equal(IlRefKind.Method, callee.Kind);
            Assert.Equal("P", callee.Type!.Name);
            Assert.Equal("F", callee.Member!.Name);
            Assert.Equal([TypeKind.Int], callee.Member.Params!.Select(p => p.Type.Kind));
        }
    }

    // A field, an accessor and a constructor are named by the symbol of the member and its role
    [Fact]
    public void AMemberOfAType_IsNamedByItsSymbolAndItsRole()
    {
        var program = "public class Box { public int F; int v; public int Value { get { return v; } set { v = value; } } public Box(int f) { F = f; } public Box() { } }"
            + " public static class P { public static int Read(Box b) { return b.F; } public static int Get(Box b) { return b.Value; } public static void Set(Box b) { b.Value = 1; }"
            + " public static Box Make() { return new Box(2); } public static void Main() { } }";
        var export = Exported(program);
        var field = Assert.IsType<IlField>(IlShape.Returned(MethodOf(export, "P", "Read").Body!)).Field;
        Assert.Equal(IlRefKind.Field, field.Kind);
        Assert.Equal(SymKind.Field, field.Member!.Kind);
        Assert.Equal("F", field.Member.Name);
        Assert.Equal("Box", field.Type!.Name);
        var getter = Assert.IsType<IlInvoke>(IlShape.Returned(MethodOf(export, "P", "Get").Body!)).Method;
        Assert.Equal(IlRefKind.Getter, getter.Kind);
        Assert.Equal(SymKind.Property, getter.Member!.Kind);
        Assert.Equal("Value", getter.Member.Name);
        var setter = Assert.IsType<IlInvoke>(Assert.IsType<IlCallStat>(MethodOf(export, "P", "Set").Body!.Stats.Single()).Call).Method;
        Assert.Equal(IlRefKind.Setter, setter.Kind);
        Assert.Same(getter.Member, setter.Member);
        var ctor = Assert.IsType<IlNewObj>(IlShape.Returned(MethodOf(export, "P", "Make").Body!)).Ctor;
        Assert.Equal(IlRefKind.Constructor, ctor.Kind);
        Assert.Equal(SymKind.Ctor, ctor.Member!.Kind);
        Assert.Equal(1, ctor.Member.ParamCount);
        // An entity has one reference, wherever it is named
        Assert.Same(field, field.Member.Ref);
        Assert.Same(getter, getter.Member.GetterRef);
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlCall(\"__tcs_trunc\", [IlVar(\"f\")]), \"int\"); IlTemp(\"__tcs_t1\", IlCall(\"__tcs_char\", [IlVar(\"n\")]), \"char\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"k\")), IlVar(\"c\")), IlVar(\"b\")), IlLit(Int, 97)), IlVar(\"__tcs_t1\")), IlVar(\"b\"))) }", body);
        Assert.Equal(1, body.Split("__tcs_char").Length - 1);
        InOrder(Body(Casts, "ToFloat"), "IlLocal(\"j\", IlVar(\"n\"), \"K\")", "IlNumericConvert(IlVar(\"n\"), \"float\", False)", "IlLit(Float, 3.0)");
    }

    // A cast to a class is checked at run time, as is a cast to an interface, to object and to string
    [Fact]
    public void ACastOfAReference()
    {
        InOrder(Body(Casts, "References"), "IlLocal(\"q\", IlCast(IlVar(\"s\"), \"Sq\"), \"Sq\")", "IlLocal(\"t\", IlCast(IlVar(\"o\"), \"Sq\"), \"Sq\")", "IlLocal(\"u\", IlRefCast(IlVar(\"o\"), \"IShape\"), \"IShape\")",
            "IlLocal(\"p\", IlRefCast(IlVar(\"s\"), \"object\"), \"object\")", "IlLocal(\"str\", IlRefCast(IlVar(\"o\"), \"string\"), \"string\")", "IlCall(\"__tcs_refeq\", [IlVar(\"p\"), IlVar(\"o\")])");
    }

    // `as` gives the object or null, and a type pattern on an object tests a class, an interface or a string
    [Fact]
    public void AsAndThePatternsOfAnObject()
    {
        InOrder(Body(Casts, "As"), "IlLocal(\"i\", IlAs(IlVar(\"o\")), \"IShape\")", "IlAssign(IlVar(\"str\"), IlAs(IlVar(\"o\")))", "IlBin(And, IlIsPrimType(IlVar(\"str\"), String), IlUn(Not, IlIsType(IlVar(\"o\"), \"Sq\")))",
            "IlInvoke(IlNonNull(IlBin(Coalesce, IlVar(\"i\"), IlVar(\"s\"))), \"get_Sides\", [])");
    }

    // A value where an object is expected: a reference is the same object, and a number and a bool go to a box
    [Fact]
    public void AValueAsAnObject_IsAnUpcast()
    {
        InOrder(Body(Casts, "Boxes"), "IlLocal(\"a\", IlUpcast(IlVar(\"n\")), \"object\")", "IlLocal(\"b\", IlUpcast(IlVar(\"s\")), \"object\")", "IlLocal(\"c\", IlUpcast(IlVar(\"q\")), \"object\")",
            "IlStaticCall(\"P\", \"O(object)\", [IlUpcast(IlLit(Float, 1.5))])", "IlStaticCall(\"P\", \"O(object)\", [IlUpcast(IlLit(Bool, true))])", "IlCall(\"__tcs_refeq\", [IlVar(\"a\"), IlVar(\"b\")])", "IlBin(Ne, IlVar(\"c\"), IlLit(Null, null))");
    }

    // `l ?? r` evaluates r only when l is null. When r needs statements, they go under an if
    [Fact]
    public void ACoalescence_IsLazy()
    {
        Assert.Equal("{ IlLocal(\"__tcs_t1\", IlVar(\"a\"), \"string\"); IlIf([(IlBin(Eq, IlVar(\"__tcs_t1\"), IlLit(Null, null)), { IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlVar(\"__tcs_t1\"), IlCall(\"__tcs_str\", [IlVar(\"__tcs_t0\")])) })], null); IlReturn(IlBin(Concat, IlBin(Concat, IlParen(IlBin(Coalesce, IlBin(Coalesce, IlVar(\"a\"), IlVar(\"b\")), IlLit(String, \"\"))), IlParen(IlBin(Coalesce, IlVar(\"__tcs_t1\"), IlLit(String, \"\")))), IlLit(String, \"Coalesce\"))) }", Body(Casts, "Coalesce"));
        InOrder(Body(Casts, "CoalesceOfStatements"), "IlLocal(\"__tcs_t1\", IlVar(\"a\")", "IlIf([(IlBin(Eq, IlVar(\"__tcs_t1\"), IlLit(Null, null)), {", "IlAssign(IlVar(\"n\")", "IlAssign(IlVar(\"__tcs_t1\"), IlTernary(", "IlReturn(IlVar(\"__tcs_t1\"))");
    }

    // `with` copies its source (and finds a null one) before the values. The node stays whole unless the values depend on their order: then the copy is first, in a temporary
    [Fact]
    public void AWith_CopiesBeforeTheValues()
    {
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlWith(IlNonNull(IlVar(\"p\")), []), \"Pt\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"X\"), IlVar(\"__tcs_t1\")); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Tag\"), IlLit(String, \"t\")); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Casts, "Copy"));
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlWith(IlNonNull(IlVar(\"p\")), []), \"Pt\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"X\"), IlVar(\"__tcs_t1\")); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Y\"), IlVar(\"__tcs_t2\")); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Casts, "CopyInOrder"));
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
        var body = IlNodes.Dump(MethodOf(export, "P", "F").Body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"t\")), \"width\"), IlVar(\"__tcs_t0\")); IlLocal(\"c\", IlStructCopy(IlBin(AddNum, IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)), False), \"Vec\"); IlLocal(\"n\", null, \"int\"); IlCallOut([IlVar(\"n\")], IlHostCall(\"host.size\", [IlVar(\"t\")])); IlTemp(\"__tcs_t2\", IlField(IlNonNull(IlVar(\"t\")), \"width\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t3\", IlInvoke(IlNonNull(IlVar(\"t\")), \"area\", [IlVar(\"__tcs_t1\")]), \"int\"); IlTemp(\"__tcs_t4\", IlHostValue(\"host.count\"), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t2\"), IlVar(\"__tcs_t3\")), IlVar(\"__tcs_t4\")), IlField(IlVar(\"c\"), \"x\")), IlVar(\"n\"))) }", body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewRecord(\"Tex\", [(\"width\", IlVar(\"__tcs_t0\"))])) }", IlNodes.Dump(MethodOf(export, "P", "Made").Body));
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
                if (c.Name != "P" || m.Name != "F") continue;
                Assert.Equal("{ IlCallStat(IlHostCall(\"host.say\", [IlVar(\"p\")])); IlTemp(\"__tcs_t3\", IlHostCall(\"host.read\", [IlVar(\"p\")]), \"string\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg\", []), \"int\"); IlTemp(\"__tcs_t2\", IlHostCall(\"host.count\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")]), \"int\"); IlReturn(IlBin(Concat, IlParen(IlBin(Coalesce, IlVar(\"__tcs_t3\"), IlLit(String, \"\"))), IlCall(\"__tcs_str\", [IlVar(\"__tcs_t2\")]))) }", IlNodes.Dump(m.Body));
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
        Assert.Equal("{ IlLocal(\"v\", null, \"int\"); IlLocal(\"__tcs_t0\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t0\"), IlVar(\"v\")], IlCall(\"Dict.TryGet\", [IlVar(\"d\"), IlVar(\"k\"), IlLit(Int, 0)])); IlIf([(IlBin(And, IlVar(\"__tcs_t0\"), IlBin(Gt, IlVar(\"v\"), IlLit(Int, 0))), { IlReturn(IlVar(\"v\")) })], null); IlReturn(IlLit(Int, 0)) }", Body(Outs, "TryGet"));
        Assert.Equal("{ IlLocal(\"n\", null, \"int\"); IlLocal(\"__tcs_t0\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t0\"), IlVar(\"n\")], IlCall(\"Math.TryParseInt\", [IlVar(\"s\"), IlLit(Int, 0)])); IlIf([(IlUn(Not, IlVar(\"__tcs_t0\")), { IlAssign(IlVar(\"n\"), IlUn(Neg, IlLit(Int, 1))) })], null); IlLocal(\"f\", null, \"float\"); IlLocal(\"__tcs_t1\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t1\"), IlVar(\"f\")], IlCall(\"Math.TryParseFloat\", [IlVar(\"s\"), IlLit(Float, 0.0)])); IlReturn(IlVar(\"n\")) }", Body(Outs, "Parse"));
    }

    // The receiver is checked at the call, after the arguments. A discard is a temporary nothing reads, and a call that gives no value has no target for it
    [Fact]
    public void ACallWithOutArguments_OfAMethodOfTheProgram()
    {
        Assert.Equal("{ IlLocal(\"v\", null, \"int\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlLocal(\"__tcs_t1\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t1\"), IlVar(\"v\")], IlInvoke(IlNonNull(IlVar(\"b\")), \"Get(int,out int)\", [IlVar(\"__tcs_t0\")])); IlIf([(IlVar(\"__tcs_t1\"), { IlReturn(IlVar(\"v\")) })], null); IlReturn(IlLit(Int, 0)) }", Body(Outs, "OfObject"));
        Assert.Equal("{ IlLocal(\"s\", null, \"string\"); IlLocal(\"__tcs_t0\", null, \"int\"); IlCallOut([IlVar(\"__tcs_t0\"), IlVar(\"s\")], IlInvoke(IlNonNull(IlVar(\"b\")), \"Two(out int,out string)\", [])); IlReturn(IlVar(\"s\")) }", Body(Outs, "Dropped"));
    }

    // A local an out argument writes inside an expression is unstable: a read before the call goes to a temporary
    [Fact]
    public void AReadBeforeAnOutArgumentWritesTheLocal_GoesToATemporary()
    {
        Assert.Equal("{ IlLocal(\"x\", IlVar(\"y\"), \"int\"); IlLocal(\"r\", null, \"int\"); IlTemp(\"__tcs_t1\", IlVar(\"x\"), \"int\"); IlLocal(\"__tcs_t0\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t0\"), IlVar(\"x\"), IlVar(\"r\")], IlStaticCall(\"P\", \"Div(int,int,out int,out int)\", [IlVar(\"x\"), IlLit(Int, 2)])); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t1\"), IlTernary(IlVar(\"__tcs_t0\"), IlVar(\"x\"), IlVar(\"r\")))) }", Body(Outs, "ReadThenOut"));
        Assert.Equal("{ IlLocal(\"x\", IlVar(\"y\"), \"int\"); IlWhile(IlLit(Bool, true), { IlLocal(\"__tcs_t0\", null, \"int\"); IlLocal(\"__tcs_t1\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t1\"), IlVar(\"x\"), IlVar(\"__tcs_t0\")], IlStaticCall(\"P\", \"Div(int,int,out int,out int)\", [IlVar(\"x\"), IlLit(Int, 2)])); IlIf([(IlUn(Not, IlVar(\"__tcs_t1\")), { IlBreak() })], null) }, null); IlReturn(IlVar(\"x\")) }", Body(Outs, "InALoop"));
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
        Assert.Contains("IlReturn(IlClosure([\"v\"], null, IlBin(AddNum, IlVar(\"v\"), IlVar(\"n\"))))", Body(Functions, "Made"));
        Assert.Contains("IlReturn(IlMethodGroup(\"P\", \"Twice(int)\"))", Body(Functions, "Group"));
        Assert.Contains("IlReturn(IlClosure([\"v\"], null, IlCall(\"List.Add\", [IlVar(\"l\"), IlVar(\"v\")])))", Body(Functions, "Dropped"));
        InOrder(Body(Functions, "Stats"), "IlClosure([], { IlLocal(\"k\", " + Call, "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Fn\"), IlLit(Null, null)) }, null)");
    }

    // The value called, then the arguments, then the call, which checks the value
    [Fact]
    public void ACallOfAFunctionValue_ChecksTheValueAfterTheArguments()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t3\", IlDynCall(IlNonNull(IlVar(\"f\")), [IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"b\")), \"Fn\"), \"System.Func<int, int>\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t4\", IlDynCall(IlNonNull(IlVar(\"__tcs_t1\")), [IlVar(\"__tcs_t2\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\"))) }", Body(Functions, "Called"));
    }

    // A local a function value writes can change at any call: a read before a call goes to a temporary, in the body that declares it and in a function value that reads it
    [Fact]
    public void ALocalAFunctionValueWrites_IsUnstable()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlVar(\"x\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Apply(Func<int,int>,int)\", [IlClosure([\"v\"], { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlReturn(IlVar(\"v\")) }, null), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")), IlVar(\"x\"))) }", Body(Functions, "WrittenInside"));
        Assert.Equal("{ IlLocal(\"up\", IlClosure([], { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))) }, null), \"System.Action\"); IlLocal(\"f\", IlClosure([\"v\"], { IlTemp(\"__tcs_t0\", IlVar(\"x\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")), IlVar(\"v\"))) }, null), \"System.Func<int, int>\"); IlCallStat(IlDynCall(IlNonNull(IlVar(\"up\")), [])); IlReturn(IlDynCall(IlNonNull(IlVar(\"f\")), [IlLit(Int, 1)])) }", Body(Functions, "WrittenByAnother"));
    }

    // A local that function values only read does not change while an expression of its body is evaluated
    [Fact]
    public void ALocalFunctionValuesOnlyRead_IsStable()
    {
        Assert.Equal("{ IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Apply(Func<int,int>,int)\", [IlClosure([\"v\"], null, IlBin(AddNum, IlVar(\"v\"), IlVar(\"x\"))), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"x\"), IlVar(\"__tcs_t0\"))) }", Body(Functions, "OnlyRead"));
    }

    // The body of a function value is ordered as a body: its temporaries are its own statements, numbered on from those of the body around it
    [Fact]
    public void TheBodyOfAFunctionValue_IsOrderedAsABody()
    {
        Assert.Equal("{ IlLocal(\"g\", IlClosure([\"v\"], { IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlDynCall(IlNonNull(IlVar(\"f\")), [IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t2\", IlCall(\"__tcs_idiv\", [IlVar(\"__tcs_t1\"), IlVar(\"v\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"v\"), IlVar(\"__tcs_t2\"))) }, null), \"System.Func<int, int>\"); IlReturn(IlDynCall(IlNonNull(IlVar(\"g\")), [IlLit(Int, 2)])) }", Body(Functions, "Inside"));
    }

    // A built-in that calls a function it is given checks the function where it is given. A function made in place is never null
    [Fact]
    public void AFunctionGivenToABuiltin_IsCheckedWhereItIsGiven()
    {
        InOrder(Body(Functions, "Given"), "IlCallStat(IlCall(\"List.Sort\", [IlVar(\"l\"), IlClosure([\"a\", \"b\"], null, IlBin(Sub, IlVar(\"b\"), IlVar(\"a\")))]))",
            "IlCallStat(IlCall(\"List.Sort\", [IlVar(\"l\"), IlNonNull(IlVar(\"order\"))]))", "IlCall(\"List.FindIndex\", [IlVar(\"l\"), IlNonNull(IlVar(\"small\"))])", "IlCall(\"List.RemoveAll\", [IlVar(\"l\"), IlClosure([\"v\"]");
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
        Assert.Equal("{ IlLocal(\"c\", IlCall(\"List.Copy\", [IlVar(\"l\")]), \"System.Collections.Generic.List<int>\"); IlAssign(IlVar(\"c\"), IlCall(\"List.Copy\", [IlVar(\"a\")])); IlTemp(\"__tcs_t0\", IlCall(\"Dict.Values\", [IlVar(\"d\")]), \"System.Collections.Generic.Dictionary<string, int>.ValueCollection\"); IlReturn(IlCall(\"List.Copy\", [IlVar(\"__tcs_t0\")])) }", Body(More, "Copy"));
    }

    // The elements are operands in order: one read before a call goes to a temporary
    [Fact]
    public void TheElementsOfANewListOrArray_AreInOrder()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlLocal(\"a\", IlArrayOf(\"int\", [IlVar(\"x\"), IlVar(\"__tcs_t0\")]), \"int[]\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t2\", IlIndex(IlVar(\"a\"), IlLit(Int, 0), True), \"int\"); IlReturn(IlNewList(\"int\", [IlVar(\"x\"), IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\")])) }", Body(More, "Elements"));
    }

    // A HashSet is iterated over the elements it has when the loop starts, a Dictionary by its pairs, and its keys as the copy the runtime gives
    [Fact]
    public void Foreach_OverASetAndADictionary()
    {
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlDo({ IlTemp(\"__tcs_elements\", IlCall(\"TcsHashSet.ToList\", [IlVar(\"h\")]), \"System.Collections.Generic.List<int>\"); IlForeachList(\"v\", IlVar(\"__tcs_elements\"), { IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"v\"))) }) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverASet"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlForeachDict(\"kv\", IlVar(\"d\"), { IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlCall(\"String.Split\", [IlField(IlVar(\"kv\"), \"Key\"), IlCall(\"__tcs_cstr\", [IlLit(Int, 32)])]), \"string[]\"); IlTemp(\"__tcs_t2\", IlLen(IlVar(\"__tcs_t1\")), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlBin(AddNum, IlBin(AddNum, IlField(IlVar(\"kv\"), \"Value\"), IlVar(\"__tcs_t0\")), IlVar(\"__tcs_t2\")))) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverPairs"));
        Assert.Equal("{ IlLocal(\"n\", IlLit(Int, 0), \"int\"); IlTemp(\"__tcs_t0\", IlCall(\"Dict.Keys\", [IlVar(\"d\")]), \"System.Collections.Generic.Dictionary<string, int>.KeyCollection\"); IlForeachList(\"k\", IlVar(\"__tcs_t0\"), { IlTemp(\"__tcs_t1\", IlIndex(IlVar(\"d\"), IlVar(\"k\"), False), \"int\"); IlAssign(IlVar(\"n\"), IlBin(AddNum, IlVar(\"n\"), IlVar(\"__tcs_t1\"))) }); IlReturn(IlVar(\"n\")) }", Body(More, "OverKeys"));
    }

    // == on the IL compares the members of two records and the identity of two collections
    [Fact]
    public void RecordsAndCollections_AreCompared()
    {
        InOrder(Body(More, "Same"), "IlBin(Eq, IlVar(\"p\"), IlVar(\"q\"))", "IlBin(Ne, IlVar(\"p\"), IlVar(\"q\"))", "IlBin(Eq, IlVar(\"l\"), IlVar(\"m\"))", "IlBin(Ne, IlVar(\"l\"), IlVar(\"m\"))");
    }

    // + - * and the negation of ints fault on overflow in a checked context. One that can fault is ordered as an operand that acts
    [Fact]
    public void CheckedArithmetic_IsACallThatFaults()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlCall(\"__tcs_cneg\", [IlVar(\"a\")]), \"int\"); IlTemp(\"__tcs_t1\", IlCall(\"__tcs_cmul\", [IlVar(\"b\"), IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t2\", IlCall(\"__tcs_cadd\", [IlVar(\"a\"), IlVar(\"__tcs_t1\")]), \"int\"); IlTemp(\"__tcs_t3\", IlCall(\"__tcs_csub\", [IlVar(\"a\"), IlVar(\"b\")]), \"int\"); IlReturn(IlBin(Sub, IlBin(AddNum, IlVar(\"__tcs_t2\"), IlBin(AddNum, IlVar(\"a\"), IlVar(\"b\"))), IlVar(\"__tcs_t3\"))) }", Body(More, "Checked"));
    }

    // A condition that needs statements runs them after the body, where a continue goes: the step of a while on a temporary
    [Fact]
    public void DoWhile_IsARepeat_OrAWhileWithAStep()
    {
        Assert.Equal("{ IlWhile(IlLit(Bool, true), { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))) }, { IlIf([(IlUn(Not, IlBin(Lt, IlVar(\"x\"), IlLit(Int, 10))), { IlBreak() })], null) }); IlReturn(IlVar(\"x\")) }", Body(More, "Repeat"));
        Assert.Equal("{ IlWhile(IlLit(Bool, true), { IlAssign(IlVar(\"x\"), IlBin(AddNum, IlVar(\"x\"), IlLit(Int, 1))) }, { IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlCall(\"__tcs_idiv\", [IlVar(\"x\"), IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlIf([(IlUn(Not, IlBin(Lt, IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\")), IlLit(Int, 20))), { IlBreak() })], null) }); IlReturn(IlVar(\"x\")) }", Body(More, "RepeatWithStatements"));
    }

    // A T? is a value in a wrap or null. Its value faults when it has none, so it is an operand that acts
    [Fact]
    public void ANullableValue_IsWrappedTestedAndRead()
    {
        InOrder(Body(More, "Wrapped"), "IlReturn(IlLit(Null, null))", "IlReturn(IlNullableWrap(IlTernary(IlBin(Gt, IlVar(\"v\"), IlLit(Int, 0)), IlLit(Int, 1), IlLit(Int, 2)), \"K\"))");
        Assert.Equal("{ IlLabeled(L0, { IlLabeled(L1, { IlIf([(IlUn(Not, IlNullableHasValue(IlVar(\"k\"))), { IlLeave(L1) })], null); IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Kind\"), \"K?\"); IlIf([(IlUn(Not, IlUn(Not, IlNullableHasValue(IlVar(\"__tcs_t0\")))), { IlLeave(L0) })], null) }); IlDo({ IlReturn(IlLit(Int, 0)) }) }); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Kind\"), IlNullableWrap(IlLit(Int, 0), \"K\")); IlTemp(\"__tcs_t1\", IlNullableValue(IlVar(\"k\")), \"K\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t1\"), IlVar(\"__tcs_t2\"))) }", Body(More, "Held"));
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
        var c = export.Classes.Single(x => x.Name == "C");
        // The initial values of Count, Items, Inc, Name and Next
        Assert.Equal(5, c.Fields.Count(f => f.Init != null));
        // The default values of k, s and c
        Assert.Equal(3, c.Methods.Single(m => m.CsName == "Sum").ParameterDefaults.Count(d => d != null));
    }

    private static ExMethod MethodOf(ExportResult export, string type, string name)
    {
        foreach (var c in export.Classes)
        {
            if (c.Name != type) continue;
            foreach (var m in c.Methods)
            {
                if (m.CsName == name || m.Name == name) return m;
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + name);
    }

    // A body that is one expression returns its value, or for a member that gives none is the expression as a statement. It is ordered as any body
    [Fact]
    public void ABodyThatIsOneExpression_IsAReturnOrAStatement()
    {
        var export = Exported(Kinds);
        Assert.Equal("{ IlReturn(IlBin(Mul, IlField(IlVar(\"self\"), \"A\"), IlLit(Int, 2))) }", IlNodes.Dump(MethodOf(export, "C", "get_Twice").Body));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlVar(\"self\"), \"A\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", IlNodes.Dump(MethodOf(export, "C", "get_Prop").Body));
        Assert.Equal("{ IlAssign(IlField(IlVar(\"self\"), \"A\"), IlVar(\"value\")) }", IlNodes.Dump(MethodOf(export, "C", "set_Prop").Body));
        Assert.Equal("{ IlAssign(IlField(IlVar(\"self\"), \"A\"), IlBin(AddNum, IlField(IlVar(\"self\"), \"A\"), IlLit(Int, 1))) }", IlNodes.Dump(MethodOf(export, "C", "Bump").Body));
        Assert.Equal("{ IlCallStat(IlInvoke(IlVar(\"self\"), \"Bump()\", [])) }", IlNodes.Dump(MethodOf(export, "C", "Call").Body));
        Assert.Equal("{ IlLocal(\"__tcs_t0\", null, \"bool\"); IlCallOut([IlVar(\"__tcs_t0\"), IlVar(\"n\")], IlCall(\"Math.TryParseInt\", [IlVar(\"s\"), IlLit(Int, 0)])); IlReturn(IlBin(And, IlVar(\"__tcs_t0\"), IlBin(Gt, IlVar(\"n\"), IlField(IlVar(\"self\"), \"A\")))) }", IlNodes.Dump(MethodOf(export, "C", "Try").Body));
        Assert.Equal("{ IlAssign(IlVar(\"n\"), IlField(IlVar(\"self\"), \"A\")) }", IlNodes.Dump(MethodOf(export, "C", "Give").Body));
        foreach (var c in export.Classes)
        {
            if (c.Name == "C") Assert.Equal("{ IlAssign(IlField(IlVar(\"self\"), \"A\"), IlVar(\"x\")) }", IlNodes.Dump(c.Ctors[0].Body));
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
            if (c.Name != "C") continue;
            foreach (var f in c.Fields) inits[f.Name] = f.Init != null ? IlNodes.Dump(f.Init) : "";
        }
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", inits["Count"]);
        Assert.Equal("{ IlReturn(IlNewList(\"int\", [IlLit(Int, 1), IlLit(Int, 2)])) }", inits["Items"]);
        Assert.Equal("{ IlReturn(IlClosure([\"v\"], null, IlBin(AddNum, IlVar(\"v\"), IlLit(Int, 1)))) }", inits["Inc"]);
        Assert.Equal("{ IlReturn(IlBin(Concat, IlLit(String, \"n\"), IlCall(\"__tcs_str\", [IlLit(Int, 1)]))) }", inits["Name"]);
        Assert.Equal("{ IlReturn(IlLit(Null, null)) }", inits["Next"]);
        Assert.Equal("", inits["A"]);
        var defaults = MethodOf(export, "C", "Sum").ParameterDefaults;
        Assert.Equal(["IlLit(Int, 5)", "IlLit(Null, null)", "IlLit(Null, null)"], defaults.Select(d => IlNodes.Dump(d!)).ToList());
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
        InOrder(IlNodes.Dump(MethodOf(export, "TopLevel", "Main").Body), "IlLocal(\"x\", IlStaticCall(\"Q\", \"Arg()\", [])", "IlLocal(\"twice\", IlClosure([\"v\"]", "IlDynCall(IlNonNull(IlVar(\"twice\"))");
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
        Assert.Equal("{ IlLocal(\"b\", IlStructCopy(IlVar(\"a\"), False), \"V\"); IlAssign(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), IlStructCopy(IlVar(\"b\"), False)); IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlTemp(\"__tcs_t1\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlLit(Int, 0), True), IlStructCopy(IlVar(\"__tcs_t1\"), False)); IlLocal(\"c\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"a\"), False)]), False), \"V\"); IlReturn(IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False)) }", body);
        Assert.Contains("IlReturn(IlStructCopy(IlVar(\"v\"), False))", Body(Structs, "Echo"));
    }

    // A new value is not copied: a constructor, a default value, a tuple. An element of a tuple is a copy point
    [Fact]
    public void ANewStruct_IsNotCopied()
    {
        var body = Body(Structs, "Fresh");
        Assert.Contains("IlLocal(\"a\", IlStaticCall(\"V\", \"ctor(int)\", [IlLit(Int, 1)]), \"V\")", body);
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), IlNewObj(\"V\", [], \"new\"))", body);
        Assert.Contains("IlStaticCall(\"ValueTuple_of_V_int\", \"ctor(V,int)\", [IlStructCopy(IlVar(\"a\"), False), IlLit(Int, 2)])", body);
    }

    // A field of a struct in a variable is a place. The object the struct is in is checked before the value, and an element of an array it is in is read before the value
    [Fact]
    public void AFieldOfAStruct_IsAPlace_FoundBeforeTheValue()
    {
        var body = Body(Structs, "Places");
        Assert.Contains("IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1))", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Val\"), \"X\"), IlVar(\"__tcs_t1\")); IlLocal(\"__tcs_t2\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t3\", IlStructCopy(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"__tcs_t3\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"__tcs_t4\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), null); IlTemp(\"__tcs_t5\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), \"X\"), IlVar(\"__tcs_t5\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Val\"), \"X\"), IlVar(\"__tcs_t1\")); IlLocal(\"__tcs_t2\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t3\", IlStructCopy(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"__tcs_t3\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"__tcs_t4\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), null); IlTemp(\"__tcs_t5\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), \"X\"), IlVar(\"__tcs_t5\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
        Assert.Equal("{ IlAssign(IlField(IlVar(\"a\"), \"X\"), IlLit(Int, 1)); IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Val\"), \"X\"), IlVar(\"__tcs_t1\")); IlLocal(\"__tcs_t2\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t3\", IlStructCopy(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), False), \"Seg\"); IlAssign(IlField(IlField(IlField(IlNonNull(IlVar(\"__tcs_t2\")), \"S\"), \"A\"), \"X\"), IlBin(AddNum, IlField(IlField(IlVar(\"__tcs_t3\"), \"A\"), \"X\"), IlLit(Int, 2))); IlLocal(\"__tcs_t4\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), null); IlTemp(\"__tcs_t5\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlIndex(IlVar(\"__tcs_t4\"), IlLit(Int, 0), True), \"X\"), IlVar(\"__tcs_t5\")); IlReturn(IlField(IlVar(\"a\"), \"X\")) }", body);
    }

    // A method called on a variable takes the variable: the operands of the place, then the arguments
    [Fact]
    public void AMethodOfAStruct_IsCalledOnTheVariable()
    {
        var body = Body(Structs, "Calls");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"a\"), IlVar(\"__tcs_t0\")]), \"int\"); IlTemp(\"__tcs_t1\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t2\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"V\", \"Bump(int)\", [IlField(IlNonNull(IlVar(\"__tcs_t1\")), \"Val\"), IlVar(\"__tcs_t2\")]), \"int\"); IlLocal(\"__tcs_t5\", IlField(IlNonNull(IlVar(\"h\")), \"Arr\"), \"V[]\"); IlLocal(\"_\", IlIndex(IlVar(\"__tcs_t5\"), IlLit(Int, 1), True), null); IlTemp(\"__tcs_t6\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlTemp(\"__tcs_t7\", IlStaticCall(\"V\", \"Bump(int)\", [IlIndex(IlVar(\"__tcs_t5\"), IlLit(Int, 1), True), IlVar(\"__tcs_t6\")]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t7\"))) }", body);
        var props = Body(Structs, "Props");
        Assert.Equal("{ IlCallStat(IlStaticCall(\"V\", \"set_P\", [IlVar(\"a\"), IlLit(Int, 3)])); IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"h\")), \"Holder\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlStaticCall(\"V\", \"set_P\", [IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"Val\"), IlVar(\"__tcs_t1\")])); IlTemp(\"__tcs_t2\", IlStaticCall(\"V\", \"get_P\", [IlVar(\"a\")]), \"int\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"get_P\", [IlField(IlNonNull(IlVar(\"h\")), \"Val\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t2\"), IlVar(\"__tcs_t3\"))) }", props);
    }

    // Called on a value (an element of a List, an auto property, a readonly field, the result of a call) it takes a copy
    [Fact]
    public void AMethodOfAStruct_IsCalledOnACopyOfAValue()
    {
        var body = Body(Structs, "OnValues");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"__tcs_t1\", IlStructCopy(IlIndex(IlVar(\"__tcs_t0\"), IlLit(Int, 0), True), False), \"V\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t1\"), IlLit(Int, 1)]), \"int\"); IlTemp(\"__tcs_t2\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t2\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"__tcs_t5\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"__tcs_t6\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t5\"), IlLit(Int, 3)]), \"int\"); IlTemp(\"__tcs_t7\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"__tcs_t8\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"__tcs_t7\"), False)]), False), \"V\"); IlTemp(\"__tcs_t9\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t8\"), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t6\")), IlVar(\"__tcs_t9\"))) }", body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"__tcs_t1\", IlStructCopy(IlIndex(IlVar(\"__tcs_t0\"), IlLit(Int, 0), True), False), \"V\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t1\"), IlLit(Int, 1)]), \"int\"); IlTemp(\"__tcs_t2\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t2\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"__tcs_t5\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"__tcs_t6\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t5\"), IlLit(Int, 3)]), \"int\"); IlTemp(\"__tcs_t7\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"__tcs_t8\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"__tcs_t7\"), False)]), False), \"V\"); IlTemp(\"__tcs_t9\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t8\"), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t6\")), IlVar(\"__tcs_t9\"))) }", body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"__tcs_t1\", IlStructCopy(IlIndex(IlVar(\"__tcs_t0\"), IlLit(Int, 0), True), False), \"V\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t1\"), IlLit(Int, 1)]), \"int\"); IlTemp(\"__tcs_t2\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t2\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"__tcs_t5\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"__tcs_t6\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t5\"), IlLit(Int, 3)]), \"int\"); IlTemp(\"__tcs_t7\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"__tcs_t8\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"__tcs_t7\"), False)]), False), \"V\"); IlTemp(\"__tcs_t9\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t8\"), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t6\")), IlVar(\"__tcs_t9\"))) }", body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"h\")), \"Items\"), \"System.Collections.Generic.List<V>\"); IlTemp(\"__tcs_t1\", IlStructCopy(IlIndex(IlVar(\"__tcs_t0\"), IlLit(Int, 0), True), False), \"V\"); IlTemp(\"__tcs_t3\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t1\"), IlLit(Int, 1)]), \"int\"); IlTemp(\"__tcs_t2\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Auto\"), False), \"V\"); IlTemp(\"__tcs_t4\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t2\"), IlLit(Int, 2)]), \"int\"); IlTemp(\"__tcs_t5\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Fixed\"), False), \"V\"); IlTemp(\"__tcs_t6\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t5\"), IlLit(Int, 3)]), \"int\"); IlTemp(\"__tcs_t7\", IlStructCopy(IlField(IlNonNull(IlVar(\"h\")), \"Val\"), False), \"V\"); IlTemp(\"__tcs_t8\", IlStructCopy(IlStaticCall(\"P\", \"Echo(V)\", [IlStructCopy(IlVar(\"__tcs_t7\"), False)]), False), \"V\"); IlTemp(\"__tcs_t9\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"__tcs_t8\"), IlLit(Int, 4)]), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlBin(AddNum, IlVar(\"__tcs_t3\"), IlVar(\"__tcs_t4\")), IlVar(\"__tcs_t6\")), IlVar(\"__tcs_t9\"))) }", body);
    }

    // A local is not stable when a method that can change it is called on it inside an expression. A readonly method changes nothing
    [Fact]
    public void AStructLocalAMethodCanChange_IsUnstable()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlVar(\"a\"), \"X\"), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"V\", \"Bump(int)\", [IlVar(\"a\"), IlLit(Int, 1)]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", Body(Structs, "Unstable"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"V\", \"Twice()\", [IlVar(\"a\")]), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlBin(AddNum, IlBin(AddNum, IlField(IlVar(\"a\"), \"X\"), IlVar(\"__tcs_t0\")), IlVar(\"__tcs_t1\"))) }", Body(Structs, "Stable"));
    }

    // The equality of a record struct is a function of the type, and a with copies its source
    [Fact]
    public void ARecordStruct_IsComparedByItsMembers()
    {
        Assert.Equal("{ IlLocal(\"__tcs_t1\", IlStaticCall(\"RP\", \"op_Equality\", [IlVar(\"p\"), IlVar(\"q\")]), \"bool\"); IlIf([(IlUn(Not, IlVar(\"__tcs_t1\")), { IlTemp(\"__tcs_t0\", IlWith(IlStructCopy(IlVar(\"q\"), False), [(\"A\", IlLit(Int, 3))]), \"RP\"); IlAssign(IlVar(\"__tcs_t1\"), IlParen(IlUn(Not, IlStaticCall(\"RP\", \"op_Equality\", [IlVar(\"p\"), IlVar(\"__tcs_t0\")])))) })], null); IlReturn(IlVar(\"__tcs_t1\")) }", Body(Structs, "Same"));
    }

    // The variable of a foreach and the parameter of a function value take the element as the runtime has it: the body copies it first
    [Fact]
    public void AnElementTheRuntimePasses_IsCopiedWhereTheBodyStarts()
    {
        Assert.Contains("IlForeachList(\"v\", IlVar(\"l\"), { IlAssign(IlVar(\"v\"), IlStructCopy(IlVar(\"v\"), False)); ", Body(Structs, "Loop"));
        Assert.Contains("IlClosure([\"v\"], { IlAssign(IlVar(\"v\"), IlStructCopy(IlVar(\"v\"), False)); IlReturn(IlField(IlVar(\"v\"), \"X\")) }, null)", Body(Structs, "Fn"));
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
        return IlNodes.Dump(MethodOf(Exported(Generics), type, method).Body);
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
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Id<int>(int)\", [IlLit(Int, 2)]), \"int\"); IlLocal(\"b\", IlStaticCall(\"Box_of_int\", \"Of(int:!0)\", [IlVar(\"__tcs_t0\")]), \"Box_of_int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Pick<int>(List<int>,int)\", [IlVar(\"l\"), IlLit(Int, 0)]), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlVar(\"__tcs_t1\")); IlTemp(\"__tcs_t2\", IlField(IlNonNull(IlVar(\"b\")), \"Value\"), \"int\"); IlTemp(\"__tcs_t3\", IlField(IlNewObj(\"Box_of_int\", [IlLit(Int, 3)], \"new(int)\"), \"Value\"), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t2\"), IlVar(\"__tcs_t3\"))) }", body);
        Assert.Contains("IlStaticCall(\"P\", \"Pick<int>(List<int>,int)\", [IlVar(\"l\"), IlLit(Int, 0)])", body);
        Assert.Contains("IlNewObj(\"Box_of_int\", [IlLit(Int, 3)], \"new(int)\")", body);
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
        Assert.Contains("IlReturn(IlNewObj(\"Thing\", [], \"new\"))", IlNodes.Dump(MethodOf(export, "P", "Make").Body));
        InOrder(IlNodes.Dump(MethodOf(export, "P", "Store<int>(Box_of_int,int[],int)").Body), "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlVar(\"v\"))",
            "IlAssign(IlIndex(IlVar(\"a\"), IlLit(Int, 0), True), IlVar(\"v\"))",
            "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlLit(Int, 0))");
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Value\"), IlLit(Null, null))", IlNodes.Dump(MethodOf(export, "P", "Store<string>(Box_of_string,string[],string)").Body));
        Assert.Contains("IlCall(\"__tcs_str\", [IlField(IlVar(\"self\"), \"Value\")])", IlNodes.Dump(MethodOf(export, "Box_of_int", "Show").Body));
        Assert.Contains("IlBin(Coalesce, IlField(IlVar(\"self\"), \"Value\"), IlLit(String, \"\"))", IlNodes.Dump(MethodOf(export, "Box_of_string", "Show").Body));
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
        foreach (var c in export.Classes) names.Add(c.Name);
        foreach (var st in export.Structs) names.Add(st.Name);
        Assert.Equal(1, names.Count(n => n == "Box_of_int"));
        Assert.Contains("ValueTuple_of_int_Box_of_int", names);
        Assert.DoesNotContain(names, n => n.StartsWith("Unused") || n == "Box");
    }

    // An extension method called on its first argument is the static call
    [Fact]
    public void AnExtensionMethod_IsAStaticCallWithTheReceiverFirst()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Twice(int)\", [IlVar(\"n\")]), \"int\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Twice(int)\", [IlVar(\"n\")]), \"int\"); IlReturn(IlBin(AddNum, IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"))) }", GenericBody("P", "Extended"));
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
        Assert.Equal("{ IlLocal(\"__tcs_t0\", null, \"int\"); IlIf([(IlNullableHasValue(IlVar(\"a\")), { IlAssign(IlVar(\"__tcs_t0\"), IlNullableValue(IlVar(\"a\"))) })], { IlAssign(IlVar(\"__tcs_t0\"), IlStaticCall(\"P\", \"Arg()\", [])) }); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Rest, "Coalesced"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNullableGetOrDefault(IlVar(\"a\"), IlVar(\"__tcs_t0\"))) }", Body(Rest, "Fallback"));
    }

    // `x ??= v` evaluates and writes v only when x has no value
    [Fact]
    public void ACoalescingAssignment_WritesOnlyWhenThereIsNoValue()
    {
        var body = Body(Rest, "CoalesceAssign");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Opt\"), \"int?\"); IlIf([(IlUn(Not, IlNullableHasValue(IlVar(\"__tcs_t0\"))), { IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"Opt\"), IlNullableWrap(IlVar(\"__tcs_t1\"), \"int\")) })], null) }", body);
    }

    // A built-in method on a variable of a value type reads the variable after its argument
    [Fact]
    public void ABuiltinMethodOnAVariable_ReadsItAfterTheArgument()
    {
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlNonNull(IlVar(\"b\")), \"Box\"); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlCall(\"Math.CompareTo\", [IlField(IlNonNull(IlVar(\"__tcs_t0\")), \"F\"), IlVar(\"__tcs_t1\")])) }", Body(Rest, "Compare"));
    }

    // The numbers of an enum of a narrow type are wrapped to its range
    [Fact]
    public void AnEnumOfANarrowType_IsWrapped()
    {
        var body = Body(Rest, "Wrapped");
        Assert.Contains("IlAssign(IlVar(\"s\"), IlParen(IlBin(BitAnd, IlBin(AddNum, IlVar(\"s\"), IlLit(Int, 1)), IlLit(Int, 255))))", body);
        Assert.Contains("IlReturn(IlParen(IlBin(BitAnd, IlVar(\"n\"), IlLit(Int, 255))))", body);
    }

    // The text of a struct that declares ToString() is made on a copy, the text of an object that declares it is empty for null, and a `T?` and an object have the text of what they hold
    [Fact]
    public void TheTextOfAnyValue()
    {
        var body = Body(Rest, "Texts");
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"V\", \"ToString()\", [IlStructCopy(IlVar(\"v\"), False)]), \"string\"); IlLocal(\"__tcs_b0\", IlVar(\"b\"), \"Box\"); IlLocal(\"__tcs_t1\", null, \"string\"); IlIf([(IlBin(Ne, IlVar(\"__tcs_b0\"), IlLit(Null, null)), { IlAssign(IlVar(\"__tcs_t1\"), IlInvoke(IlNonNull(IlVar(\"__tcs_b0\")), \"ToString()\", [])) })], { IlAssign(IlVar(\"__tcs_t1\"), IlLit(String, \"\")) }); IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"\"), IlBin(Coalesce, IlVar(\"__tcs_t0\"), IlLit(String, \"\"))), IlBin(Coalesce, IlVar(\"__tcs_t1\"), IlLit(String, \"\"))), IlCall(\"__tcs_nstr\", [IlVar(\"o\")])), IlCall(\"__tcs_nstr\", [IlVar(\"n\")])), IlBin(Concat, IlCall(\"String.FormatEnum\", [IlVar(\"c\"), IlLit(String, \"Color\"), IlLit(String, \"D\")]), IlCall(\"String.Align\", [IlCall(\"__tcs_nstr\", [IlVar(\"n\")]), IlLit(Int, 3)])))) }", body);
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"V\", \"ToString()\", [IlStructCopy(IlVar(\"v\"), False)]), \"string\"); IlLocal(\"__tcs_b0\", IlVar(\"b\"), \"Box\"); IlLocal(\"__tcs_t1\", null, \"string\"); IlIf([(IlBin(Ne, IlVar(\"__tcs_b0\"), IlLit(Null, null)), { IlAssign(IlVar(\"__tcs_t1\"), IlInvoke(IlNonNull(IlVar(\"__tcs_b0\")), \"ToString()\", [])) })], { IlAssign(IlVar(\"__tcs_t1\"), IlLit(String, \"\")) }); IlReturn(IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlBin(Concat, IlLit(String, \"\"), IlBin(Coalesce, IlVar(\"__tcs_t0\"), IlLit(String, \"\"))), IlBin(Coalesce, IlVar(\"__tcs_t1\"), IlLit(String, \"\"))), IlCall(\"__tcs_nstr\", [IlVar(\"o\")])), IlCall(\"__tcs_nstr\", [IlVar(\"n\")])), IlBin(Concat, IlCall(\"String.FormatEnum\", [IlVar(\"c\"), IlLit(String, \"Color\"), IlLit(String, \"D\")]), IlCall(\"String.Align\", [IlCall(\"__tcs_nstr\", [IlVar(\"n\")]), IlLit(Int, 3)])))) }", body);
        InOrder(body, "IlCall(\"__tcs_nstr\", [IlVar(\"o\")])", "IlCall(\"__tcs_nstr\", [IlVar(\"n\")])", "IlCall(\"String.FormatEnum\", [IlVar(\"c\"), IlLit(String, \"Color\"), IlLit(String, \"D\")])",
            "IlCall(\"String.Align\", [IlCall(\"__tcs_nstr\", [IlVar(\"n\")]), IlLit(Int, 3)])");
    }

    // An operator the program declares is a call of its method, with the operands as arguments
    [Fact]
    public void AnOperatorOfTheProgram_IsACallOfItsMethod()
    {
        var body = Body(Rest, "Added");
        Assert.Contains("IlAssign(IlVar(\"a\"), IlStructCopy(IlStaticCall(\"V\", \"__add(V,V)\", [IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)]), False))", body);
        Assert.Contains("IlReturn(IlStructCopy(IlStaticCall(\"V\", \"__add(V,V)\", [IlStructCopy(IlVar(\"a\"), False), IlStructCopy(IlVar(\"b\"), False)]), False))", body);
    }

    // An object with an initializer is the object in a temporary and one statement for each member, in order
    [Fact]
    public void AnInitializer_SetsTheMembersInOrder()
    {
        Assert.Equal("{ IlLocal(\"__tcs_b0\", IlNewObj(\"Box\", [], \"new\"), \"Box\"); IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlAssign(IlField(IlNonNull(IlVar(\"__tcs_b0\")), \"F\"), IlVar(\"__tcs_t0\")); IlTemp(\"__tcs_t1\", IlField(IlNonNull(IlVar(\"__tcs_b0\")), \"Tags\"), \"System.Collections.Generic.List<int>\"); IlCallStat(IlCall(\"List.Add\", [IlVar(\"__tcs_t1\"), IlLit(Int, 1)])); IlAssign(IlField(IlField(IlNonNull(IlVar(\"__tcs_b0\")), \"P\"), \"X\"), IlLit(Int, 2)); IlReturn(IlVar(\"__tcs_b0\")) }", Body(Rest, "Made"));
        Assert.Equal("{ IlTemp(\"__tcs_t0\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlReturn(IlNewDict(\"string\", \"int\", [(IlLit(String, \"a\"), IlVar(\"__tcs_t0\"))])) }", Body(Rest, "Pairs"));
        Assert.Equal("{ IlLocal(\"__tcs_t0\", IlNewHashSet(\"System.Collections.Generic.HashSet<int>\"), \"System.Collections.Generic.HashSet<int>\"); IlCallStat(IlCall(\"TcsHashSet.Add\", [IlVar(\"__tcs_t0\"), IlLit(Int, 1)])); IlTemp(\"__tcs_t1\", IlStaticCall(\"P\", \"Arg()\", []), \"int\"); IlCallStat(IlCall(\"TcsHashSet.Add\", [IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")])); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Rest, "Set"));
    }

    // `a?.b` evaluates a once and reads b under the test that a is not null
    [Fact]
    public void AConditionalAccess_IsATestOnTheReceiverHeldOnce()
    {
        Assert.Equal("{ IlLocal(\"__tcs_b0\", IlVar(\"b\"), \"Box\"); IlLocal(\"__tcs_t0\", null, \"int?\"); IlIf([(IlBin(Ne, IlVar(\"__tcs_b0\"), IlLit(Null, null)), { IlLocal(\"__tcs_b1\", IlField(IlNonNull(IlVar(\"__tcs_b0\")), \"Next\"), \"Box\"); IlLocal(\"__tcs_t1\", null, \"int?\"); IlIf([(IlBin(Ne, IlVar(\"__tcs_b1\"), IlLit(Null, null)), { IlTemp(\"__tcs_t2\", IlField(IlNonNull(IlVar(\"__tcs_b1\")), \"F\"), \"int\"); IlAssign(IlVar(\"__tcs_t1\"), IlNullableWrap(IlVar(\"__tcs_t2\"), \"int\")) })], { IlAssign(IlVar(\"__tcs_t1\"), IlLit(Null, null)) }); IlAssign(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\")) })], { IlAssign(IlVar(\"__tcs_t0\"), IlLit(Null, null)) }); IlReturn(IlVar(\"__tcs_t0\")) }", Body(Rest, "Linked"));
        Assert.Equal("{ IlLocal(\"__tcs_b0\", IlVar(\"b\"), \"Box\"); IlIf([(IlBin(Ne, IlVar(\"__tcs_b0\"), IlLit(Null, null)), { IlTemp(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"__tcs_b0\")), \"Next\"), \"Box\"); IlCallStat(IlInvoke(IlNonNull(IlVar(\"__tcs_t0\")), \"Get()\", [])) })], null) }", Body(Rest, "LinkedCall"));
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
        InOrder(Body(Rest, "Swap"), "IlLocal(\"__tcs_t0\", IlField(IlNonNull(IlVar(\"b\")), \"Arr\")", "IlLocal(\"__tcs_t1\", " + Call, "IlLocal(\"__tcs_b0\", IlVar(\"x\"), \"int\")",
            "IlLocal(\"__tcs_b1\", IlField(IlNonNull(IlVar(\"b\")), \"F\"), \"int\")", "IlAssign(IlField(IlNonNull(IlVar(\"b\")), \"F\"), IlVar(\"__tcs_b0\"))",
            "IlAssign(IlIndex(IlVar(\"__tcs_t0\"), IlVar(\"__tcs_t1\"), True), IlVar(\"__tcs_b1\"))");
    }

    // Forms that have a bound tree
    [Theory]
    [InlineData("static void G(Func<V, int> f) { } static void F() { G(v => v.X); }")]
    [InlineData("static V F(V[] a) { return a[0]; }")]
    [InlineData("static void F(List<V> l, V v) { l.Add(v); }")]
    [InlineData("static int F(Dictionary<int, int> d) { return d.Keys.Count; }")]
    [InlineData("static int F(HashSet<V> h) { int n = 0; foreach (var x in h) n += x.X; return n; }")]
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
    [InlineData("static int F(Dictionary<Func<int>, int> d) { return d.Count; }")]
    public void AMember_HasIl(string member)
    {
        AssertEveryBodyHasIl(Exported(WithMembers(member + " public static void Main() { }")));
    }
}
