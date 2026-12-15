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
    /// <summary>Extracts the IL that the VM accepts from the compile result: the errors that do not block the VM do not stop it.
    /// If there are blocking diagnostics, returns null and puts them in blocking.</summary>
    public static ExportResult? Exported(CompileResult result, List<Diagnostic> blocking)
    {
        int stop = 0;
        foreach (var d in result.Diagnostics)
        {
            if (!d.Stops(Outputs.Vm)) continue;
            blocking.Add(d);
            stop++;
        }
        if (result.Export == null || stop > 0)
        {
            if (stop == 0) blocking.Add(Diagnostic.Plain("export failed"));
            return null;
        }
        if (result.Export.Diagnostics.Count > 0)
        {
            foreach (var d in result.Export.Diagnostics) blocking.Add(Diagnostic.Plain(d));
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
                if (f.Init != null && added.Contains(o.Name + "\n" + m.Labels.Name(f.Id))) fresh.Add(f);
            }
            if (fresh.Count == 0) continue;
            string owner = o.Name;
            m.Request(Names.ReloadStatic(owner), def => new FunctionCompiler(m, def, owner).CompileStaticInit(fresh, false));
        }
        m.CompilePending();
        if (fail.Failed) return new List<int>();
        plan = ReloadPlan.Write(restart);
        return m.Write();
    }

    private static ModuleBuilder Build(ExportResult program, string entryClass, List<string> exports, List<string> traces, CFail fail)
    {
        var m = new ModuleBuilder(program, traces, fail);
        var labels = program.Labels;
        var classes = new List<ExClass>();
        foreach (var c in program.Classes)
        {
            if (!c.IsInterface && !c.IsExternal) classes.Add(c);
        }
        foreach (var c in program.Classes)
        {
            // The same goes for --ref stub classes (host data classes have no inheritance either)
            if (!c.IsInterface && c.Base != null)
            {
                fail.Limit("class inheritance is outside TinyC#" + (c.IsExternal ? " (the --ref class " + labels.Name(c.Id) + " has a base class)" : ""));
                return m;
            }
        }

        // --trace: classes declared in the recorded files (classes with only statics and no methods also become roots of the value tree and of the state snapshot)
        foreach (var c in classes)
        {
            if (c.File != "" && m.IsTraced(c.File)) m.TraceClass(labels.Name(c.Id));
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
                m.Request(Names.StaticInit(name), def => new FunctionCompiler(m, def, name).CompileStaticInit(inits, lazy));
            }
        }

        var entry = IlEntry.Find(program, entryClass, out string entryError);
        if (entry == "" && entryClass != "")
        {
            fail.Limit(entryError);
            return m;
        }
        foreach (var c in classes)
        {
            if (labels.Name(c.Id) != entry) continue;
            foreach (var x in c.Methods)
            {
                if (labels.Name(x.Id) != "Main()" || !x.IsStatic) continue;
                string mc = labels.Name(c.Id);
                var main = x;
                m.Entry = m.Request(Names.Display(mc, "Main()"), def => new FunctionCompiler(m, def, mc).CompileMethod(main));
            }
        }
        foreach (var export in exports)
        {
            // The class is the text before the last `.` that is not in the parameter list (`N.Game.Add(N.Item)`)
            int dot = -1;
            var u = new TinySystem.Text.Utf8Bytes(export);
            for (int i = 0; i < u.Length && u[i] != '('; i++)
            {
                if (u[i] == '.') dot = i;
            }
            string head = ContractFacts.Sub(export, 0, dot < 0 ? 0 : dot);
            ExClass? cls = null;
            foreach (var c in classes)
            {
                if (labels.Name(c.Id) == head || c.DisplayName == head)
                {
                    cls = c;
                    break;
                }
            }
            if (cls == null)
            {
                fail.Limit("no class for export " + export);
                return m;
            }
            string mname = ContractFacts.Sub(export, dot + 1, u.Length);
            foreach (var x in cls.Methods)
            {
                if (!x.IsStatic || !(mname == "*" || labels.ShortName(x.Id) == mname || labels.Name(x.Id) == mname)) continue;
                string ec = labels.Name(cls.Id);
                var method = x;
                m.Request(Names.Display(ec, labels.Name(method.Id)), def => new FunctionCompiler(m, def, ec).CompileMethod(method));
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
                string hc = labels.Name(c.Id);
                var method = x;
                m.Request(Names.Display(hc, labels.Name(method.Id)), def => new FunctionCompiler(m, def, hc).CompileMethod(method));
            }
        }
        // Reload hooks (hot-reload §8): the instance OnReload and the static OnReload of the entry type
        // are built even if unreachable (tvm_apply calls them)
        foreach (var c in classes)
        {
            foreach (var x in c.Methods)
            {
                if (labels.Name(x.Id) != "OnReload()") continue;
                if (x.IsStatic && !(m.Entry >= 0 && m.Functions[m.Entry].Name == Names.Display(labels.Name(c.Id), "Main()"))) continue;
                string rc = labels.Name(c.Id);
                var method = x;
                m.Request(Names.Display(rc, labels.Name(method.Id)), def => new FunctionCompiler(m, def, rc).CompileMethod(method));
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
                ExCtor? positional = null;
                foreach (var c in ci.Ctors)
                {
                    if (c.ParameterFields.Count > 0) positional = c;
                }
                foreach (var f in ci.Fields)
                {
                    if (f.IsStatic || f.Init == null) continue;
                    var field = f;
                    string typeName = name;
                    m.Request(Names.FieldInit(typeName, m.Labels.Name(field.Id)), def => new FunctionCompiler(m, def, typeName).CompileFieldInit(field, positional));
                    added = true;
                }
            }
            m.CompilePending();
        }
    }
}
