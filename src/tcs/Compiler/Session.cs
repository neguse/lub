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

// What one compile reports, which the session gathers from what each layer gave, at positions in the parse of the compile
public sealed class CompileReports
{
    public readonly Diagnostics Diags = new Diagnostics();
    // What the program names of the host (the types and members of --ref declarations), in the order the export lists them (Session.SortHostUses)
    public readonly List<HostUse> HostUses = new List<HostUse>();
    // The libraries the program uses: those a source of the program imports with a using, and those a name written in a source or a --ref declaration resolves into.
    // Every library is declared, so that the symbol table does not depend on bodies; only these have their bodies bound and their declarations output
    public readonly HashSet<SourceFile> UsedLibraries = new HashSet<SourceFile>();

    // What a layer reported goes to the compile: its remarks at their positions in the parse of the compile c
    public void Add(Compilation c, Reported output)
    {
        AddUses(c, output);
        foreach (var d in output.Diags.Items) Diags.Add(c.Shown(d));
    }

    // The host and the libraries a layer named
    public void AddUses(Compilation c, Reported output)
    {
        foreach (var u in output.HostUses) HostUses.Add(u);
        foreach (var f in output.Libraries) UsedLibraries.Add(c.Files[f]);
    }

    // What Declare and the constants pass reported, once the binds decided which libraries the program uses: a library the program does not use is not a part of it,
    // so what declaring it reports is not reported (a global type of the program can take a name the library's signatures write, a `Dictionary<K, V>` of its own)
    public void AddDeclared(Compilation c, Reported output)
    {
        foreach (var d in output.Diags.Items) Diags.Add(c.Shown(d));
        if (output.OfLibraries == null) return;
        foreach (var kv in output.OfLibraries)
        {
            if (!UsedLibraries.Contains(c.Files[kv.Key])) continue;
            foreach (var d in kv.Value.Items) Diags.Add(c.Shown(d));
        }
    }
}

// What Declare and the constants pass made of the files of a compile: the symbol table, the constants and the bodies of their values, and what each reported.
// The session keeps it while every file has the same signatures as those layers read them (SyntaxFile.SameSignatures: the signature tokens and the nullable context):
// it holds no parse, and its positions are anchors and tokens
public sealed class Declared
{
    // The files it was made of, in the order of the compile, and the parse of each the next compile compares its signatures with
    public readonly List<SessionFile> Files;
    public readonly List<SyntaxFile> Parses;
    public readonly SymbolTable Symbols;
    public readonly Reported Declare;
    public readonly ConstTable Consts;
    // The bodies of the defaults of the parameters and of the values of the const fields
    public readonly Bodies Constants;
    public readonly Reported ConstantsReported;

    public Declared(List<SessionFile> files, List<SyntaxFile> parses, SymbolTable symbols, Reported declare, ConstTable consts, Bodies constants, Reported constantsReported)
    {
        Files = files;
        Parses = parses;
        Symbols = symbols;
        Declare = declare;
        Consts = consts;
        Constants = constants;
        ConstantsReported = constantsReported;
    }
}

// What the bind of one site gave, kept while what the bind read of the parse is the same: the tokens of the site (the declaration of its member, or the top-level
// statements of its file), as the parse it was last compared with has them (Parse, tokens First to Last; SyntaxFile.SameToken), and the nullable context of its file.
// Besides those the bind reads the symbol table and the constants, which are the same while the session keeps the symbol table (BindMemo.Symbols), and nothing else.
// What it gives holds no parse, no position in a file and no count of bytes between tokens, so it is what a bind of the same tokens in this compile gives,
// whatever trivia and directives lie between them. Flow is a function of the bound body, and its remarks are kept with it
public sealed class BindEntry
{
    public SyntaxFile Parse;
    public int First;
    public int Last;
    public readonly BodyBind Bound;
    public List<Remark>? Flow;
    // The compile that last used it (BindMemo.Begin)
    public int Used;

    public BindEntry(SyntaxFile parse, int first, int last, BodyBind bound)
    {
        Parse = parse;
        First = first;
        Last = last;
        Bound = bound;
    }
}

// What the binds of the sites gave, by site, for the compiles of one symbol table: each is used again while the tokens of its site and the nullable context of its file
// are the same (BindEntry)
public sealed class BindMemo
{
    public readonly SymbolTable Symbols;
    // The sites of members by kind (SiteKind) and member, and the top-level statements by file
    private readonly List<Dictionary<Symbol, BindEntry>> _members = new List<Dictionary<Symbol, BindEntry>>();
    private readonly Dictionary<int, BindEntry> _statements = new Dictionary<int, BindEntry>();
    // The number of the compile being made (each Begin starts another), and how many sites it bound and how many it took from here
    private int _compile;
    public int Bound;
    public int Reused;

