using System.Collections.Generic;
using TcsC;
using Tcs;

namespace TcsVm;

/// <summary>Builds a .tcsb from the IL output (Tcs.ExportResult) (docs/tcs/vm-design.md §15).
/// Only functions reachable from the entry and the static initializers are built. Errors are recorded in CFail, and the output is used only when there are no errors.</summary>
/// <summary>What the next reload needs of a version it replaces: its statics (the new version runs the initializers of the statics it adds).</summary>
public sealed class VmDescription
{
    public List<StaticKey> Statics = new List<StaticKey>();
}

public static class VmEmitter
{
    /// <summary>The diagnostics that stop the VM: all but the compliance errors it accepts (VmAccepted).</summary>
    public static List<string> Diagnostics(List<string> diagnostics)
    {
        var r = new List<string>();
        foreach (var d in diagnostics)
        {
            if (!VmAccepted.Is(d)) r.Add(d);
        }
        return r;
    }

    /// <summary>Extracts the IL that the VM accepts from the compile result. If there are blocking diagnostics, returns null and puts them in blocking.</summary>
    public static ExportResult? Exported(CompileResult result, List<Diagnostic> blocking)
    {
        int errors = 0;
        int stop = 0;
        foreach (var d in result.Diagnostics)
        {
            if (!d.IsError) continue;
            errors++;
            if (VmAccepted.Is(d.ToString())) continue;
            blocking.Add(d);
            stop++;
        }
        if (result.Export == null || stop > 0)
        {
            if (stop == 0) blocking.Add(Diagnostic.Plain("export failed"));
            return null;
        }
        var more = Diagnostics(result.Export.Diagnostics);
        if (more.Count > 0)
        {
            foreach (var d in more) blocking.Add(Diagnostic.Plain(d));
            return null;
        }
        // A body that could not be turned into IL becomes null, and the VM can only say "no IL body" about the caller, so report the reason and location here and stop
        if (result.Export.InternalErrors.Count > 0)
        {
            foreach (var ie in result.Export.InternalErrors) blocking.Add(Diagnostic.Plain("internal: " + ie));
            return null;
        }
        return result.Export;
    }

    /// <param name="entryClass">The class that has Main ("" if there is only one Main)</param>
    /// <param name="exports">Functions to build besides the entry (`C.M`; the host looks them up with tvm_find). `C.*` means all static methods of class C</param>
    public static List<int> Emit(ExportResult program, string entryClass, List<string> exports, List<string> traces, CFail fail)
    {
        var m = Build(program, entryClass, exports, traces, fail);
        if (fail.Failed) return new List<int>();
        return m.Write();
    }

    /// <summary>Same as Emit. Returns the description of the module (the old version for the next EmitReload) in desc.</summary>
    public static List<int> Emit(ExportResult program, string entryClass, List<string> exports, List<string> traces, CFail fail, out VmDescription desc)
    {
        desc = new VmDescription();
        var m = Build(program, entryClass, exports, traces, fail);
        if (fail.Failed) return new List<int>();
        desc.Statics = m.StaticKeys();
        return m.Write();
    }

    /// <summary>batch (the form of the watch stream and tvm_apply_batch): u32 module length, module, u32 plan length, plan.</summary>
    public static List<int> Batch(List<int> module, List<int> plan)
    {
        var w = new List<int>();
        VBytes.I32(w, module.Count);
        VBytes.Bytes(w, module);
        VBytes.I32(w, plan.Count);
        VBytes.Bytes(w, plan);
        return w;
    }

