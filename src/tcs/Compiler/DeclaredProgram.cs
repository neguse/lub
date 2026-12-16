using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// The symbol table: what Declare makes of the signatures of the files of a compile, which nothing writes after Declare.
// The session keeps it from one compile to the next while the signature text of every file is the same (Session), so it holds no parse and nothing a compile reports:
// a declaration is a position (DeclRef) and a scope names its file by its index, which the compile that reads them resolves against its own parse (Compilation)
public sealed class SymbolTable
{
    // The types the program declares (its sources, --ref declarations and the libraries), in the order they are declared
    public readonly List<TypeDeclSym> Types = new List<TypeDeclSym>();
    // The types the program declares, by full name and type parameter count (TypeKey: `Box` and `Box<T>` are two types)
    public readonly Dictionary<string, TypeDeclSym> TypesByFullName = new Dictionary<string, TypeDeclSym>();
    public readonly HashSet<string> Namespaces = new HashSet<string>();
    // Extension methods of static classes (by name)
    public readonly Dictionary<string, List<Symbol>> Extensions = new Dictionary<string, List<Symbol>>();
    // The scope of each declared type, which the names written in it are resolved in (TypeNames), and of a member written in a later declaration of a partial type
    public readonly Dictionary<TypeDeclSym, TypeScope> Scopes = new Dictionary<TypeDeclSym, TypeScope>();
    public readonly Dictionary<Symbol, TypeScope> MemberScopes = new Dictionary<Symbol, TypeScope>();
    // The global usings of all files (excluding aliases)
    public readonly List<string> GlobalUsings = new List<string>();

    /// <summary>TypesByFullName の key: 名前と、generic なら type parameter の数 (`N.Box`1`)。</summary>
    public static string TypeKey(string full, int arity) => arity == 0 ? full : full + "`" + arity;

    // The key the type full declared in file has in TypesByFullName. The library's System.ValueTuple of each arity is the tuple of that many elements,
    // which tuple syntax names and a name does not (TypeTable.TupleKey)
    public static string DeclKey(SourceFile file, string full, int arity) => file.IsLibrary && full == "System.ValueTuple" ? TypeTable.TupleKey(arity) : TypeKey(full, arity);
}

// One compile's view of the program: the files as parsed for it, the symbol table of their signatures, and the session's tables of types and identities.
// It resolves what the symbol table and the kept layers hold (DeclRef, Anchor) against this parse, and holds nothing a compile reports (the session does: CompileReports)
public sealed class Compilation : DeclPlaces
{
    // The files of the compile, in their order (the order of the diagnostics), and the syntax of each (same order)
    public readonly List<SourceFile> Files = new List<SourceFile>();
    public readonly List<SyntaxFile> Syntax;
    public readonly SymbolTable Symbols;
    // Every type of the session is made once, here
    public readonly TypeTable Interner;
    // The identities of the entities (the session's)
    public readonly Identity Ids;

    public Compilation(List<SyntaxFile> syntax, SymbolTable symbols, TypeTable interner, Identity ids)
    {
        Syntax = syntax;
        foreach (var f in syntax) Files.Add(f.Source);
        Symbols = symbols;
        Interner = interner;
        Ids = ids;
    }

    /// <summary>file が compile の何番目の file か。</summary>
    public int IndexOf(SyntaxFile file)
    {
        for (int i = 0; i < Syntax.Count; i++)
        {
            if (Syntax[i] == file) return i;
        }
        return -1;
    }

    // ---- what an anchor (a position kept from one compile to the next) is in this parse ----

    public SourceFile? File(Anchor a) => a.Kind == AnchorKind.None ? null : Files[a.File];

    // The token of the anchor a in this parse (-1: none)
    public int Token(Anchor a)
    {
        switch (a.Kind)
        {
            case AnchorKind.Signature:
                return new SignatureTokens(Syntax[a.File]).Token(a.Index);
            case AnchorKind.Declared:
                return SyntaxNodes.At(Node(new DeclRef(a.File, a.Index, a.Part)));
            case AnchorKind.Site:
                return Syntax[a.File].Decls[a.Index].First;
            case AnchorKind.Statements:
                return Syntax[a.File].Root.Statements![0].First;
        }
        return -1;
    }

    // Where the tokens of the file of the anchor a start in this parse: the position token tokens after a's token starts at Starts(a)[Token(a) + token]
    public int[] Starts(Anchor a) => Syntax[a.File].Tokens.Start;

