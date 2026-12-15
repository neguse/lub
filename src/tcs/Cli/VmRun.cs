using System.Collections.Generic;
using TcsC;
using TcsVm;

namespace Tcs;

// `tcs vm`: builds a tcs VM .tcsb. VmBackend turns the IL into a .tcsb.
public sealed class VmOptions
{
    public const string Usage = "usage: tcs vm [--entry CLASS] [--export CLASS.METHOD|CLASS.*] [--ref HOST_STUB.cs] [--trace PATH_PREFIX] [--dump-il] [--reload-from OLD.cs ... --plan OUT.plan | --batch OUT.batch] [-o OUT.tcsb] INPUT.cs ...";
    public List<string> Inputs = new List<string>();
    // --trace: records statements and assignments in files under this path (the tcsvm.h check)
    public List<string> Traces = new List<string>();
    public string Output = "";
    public string Entry = "";
    public bool Dump;
    public List<string> Exports = new List<string>();
    public List<string> ReloadFrom = new List<string>();
    public List<string> Refs = new List<string>();
    public string PlanOut = "";
    public string BatchOut = "";
}

public sealed class VmRun
{
    private VmOptions _o;

    public VmRun(VmOptions o)
    {
        _o = o;
    }

    public static int VError(string message)
    {
        CliProcess.Err("tcs vm: " + message + "\n");
        return 1;
    }

    // If the output path is the same file as any input (inputs, --ref, --reload-from), the error message
    private string InputClash(string output)
    {
        var inputs = new List<string>();
        foreach (var p in _o.Refs) inputs.Add(p);
        foreach (var p in _o.ReloadFrom) inputs.Add(p);
        return Cli.InputClash(output, _o.Inputs, inputs);
    }

    // Before writing, checks that no input gets overwritten (stops without writing anything)
    private string OutputsClash()
    {
        string clash = InputClash(_o.Output);
        if (clash == "") clash = InputClash(_o.PlanOut);
        if (clash == "") clash = InputClash(_o.BatchOut);
        return clash;
    }

    private int WriteBytes(string path, List<int> bytes)
    {
        string clash = InputClash(path);
        if (clash != "") return VError(clash);
        string failure = TcsFiles.WriteBytes(path, VBytes.ToByteString(bytes));
        if (failure != "") return VError(failure);
        return 0;
    }

    // All the work is done in the first Step
    public int Step()
    {
        var job = new TcsToVm();
        job.Entry = _o.Entry;
        job.Exports = _o.Exports;
        job.Traces = _o.Traces;
        job.DumpIl = _o.Dump;
        foreach (var p in _o.Inputs)
        {
            if (!job.Inputs.SourceFile(p)) return VError("could not find file: " + p);
        }
        string clash = _o.Dump ? "" : OutputsClash();
        if (clash != "") return VError(clash);
        foreach (var p in _o.Refs)
        {
            if (!job.Inputs.ReferenceFile(p)) return VError("could not find file: " + p);
        }
        if (!_o.Dump)
        {
            if (_o.Output == "") return VError("-o is required");
            if (_o.ReloadFrom.Count > 0)
            {
                // reload: builds the new module and the plan (--plan) from the old version (--reload-from) and the new version (docs/tcs/object-model.md §6.1)
                if (_o.PlanOut == "" && _o.BatchOut == "") return VError("--plan or --batch is required with --reload-from");
                foreach (var p in _o.ReloadFrom)
                {
                    if (!job.OldSources.SourceFile(p)) return VError("could not find file: " + p);
                }
            }
        }
        var r = job.Step()!;
        if (r.Failure != "") return VError(r.Failure);
        if (r.Failed) return VError("TinyC# diagnostics" + (r.OldVersion ? " (old version)" : "") + ":\n" + string.Join("\n", r.ErrorLines()));
        if (_o.Dump)
        {
            CliProcess.Out(r.Text);
            return 0;
        }
        if (WriteBytes(_o.Output, r.Module) != 0) return 1;
        if (_o.PlanOut != "" && WriteBytes(_o.PlanOut, r.Plan) != 0) return 1;
        if (_o.BatchOut != "" && WriteBytes(_o.BatchOut, r.Batch) != 0) return 1;
        return 0;
    }
}