    /// <summary>reload (docs/tcs/object-model.md §6): builds the old and new versions with the same entry / exports and returns the new module (the plan in plan).
    /// The plan is the restart reasons (ReloadRules; the caller computes them and passes them to restart). The VM maps the types, fields and closures of
    /// the old version to the new module itself. As functions, the new version gets the initializers of added statics and of
    /// statics to re-evaluate (reinit; ReloadRules.ReinitStatics) (`type.&lt;reload-static&gt;`).</summary>
    public static List<int> EmitReload(ExportResult oldProgram, ExportResult newProgram, string entryClass, List<string> exports,
        List<string> restart, List<string> reinit, List<string> traces, CFail fail, out List<int> plan)
    {
        plan = new List<int>();
        var old = Build(oldProgram, entryClass, exports, traces, fail);
        if (fail.Failed) return new List<int>();
        var oldDesc = new VmDescription();
        oldDesc.Statics = old.StaticKeys();
        var module = EmitReload(oldDesc, newProgram, entryClass, exports, restart, reinit, traces, fail, out List<int> plan1, out VmDescription unused);
        plan = plan1;
        return module;
    }

    /// <summary>Same as EmitReload. The old version is the description returned by the previous Emit / EmitReload (the old version is not rebuilt). Returns the new version's description in newDesc.</summary>
    public static List<int> EmitReload(VmDescription oldDesc, ExportResult newProgram, string entryClass, List<string> exports,
        List<string> restart, List<string> reinit, List<string> traces, CFail fail, out List<int> plan, out VmDescription newDesc)
    {
        plan = new List<int>();
        newDesc = new VmDescription();
        var m = Build(newProgram, entryClass, exports, traces, fail);
        if (fail.Failed) return new List<int>();
        newDesc.Statics = m.StaticKeys();
        var added = ReloadPlan.AddedStatics(oldDesc.Statics, newDesc.Statics);
        foreach (var key in reinit) added.Add(key);
        foreach (var o in m.StaticOwners())
        {
            var fresh = new List<ExField>();
            foreach (var f in o.Statics)
            {
                if (f.Init != null && added.Contains(o.Name + "\n" + f.Name)) fresh.Add(f);
            }
            if (fresh.Count == 0) continue;
            string owner = o.Name;
            m.Request(owner + ".<reload-static>", def => new FunctionCompiler(m, def, owner).CompileStaticInit(fresh, false));
        }
        m.CompilePending();
        if (fail.Failed) return new List<int>();
        plan = ReloadPlan.Write(restart);
        return m.Write();
    }