    // The byte offset in this parse of the position token tokens after the token of a and offset bytes into the token so reached (0: no anchor)
    public int Pos(Anchor a, int token, int offset) => a.Kind == AnchorKind.None ? 0 : Syntax[a.File].Tokens.Start[Token(a) + token] + offset;

    /// <summary>r を、この compile の parse での位置の診断にする。</summary>
    public Diagnostic Shown(Remark r)
    {
        var file = File(r.At);
        var d = new Diagnostic(r.Code, r.Message, file, file != null ? Pos(r.At, r.Token, r.Offset) : 0, r.IsError);
        d.Row = r.Row;
        return d;
    }

    // ---- what a declaration position (DeclRef) points at ----

    public SyntaxFile FileOf(DeclRef d) => Syntax[d.File];

    // The declaration d is a part of, as SyntaxFile.Decls has it (of a field's declarator, its field declaration)
    public MemberSyntax Member(DeclRef d) => Syntax[d.File].Decls[d.Ordinal];

    // The syntax d points at
    public Syntax Node(DeclRef d)
    {
        var m = Member(d);
        if (d.Part == DeclRef.Whole) return m;
        switch (m)
        {
            case FieldSyntax field:
                return field.Vars[d.Part];
            case MethodSyntax method:
                return method.Params![d.Part];
            case CtorSyntax ctor:
                return ctor.Params![d.Part];
            case OperatorSyntax op:
                return op.Params![d.Part];
            case EventSyntax ev:
                return ev.Vars[d.Part];
            case IndexerSyntax indexer:
                return indexer.Params![d.Part];
        }
        var positional = ((TypeDeclSyntax)m).Positional!;
        return d.Part == DeclRef.ParamList ? positional : positional.Params![d.Part];
    }

    // The declaration of a member, a positional parameter list or a positional parameter (null: a member of a built-in type)
    public Syntax? DeclOf(Symbol m) => m.Decl != null ? Node(m.Decl.Value) : null;

    public TypeDeclSyntax DeclOf(TypeDeclSym t) => (TypeDeclSyntax)Member(t.Decl);

    // The byte offsets in its file of the initial value written on the field or the property m; InitEnd is 0 when it has none
    public int InitPos(Symbol m)
    {
        var init = InitOf(m);
        return init != null ? FileOf(m.Decl!.Value).Pos(init) : 0;
    }

    public int InitEnd(Symbol m)
    {
        var init = InitOf(m);
        return init != null ? FileOf(m.Decl!.Value).End(init) : 0;
    }

    private ExprSyntax? InitOf(Symbol m)
    {
        var decl = DeclOf(m);
        if (decl is VarDeclaratorSyntax v) return v.Init;
        if (decl is PropertySyntax p) return p.Init;
        return null;
    }

    public SourceFile File(DeclRef d) => Files[d.File];

    // Where a diagnostic at the declaration is reported
    public int Pos(DeclRef d) => FileOf(d).Pos(Node(d));
}

// What resolving the names written in a file and binding report: the diagnostics, the types and members of the host named (HostUse), and the libraries the names resolve into.
// Declare and the constants pass report into those of the compile (Compilation.Reports). The bind of a site reports into its own (Of), which are a part of what the bind gives.
// Every position is kept as an anchor, tokens after it and bytes into the token (AnchorKind), so what a layer reports is the same wherever an edit moves the code
// it is about and whatever trivia an edit changes: a position inside the site being bound is relative to the site (its declaration, or the top-level statements),
// and any other position, of the bind or of Declare, is its signature token
public sealed class Reports
{
    private readonly Compilation _c;
    // What is reported, or during a trial bind its scratch (Trial)
    private Remarks _diags;
    private List<HostUse> _hostUses;
    private HashSet<int> _libraries;
    // Declare and the constants pass declare every library, used or not: what they report about a library is kept apart, by its file, and is a part of a compile
    // only when the program uses that library (CompileReports.AddDeclared). Null: what is reported is of the program (the bind of a site)
    private readonly Dictionary<int, Remarks>? _ofLibraries;
    // Whether the rows of the API (TCS1002, Refusal.Api) apply: not inside nameof, which reads a name and never calls it
    public bool ApiRows = true;
    // The site being bound, and its tokens in the parse: from its anchor's token (_first) to its last token (_last), in file _site.File.
    // AnchorKind.None (Declare and the constants pass) anchors every position at its signature token
    private Anchor _site;
    private int _first;
    private int _last;
    // The signature tokens of the last file a position was anchored at a signature token in
    private SignatureTokens? _signatures;
    private SyntaxFile? _signaturesOf;

