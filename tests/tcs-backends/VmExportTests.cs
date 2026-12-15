namespace TinyCs.Backends.Tests;

/// <summary>The place that extracts the IL the VM receives from the compile result (TcsVm.VmEmitter.Exported).</summary>
public class VmExportTests
{
    [Fact]
    public void Exported_StopsWithTheReasonWhenTheIlBreaksARule()
    {
        var result = new Tcs.CompileResult { Export = new Tcs.ExportResult(new Tcs.Identity(), new Tcs.Labels()) };
        result.Export.InternalErrors.Add("order: two operands of BoundCall act");
        var diagnostics = new List<Tcs.Diagnostic>();

        var exported = TcsVm.VmEmitter.Exported(result, diagnostics);

        Assert.Null(exported);
        Assert.Equal(["internal: order: two operands of BoundCall act"], diagnostics.Select(d => d.ToString()));
    }
}
