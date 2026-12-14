using Tcs;
namespace TinyCs.Tests;

/// <summary>closure が外から捕捉する変数の名前を IL が持つこと (Compiler/IlCaptures.cs) を確かめる。</summary>
public class IlCapturesTests
{
    private static IlVar Var(string name) => new IlVar(name, IlType.Int, null);

    private static IlBlock Block(params IlStat[] stats) => new IlBlock(stats.ToList());

    private static IlClosure Returning(IlExpr value, params string[] parameters) =>
        IlCaptures.Closure(0, parameters.ToList(), null, value, null, null);

    private static IlClosure Running(IlBlock body, params string[] parameters) =>
        IlCaptures.Closure(0, parameters.ToList(), body, null, null, null);

    [Fact]
    public void FreeNamesAreTheVariablesDeclaredOutside_InTheOrderTheyAppear()
    {
        var sum = IlTyping.Bin(IlBinOp.AddNum, IlTyping.Bin(IlBinOp.AddNum, Var("b"), Var("p"), null), IlTyping.Bin(IlBinOp.AddNum, Var("a"), Var("b"), null), null);
        Assert.Equal(["b", "a"], Returning(sum, "p").Free);
    }

    [Fact]
    public void LocalOfTheClosureIsNotFree_FromItsDeclarationOn()
    {
        // `var x = x0 + y; return x + y;` and a use of z before the closure declares its own z
        var body = Block(
            new IlAssign(Var("z"), IlLiterals.Int(1), null),
            new IlLocal("x", IlTyping.Bin(IlBinOp.AddNum, Var("x0"), Var("y"), null), null, null),
            new IlLocal("z", null, IlType.Int, null),
            new IlReturn(IlTyping.Bin(IlBinOp.AddNum, Var("x"), Var("z"), null), null));
        Assert.Equal(["z", "x0", "y"], Running(body).Free);
    }

    [Fact]
    public void DeclarationInAnInnerBlockEndsWithTheBlock()
    {
        var inner = Block(new IlLocal("t", IlLiterals.Int(1), null, null), new IlAssign(Var("t"), Var("u"), null));
        var body = Block(new IlScope(inner, null), new IlReturn(Var("t"), null));
        Assert.Equal(["u", "t"], Running(body).Free);
    }

    [Fact]
    public void LoopVariablesAndTemporariesAreLocals()
    {
        var loop = new IlLoop(new IlLabel(), Block(new IlLocal("i", Var("from"), IlType.Int, null), new IlAssign(Var("s"), Var("i"), null)), null);
        var each = new IlLoop(new IlLabel(), Block(new IlLocal("item", Var("list"), IlType.Int, null), new IlAssign(Var("s"), Var("item"), null)), null);
        var m = new IlTemp("m", Var("pair"), IlType.Int, null);
        var n = new IlLocal("n", Var("m"), IlType.Int, null);
        var body = Block(loop, each, m, n, new IlReturn(Var("n"), null));
        Assert.Equal(["from", "s", "list", "pair"], Running(body).Free);
    }

    // The statements of a labeled statement are in the scope around it: a local declared in it is still there after it
    [Fact]
    public void ALabeledStatementIsNotAScope()
    {
        var labeled = new IlLabeled(new IlLabel(), Block(new IlLocal("t", Var("u"), IlType.Int, null)), null);
        Assert.Equal(["u"], Running(Block(labeled, new IlReturn(Var("t"), null))).Free);
        var scope = new IlScope(Block(new IlLocal("t", Var("u"), IlType.Int, null)), null);
        Assert.Equal(["u", "t"], Running(Block(scope, new IlReturn(Var("t"), null))).Free);
    }

    [Fact]
    public void FreeNamesOfANestedClosurePassThroughUnlessDeclaredHere()
    {
        var nested = Returning(IlTyping.Bin(IlBinOp.AddNum, IlTyping.Bin(IlBinOp.AddNum, Var("outer"), Var("mine"), null), Var("q"), null), "q");
        var body = Block(new IlLocal("mine", IlLiterals.Int(1), null, null), new IlReturn(nested, null));
        var closure = Running(body);
        Assert.Equal(["outer"], closure.Free);
        // The closure's own variable that the nested closure captures
        Assert.Equal(["mine"], IlCaptures.CapturedIn(body).Where(name => name != "outer"));
    }

    [Fact]
    public void CapturedInAFunctionAreTheFreeNamesOfItsClosures()
    {
        var first = Returning(Var("a"));
        var second = Returning(IlTyping.Bin(IlBinOp.AddNum, Var("b"), Var("a"), null));
        var body = Block(
            new IlLocal("f", first, null, null),
            new IlIf(new List<IlArm> { new IlArm(Var("c"), Block(new IlReturn(second, null))) }, null, null));
        Assert.Equal(["a", "b"], IlCaptures.CapturedIn(body));
        Assert.Empty(IlCaptures.CapturedIn(Block(new IlReturn(Var("a"), null))));
    }

    [Fact]
    public void LambdaOfAProgramHasItsFreeNames()
    {
        var program = IlExport.Export(["""
            using System;
            public static class P
            {
                public static Func<int, int> Adder(int by)
                {
                    int count = 0;
                    return x => { int local = x + by; count += local; return count; };
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var body = program.Classes.Single().Methods.Single().Body!;
        var closure = (IlClosure)body.Stats.OfType<IlReturn>().Single().Value!;
        Assert.Equal(2, closure.Free.Count);
        Assert.Equal(closure.Free, IlCaptures.CapturedIn(body));
    }
}