    private Reports(Compilation c, Dictionary<int, Remarks>? ofLibraries)
    {
        _c = c;
        _diags = new Remarks();
        _hostUses = new List<HostUse>();
        _libraries = new HashSet<int>();
        _ofLibraries = ofLibraries;
        _site = new Anchor(AnchorKind.None, -1, -1, 0);
    }

    /// <summary>空の報告の先 (site の bind のもの)。</summary>
    public static Reports Of(Compilation c) => new Reports(c, null);

    /// <summary>Declare と定数の pass の報告の先: library の file についての報告は、その file ごとに分けておく。</summary>
    public static Reports Declaring(Compilation c) => new Reports(c, new Dictionary<int, Remarks>());

    /// <summary>報告したもの (parse も compile も持たない値)。</summary>
    public Reported Taken() => new Reported(_diags, _hostUses, _libraries, _ofLibraries);

    // A remark goes to what is reported, or of a library to the remarks of that library
    private void Add(Remark r)
    {
        if (_ofLibraries != null && r.At.Kind != AnchorKind.None && _c.Files[r.At.File].IsLibrary)
        {
            Remarks? of;
            if (!_ofLibraries.TryGetValue(r.At.File, out of))
            {
                of = new Remarks();
                _ofLibraries[r.At.File] = of;
            }
            of.Add(r);
        }
        else _diags.Add(r);
    }

    /// <summary>
    /// 試しの bind: 以後の報告は scratch に行く。End で、binding が残るなら診断を全部残し、残らないなら全部捨てる (host の使用と library は残す)。
    /// 返すのは試しの前の報告の先。
    /// </summary>
    public Reported Trial()
    {
        var outer = new Reported(_diags, _hostUses, _libraries, null);
        _diags = new Remarks();
        _hostUses = new List<HostUse>();
        _libraries = new HashSet<int>();
        return outer;
    }

    /// <summary>試しの bind を終える: keep なら scratch の診断を全部 outer に足し、host の使用と library はいつも足して、outer に戻す。</summary>
    public void End(Reported outer, bool keep)
    {
        if (keep)
        {
            foreach (var d in _diags.Items) outer.Diags.Add(d);
        }
        foreach (var u in _hostUses) outer.HostUses.Add(u);
        foreach (var f in _libraries) outer.Libraries.Add(f);
        _diags = outer.Diags;
        _hostUses = outer.HostUses;
        _libraries = outer.Libraries;
    }

    // Positions from here on are relative to the site (a declaration or the top-level statements) whose tokens are first to last: those outside it are signature tokens
    public void Site(Anchor site, int first, int last)
    {
        _site = site;
        _first = first;
        _last = last;
    }

    // The anchor of token of file, how many tokens after the anchor's it is (tokens) and how many bytes into it pos is (offset): the site's when the token is in it,
    // else the token itself as a signature token
    public Anchor Where(SyntaxFile file, int token, int pos, out int tokens, out int offset)
    {
        offset = pos - file.Tokens.Start[token];
        if (_site.Kind != AnchorKind.None && token >= _first && token <= _last && _c.Syntax[_site.File] == file)
        {
            tokens = token - _first;
            return _site;
        }
        tokens = 0;
        if (_signaturesOf != file)
        {
            _signatures = new SignatureTokens(file);
            _signaturesOf = file;
        }
        int ordinal = _signatures!.Ordinal(token);
        // A body token outside the site is no position a layer that the session keeps reports at
        if (ordinal < 0)
        {
            offset = 0;
            return new Anchor(AnchorKind.None, -1, -1, 0);
        }
        return new Anchor(AnchorKind.Signature, _c.IndexOf(file), ordinal, 0);
    }

    // The anchor of where the node at, written in file, is reported, with the tokens after it and the bytes into the token so reached
    public Anchor Where(SyntaxFile file, Syntax at, out int tokens, out int offset)
    {
        int t;
        int o;
        var where = Where(file, SyntaxNodes.At(at), file.Pos(at), out t, out o);
        tokens = t;
        offset = o;
        return where;
    }