    public BindMemo(SymbolTable symbols)
    {
        Symbols = symbols;
        for (int k = 0; k <= (int)SiteKind.Refused; k++) _members.Add(new Dictionary<Symbol, BindEntry>());
    }

    /// <summary>次の compile の bind を始める。</summary>
    public void Begin()
    {
        _compile++;
        Bound = 0;
        Reused = 0;
    }

    // The bind of a site: what the bind of it gave before, while the site has the same tokens and its file the same nullable context; else the binder binds it,
    // and what it gives is kept
    public BindEntry Bind(Binder binder, Compilation c, BodySite site)
    {
        SyntaxFile file;
        int first;
        int last;
        if (site.Kind == SiteKind.TopLevel)
        {
            file = c.Syntax[site.File];
            var statements = file.Root.Statements!;
            first = statements[0].First;
            last = statements[statements.Count - 1].Last;
        }
        else
        {
            var d = site.Member!.Decl!.Value;
            file = c.FileOf(d);
            var decl = c.Member(d);
            first = decl.First;
            last = decl.Last;
        }
        BindEntry? entry;
        bool found = site.Kind == SiteKind.TopLevel ? _statements.TryGetValue(site.File, out entry) : _members[(int)site.Kind].TryGetValue(site.Member!, out entry);
        if (found && Same(entry!, file, first, last))
        {
            entry!.Parse = file;
            entry.First = first;
            entry.Last = last;
            entry.Used = _compile;
            Reused++;
            return entry;
        }
        var made = new BindEntry(file, first, last, binder.Bind(site));
        made.Used = _compile;
        if (site.Kind == SiteKind.TopLevel) _statements[site.File] = made;
        else _members[(int)site.Kind][site.Member!] = made;
        Bound++;
        return made;
    }

    // Whether the site entry was bound from reads in file as tokens first to last what it read then: the same tokens, in a file of the same nullable context
    private static bool Same(BindEntry entry, SyntaxFile file, int first, int last)
    {
        if (entry.Parse == file && entry.First == first && entry.Last == last) return true;
        return entry.Parse.NullableEnabled == file.NullableEnabled && SyntaxFile.SameTokens(entry.Parse, entry.First, entry.Last, file, first, last);
    }

    /// <summary>compile が終わった: その compile が使わなかったもの (消えた site、token が変わる前のもの) を捨てる。</summary>
    public void Commit()
    {
        foreach (var byMember in _members)
        {
            var gone = new List<Symbol>();
            foreach (var kv in byMember)
            {
                if (kv.Value.Used != _compile) gone.Add(kv.Key);
            }
            foreach (var m in gone) byMember.Remove(m);
        }
        var files = new List<int>();
        foreach (var kv in _statements)
        {
            if (kv.Value.Used != _compile) files.Add(kv.Key);
        }
        foreach (var f in files) _statements.Remove(f);
    }
}

// An incremental compile session. Add, replace, and remove files, then compile.
// Parsing is redone only for files whose contents changed. Declaration and the constants are redone only when the signatures of a file changed (its signature tokens
// or its nullable context) or the files changed (Declared): otherwise the compile reads the symbol table, the constants and what they reported as the last compile
// made them, at the positions of its own parse. The bind of a site is redone only when the tokens of its site or the nullable context of its file changed, or the
// symbol table is another (BindMemo). Lowering a body (as the body of a function, closed with type arguments) is redone only when its bind was redone, or the symbol
// table is another (LowerMemo). An edit of trivia alone reparses its file, and lowers nothing again. The output is redone every time.
// A compile is split into Steps: parsing each changed file one at a time, gathering the files, declaration, constants, binding, output.
// The output depends on the mode: ExportOnly gives IL, CheckOnly checks IL building, and otherwise only binding and compliance diagnostics.
// The host calls Step repeatedly and can do other work between Steps (receiving new edits, tcs2c GC frame boundaries)
public sealed class Session
{
    private readonly List<SessionFile> _files = new List<SessionFile>();
    private string _entry = "";
    // The identities of the entities, interned across the compiles of the session
    private readonly Identity _identity = new Identity();
    // The types, interned across the compiles of the session while the symbol table is the same (TypeTable.Reset)
    private readonly TypeTable _types = new TypeTable();
    // What the last compile that finished declared (null: none yet, or a compile that declared the files again did not finish)
    private Declared? _declared;
    // What the binds of the sites gave (null: no compile bound yet)
    private BindMemo? _binds;
    // What lowering gave, by unit, for the symbol table of _binds (null: no compile lowered with it yet)
    private LowerMemo? _lower;

