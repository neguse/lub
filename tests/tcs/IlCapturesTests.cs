using Tcs;
namespace TinyCs.Tests;

/// <summary>closure が外から捕捉する変数の名前を IL が持つこと (Compiler/IlCaptures.cs) を確かめる。</summary>
public class IlCapturesTests
{
    private static IlVar Var(string name) => new IlVar(name, IlType.Int, null);

    private static IlBlock Block(params IlStat[] stats) => new IlBlock(stats.ToList());

    private static IlClosure Returning(IlExpr value, params string[] parameters) =>
        IlCaptures.Closure(parameters.ToList(), null, value, null, null);

    private static IlClosure Running(IlBlock body, params string[] parameters) =>
        IlCaptures.Closure(parameters.ToList(), body, null, null, null);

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
        var body = Block(new IlDo(inner, null), new IlReturn(Var("t"), null));
        Assert.Equal(["u", "t"], Running(body).Free);
    }

    [Fact]
    public void LoopVariablesAndDeclaringAssignmentsAreLocals()
    {
        var loop = new IlNumericFor("i", Var("from"), Var("to"), false, Block(new IlAssign(Var("s"), Var("i"), null)), null);
        var each = new IlForeachList("item", Var("list"), Block(new IlAssign(Var("s"), Var("item"), null)), null);
        var pairs = new IlForPairs("k", "v", Var("dict"), Block(new IlAssign(Var("k"), Var("v"), null)), null);
        var declare = new IlMultiAssign(new List<IlExpr> { Var("m"), Var("n") }, new List<IlExpr> { Var("pair") }, true, null);
        var body = Block(loop, each, pairs, declare, new IlReturn(IlTyping.Bin(IlBinOp.AddNum, Var("m"), Var("n"), null), null));
        Assert.Equal(["from", "to", "s", "list", "dict", "pair"], Running(body).Free);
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
