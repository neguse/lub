using System.Collections.Generic;

namespace Tcs;

// One file of a session. Holds the tree as parsed and does not reparse it until the contents change
public sealed class SessionFile
{
    public string Path;
    public string Text;
    // 0 = user source, 1 = --ref declarations, 2 = library shipped with tcs
    public int Role;
    public SourceFile? Source;
    public Node? Unit;
    public Diagnostics Diags = new Diagnostics();
    public bool Dirty = true;

    public SessionFile(string path, string text, int role)
    {
        Path = path;
        Text = text;
        Role = role;
    }
}

// An incremental compile session. Add, replace, and remove files, then compile.
// Parsing is redone only for files whose contents changed; declaration, binding, and output are redone every time on the parsed trees, which nothing writes to.
// A compile is split into Steps: parsing each changed file one at a time, compliance check and tree assembly, declaration, binding, output.
// The output depends on the mode: ExportOnly gives IL, CheckOnly checks IL building, and otherwise only binding and compliance diagnostics.
// The host calls Step repeatedly and can do other work between Steps (receiving new edits, tcs2c GC frame boundaries)
public sealed class Session
{
    private readonly List<SessionFile> _files = new List<SessionFile>();
    private string _entry = "";
    // The identities of the entities, interned across the compiles of the session
    private readonly Identity _identity = new Identity();

    // State of an in-progress compile
    private int _phase;
    private Compilation? _c;
    private Declarer? _declarer;
    private CompileResult _result = new CompileResult();
    // Number of diagnostics before declaration
    private int _declareMark;

    // Number of files parsed in the last compile (measures how well incremental compilation works)
    public int ParsedFiles;
    // How many compiles have finished
    public int Revision;
    // Produce the input for tcs c and tcs vm (type metadata and body IL)
    public bool ExportOnly;
    // Check only (tcs check and the analyzer): does not return IL, but builds it and reports bodies that cannot be built, entry class errors, and internal build errors as diagnostics
    public bool CheckOnly;
    // Keep the bound declarations (type and member symbols, syntax trees) in Declarations. Used by the tool that reads API descriptions (lub-gen)
    public bool KeepDeclarations;
    // Check the tree each lowering pass gives against its stage (BoundVerifier) and the exit form of the order pass (Order.Violation).
    // Those are checks of the compiler itself: the sessions of the Api turn them on when TCS_VERIFY is 1 (TcsCompile.Verify), which the test runner sets for the tests.
    // The checks of the IL (IlTypeCheck, IlOrderCheck) run on every compile, because they protect both backends
    public bool VerifyStages;
    public Compilation? Declarations;
    // The binder that bound them (kept with them)
    public Binder? Binder;

    private const int PhaseIdle = 0;
    private const int PhaseParse = 1;
    private const int PhaseDeclare = 3;
    private const int PhaseBind = 4;
    private const int PhaseEmit = 5;
    public Session(string entry)
    {
        _entry = entry;
    }

    public CompileResult Result => _result;

    public bool Busy => _phase != PhaseIdle;

    // Add or replace a user source (not reparsed if the contents are the same)
    public void SetSource(string path, string text) => Set(path, text, 0);

    public void SetReference(string path, string text) => Set(path, text, 1);

    public void SetLibrary(string path, string text) => Set(path, text, 2);

    // Add as a separate file even if the same path exists (for hosts that list inputs without paths)
    public void Add(string path, string text, int role)
    {
        _files.Add(new SessionFile(path, text, role));
    }

    // The parsed tree of the file at path (reparsed if the contents changed). null if missing
    public Node? ParsedUnit(string path)
    {
        foreach (var f in _files)
        {
            if (f.Path != path) continue;
            if (f.Dirty) ParseFile(f);
            return f.Unit;
        }
        return null;
    }