    private static ModuleBuilder Build(ExportResult program, string entryClass, List<string> exports, List<string> traces, CFail fail)
    {
        var m = new ModuleBuilder(program, traces, fail);
        var classes = new List<ExClass>();
        foreach (var c in program.Classes)
        {
            if (!c.IsInterface && !c.IsExternal) classes.Add(c);
        }
        foreach (var c in program.Classes)
        {
            // The same goes for --ref stub classes (host data classes have no inheritance either)
            if (!c.IsInterface && c.BaseName != null)
            {
                fail.Report("class inheritance is outside TinyC#" + (c.IsExternal ? " (the --ref class " + c.Name + " has a base class)" : ""));
                return m;
            }
        }

        // --trace: classes declared in the recorded files (classes with only statics and no methods also become roots of the value tree and of the state snapshot)
        foreach (var c in classes)
        {
            if (c.File != "" && m.IsTraced(c.File)) m.TraceClass(c.Name);
        }

        // Static initializers are listed first (the VM runs them in list order). Constant-only types first, lazy types after them
        // (a lazy type's function does nothing from the second call on. It is also called before static reads and writes)
        var owners = m.StaticOwners();
        for (int pass = 0; pass < 2; pass++)
        {
            bool lazy = pass == 1;
            foreach (var o in owners)
            {
                var inits = new List<ExField>();
                foreach (var f in o.Statics)
                {
                    if (f.Init != null) inits.Add(f);
                }
                if (inits.Count == 0 || m.IsLazyStatic(o.Name) != lazy) continue;
                string name = o.Name;
                m.Request(name + ".<static>", def => new FunctionCompiler(m, def, name).CompileStaticInit(inits, lazy));
            }
        }

        var entry = IlEntry.Find(program, entryClass, out string entryError);
        if (entry == "" && entryClass != "")
        {
            fail.Report(entryError);
            return m;
        }
        foreach (var c in classes)
        {
            if (c.Name != entry) continue;
            foreach (var x in c.Methods)
            {
                if (x.Name != "Main" || !x.IsStatic || x.Parameters.Count != 0) continue;
                var mc = c;
                var main = x;
                m.Entry = m.Request(mc.Name + ".Main", def => new FunctionCompiler(m, def, mc.Name).CompileMethod(main));
            }
        }
        foreach (var export in exports)
        {
            int dot = -1;
            var u = new TinySystem.Text.Utf8Bytes(export);
            for (int i = u.Length - 1; i >= 0; i--)
            {
                if (u[i] == '.')
                {
                    dot = i;
                    break;
                }
            }
            string head = ContractFacts.Sub(export, 0, dot < 0 ? 0 : dot);
            ExClass? cls = null;
            foreach (var c in classes)
            {
                if (c.Name == head || c.DisplayName == head)
                {
                    cls = c;
                    break;
                }
            }
            if (cls == null)
            {
                fail.Report("no class for export " + export);
                return m;
            }
            string mname = ContractFacts.Sub(export, dot + 1, u.Length);
            foreach (var x in cls.Methods)
            {
                if (!x.IsStatic || !(mname == "*" || x.Name == mname)) continue;
                var ec = cls;
                var method = x;
                m.Request(ec.Name + "." + method.Name, def => new FunctionCompiler(m, def, ec.Name).CompileMethod(method));
            }
        }
        // Per-module mixing (X-4): instance methods of classes that implement a --ref module's interface are called from the C module
        // (tvm_invoke_method), so they are built even if they are unreachable inside the VM
        foreach (var c in classes)
        {
            if (c.HostInterfaces.Count == 0) continue;
            foreach (var x in c.Methods)
            {
                if (x.IsStatic || x.Body == null) continue;
                var hc = c;
                var method = x;
                m.Request(hc.Name + "." + method.Name, def => new FunctionCompiler(m, def, hc.Name).CompileMethod(method));
            }
        }
        // Reload hooks (hot-reload §8): the instance OnReload and the static OnReload of the entry type
        // are built even if unreachable (tvm_apply calls them)
        foreach (var c in classes)
        {
            foreach (var x in c.Methods)
            {
                if (x.Name != "OnReload" || x.Parameters.Count != 0) continue;
                if (x.IsStatic && !(m.Entry >= 0 && m.Functions[m.Entry].Name == c.Name + ".Main")) continue;
                var rc = c;
                var method = x;
                m.Request(rc.Name + "." + method.Name, def => new FunctionCompiler(m, def, rc.Name).CompileMethod(method));
            }
        }
        m.CompilePending();
        RequestFieldInits(m);
        return m;
    }

    /// <summary>Builds the initializers of instance fields of classes in the type table (`type.&lt;init&gt;field`) even if they are unreachable.
    /// Reload and state loading (docs/tcs/vm-design.md §12.1, §13.4) call them to give the fields that got no value from the old version their initializer values.
    /// An initializer may add new classes to the type table, so this repeats until no more are added.</summary>
    private static void RequestFieldInits(ModuleBuilder m)
    {
        var done = new Dictionary<string, bool>();
        bool added = true;
        while (added && !m.Fail.Failed)
        {
            added = false;
            foreach (var name in m.UsedClasses())
            {
                if (done.ContainsKey(name)) continue;
                done[name] = true;
                var ci = m.ClassInfo(name);
                if (ci == null) continue;
                foreach (var f in ci.Fields)
                {
                    if (f.IsStatic || f.Init == null) continue;
                    var field = f;
                    string typeName = name;
                    m.Request(typeName + ".<init>" + field.Name, def => new FunctionCompiler(m, def, typeName).CompileFieldInit(field));
                    added = true;
                }
            }
            m.CompilePending();
        }
    }
}
