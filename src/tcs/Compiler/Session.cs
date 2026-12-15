using System.Collections.Generic;

namespace Tcs;

// One file of a session. Holds the tree as parsed and does not reparse it until the contents change
public sealed class SessionFile
{
    public string Path;
    public string Text;
    // 0 = user source, 1 = --ref declarations, 2 = library shipped with tcs
    public int Role;
    // The parse of the text, made again only when the text or the role changes
    public SyntaxFile? Syntax;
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
// A compile is split into Steps: parsing each changed file one at a time, compliance check and tree assembly, declaration, constants, binding, output.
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
    private ConstTable? _consts;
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
    // Check the tree each lowering pass gives against its stage (BoundVerifier) and the exit forms of the desugar and order passes (Desugar.Violation, OrderCheck).
    // Those are checks of the compiler itself: the sessions of the Api turn them on when TCS_VERIFY is 1 (TcsCompile.Verify), which the test runner sets for the tests.
    // The checks of the IL (IlTypeCheck, IlOrderCheck) run on every compile, because they protect both backends
    public bool VerifyStages;
    public Compilation? Declarations;
    // The constants the signatures declare (kept with them)
    public ConstTable? Consts;
    // The binder that bound them (kept with them)
    public Binder? Binder;

    private const int PhaseIdle = 0;
    private const int PhaseParse = 1;
    private const int PhaseDeclare = 3;
    private const int PhaseConstants = 4;
    private const int PhaseBind = 5;
    private const int PhaseEmit = 6;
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
        _consts = null;
        Declarations = null;
        Consts = null;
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
                // Once there are no files left to reparse, gather them in the same step
                Gather();
                _phase = HasSyntaxError(_c!.Diags) ? PhaseEmit : PhaseDeclare;
                _declareMark = _c.Diags.Items.Count;
                return false;
            case PhaseDeclare:
                _declarer = new Declarer(_c!);
                _declarer.DeclareAll();
                _phase = PhaseConstants;
                return false;
            case PhaseConstants:
                // The constants are made from the signatures, before any body is bound: the bodies only read them
                _consts = Binder.Constants(_c!, _declarer!);
                _phase = PhaseBind;
                return false;
            case PhaseBind:
                var binder = new Binder(_c!, _declarer!, _consts!);
                binder.BindAll();
                AnalyzeFlow(_c!, binder.Flows);
                if (KeepDeclarations) Binder = binder;
                DropUnusedLibraries(_c!, _declareMark);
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
        var role = f.Role == 1 ? SourceRole.Reference : f.Role == 2 ? SourceRole.Library : SourceRole.User;
        f.Syntax = Parser.Parse(new SourceFile(f.Path, f.Text, role));
        f.Dirty = false;
        ParsedFiles++;
    }

    // A file the compile reads: its source and syntax, in the order of the files, and the diagnostics of its parse.
    // A --ref file is read for its declarations only, so the forms of it the subset does not have are not reported
    private static void Include(Compilation c, SyntaxFile f)
    {
        c.Files.Add(f.Source);
        c.Syntax.Add(f);
        foreach (var d in f.Diagnostics) c.Diags.Add(d);
        if (!f.Source.IsRef)
        {
            foreach (var d in f.Refused) c.Diags.Add(d);
        }
    }

    // Put the parsed trees into the compilation in the order: user sources, --ref, libraries.
    // Every library is declared, so that which declarations the symbol table has never depends on a body. A library that declares a type a source of the program
    // declares too (under the same key of TypesByFullName, which would be a second declaration of it) is left out: the program brings its own version of it
    private void Gather()
    {
        var c = new Compilation(_identity);
        _c = c;
        var userTypes = new HashSet<string>();
        var userUsings = new HashSet<string>();
        for (int role = 0; role < 2; role++)
        {
            foreach (var f in _files)
            {
                if (f.Role != role) continue;
                var syntax = f.Syntax!;
                Include(c, syntax);
                if (role == 0) CollectDeclarations(syntax, syntax.Root.Usings, syntax.Root.Members, "", new HashSet<string>(), userTypes, userUsings);
            }
        }
        foreach (var f in _files)
        {
            if (f.Role != 2) continue;
            var syntax = f.Syntax!;
            var libNamespaces = new HashSet<string>();
            var libTypes = new HashSet<string>();
            CollectDeclarations(syntax, syntax.Root.Usings, syntax.Root.Members, "", libNamespaces, libTypes, new HashSet<string>());
            bool replaced = false;
            foreach (var t in libTypes)
            {
                if (userTypes.Contains(t)) replaced = true;
            }
            if (replaced) continue;
            Include(c, syntax);
            foreach (var ns in libNamespaces)
            {
                if (Imports(userUsings, ns)) c.UsedLibraries.Add(syntax.Source);
            }
        }
    }

    // The flow analysis (Flow.cs) of each body the binder gives for it. Flow says where in the body a diagnostic is (BoundPos.None for nowhere):
    // each goes to the diagnostics of the compile at that position of the file of the body
    private static void AnalyzeFlow(Compilation c, List<FlowBody> bodies)
    {
        foreach (var body in bodies)
        {
            var flow = Flow.Analyze(body.Body);
            foreach (var d in flow.Diagnostics)
            {
                if (d.Pos != BoundPos.None && body.Body.File != null) c.Diags.Error(d.Code, d.Message, body.Body.File, body.Body.Anchor + d.Pos);
                else c.Diags.Error(d.Code, d.Message, null, 0);
            }
            if (flow.EndReachable && body.Giving != "") c.Error("CS0161", "'" + body.Giving + "': not all code paths return a value", body.File, body.Member);
            foreach (var o in flow.UnassignedAtEnd) c.Error("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", body.File, body.Member);
        }
    }

    // A text that does not parse is not declared or bound. The parser keeps no node for what it could not read, and the gaps would
    // be reported again as names, types and bodies that are missing
    private static bool HasSyntaxError(Diagnostics diags) => diags.CSharpErrorSince(0);

    // A library the program does not use is not a part of it, so what declaring that library reports (from mark on) is not reported.
    // A global type of the program can take a name the library's signatures write (a `Dictionary<K, V>` of its own), which a compile that uses the library reports
    private static void DropUnusedLibraries(Compilation c, int mark)
    {
        var kept = new List<Diagnostic>();
        for (int i = 0; i < c.Diags.Items.Count; i++)
        {
            var d = c.Diags.Items[i];
            if (i >= mark && d.File != null && d.File.IsLibrary && !c.UsedLibraries.Contains(d.File))
            {
                if (d.IsError) c.Diags.ErrorCount--;
                continue;
            }
            kept.Add(d);
        }
        c.Diags.Items = kept;
    }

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

    private void Finish()
    {
        var c = _c!;
        var result = new CompileResult();
        // Assemble reads the summaries of the bodies that have a tree, so what it refuses is reported beside C#'s errors.
        // Lowering needs a program that is C#: a refusal leaves its body without IL, and C#'s error leaves no program to lower
        if (ExportOnly || CheckOnly)
        {
            bool csharp = !c.Diags.CSharpErrorSince(0);
            var set = Assemble.Program(c.Files, c.UsedLibraries, c.Types, c.Bodies, c.Interner, c.Ids, c);
            foreach (var d in set.Diagnostics) c.Diags.Add(d);
            // A program whose generics cannot be closed has no IL. A refusal of a form that only the C output cannot have leaves the IL whole
            bool closed = true;
            foreach (var d in set.Diagnostics)
            {
                if (d.Stops(Outputs.Vm)) closed = false;
            }
            ExportResult? export = null;
            if (closed && csharp)
            {
                var exporter = new IlExporter(c, set, _consts!);
                exporter.VerifyStages = VerifyStages;
                export = exporter.Export();
            }
            // IL made from a program with errors can be partial, so it is checked only for a program without them
            bool whole = c.Diags.ErrorCount == 0;
            if (export != null && ExportOnly)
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
                if (whole && export != null)
                {
                    foreach (var ie in export.InternalErrors) c.Diags.Add(Diagnostic.Plain("internal: " + ie));
                }
            }
        }
        result.Diagnostics = c.Diags.Sorted(c.Files);
        foreach (var d in result.Diagnostics)
        {
            if (d.IsError) result.ErrorCount++;
        }
        result.Ok = result.ErrorCount == 0;
        _result = result;
        if (KeepDeclarations)
        {
            Declarations = c;
            Consts = _consts;
        }
        _c = null;
        _declarer = null;
        _consts = null;
    }

    // Whether one of the usings (the names they are written with: a namespace, the type of `using static`, the target of an alias) imports the namespace ns:
    // it names ns or a name inside ns
    private static bool Imports(HashSet<string> usings, string ns)
    {
        foreach (var u in usings)
        {
            if (u == ns || u.StartsWith(ns + ".")) return true;
        }
        return false;
    }

    // The namespaces the file declares, the types it declares outside any type (by Compilation.DeclKey), and the names its usings are written with
    private static void CollectDeclarations(SyntaxFile file, List<UsingSyntax>? usings, List<MemberSyntax>? members, string ns, HashSet<string> namespaces, HashSet<string> types, HashSet<string> usingNames)
    {
        if (usings != null)
        {
            foreach (var u in usings) usingNames.Add(u.Name);
        }
        if (members == null) return;
        foreach (var m in members)
        {
            if (m is NamespaceSyntax n)
            {
                string inner = ns == "" ? n.Name : ns + "." + n.Name;
                namespaces.Add(inner);
                CollectDeclarations(file, n.Usings, n.Members, inner, namespaces, types, usingNames);
            }
            else if (m is TypeDeclSyntax t && t.Name != "") types.Add(Compilation.DeclKey(file.Source, ns == "" ? t.Name : ns + "." + t.Name, t.TypeParams != null ? t.TypeParams.Count : 0));
        }
    }
}