    public bool Remove(string path)
    {
        for (int i = 0; i < _files.Count; i++)
        {
            if (_files[i].Path == path)
            {
                _files.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    private void Set(string path, string text, int role)
    {
        foreach (var f in _files)
        {
            if (f.Path != path) continue;
            if (f.Text != text || f.Role != role)
            {
                f.Text = text;
                f.Role = role;
                f.Dirty = true;
            }
            return;
        }
        _files.Add(new SessionFile(path, text, role));
    }

    // Start a compile (if a previous compile is in progress, discard it and start over)
    public void Start()
    {
        _phase = PhaseParse;
        _c = null;
        _declarer = null;
        Declarations = null;
        Binder = null;
        ParsedFiles = 0;
    }

    // Advance the compile by one step. Returns true when finished and puts the result in Result
    public bool Step()
    {
        switch (_phase)
        {
            case PhaseIdle:
                return true;
            case PhaseParse:
                foreach (var f in _files)
                {
                    if (!f.Dirty) continue;
                    ParseFile(f);
                    return false;
                }
                // Once there are no files left to reparse, assemble in the same step
                Assemble();
                _phase = HasSyntaxError(_c!.Diags) ? PhaseEmit : PhaseDeclare;
                _declareMark = _c.Diags.Items.Count;
                return false;
            case PhaseDeclare:
                _declarer = new Declarer(_c!);
                _declarer.DeclareAll();
                _phase = PhaseBind;
                return false;
            case PhaseBind:
                var binder = new Binder(_c!, _declarer!);
                binder.BindAll();
                if (KeepDeclarations) Binder = binder;
                if (HasUndeclared(_c!.Diags)) DropCSharpErrorsFrom(_c.Diags, _declareMark);
                _phase = PhaseEmit;
                return false;
            case PhaseEmit:
                Finish();
                _phase = PhaseIdle;
                Revision++;
                return true;
        }
        return true;
    }

    // Run Step from Start to the end
    public CompileResult Compile()
    {
        Start();
        while (!Step())
        {
        }
        return _result;
    }

    private void ParseFile(SessionFile f)
    {
        f.Source = new SourceFile(0, f.Path, f.Text, f.Role == 1);
        f.Diags = new Diagnostics();
        f.Unit = Parser.ParseFile(f.Source, f.Diags);
        f.Dirty = false;
        ParsedFiles++;
    }

    // Put the parsed trees into the compilation in the order: user sources, --ref, used libraries
    private void Assemble()
    {
        var c = new Compilation(_identity);
        _c = c;
        var userNamespaces = new HashSet<string>();
        var userUsings = new HashSet<string>();
        for (int role = 0; role < 2; role++)
        {
            foreach (var f in _files)
            {
                if (f.Role != role) continue;
                f.Source!.IsLibrary = false;
                f.Source.Id = c.Files.Count;
                c.Files.Add(f.Source);
                c.Units.Add(f.Unit!);
                Merge(c.Diags, f.Diags);
                if (role == 0)
                {
                    CollectNamespaces(f.Unit!, "", userNamespaces, userUsings);
                    // A file without usings writes library types with qualified names (`TinySystem.Linq.Enumerable.Count(...)`)
                    CollectQualifiedPrefixes(f.Unit!, userUsings);
                }
            }
        }
        // A library is read only when the user has a using for its namespace, and not when the user declares the same namespace
        foreach (var f in _files)
        {
            if (f.Role != 2) continue;
            // The System.ValueTuple declaration is read only when tuple syntax is present
            if (f.Source!.Path == "TinySystem/ValueTuple.cs")
            {
                bool tuples = false;
                foreach (var u in _files)
                {
                    if (u.Role == 0 && u.Unit != null && ContainsTupleSyntax(u.Unit)) tuples = true;
                }
                if (!tuples) continue;
                f.Source.IsLibrary = true;
                f.Source.Id = c.Files.Count;
                c.Files.Add(f.Source);
                c.Units.Add(f.Unit!);
                Merge(c.Diags, f.Diags);
                continue;
            }
            var libNamespaces = new HashSet<string>();
            CollectNamespaces(f.Unit!, "", libNamespaces, new HashSet<string>());
            bool declaredByUser = false;
            bool used = false;
            foreach (var ns in libNamespaces)
            {
                if (userNamespaces.Contains(ns)) declaredByUser = true;
                if (userUsings.Contains(ns)) used = true;
            }
            if (declaredByUser || !used) continue;
            f.Source!.IsLibrary = true;
            f.Source.Id = c.Files.Count;
            c.Files.Add(f.Source);
            c.Units.Add(f.Unit!);
            Merge(c.Diags, f.Diags);
        }
        // Compliance checks decided by syntax alone (TCS1001). --ref declarations and libraries are excluded
        var compliance = new Compliance(c.Diags);
        for (int i = 0; i < c.Units.Count; i++)
        {
            if (!c.Files[i].IsRef && !c.Files[i].IsLibrary) compliance.CheckUnit(c.Units[i]);
        }
    }

    // Tuple type / expression syntax (not including the var (a, b) declaration form)
    private static bool ContainsTupleSyntax(Node n)
    {
        if (n.Kind == NodeKind.TupleType || n.Kind == NodeKind.Tuple) return true;
        if (n.Kind == NodeKind.DeconstructAssign && n.Text != "var") return true;
        if (n.Kind == NodeKind.Foreach && n.Count > 0 && n.Text != "(var)") return true;
        if (n.A != null && ContainsTupleSyntax(n.A)) return true;
        if (n.B != null && ContainsTupleSyntax(n.B)) return true;
        if (n.C != null && ContainsTupleSyntax(n.C)) return true;
        if (n.D != null && ContainsTupleSyntax(n.D)) return true;
        if (n.List != null)
        {
            foreach (var x in n.List)
            {
                if (ContainsTupleSyntax(x)) return true;
            }
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2)
            {
                if (ContainsTupleSyntax(x)) return true;
            }
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3)
            {
                if (ContainsTupleSyntax(x)) return true;
            }
        }
        return false;
    }

    // A text that does not parse is not declared or bound. The parser keeps no node for what it could not read, and the gaps would
    // be reported again as names, types and bodies that are missing
    private static bool HasSyntaxError(Diagnostics diags) => diags.CSharpErrorSince(0);

    // Whether a refusal kept out of the symbol table what the refused form declares (the members of another part of a partial type,
    // a base class, operators, events, the expanded form of params, the variables of a pattern, the value of a constant)
    private static bool HasUndeclared(Diagnostics diags)
    {
        foreach (var d in diags.Items)
        {
            if (d.Row != null && d.Row.Undeclared) return true;
        }
        return false;
    }

    // Then a lookup, conversion, overload or implementation check can miss what C# has, so the C# errors of such misses
    // (reported from mark on, by declaration and binding) are not reported
    private static void DropCSharpErrorsFrom(Diagnostics diags, int mark)
    {
        var kept = new List<Diagnostic>();
        for (int i = 0; i < diags.Items.Count; i++)
        {
            var d = diags.Items[i];
            if (i >= mark && IsCascadeError(d.Code))
            {
                if (d.IsError) diags.ErrorCount--;
                continue;
            }
            kept.Add(d);
        }
        diags.Items = kept;
    }

    // The C# errors of a miss: name lookup, member, overload, conversion, operator, constant, reachability, interface implementation
    private static bool IsCascadeError(string code)
    {
        switch (code)
        {
            case "CS0019":
            case "CS0021":
            case "CS0022":
            case "CS0023":
            case "CS0029":
            case "CS0030":
            case "CS0103":
            case "CS0117":
            case "CS0123":
            case "CS0150":
            case "CS0161":
            case "CS0165":
            case "CS0234":
            case "CS0246":
            case "CS0266":
            case "CS0305":
            case "CS0428":
            case "CS0535":
            case "CS0815":
            case "CS1061":
            case "CS1501":
            case "CS1503":
            case "CS1579":
            case "CS1660":
                return true;
        }
        return false;
    }

    private static void Merge(Diagnostics into, Diagnostics from)
    {
        foreach (var d in from.Items) into.Add(d);
    }

    private void Finish()
    {
        var c = _c!;
        var result = new CompileResult();
        // Lowering needs a program that is C#: a refusal leaves its body without IL, and C#'s error leaves no program to lower
        if ((ExportOnly || CheckOnly) && !c.Diags.CSharpErrorSince(0))
        {
            var exporter = new IlExporter(c);
            exporter.VerifyStages = VerifyStages;
            var export = exporter.Export();
            foreach (var d in exporter.Refused) c.Diags.Add(d);
            // IL made from a program with errors can be partial, so it is checked only for a program without them
            bool whole = c.Diags.ErrorCount == 0;
            // A program whose generics cannot be closed has no IL
            if (exporter.Instances.Error != "") c.Diags.Add(Diagnostic.Plain(exporter.Instances.Error));
            else if (ExportOnly)
            {
                result.Export = export;
                if (whole && export.InternalErrors.Count == 0)
                {
                    foreach (var broken in IlTypeCheck.Violations(export)) export.InternalErrors.Add(broken);
                }
            }
            if (CheckOnly)
            {
                var entryErrors = new List<string>();
                if (_entry != "") EntryClass.Resolve(c, _entry, entryErrors);
                foreach (var e in entryErrors) c.Diags.Add(Diagnostic.Plain(e));
                if (whole)
                {
                    foreach (var ie in export.InternalErrors) c.Diags.Add(Diagnostic.Plain("internal: " + ie));
                }
            }
        }
        result.Diagnostics = c.Diags.Sorted();
        foreach (var d in result.Diagnostics)
        {
            if (d.IsError) result.ErrorCount++;
        }
        result.Ok = result.ErrorCount == 0;
        _result = result;
        if (KeepDeclarations) Declarations = c;
        _c = null;
        _declarer = null;
    }

    // Declared namespaces and namespaces with usings
    // A qualified name (`A.B.C`) and its prefixes (`A`, `A.B`). The same for using alias targets
    private static void CollectQualifiedPrefixes(Node n, HashSet<string> into)
    {
        if (n.Kind == NodeKind.Member || n.Kind == NodeKind.TypeName && n.A != null)
        {
            var dotted = DottedName(n);
            if (dotted != null) AddPrefixes(dotted, into);
        }
        else if (n.Kind == NodeKind.Using) AddPrefixes(n.Text, into);
        if (n.A != null) CollectQualifiedPrefixes(n.A, into);
        if (n.B != null) CollectQualifiedPrefixes(n.B, into);
        if (n.C != null) CollectQualifiedPrefixes(n.C, into);
        if (n.D != null) CollectQualifiedPrefixes(n.D, into);
        if (n.List != null)
        {
            foreach (var x in n.List) CollectQualifiedPrefixes(x, into);
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2) CollectQualifiedPrefixes(x, into);
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3) CollectQualifiedPrefixes(x, into);
        }
    }

    private static string? DottedName(Node n)
    {
        if (n.Kind == NodeKind.Name || n.Kind == NodeKind.TypeName && n.A == null) return n.Text;
        if ((n.Kind == NodeKind.Member || n.Kind == NodeKind.TypeName) && n.A != null)
        {
            var left = DottedName(n.A);
            if (left == null) return null;
            return left + "." + n.Text;
        }
        return null;
    }

    private static void AddPrefixes(string dotted, HashSet<string> into)
    {
        var parts = dotted.Split('.');
        string acc = "";
        foreach (var p in parts)
        {
            acc = acc == "" ? p : acc + "." + p;
            into.Add(acc);
        }
    }

    public static void CollectNamespaces(Node container, string ns, HashSet<string> declared, HashSet<string> usings)
    {
        if (container.List == null) return;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Using) usings.Add(n.Text);
            else if (n.Kind == NodeKind.Namespace)
            {
                string inner = ns == "" ? n.Text : ns + "." + n.Text;
                declared.Add(inner);
                CollectNamespaces(n, inner, declared, usings);
            }
        }
    }
}
