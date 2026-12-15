using Tcs;

namespace TinyCs.Tests;

// The backends write a statement as it is, and decide no order inside it: a statement runs at most one operation, as its whole value, and every operand does nothing (il-spec §4).
// The IL check refuses an IL in which that does not hold, whatever made the IL
public class IlOrderCheckTests
{
    private static readonly IlType Box = IlType.Declared(IlTypeKind.Class, "Box");
    private static readonly IlType Pt = IlType.Declared(IlTypeKind.Struct, "Pt");
    private static readonly IlExpr A = new IlVar("a", IlType.Int, null);
    private static readonly IlExpr B = new IlVar("b", IlType.Int, null);

    private static IlExpr Call(string name)
    {
        return new IlStaticCall(IlNames.Named(IlRefKind.Method, "P", name), new List<IlExpr>(), IlType.Int, null);
    }

    private static IlExpr Add(IlExpr l, IlExpr r)
    {
        return new IlBin(IlBinOp.AddNum, l, r, IlType.Int, null);
    }

    // What the check finds in a method P.M with these statements. Pt is a struct with the instance method Move
    private static List<string> Found(params IlStat[] stats)
    {
        var program = new ExportResult();
        var p = new ExClass { Name = "P" };
        p.Methods.Add(new ExMethod { Name = "M", IsStatic = true, Body = new IlBlock(stats.ToList()) });
        program.Classes.Add(p);
        var pt = new ExStruct { Name = "Pt" };
        pt.Methods.Add(new ExMethod { Name = "Move" });
        program.Structs.Add(pt);
        var found = new List<string>();
        IlOrderCheck.Check(program, found);
        return found;
    }

    private static IlStat Return(IlExpr e) => new IlReturn(e, null);

    [Fact]
    public void AnOperation_IsTheWholeValueOfAStatement()
    {
        Assert.Empty(Found(Return(Add(A, B))));
        Assert.Empty(Found(Return(Call("F"))));
        Assert.Empty(Found(new IlLocal("x", Call("F"), IlType.Int, null)));
        Assert.Empty(Found(new IlTemp("t", Call("F"), IlType.Int, null), Return(Add(new IlVar("t", IlType.Int, null), IlLiterals.Int(1)))));
        Assert.Empty(Found(new IlAssign(A, Call("F"), null)));
        Assert.Empty(Found(new IlCallStat(Call("F"), null)));
        // The copy of a struct is of the value the operation gives
        Assert.Empty(Found(Return(new IlStructCopy(new IlStaticCall(IlNames.Named(IlRefKind.Method, "P", "Make"), new List<IlExpr>(), Pt, null), false, Pt, null))));
    }

    [Fact]
    public void AnOperationThatIsAnOperand_IsRefused()
    {
        Assert.Contains("P.M: an operation is not the whole value of a statement: IlStaticCall(\"P\", \"F\", [])", Assert.Single(Found(Return(Add(Call("F"), IlLiterals.Int(1))))));
        Assert.Equal(2, Found(Return(Add(Call("F"), Call("G")))).Count);
        var args = new List<IlExpr> { A, Call("F"), B };
        Assert.Single(Found(Return(new IlStaticCall(IlNames.Named(IlRefKind.Method, "P", "H"), args, IlType.Int, null))));
        // A read that can fault is an operation too
        var box = new IlVar("o", Box, null);
        var read = new IlField(new IlNonNull(box, Box, null), IlNames.Named(IlRefKind.Field, "", "F"), IlType.Int, null);
        Assert.Empty(Found(Return(read)));
        Assert.Single(Found(Return(Add(read, A))));
        // A field of the object a method runs on, and of a struct, does nothing
        Assert.Empty(Found(Return(Add(new IlField(new IlVar("<this>", Box, null), IlNames.Named(IlRefKind.Field, "", "F"), IlType.Int, null), A))));
        Assert.Empty(Found(Return(Add(new IlField(new IlVar("s", Pt, null), IlNames.Named(IlRefKind.Field, "", "X"), IlType.Int, null), A))));
    }

