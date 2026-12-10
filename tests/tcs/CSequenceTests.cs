using Tcs;
using TcsC;

namespace TinyCs.Tests;

// C does not order the operands of an expression, so CSequence puts the operands before one that does something in temps:
// the C backend writes the operands as they are and makes no temp for the order itself
public class CSequenceTests
{
    private const string Program = """
        using System;
        public class Box { public int F; }
        public static class P
        {
            static int Arg() { return 1; }
            static Box Make() { return null; }
            public static int Plain(int a, int b) { return a + b; }
            public static int Literal() { return Arg() + 1; }
            public static int Before(int a) { return a + Arg(); }
            public static int After(int a) { return Arg() + a; }
            public static int Both() { return Arg() - Arg(); }
            public static bool Logical(int a) { return a > 0 && Arg() > 0; }
            public static Box Fallback(Box b) { return Make() ?? b; }
            public static Box FallbackOfVariable(Box a, Box b) { return a ?? b; }
            public static bool Test(object o) { return Make() is Box; }
            public static void Main() { }
        }
        """;

    private static string Body(string method)
    {
        var session = new Session("") { ExportOnly = true };
        session.SetSource("p.cs", Program);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        CSequence.Apply(result.Export!);
        foreach (var c in result.Export!.Classes)
        {
            if (c.Name != "P") continue;
            foreach (var m in c.Methods)
            {
                if (m.Name == method) return IlNodes.Dump(m.Body);
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + method);
    }

    [Theory]
    [InlineData("Plain")]
    [InlineData("Literal")]
    [InlineData("Logical")]
    [InlineData("FallbackOfVariable")]
    public void OperandsWhoseOrderCannotBeSeen_StayAsTheyAre(string method)
    {
        Assert.DoesNotContain("__tcs_op", Body(method));
    }

    [Fact]
    public void OperandBeforeOneThatDoesSomething_GoesToATemp()
    {
        var before = Body("Before");
        Assert.Contains("IlLocal(\"__tcs_op0\", IlVar(\"a\")", before);
        Assert.Contains("IlBin(AddNum, IlVar(\"__tcs_op0\"), IlStaticCall(", before);

        // The call is first: once it is in a temp, nothing in the expression does anything
        var after = Body("After");
        Assert.Contains("IlLocal(\"__tcs_op0\", IlStaticCall(", after);
        Assert.Contains("IlBin(AddNum, IlVar(\"__tcs_op0\"), IlVar(\"a\"))", after);

        var both = Body("Both");
        Assert.Contains("IlLocal(\"__tcs_op0\", IlStaticCall(", both);
        Assert.Contains("IlBin(Sub, IlVar(\"__tcs_op0\"), IlStaticCall(", both);
    }

    // `a ?? b` and a type test name their operand twice in C
    [Fact]
    public void OperandWrittenTwice_GoesToATemp()
    {
        Assert.Contains("IlBin(Coalesce, IlVar(\"__tcs_op0\"), IlVar(\"b\"))", Body("Fallback"));
        Assert.Contains("IlIsType(IlVar(\"__tcs_op0\")", Body("Test"));
    }

    [Fact]
    public void IsSequenced_TellsAnExpressionWhoseOrderCanBeSeen()
    {
        var a = new IlVar("a", IlType.Int, null);
        var call = new IlStaticCall("P", "Arg", new List<IlExpr>(), IlType.Int, null);
        Assert.True(CSequence.IsSequenced(new IlBin(IlBinOp.AddNum, a, a, IlType.Int, null)));
        Assert.True(CSequence.IsSequenced(new IlBin(IlBinOp.AddNum, call, IlLiterals.Int(1), IlType.Int, null)));
        Assert.False(CSequence.IsSequenced(new IlBin(IlBinOp.AddNum, a, call, IlType.Int, null)));
        Assert.False(CSequence.IsSequenced(new IlBin(IlBinOp.AddNum, call, a, IlType.Int, null)));
        Assert.True(CSequence.IsSequenced(new IlBin(IlBinOp.AddNum, new IlVar("__tcs_op0", IlType.Int, null), call, IlType.Int, null)));
    }
}
