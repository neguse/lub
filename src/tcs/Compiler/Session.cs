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
    private Bodies? _bodies;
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
    // The bodies the binder bound, kept with Declarations
    public Bodies? Bodies;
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
        _bodies = null;
        Declarations = null;
        Bodies = null;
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
                _phase = PhaseDeclare;
                _declareMark = _c!.Diags.Items.Count;
                return false;
            case PhaseDeclare:
                _declarer = new Declarer(_c!);
                _declarer.DeclareAll();
                Add(_c!, _c!.Reports.Taken());
                _phase = PhaseConstants;
                return false;
            case PhaseConstants:
                // The constants are made from the signatures, before any body is bound: the bodies only read them
                _consts = Constants(_c!, _declarer!.TypeNames, _bodies!);
                _phase = PhaseBind;
                return false;
            case PhaseBind:
                var flows = new List<FlowBody>();
                var binder = BindBodies(_c!, _declarer!.TypeNames, _consts!, _bodies!, flows);
                AnalyzeFlow(_c!, flows);
                if (KeepDeclarations) Binder = binder;
                DropUnusedLibraries(_c!, _declareMark);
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

    // A file the compile reads: its source and syntax, in the order of the files, and the diagnostics of its parse
    private static void Include(Compilation c, SyntaxFile f)
    {
        c.Files.Add(f.Source);
        c.Syntax.Add(f);
        foreach (var d in f.Diagnostics) c.Diags.Add(d);
    }

    // Put the parsed trees into the compilation in the order: user sources, --ref, libraries.
    // Every library is declared, so that which declarations the symbol table has never depends on a body. A library that declares a type a source of the program
    // declares too (under the same key of TypesByFullName, which would be a second declaration of it) is left out: the program brings its own version of it
    private void Gather()
    {
        var c = new Compilation(_identity);
        _c = c;
        _bodies = new Bodies();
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

    /// <summary>
    /// program の body を 1 つずつ bind し、結果を bodies と compile (診断、host の使用、使う library) に足す。flow を解析する body は flows に足す。
    /// 各 bind は、宣言と定数とその層までの診断だけを読む。program の body の後に、それらが使う library の body を、最後に --ref の宣言の初期値を bind する。
    /// </summary>
    /// <summary>定数の pass: 表を作り、その報告を compile に足す。</summary>
    public static ConstTable Constants(Compilation c, TypeNames names, Bodies bodies)
    {
        var output = Reports.Of(c);
        var consts = Binder.Constants(c, names, bodies, output, new List<Diagnostic>(c.Diags.Items));
        Add(c, output.Taken());
        return consts;
    }

    public static Binder BindBodies(Compilation c, TypeNames names, ConstTable consts, Bodies bodies, List<FlowBody> flows)
    {
        var binder = new Binder(c, names, consts, bodies.Defaults);
        var refused = new List<BodyRefusal>();
        foreach (var site in binder.ProgramSites()) Take(c, bodies, binder.Bind(site), refused, flows);
        var units = Reports.Of(c);
        binder.OneTopLevelUnit(units);
        Add(c, units.Taken());
        // The bodies of a library are bound when the program uses it, which the program's own bodies, bound by now, decide (Compilation.UsedLibraries)
        foreach (var site in binder.LibrarySites(c.UsedLibraries)) Take(c, bodies, binder.Bind(site), refused, flows);
        foreach (var site in binder.HostSites()) Take(c, bodies, binder.Bind(site), refused, flows);
        // What the binds refused is reported when nothing the compile reported explains it
        foreach (var r in Binder.ReportRefused(refused, c.Diags.Items, c)) c.Diags.Add(c.Shown(r));
        return binder;
    }

    // What the bind of one site gives goes to the bodies and to the compile
    private static void Take(Compilation c, Bodies bodies, BodyBind bound, List<BodyRefusal> refused, List<FlowBody> flows)
    {
        bodies.Add(bound, c.Files);
        Add(c, bound.Reports);
        foreach (var r in bound.Refused) refused.Add(r);
        if (bound.Analyzed != null) flows.Add(bound.Analyzed);
    }

    // What a layer reported goes to the compile: its remarks at their positions in the parse of the compile
    private static void Add(Compilation c, Reported output)
    {
        foreach (var d in output.Diags.Items) c.Diags.Add(c.Shown(d));
        foreach (var u in output.HostUses) c.HostUses.Add(u);
        foreach (var f in output.Libraries) c.UsedLibraries.Add(c.Files[f]);
    }

    // The flow analysis (Flow.cs) of each body the binder gives for it. Flow says where in the body a diagnostic is (BoundPos.None for nowhere):
    // each goes to the diagnostics of the compile at that position of the body
    private static void AnalyzeFlow(Compilation c, List<FlowBody> bodies)
    {
        foreach (var body in bodies)
        {
            var flow = Flow.Analyze(body.Body);
            var b = body.Body;
            foreach (var d in flow.Diagnostics)
            {
                if (d.Pos != BoundPos.None && b.Where.Kind != AnchorKind.None) c.Diags.Add(c.Shown(new Remark(d.Code, d.Message, true, null, b.Where, b.Start + d.Pos)));
                else c.Diags.Error(d.Code, d.Message, null, 0);
            }
            if (flow.EndReachable && body.Giving != "") c.Diags.Add(c.Shown(new Remark("CS0161", "'" + body.Giving + "': not all code paths return a value", true, null, body.At, body.Offset)));
            foreach (var o in flow.UnassignedAtEnd) c.Diags.Add(c.Shown(new Remark("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", true, null, body.At, body.Offset)));
        }
    }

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

    // The uses of the host in the order the export lists them: by file, by position in the file, and at one position the outer one first.
    // The sort is stable, so uses at one position and depth keep the order they were found in
    private static void SortHostUses(Compilation c)
    {
        var uses = c.HostUses;
        var file = new List<int>();
        var pos = new List<int>();
        var signatures = new Dictionary<int, SignatureTokens>();
        foreach (var u in uses)
        {
            file.Add(u.At.File);
            int at;
            if (u.At.Kind == AnchorKind.Signature)
            {
                SignatureTokens? sig;
                if (!signatures.TryGetValue(u.At.File, out sig))
                {
                    sig = new SignatureTokens(c.Syntax[u.At.File]);
                    signatures[u.At.File] = sig;
                }
                at = sig.Start(u.At.Index);
            }
            else at = c.Pos(u.At);
            pos.Add(at + u.Offset);
        }
        for (int i = 1; i < uses.Count; i++)
        {
            var x = uses[i];
            int xf = file[i];
            int xp = pos[i];
            int j = i - 1;
            while (j >= 0 && (file[j] > xf || file[j] == xf && (pos[j] > xp || pos[j] == xp && uses[j].Depth > x.Depth)))
            {
                uses[j + 1] = uses[j];
                file[j + 1] = file[j];
                pos[j + 1] = pos[j];
                j--;
            }
            uses[j + 1] = x;
            file[j + 1] = xf;
            pos[j + 1] = xp;
        }
    }

    private void Finish()
    {
        var c = _c!;
        var result = new CompileResult();
        SortHostUses(c);
        // Assemble reads the summaries of the bodies that have a tree, so what it refuses is reported beside C#'s errors.
        // Lowering needs a program that is C#: a refusal leaves its body without IL, and C#'s error leaves no program to lower
        if (ExportOnly || CheckOnly)
        {
            bool csharp = !c.Diags.CSharpErrorSince(0);
            var set = Assemble.Program(c.Files, c.UsedLibraries, c.Types, _bodies!, c.Interner, c.Ids, c);
            foreach (var d in set.Diagnostics) c.Diags.Add(c.Shown(d));
            // A program whose generics cannot be closed has no IL. A refusal of a form that only the C output cannot have leaves the IL whole
            bool closed = true;
            foreach (var d in set.Diagnostics)
            {
                if (d.Stops(Outputs.Vm)) closed = false;
            }
            ExportResult? export = null;
            if (closed && csharp)
            {
                var exporter = new IlExporter(c, set, _consts!, _bodies!);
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
            Bodies = _bodies;
            Consts = _consts;
        }
        _c = null;
        _declarer = null;
        _consts = null;
        _bodies = null;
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