    // The operand of `&&`, `||`, `?:` that is evaluated only when it is needed does nothing either: one with an operation is a statement under an if
    [Fact]
    public void AnOperandEvaluatedWhenNeeded_DoesNothing()
    {
        var g = new IlStaticCall(IlNames.Named(IlRefKind.Method, "P", "G"), new List<IlExpr>(), IlType.Bool, null);
        var flag = new IlVar("c", IlType.Bool, null);
        Assert.Single(Found(Return(new IlBin(IlBinOp.And, flag, g, IlType.Bool, null))));
        Assert.Single(Found(Return(new IlTernary(flag, Call("F"), A, IlType.Int, null))));
        Assert.Empty(Found(Return(new IlBin(IlBinOp.And, flag, new IlBin(IlBinOp.Lt, A, B, IlType.Bool, null), IlType.Bool, null))));
    }

    // A condition and the collection of a foreach are operands
    [Fact]
    public void ACondition_DoesNothing()
    {
        var g = new IlStaticCall(IlNames.Named(IlRefKind.Method, "P", "G"), new List<IlExpr>(), IlType.Bool, null);
        var empty = new IlBlock(new List<IlStat>());
        Assert.Single(Found(new IlIf(new List<IlArm> { new IlArm(g, empty) }, null, null)));
        var flag = new IlVar("c", IlType.Bool, null);
        Assert.Empty(Found(new IlIf(new List<IlArm> { new IlArm(flag, empty) }, null, null)));
        // The statements inside are checked as those of the body
        var inner = new IlBlock(new List<IlStat> { Return(Add(Call("F"), A)) });
        Assert.Single(Found(new IlIf(new List<IlArm> { new IlArm(flag, inner) }, null, null)));
        Assert.Single(Found(new IlLabeled(new IlLabel(), inner, null)));
        Assert.Single(Found(new IlLoop(new IlLabel(), inner, null)));
    }

    // The body of a function value is a body of its own
    [Fact]
    public void TheBodyOfAFunctionValue_IsCheckedAsABody()
    {
        var good = new IlBlock(new List<IlStat> { Return(Call("F")) });
        var bad = new IlBlock(new List<IlStat> { Return(Add(Call("F"), A)) });
        Assert.Empty(Found(new IlLocal("f", new IlClosure(0, new List<string>(), good, null, new List<string>(), null, null), null, null)));
        Assert.Single(Found(new IlLocal("f", new IlClosure(0, new List<string>(), bad, null, new List<string>(), null, null), null, null)));
        Assert.Empty(Found(new IlLocal("f", new IlClosure(0, new List<string>(), null, Call("F"), new List<string>(), null, null), null, null)));
        Assert.Single(Found(new IlLocal("f", new IlClosure(0, new List<string>(), null, Add(Call("F"), A), new List<string>(), null, null), null, null)));
    }

    // The check of a receiver is the operation's own: the receiver and the arguments do nothing
    [Fact]
    public void TheCheckOfAReceiver_IsPartOfItsOperation()
    {
        var recv = new IlNonNull(new IlVar("o", Box, null), Box, null);
        Assert.Empty(Found(Return(new IlInvoke(recv, IlNames.Named(IlRefKind.Method, "", "Plus"), new List<IlExpr> { A }, IlType.Int, null))));
        Assert.Single(Found(Return(new IlInvoke(recv, IlNames.Named(IlRefKind.Method, "", "Plus"), new List<IlExpr> { Call("F") }, IlType.Int, null))));
        var chained = new IlNonNull(new IlField(recv, IlNames.Named(IlRefKind.Field, "", "Next"), Box, null), Box, null);
        Assert.Single(Found(Return(new IlInvoke(chained, IlNames.Named(IlRefKind.Method, "", "Plus"), new List<IlExpr> { A }, IlType.Int, null))));
    }

