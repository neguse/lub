using TinyCs.Vm;

namespace TinyCs.Backends.Tests;

/// <summary>Errors when the VM backend cannot build a function have the same form as other diagnostics (`path(line,col): error ...`) and carry the location of the statement being converted.</summary>
public class VmErrorPositionTests
{
    [Fact]
    public void FunctionError_CarriesTheStatementPosition()
    {
        var fail = new TcsC.CFail();
        TcsVm.VmEmitter.Emit(Broken(), "P", [], [], fail);

        Assert.StartsWith("Pos.cs(7,9): error TCS1001: ", fail.Error);
        Assert.Contains("type 'quad' is not in the VM yet", fail.Error);
    }

    // The error belongs to the conversion that made it: conversions that run at the same time do not see it
    [Fact]
    public void AnErrorOfOneConversion_IsNotSeenByAnother()
    {
        var broken = new string[32];
        var generated = new string[32];
        Parallel.For(0, 64, i =>
        {
            if (i % 2 == 0)
            {
                var fail = new TcsC.CFail();
                TcsVm.VmEmitter.Emit(Broken(), "P", [], [], fail);
                broken[i / 2] = fail.Error;
            }
            else
            {
                generated[i / 2] = SelfHostC.Emit([Source], "P");
            }
        });

        Assert.All(broken, error => Assert.Contains("type 'quad' is not in the VM yet", error));
        Assert.All(generated, c => Assert.Contains("tcs_m_P_Main", c));
    }

    private const string Source = """
        using System;
        public static class P
        {
            public static void Main()
            {
                float y = 1f;
                float a = y + 2f;
                Console.WriteLine(a);
            }
        }
        """;

    // A program that passes the check does not stop the VM backend, so the error is made by giving the backend IL with a type it does not have
    private static Tcs.ExportResult Broken()
    {
        var program = IlExport.Export([Source], sourcePaths: ["Pos.cs"]);
        Assert.Empty(program.Diagnostics);
        var body = program.Classes.Single(c => program.Labels.Name(c.Id) == "P").Methods.Single(m => program.Labels.ShortName(m.Id) == "Main").Body!;
        var local = (Tcs.IlLocal)body.Stats[1];
        var quad = program.Ids.Type(null, "quad", 0);
        program.Labels.Type(quad, "quad", "quad");
        body.Stats[1] = local with { Type = Tcs.IlType.Declared(Tcs.IlTypeKind.Named, quad) };
        return program;
    }
}
