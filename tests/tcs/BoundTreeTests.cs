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

    private static string Body(string method)
    {
        foreach (var c in Exported(Program).Classes)
        {
            foreach (var m in c.Methods)
            {
                if (c.Name == "P" && m.Name == method) return IlNodes.Dump(m.Body);
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + method);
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
                public static int F(int[] a) { return a[0]; }
                public static void Main() { }
            }
            """);
        Assert.Equal(1, export.BoundBodies);
        Assert.Equal(["expression Index"], export.UnboundBodies);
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
}
