using System;
using System.Collections.Generic;

namespace Tcs;

// The front end as a job: the checks of `tcs check`, or the IL that the backends read.
// Step advances it: null while it continues, the result when it is done (the job does not keep the result). How much one Step does is not part of the contract.
public sealed class TcsCompile
{
    public TcsInputs Inputs = new TcsInputs();
    // Check: the entry class to check ("" for none)
    public string Entry = "";

    private bool _check;
    private Outputs _output = Outputs.Both;
    private Session? _session;

    // The same checks as `tcs check`. Blocking is the errors; warnings stay in Diagnostics
    public static TcsCompile Check()
    {
        var job = new TcsCompile();
        job._check = true;
        return job;
    }

    // The IL (what the backends read) for one output: the errors that block it stop the job, and the others come with Il in Diagnostics
    public static TcsCompile Il(Outputs output)
    {
        var job = new TcsCompile();
        job._output = output;
        return job;
    }

    public TcsResult? Step()
    {
        if (_session == null)
        {
            _session = NewSession();
            _session.Start();
            return null;
        }
        if (!_session.Step()) return null;
        var compiled = _session.Result;
        _session = null;
        return Finish(compiled);
    }

    // Runs to the end in one call (no GC boundary in the C build)
    public TcsResult Run()
    {
        return Finish(NewSession().Compile());
    }

    private Session NewSession()
    {
        if (!_check) return IlSession(Inputs);
        var session = new Session(Entry);
        session.CheckOnly = true;
        session.VerifyStages = Verify;
        Inputs.AddTo(session);
        return session;
    }

    // Whether a session checks what each lowering pass gives (Session.VerifyStages): when the environment variable TCS_VERIFY is 1.
    // The analyzer compiles the compiler's files and may not read the environment, so it is read here
    public static bool Verify => Environment.GetEnvironmentVariable("TCS_VERIFY") == "1";

    // A compile session that builds the IL of inputs
    public static Session IlSession(TcsInputs inputs)
    {
        var session = new Session("");
        session.ExportOnly = true;
        session.VerifyStages = Verify;
        inputs.AddTo(session);
        return session;
    }

    private TcsResult Finish(CompileResult compiled)
    {
        return _check ? CheckResult(compiled) : IlResult(compiled, _output);
    }

    private static TcsResult CheckResult(CompileResult compiled)
    {
        var r = new TcsResult();
        foreach (var d in compiled.Diagnostics)
        {
            r.Diagnostics.Add(d);
            if (d.IsError) r.Blocking.Add(d);
        }
        if (!compiled.Ok && r.Blocking.Count == 0)
        {
            var failed = Diagnostic.Plain("compile failed");
            r.Diagnostics.Add(failed);
            r.Blocking.Add(failed);
        }
        if (r.Blocking.Count > 0) r.Kind = "error";
        return r;
    }

    // The result of an IL compile for output
    private static TcsResult IlResult(CompileResult compiled, Outputs output)
    {
        var r = new TcsResult();
        foreach (var d in compiled.Diagnostics)
        {
            r.Diagnostics.Add(d);
            if (d.Stops(output)) r.Blocking.Add(d);
        }
        if (compiled.Export == null || r.Blocking.Count > 0)
        {
            if (r.Blocking.Count == 0)
            {
                var failed = Diagnostic.Plain("export failed");
                r.Diagnostics.Add(failed);
                r.Blocking.Add(failed);
            }
            r.Kind = "error";
            return r;
        }
        r.Il = compiled.Export;
        return r;
    }
}
