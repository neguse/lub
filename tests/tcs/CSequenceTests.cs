using Tcs;
using TcsC;

namespace TinyCs.Tests;

// C does not order the operands of an expression, so CSequence puts the operands before one that does something in temps:
// the C backend enters every expression it writes there, and makes no temp for the order itself
public class CSequenceTests
{
    private static readonly IlExpr A = new IlVar("a", IlType.Int, null);
    private static readonly IlExpr B = new IlVar("b", IlType.Int, null);

    private static IlExpr Call(string name)
    {
        return new IlStaticCall("P", name, new List<IlExpr>(), IlType.Int, null);
    }

    private static IlExpr Add(IlExpr l, IlExpr r)
    {
        return new IlBin(IlBinOp.AddNum, l, r, IlType.Int, null);
    }

    private static string Enter(IlExpr e)
    {
        return IlNodes.Dump(new CSequence(new ExportResult()).Enter(e));
    }

    [Fact]
    public void OperandsWhoseOrderCannotBeSeen_StayAsTheyAre()
    {
        Assert.DoesNotContain("__tcs_op", Enter(Add(A, B)));
        Assert.DoesNotContain("__tcs_op", Enter(Add(Call("F"), IlLiterals.Int(1))));
        // `&&` orders its sides in C as in C#
        var and = new IlBin(IlBinOp.And, new IlVar("c", IlType.Bool, null), new IlStaticCall("P", "G", new List<IlExpr>(), IlType.Bool, null), IlType.Bool, null);
        Assert.DoesNotContain("__tcs_op", Enter(and));
    }

    [Fact]
    public void OperandBeforeOneThatDoesSomething_GoesToATemp()
    {
        var before = Enter(Add(A, Call("F")));
        Assert.Contains("IlLocal(\"__tcs_op0\", IlVar(\"a\")", before);
        Assert.Contains("IlBin(AddNum, IlVar(\"__tcs_op0\"), IlStaticCall(", before);

        // The call is first: once it is in a temp, nothing in the expression does anything
        var after = Enter(Add(Call("F"), A));
        Assert.Contains("IlLocal(\"__tcs_op0\", IlStaticCall(", after);
        Assert.Contains("IlBin(AddNum, IlVar(\"__tcs_op0\"), IlVar(\"a\"))", after);

        var both = Enter(Add(Call("F"), Call("G")));
        Assert.Contains("IlLocal(\"__tcs_op0\", IlStaticCall(\"P\", \"F\"", both);
        Assert.Contains("IlBin(AddNum, IlVar(\"__tcs_op0\"), IlStaticCall(\"P\", \"G\"", both);
    }

    [Fact]
    public void ArgumentsOfACall_AreHeldUpToTheLastThatDoesSomething()
    {
        var args = new List<IlExpr> { A, Call("F"), B, Call("G"), IlLiterals.Int(1) };
        var call = Enter(new IlStaticCall("P", "H", args, IlType.Int, null));
        Assert.Contains("IlLocal(\"__tcs_op0\", IlVar(\"a\")", call);
        Assert.Contains("IlLocal(\"__tcs_op1\", IlStaticCall(\"P\", \"F\"", call);
        Assert.Contains("IlLocal(\"__tcs_op2\", IlVar(\"b\")", call);
        Assert.Contains("[IlVar(\"__tcs_op0\"), IlVar(\"__tcs_op1\"), IlVar(\"__tcs_op2\"), IlStaticCall(\"P\", \"G\", []), IlLit(Int, 1)]", call);
    }

    // `a ?? b` and a type test name their operand twice in C
    [Fact]
    public void OperandWrittenTwice_GoesToATemp()
    {
        var box = IlType.Declared(IlTypeKind.Class, "Box");
        var make = new IlStaticCall("P", "Make", new List<IlExpr>(), box, null);
        var fallback = new IlVar("b", box, null);
        Assert.Contains("IlBin(Coalesce, IlVar(\"__tcs_op0\"), IlVar(\"b\"))", Enter(new IlBin(IlBinOp.Coalesce, make, fallback, box, null)));
        Assert.DoesNotContain("__tcs_op", Enter(new IlBin(IlBinOp.Coalesce, fallback, fallback, box, null)));
        Assert.Contains("IlIsType(IlVar(\"__tcs_op0\")", Enter(new IlIsType(make, box, IlType.Bool, null)));
    }

    // The object a method runs on is never assigned, so it needs no temp
    [Fact]
    public void SelfOfAClass_IsNotHeld()
    {
        var self = new IlVar("self", IlType.Declared(IlTypeKind.Class, "Box"), null);
        var args = new List<IlExpr> { Call("F") };
        Assert.DoesNotContain("__tcs_op", Enter(new IlInvoke(self, "M", args, IlType.Int, null)));
    }

    [Fact]
    public void OutCall_PutsItsTempsBeforeTheStatement()
    {
        var args = new List<IlExpr> { A, Call("F") };
        var before = new List<IlStat>();
        var call = new CSequence(new ExportResult()).OutCall(new IlStaticCall("P", "H", args, IlType.Int, null), before);
        Assert.Single(before);
        Assert.Contains("IlLocal(\"__tcs_op0_0\", IlVar(\"a\")", IlNodes.Dump(before[0]));
        Assert.Contains("[IlVar(\"__tcs_op0_0\"), IlStaticCall(\"P\", \"F\", [])]", IlNodes.Dump(call));
    }
}
