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
}