    // An error at the syntax at, which is written in file
    public void Error(string code, string message, SyntaxFile file, Syntax at)
    {
        int tokens;
        int offset;
        var where = Where(file, at, out tokens, out offset);
        Add(new Remark(code, message, true, null, where, tokens, offset));
    }

    public void Refuse(Refusal r, SyntaxFile file, Syntax at)
    {
        if (Applies(r)) Add(RemarkOf(r, file, at));
    }

    // Whether the row r refuses what is bound
    private bool Applies(Refusal r) => ApiRows || r.Code != "TCS1002";

    /// <summary>r の行が file に書いた at で断る remark (報告はしない)。</summary>
    public Remark RemarkOf(Refusal r, SyntaxFile file, Syntax at)
    {
        int tokens;
        int offset;
        var where = Where(file, at, out tokens, out offset);
        return new Remark(r.Code, r.Message, true, r, where, tokens, offset);
    }

    /// <summary>file の token の先頭で r の行が断る。</summary>
    public void RefuseAt(Refusal r, SyntaxFile file, int token)
    {
        int tokens;
        int offset;
        if (!Applies(r)) return;
        var where = Where(file, token, file.Tokens.Start[token], out tokens, out offset);
        Add(new Remark(r.Code, r.Message, true, r, where, tokens, offset));
    }

    // An error at the declaration at, kept as that declaration position: while the signatures are the same, it is the same declaration in every parse
    public void Error(string code, string message, DeclRef at) => Add(new Remark(code, message, true, null, at.Where(), 0, 0));

    // An error at the token of the anchor at
    public void Error(string code, string message, Anchor at) => Add(new Remark(code, message, true, null, at, 0, 0));

    public void Refuse(Refusal r, DeclRef at)
    {
        if (Applies(r)) Add(new Remark(r.Code, r.Message, true, r, at.Where(), 0, 0));
    }

    /// <summary>file に書いた at が、host の宣言の member sym か型 type を名指す。depth は at が周りの式の何段内側か。</summary>
    public void UseOfHost(SyntaxFile file, Syntax at, int depth, Symbol? sym, TypeSym? type)
    {
        int tokens;
        int offset;
        var where = Where(file, at, out tokens, out offset);
        _hostUses.Add(new HostUse(where, tokens, offset, depth, sym, type));
    }

    // A name written in the file from resolves to the type decl: a library's type named in a source of the program, or in a --ref declaration whose values
    // the program receives (a tuple a host method returns), makes the program use that library. A name a library writes uses nothing
    public void UseLibrary(SyntaxFile from, TypeDeclSym? decl)
    {
        if (decl == null || from.Source.IsLibrary) return;
        if (_c.File(decl.Decl).IsLibrary) _libraries.Add(decl.Decl.File);
    }

    // A tuple of count elements written in the file from is a value of the library's System.ValueTuple
    public void UseTuple(SyntaxFile from, int count) => UseLibrary(from, _c.Interner.TupleDecl(count));
}

// What a layer reported (Reports), as a value that holds no parse: the remarks, the uses of the host and the libraries, every position an anchor and an offset
public sealed class Reported
{
    public readonly Remarks Diags;
    public readonly List<HostUse> HostUses;
    public readonly HashSet<int> Libraries;
    // What Declare and the constants pass reported about each library, by its file (null for what a bind reported)
    public readonly Dictionary<int, Remarks>? OfLibraries;

    public Reported(Remarks diags, List<HostUse> hostUses, HashSet<int> libraries, Dictionary<int, Remarks>? ofLibraries)
    {
        Diags = diags;
        HostUses = hostUses;
        Libraries = libraries;
        OfLibraries = ofLibraries;
    }
}

// A type or a member of the host (a --ref declaration) that the program names: where it is written (Token tokens after the token of At, Offset bytes into it),
// how deep the name is nested in what is written around it (of two names at one position the outer one comes first), and the member (Sym) or the type (Type)
public sealed class HostUse
{
    public readonly Anchor At;
    public readonly int Token;
    public readonly int Offset;
    public readonly int Depth;
    public readonly Symbol? Sym;
    public readonly TypeSym? Type;

    public HostUse(Anchor at, int token, int offset, int depth, Symbol? sym, TypeSym? type)
    {
        At = at;
        Token = token;
        Offset = offset;
        Depth = depth;
        Sym = sym;
        Type = type;
    }
}
