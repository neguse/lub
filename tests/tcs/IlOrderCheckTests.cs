using Tcs;

namespace TinyCs.Tests;

// The backends write a node as it is, and make no temporary for the order of its operands: the IL does not depend on that order (il-spec §4).
// The IL check refuses an IL in which it does, whatever made the IL
public class IlOrderCheckTests
{
    private static readonly IlType Box = IlType.Declared(IlTypeKind.Class, "Box");
    private static readonly IlType Pt = IlType.Declared(IlTypeKind.Struct, "Pt");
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
    public void OperandsThatDoNotAct_AreInAnyOrder()
    {
        Assert.Empty(Found(Return(Add(A, B))));
        Assert.Empty(Found(Return(Add(Call("F"), IlLiterals.Int(1)))));
        Assert.Empty(Found(Return(Add(A, Call("F")))));
        // `&&` evaluates its right side only after the left
        var and = new IlBin(IlBinOp.And, new IlStaticCall("P", "G", new List<IlExpr>(), IlType.Bool, null), new IlStaticCall("P", "H", new List<IlExpr>(), IlType.Bool, null), IlType.Bool, null);
        Assert.Empty(Found(Return(and)));
    }

    [Fact]
    public void TwoOperandsThatAct_AreRefused()
    {
        Assert.Contains("P.M: operands depend on the order they are evaluated in: IlBin(AddNum, IlStaticCall(\"P\", \"F\", []), IlStaticCall(\"P\", \"G\", []))", Assert.Single(Found(Return(Add(Call("F"), Call("G"))))));
        var args = new List<IlExpr> { A, Call("F"), B, Call("G") };
        Assert.Single(Found(Return(new IlStaticCall("P", "H", args, IlType.Int, null))));
        // A read that can fault acts too
        var box = new IlVar("o", Box, null);
        Assert.Single(Found(Return(Add(new IlField(new IlNonNull(box, Box, null), "F", IlType.Int, null), Call("F")))));
    }

    // A call can run a function value, and that one can write a variable it has from the body around it
    [Fact]
    public void AVariableAFunctionValueWrites_IsNotReadNextToAnOperandThatActs()
    {
        var write = new IlBlock(new List<IlStat> { new IlAssign(A, IlLiterals.Int(1), null) });
        var closure = new IlLocal("f", new IlClosure(new List<string>(), write, null, new List<string> { "a" }, null, null), null, null);
        Assert.Single(Found(closure, Return(Add(A, Call("F")))));
        Assert.Empty(Found(closure, Return(Add(B, Call("F")))));
        Assert.Empty(Found(closure, Return(Add(A, B))));
    }

    // The check of a receiver comes after the arguments
    [Fact]
    public void AnArgumentThatActs_IsNotAfterACheckedReceiver()
    {
        var recv = new IlNonNull(new IlVar("o", Box, null), Box, null);
        Assert.Contains("an argument acts before the check of the receiver", Assert.Single(Found(Return(new IlInvoke(recv, "Plus", new List<IlExpr> { Call("F") }, IlType.Int, null)))));
        Assert.Empty(Found(Return(new IlInvoke(recv, "Plus", new List<IlExpr> { A }, IlType.Int, null))));
        // The object a method runs on is never null: the argument may act
        var self = new IlVar("self", Box, null);
        Assert.Empty(Found(Return(new IlInvoke(self, "Plus", new List<IlExpr> { Call("F") }, IlType.Int, null))));
    }

    // A method of a struct is called on the variable the struct is in: the variable is read when the method is called
    [Fact]
    public void TheVariableAStructMethodIsCalledOn_IsAPlace()
    {
        var write = new IlBlock(new List<IlStat> { new IlAssign(new IlVar("s", Pt, null), new IlNewObj("Pt", new List<IlExpr>(), "new", Pt, null), null) });
        var closure = new IlLocal("f", new IlClosure(new List<string>(), write, null, new List<string> { "s" }, null, null), null, null);
        var s = new IlVar("s", Pt, null);
        Assert.Empty(Found(closure, Return(new IlStaticCall("Pt", "Move", new List<IlExpr> { s, Call("F") }, IlType.Int, null))));
        // As a value it is read before the call
        Assert.Single(Found(closure, Return(new IlStaticCall("P", "Take", new List<IlExpr> { s, Call("F") }, IlType.Int, null))));
        // The operands that find the variable are operands of the call
        var element = new IlIndex(new IlVar("arr", IlType.Of1(IlTypeKind.Array, "Pt[]", Pt), null), Call("G"), true, false, Pt, null);
        Assert.Single(Found(Return(new IlStaticCall("Pt", "Move", new List<IlExpr> { element, Call("F") }, IlType.Int, null))));
    }

    // The operands of the place an assignment writes are evaluated with its value
    [Fact]
    public void TheOperandsOfAnAssignedPlace_AreOperandsOfTheAssignment()
    {
        var arr = new IlVar("arr", IlType.Of1(IlTypeKind.Array, "int[]", IlType.Int), null);
        Assert.Single(Found(new IlAssign(new IlIndex(arr, Call("F"), true, false, IlType.Int, null), Call("G"), null)));
        Assert.Empty(Found(new IlAssign(new IlIndex(arr, A, true, false, IlType.Int, null), Call("G"), null)));
        // The check of the object a field is in is the write's own: the value comes before it
        var o = new IlNonNull(new IlVar("o", Box, null), Box, null);
        Assert.Empty(Found(new IlAssign(new IlField(o, "F", IlType.Int, null), Call("G"), null)));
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
