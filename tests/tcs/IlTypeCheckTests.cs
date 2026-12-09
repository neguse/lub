using Tcs;
namespace TinyCs.Tests;

/// <summary>IL の値の式がすべて型を持つことの検査 (Compiler/IlTypeCheck.cs) を確かめる。</summary>
public class IlTypeCheckTests
{
    private static ExportResult ProgramReturning(IlExpr value)
    {
        var method = new ExMethod();
        method.Name = "F";
        method.Body = new IlBlock(new List<IlStat> { new IlReturn(value, null) });
        var holder = new ExClass();
        holder.Name = "Holder";
        holder.Methods.Add(method);
        var program = new ExportResult();
        program.Classes.Add(holder);
        return program;
    }

    [Fact]
    public void ExpressionWithoutATypeIsReportedWithItsPlace()
    {
        var inner = new IlVar("x", null, null);
        var found = IlTypeCheck.Untyped(ProgramReturning(new IlParen(inner, IlType.Int, null)));
        var line = Assert.Single(found);
        Assert.StartsWith("Holder.F: IlVar has no type", line);
    }

    [Fact]
    public void NullTakesItsTypeFromItsPlace()
    {
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(IlLiterals.Null())));
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(new IlParen(IlLiterals.Null(), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(IlLiterals.Int(1))));
    }

    private static ExportResult ProgramDeclaring(IlLocal local)
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].Body!.Stats.Insert(0, local);
        return program;
    }

    // A local gets its type from its declaration or from its initial value. `_` with neither is a discard
    [Fact]
    public void LocalWithoutATypeIsReported()
    {
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, null, null))));
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, IlType.Int, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), IlType.String, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Int(1), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("_", null, null, null))));
    }

    // The check runs on every export of a program without errors, and a miss is an internal error
    [Fact]
    public void ExportOfAProgramRunsTheCheck()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Holder
            {
                public static int F(Dictionary<string, int> d, string s)
                {
                    return d.TryGetValue(s, out var v) ? v : int.TryParse(s, out var n) ? n : 0;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        Assert.Empty(IlTypeCheck.Untyped(program));
    }

    private static IlExpr Bin(IlBinOp op, IlExpr l, IlExpr r, IlType ty) => new IlBin(op, l, r, ty, null);

    // An operation takes operands of the types it works on. The backends read the IL without checking it again
    [Fact]
    public void OperandOfATypeTheOperationDoesNotTakeIsReported()
    {
        var found = IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.AddNum, IlLiterals.Int(1), IlLiterals.Str("a"), IlType.Int)));
        Assert.StartsWith("Holder.F: operands of AddNum are not numbers (int, string): IlBin(AddNum, ", Assert.Single(found));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.And, IlLiterals.Bool(true), IlLiterals.Int(1), IlType.Bool))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.BitOr, IlLiterals.Int(1), IlLiterals.Float(1f), IlType.Int))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Lt, IlLiterals.Int(1), IlLiterals.Null(), IlType.Bool))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Not, IlLiterals.Int(1), IlType.Bool, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Neg, IlLiterals.Bool(true), IlType.Int, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.BitNot, IlLiterals.Float(1f), IlType.Int, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Float(1f), IlType.Float, null))));
    }

    [Fact]
    public void OperandsTheOperationTakesAreNotReported()
    {
        var e = new IlType(IlTypeKind.Enum, "E");
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, IlLiterals.Int(1), IlLiterals.Float(2f), IlType.Float))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.BitOr, new IlParen(IlLiterals.Int(1), e, null), IlLiterals.Int(2), e))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.And, IlLiterals.Bool(true), IlLiterals.Bool(false), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Int(1), IlType.Float, null))));
    }
}
