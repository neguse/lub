// A named tcs session (src/tcs/Cli/Sessions.cs). Opened with the tcs inside lub (Tcs.ref.cs).
// Different versions of the same program (such as the saved and edited versions) can be compiled side by side under different names.
// When a compile succeeds, writes a module (.tcsb) or a batch (diff) to the path given at open. The game app (App.Use) reads it.
// Results of requested compiles are received with Take.
// The request waits for lub's compiler thread (that frame stalls for the duration of the compile), so a Take after the request always receives the result.

namespace LiderCore;

// Result of one compile
class TcsResult
{
    // module (first build), batch (apply a diff), restart (reload the module), error (stays at the last successful version),
    // faulted (tcs itself failed; the session is in an unknown state, so it is opened again)
    public string Kind = "";
    // Number of successful compiles
    public int Revision = 0;
    // Diagnostic (when Kind is error or faulted)
    public List<string> Errors = [];
    // Reason for recreating (when Kind is restart)
    public List<string> Reasons = [];
    // Changes that were applied but should be reported (when Kind is batch)
    public List<string> Notes = [];

    public static TcsResult Parse(string reply)
    {
        var r = new TcsResult { };
        var first = true;
        foreach (var line in reply.SplitBy("\n"))
        {
            if (line == "")
                continue;
            if (first)
            {
                r.Kind = line;
                first = false;
            }
            else if (line.StartsWith("revision ") && Utf8.From(line, 9).ToIntOrNull() is { } n)
                r.Revision = n;
            else if (line.StartsWith("error "))
                r.Errors.Add(Utf8.From(line, 6));
            else if (line.StartsWith("reason "))
                r.Reasons.Add(Utf8.From(line, 7));
            else if (line.StartsWith("note "))
                r.Notes.Add(Utf8.From(line, 5));
        }
        return r;
    }
}

class TcsSession
{
    public required string Name;
    List<TcsResult> done = [];

    // Opens the session (reopens it if the name is the same) and compiles files.
    // entry is the entry class, modulePath and batchPath are the paths the results are written to, exports are the functions to generate besides the entry (C.M or C.*), traces are the --trace path prefixes, and refs are the texts of references (declarations that are not compiled).
    // paths and texts are the paths and texts of the files to compile (in the same order)
    public void Open(string entry, string modulePath, string batchPath, List<string> exports, List<string> traces, List<string> refs,
        List<string> paths, List<string> texts)
    {
        Tcs.Arg("open");
        Tcs.Arg(Name);
        Tcs.Arg(entry);
        Tcs.Arg(modulePath);
        Tcs.Arg(batchPath);
        ArgList(exports);
        ArgList(traces);
        ArgList(refs);
        for (var i = 0; i < paths.Count && i < texts.Count; i++)
        {
            Tcs.Arg(paths[i]);
            Tcs.Arg(texts[i]);
        }
        Call();
    }

    // Removes the files in removed, adds the files in paths or replaces their text with texts, and compiles everything at once
    public void Update(List<string> removed, List<string> paths, List<string> texts)
    {
        Tcs.Arg("update");
        Tcs.Arg(Name);
        ArgList(removed);
        for (var i = 0; i < paths.Count && i < texts.Count; i++)
        {
            Tcs.Arg(paths[i]);
            Tcs.Arg(texts[i]);
        }
        Call();
    }

    // Adds one file or replaces its text, and compiles
    public void UpdateFile(string path, string text)
    {
        Update([], [path], [text]);
    }

    public void Close()
    {
        Tcs.Arg("close");
        Tcs.Arg(Name);
        _ = Tcs.Call();
        done.Clear();
    }

    // Receives the results of finished compiles in request order (received results are removed)
    public List<TcsResult> Take()
    {
        List<TcsResult> taken = [.. done];
        done.Clear();
        return taken;
    }

    static void ArgList(List<string> items)
    {
        Tcs.Arg($"{items.Count}");
        foreach (var item in items)
            Tcs.Arg(item);
    }

    void Call()
    {
        if (Tcs.Call() is { } reply && reply != null)
            done.Add(TcsResult.Parse(reply));
        else
        {
            var failed = new TcsResult { Kind = "error" };
            failed.Errors.Add("the tcs compiler is not in this player");
            done.Add(failed);
        }
    }
}