    // State of an in-progress compile
    private int _phase;
    private Compilation? _c;
    private CompileReports _out = new CompileReports();
    // What this compile declares (null until Declare and the constants ran, unless it is what the last compile declared), and what Declare reported
    private Declared? _now;
    private Reported? _declare;
    private List<SessionFile>? _included;
    private Bodies? _bodies;
    private CompileResult _result = new CompileResult();

    // Number of files parsed in the last compile (measures how well incremental compilation works)
    public int ParsedFiles;
    // Whether the last compile declared the files, or read what the compile before it declared
    public bool Redeclared;
    // How many sites the last compile bound, and how many it took as the compile before it bound them
    public int Bound;
    public int Reused;
    // How many units (a body as the body of a function, closed with type arguments) the last compile lowered, and how many it took as a compile before lowered them
    public int Lowered;
    public int LowerReused;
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
    // The checks of the IL (IlTypeCheck, IlOrderCheck) run on every compile, because they protect both backends: over the IL that no compile of the same symbol table
    // checked and found right (LowerMemo, ExportResult.Checked)
    public bool VerifyStages;
    public Compilation? Declarations;
    // The bodies the binder bound, kept with Declarations
    public Bodies? Bodies;
    // The constants the signatures declare (kept with them)
    public ConstTable? Consts;
    // The binder that bound them (kept with them)
    public Binder? Binder;
    // What the compile reported, kept with them
    public CompileReports? Gathered;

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