    // A method of a struct is called on the variable the struct is in (IlByRef): the operands of the call are the values that find the variable.
    // A receiver that is a value is an operand like any other
    [Fact]
    public void TheVariableAStructMethodIsCalledOn_IsAPlace()
    {
        var o = new IlNonNull(new IlVar("o", Box, null), Box, null);
        var inObject = new IlField(o, IlNames.Named(IlRefKind.Field, "", "P"), Pt, null);
        Assert.Empty(Found(Return(new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pt", "Move"), new List<IlExpr> { new IlByRef(inObject, Pt, null), A }, IlType.Int, null))));
        var element = new IlIndex(new IlVar("arr", IlType.Of1(IlTypeKind.Array, "Pt[]", Pt), null), A, true, Pt, null);
        Assert.Empty(Found(Return(new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pt", "Move"), new List<IlExpr> { new IlByRef(element, Pt, null), A }, IlType.Int, null))));
        Assert.Single(Found(Return(new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pt", "Move"), new List<IlExpr> { element, A }, IlType.Int, null))));
        var found = new IlIndex(new IlVar("arr", IlType.Of1(IlTypeKind.Array, "Pt[]", Pt), null), Call("G"), true, Pt, null);
        Assert.Single(Found(Return(new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pt", "Move"), new List<IlExpr> { new IlByRef(found, Pt, null), A }, IlType.Int, null))));
    }

    // A write to a field of an object or to an element is the operation of its statement: the value it writes does nothing
    [Fact]
    public void AWriteThatIsAnOperation_TakesAValueThatDoesNothing()
    {
        var arr = new IlVar("arr", IlType.Of1(IlTypeKind.Array, "int[]", IlType.Int), null);
        Assert.Empty(Found(new IlAssign(new IlIndex(arr, A, true, IlType.Int, null), B, null)));
        Assert.Single(Found(new IlAssign(new IlIndex(arr, A, true, IlType.Int, null), Call("G"), null)));
        Assert.Single(Found(new IlAssign(new IlIndex(arr, Call("F"), true, IlType.Int, null), B, null)));
        var o = new IlNonNull(new IlVar("o", Box, null), Box, null);
        Assert.Empty(Found(new IlAssign(new IlField(o, IlNames.Named(IlRefKind.Field, "", "F"), IlType.Int, null), A, null)));
        Assert.Single(Found(new IlAssign(new IlField(o, IlNames.Named(IlRefKind.Field, "", "F"), IlType.Int, null), Call("G"), null)));
        // A part of a struct that is in a local is the local
        Assert.Empty(Found(new IlAssign(new IlField(new IlVar("s", Pt, null), IlNames.Named(IlRefKind.Field, "", "X"), IlType.Int, null), Call("G"), null)));
    }

    // The session runs the check on every program without errors: an IL that breaks the rule is an internal error, and no backend reads it
    [Fact]
    public void ACompiledProgram_PassesTheCheck()
    {
        var session = new Session("") { ExportOnly = true };
        session.SetSource("p.cs", """
            using System;
            public struct Pt { public int X; public int Move(int d) { X += d; return X; } }
            public class Box { public int F; public Pt P; public int Plus(int v) { return F + v; } }
            public static class P
            {
                static int T(int v) { Console.WriteLine(v); return v; }
                static int Run(Box b, int x)
                {
                    Func<int> bump = () => x++;
                    var p = new Pt();
                    int[] a = new int[4];
                    a[T(1)] = x + bump() + b.Plus(T(2)) + p.Move(T(3)) + b.P.Move(x);
                    b.F = T(4) + b.F;
                    return (b ?? new Box()).F + p.X + a[1];
                }
                public static void Main() { Console.WriteLine(Run(new Box(), 1)); }
            }
            """);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Export!.InternalErrors);
    }
}
