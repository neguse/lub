using TinyCs.Vm;

namespace TinyCs.Backends.Tests;

/// <summary>Errors when the VM backend cannot build a function have the same form as other diagnostics (`path(line,col): error ...`) and carry the location of the statement being converted.
/// The error record (TcsC.CFail) is a static shared with the C backend, so this test does not run in parallel with other tests, to keep errors out of C generation running alongside.</summary>
[Collection(Name)]
public class VmErrorPositionTests
{
    public const string Name = "VM backend error";

    // A program that passes the check does not stop the VM backend, so the error is made by giving the backend IL with a type it does not have
    [Fact]
    public void FunctionError_CarriesTheStatementPosition()
    {
        var program = IlExport.Export(["""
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
            """], sourcePaths: ["Pos.cs"]);
        Assert.Empty(program.Diagnostics);
        var body = program.Classes.Single(c => c.Name == "P").Methods.Single(m => m.Name == "Main").Body!;
        var local = (Tcs.IlLocal)body.Stats[1];
        body.Stats[1] = local with { Type = Tcs.IlType.Named("quad") };

        string error;
        lock (SelfHostVm.Gate)
        {
            TcsC.CFail.Error = "";
            TcsVm.VmEmitter.Emit(program, "P", []);
            error = TcsC.CFail.Error;
            TcsC.CFail.Error = "";
        }

        Assert.StartsWith("Pos.cs(7,9): error TCS1001: ", error);
        Assert.Contains("type 'quad' is not in the VM yet", error);
    }
}

[CollectionDefinition(VmErrorPositionTests.Name, DisableParallelization = true)]
public sealed class VmErrorPositionCollection
{
}