    // Start a compile (if a previous compile is in progress, discard it and start over: what the session keeps is what the last compile that finished made)
    public void Start()
    {
        _phase = PhaseParse;
        _c = null;
        _out = new CompileReports();
        _now = null;
        _declare = null;
        _included = null;
        _bodies = null;
        Declarations = null;
        Bodies = null;
        Consts = null;
        Binder = null;
        Gathered = null;
        ParsedFiles = 0;
        Lowered = 0;
        LowerReused = 0;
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
                return false;
            case PhaseDeclare:
                if (_now == null)
                {
                    var declare = Reports.Declaring(_c!);
                    new Declarer(_c!, declare).DeclareAll();
                    _declare = declare.Taken();
                    _out.AddUses(_c!, _declare);
                    _phase = PhaseConstants;
                    return false;
                }
                _out.AddUses(_c!, _now.Declare);
                _out.AddUses(_c!, _now.ConstantsReported);
                _bodies!.AddConstants(_now.Constants);
                _phase = PhaseBind;
                return false;
            case PhaseConstants:
                {
                    // The constants are made from the signatures, before any body is bound: the bodies only read them
                    var constants = new Bodies();
                    var output = Reports.Declaring(_c!);
                    var consts = Binder.Constants(_c!, constants, output);
                    _now = new Declared(_included!, _c!.Syntax, _c.Symbols, _declare!, consts, constants, output.Taken());
                    _out.AddUses(_c!, _now.ConstantsReported);
                    _bodies!.AddConstants(constants);
                    _phase = PhaseBind;
                    return false;
                }
            case PhaseBind:
                if (_binds == null || _binds.Symbols != _c!.Symbols)
                {
                    _binds = new BindMemo(_c!.Symbols);
                    // What lowering gave is of the bodies of one symbol table too
                    _lower = null;
                }
                _binds.Begin();
                var binder = BindBodies(_c, _now!.Consts, _bodies!, new List<FlowBody>(), _out, _binds);
                Bound = _binds.Bound;
                Reused = _binds.Reused;
                if (KeepDeclarations) Binder = binder;
                _out.AddDeclared(_c!, _now.Declare);
                _out.AddDeclared(_c!, _now.ConstantsReported);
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

    // Put the parsed trees into the compilation in the order: user sources, --ref, libraries.
    // Every library is declared, so that which declarations the symbol table has never depends on a body. A library that declares a type a source of the program
    // declares too (under the same key of TypesByFullName, which would be a second declaration of it) is left out: the program brings its own version of it.
    // The symbol table is what the last compile declared when the files are the same and their signatures read the same; else Declare makes a new one
    private void Gather()
    {
        var included = new List<SessionFile>();
        var used = new List<SyntaxFile>();
        var userTypes = new HashSet<string>();
        var userUsings = new HashSet<string>();
        for (int role = 0; role < 2; role++)
        {
            foreach (var f in _files)
            {
                if (f.Role != role) continue;
                var syntax = f.Syntax!;
                included.Add(f);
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
            included.Add(f);
            foreach (var ns in libNamespaces)
            {
                if (Imports(userUsings, ns)) used.Add(syntax);
            }
        }
        var syntaxes = new List<SyntaxFile>();
        foreach (var f in included) syntaxes.Add(f.Syntax!);
        bool same = SameDeclarations(included, syntaxes);
        Redeclared = !same;
        if (same)
        {
            // The types of the last compile's closed instances are of that compile only
            _types.Forget();
            _now = _declared;
        }
        // A compile that declares again makes the types of the last symbol table no longer its: a compile after it that does not finish declares again too
        if (!same) _declared = null;
        var symbols = same ? _declared!.Symbols : new SymbolTable();
        if (!same) _types.Reset(symbols.TypesByFullName);
        var c = new Compilation(syntaxes, symbols, _types, _identity);
        _c = c;
        _included = included;
        _bodies = new Bodies();
        foreach (var f in syntaxes)
        {
            foreach (var d in f.Diagnostics) _out.Diags.Add(d);
        }
        foreach (var f in used) _out.UsedLibraries.Add(f.Source);
    }

    // Whether the files are those the last compile declared, in the same order, each with the same signatures as when it was declared
    private bool SameDeclarations(List<SessionFile> files, List<SyntaxFile> syntaxes)
    {
        var d = _declared;
        if (d == null || d.Files.Count != files.Count) return false;
        for (int i = 0; i < files.Count; i++)
        {
            if (d.Files[i] != files[i]) return false;
            var was = d.Parses[i];
            var now = syntaxes[i];
            if (was == now) continue;
            if (was.Source.Path != now.Source.Path || was.Source.Role != now.Source.Role || !SyntaxFile.SameSignatures(was, now)) return false;
        }
        return true;
    }

    /// <summary>定数の pass: 表を作り、定数の body を bodies に、その報告を into に足す。</summary>
    public static ConstTable Constants(Compilation c, Bodies bodies, CompileReports into)
    {
        var output = Reports.Of(c);
        var consts = Binder.Constants(c, bodies, output);
        into.Add(c, output.Taken());
        return consts;
    }

    /// <summary>
    /// program の body を 1 つずつ bind し、結果を bodies と into (診断、host の使用、使う library) に足す。flow を解析する body は flows に足す。
    /// 各 bind は、宣言と定数とその層までの診断だけを読む。program の body の後に、それらが使う library の body を、最後に --ref の宣言の初期値を bind する。
    /// </summary>
    public static Binder BindBodies(Compilation c, ConstTable consts, Bodies bodies, List<FlowBody> flows, CompileReports into) => BindBodies(c, consts, bodies, flows, into, null);

    // The same, with what the binds of the sites gave before (memo: null for none)
    private static Binder BindBodies(Compilation c, ConstTable consts, Bodies bodies, List<FlowBody> flows, CompileReports into, BindMemo? memo)
    {
        var binder = new Binder(c, consts, bodies.Defaults);
        foreach (var site in binder.ProgramSites()) Take(c, bodies, Bind(binder, c, site, memo), flows, into);
        var units = Reports.Of(c);
        binder.OneTopLevelUnit(units);
        into.Add(c, units.Taken());
        // The bodies of a library are bound when the program uses it, which the program's own bodies, bound by now, decide (CompileReports.UsedLibraries)
        foreach (var site in binder.LibrarySites(into.UsedLibraries)) Take(c, bodies, Bind(binder, c, site, memo), flows, into);
        foreach (var site in binder.HostSites()) Take(c, bodies, Bind(binder, c, site, memo), flows, into);
        return binder;
    }

    private static BindEntry Bind(Binder binder, Compilation c, BodySite site, BindMemo? memo)
    {
        if (memo != null) return memo.Bind(binder, c, site);
        return new BindEntry(c.Syntax[0], 0, 0, binder.Bind(site));
    }

    // What the bind of one site gives goes to the bodies and to the compile, with what flow finds in its body
    private static void Take(Compilation c, Bodies bodies, BindEntry entry, List<FlowBody> flows, CompileReports into)
    {
        var bound = entry.Bound;
        bodies.Add(bound, c.Files);
        into.Add(c, bound.Reports);
        if (bound.Analyzed == null) return;
        flows.Add(bound.Analyzed);
        if (entry.Flow == null) entry.Flow = FlowRemarks(bound.Analyzed);
        foreach (var d in entry.Flow) into.Diags.Add(c.Shown(d));
    }

    // The flow analysis (Flow.cs) of a body the binder gives for it. Flow says where in the body a diagnostic is (BoundPos.None for nowhere):
    // each is a remark at that position of the body
    private static List<Remark> FlowRemarks(FlowBody body)
    {
        var r = new List<Remark>();
        var flow = Flow.Analyze(body.Body);
        var b = body.Body;
        foreach (var d in flow.Diagnostics)
        {
            var at = d.Pos != BoundPos.None ? b.Where : new Anchor(AnchorKind.None, -1, -1, 0);
            r.Add(new Remark(d.Code, d.Message, true, null, at, d.Pos != BoundPos.None ? b.Start + d.Pos : 0, 0));
        }
        if (flow.EndReachable && body.Giving != "") r.Add(new Remark("CS0161", "'" + body.Giving + "': not all code paths return a value", true, null, body.At, body.Token, body.Offset));
        foreach (var o in flow.UnassignedAtEnd) r.Add(new Remark("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", true, null, body.At, body.Token, body.Offset));
        return r;
    }

    // The uses of the host in the order the export lists them: by file, by position in the file, and at one position the outer one first.
    // The sort is stable, so uses at one position and depth keep the order they were found in
    private static void SortHostUses(Compilation c, List<HostUse> uses)
    {
        var file = new List<int>();
        var pos = new List<int>();
        foreach (var u in uses)
        {
            file.Add(u.At.File);
            pos.Add(c.Pos(u.At, u.Token, u.Offset));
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
        var o = _out;
        var result = new CompileResult();
        SortHostUses(c, o.HostUses);
        // Assemble reads the summaries of the bodies that have a tree, so what it refuses is reported beside C#'s errors.
        // Lowering needs a program that is C#: a refusal leaves its body without IL, and C#'s error leaves no program to lower
        if (ExportOnly || CheckOnly)
        {
            bool csharp = !o.Diags.CSharpErrorSince(0);
            var set = Assemble.Program(c.Files, o.UsedLibraries, c.Symbols.Types, _bodies!, c.Interner, c.Ids, c);
            foreach (var d in set.Diagnostics) o.Diags.Add(c.Shown(d));
            // A program whose generics cannot be closed has no IL. A refusal of a form that only the C output cannot have leaves the IL whole
            bool closed = true;
            foreach (var d in set.Diagnostics)
            {
                if (d.Stops(Outputs.Vm)) closed = false;
            }
            ExportResult? export = null;
            if (closed && csharp)
            {
                // What lowering gave is kept for one symbol table (PhaseBind), and for the checks of the stages on or off
                if (_lower == null || _lower.Verified != VerifyStages) _lower = new LowerMemo(VerifyStages);
                _lower.Begin();
                var exporter = new IlExporter(c, set, _now!.Consts, _bodies!, o.HostUses, _lower);
                exporter.VerifyStages = VerifyStages;
                export = exporter.Export();
                _lower.Commit();
                Lowered = _lower.Lowered;
                LowerReused = _lower.Reused;
            }
            // IL made from a program with errors can be partial, so it is checked only for a program without them
            bool whole = o.Diags.ErrorCount == 0;
            if (export != null && ExportOnly)
            {
                result.Export = export;
                if (whole && export.InternalErrors.Count == 0)
                {
                    foreach (var broken in IlTypeCheck.Violations(export)) export.InternalErrors.Add(broken);
                    // What the checks found right of the IL of this compile, they need not walk again in a compile of the same symbol table
                    if (export.InternalErrors.Count == 0) _lower!.AllChecked();
                }
            }
            if (CheckOnly)
            {
                var entryErrors = new List<string>();
                if (_entry != "") EntryClass.Resolve(c, _entry, entryErrors);
                foreach (var e in entryErrors) o.Diags.Add(Diagnostic.Plain(e));
                if (whole && export != null)
                {
                    foreach (var ie in export.InternalErrors) o.Diags.Add(Diagnostic.Plain("internal: " + ie));
                }
            }
        }
        result.Diagnostics = o.Diags.Sorted(c.Files);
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
            Consts = _now!.Consts;
            Gathered = o;
        }
        // What this compile declared is what the next one compares with: each file as this compile parsed it
        _declared = new Declared(_included!, c.Syntax, _now!.Symbols, _now.Declare, _now.Consts, _now.Constants, _now.ConstantsReported);
        _binds!.Commit();
        _c = null;
        _now = null;
        _included = null;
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

    // The namespaces the file declares, the types it declares outside any type (by SymbolTable.DeclKey), and the names its usings are written with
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
            else if (m is TypeDeclSyntax t && t.Name != "") types.Add(SymbolTable.DeclKey(file.Source, ns == "" ? t.Name : ns + "." + t.Name, t.TypeParams != null ? t.TypeParams.Count : 0));
        }
    }
}
