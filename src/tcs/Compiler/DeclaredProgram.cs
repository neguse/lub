using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Declarations of the whole program
public sealed class Compilation : DeclPlaces
{
    // The files of the compile, in their order (the order of the diagnostics), and the syntax of each (same order)
    public List<SourceFile> Files = new List<SourceFile>();
    public List<SyntaxFile> Syntax = new List<SyntaxFile>();
    public Diagnostics Diags = new Diagnostics();
    public List<TypeDeclSym> Types = new List<TypeDeclSym>();
    // Every type of the compile is made once, here
    public readonly TypeTable Interner;
    // The identities of the entities (the session's)
    public readonly Identity Ids;
    // The types the program declares, by full name and type parameter count (TypeKey: `Box` and `Box<T>` are two types)
    public Dictionary<string, TypeDeclSym> TypesByFullName = new Dictionary<string, TypeDeclSym>();

    /// <summary>TypesByFullName の key: 名前と、generic なら type parameter の数 (`N.Box`1`)。</summary>
    public static string TypeKey(string full, int arity) => arity == 0 ? full : full + "`" + arity;

    // The key the type full declared in file has in TypesByFullName. The library's System.ValueTuple of each arity is the tuple of that many elements,
    // which tuple syntax names and a name does not (TypeTable.TupleKey)
    public static string DeclKey(SourceFile file, string full, int arity) => file.IsLibrary && full == "System.ValueTuple" ? TypeTable.TupleKey(arity) : TypeKey(full, arity);

    public HashSet<string> Namespaces = new HashSet<string>();
    // Type resolution context per type declaration
    // Extension methods of static classes (by name)
    public Dictionary<string, List<Symbol>> Extensions = new Dictionary<string, List<Symbol>>();
    // What the program names of the host (the types and members of --ref declarations): what Declare found, then what the bind of each body found, in the order of the bodies
    public List<HostUse> HostUses = new List<HostUse>();
    // The libraries the program uses: those a source of the program imports with a using, and those a name written in a source or a --ref declaration resolves into.
    // Every library is declared, so that the symbol table does not depend on bodies; only these have their bodies bound and their declarations output.
    // This is what the program's text and binding found, not a part of the symbol table
    public readonly HashSet<SourceFile> UsedLibraries = new HashSet<SourceFile>();
    // Where Declare reports: the diagnostics, the uses of the host and the libraries of the compile. The bind of a body reports into its own (Reports.Of)
    public readonly Reports Reports;

    public Compilation(Identity ids)
    {
        Interner = new TypeTable(TypesByFullName);
        Ids = ids;
        Reports = new Reports(this, Diags, HostUses, UsedLibraries);
    }

    // An error at the syntax at, which is written in file
    public void Error(string code, string message, SyntaxFile file, Syntax at)
    {
        Diags.Error(code, message, file.Source, file.Pos(at));
    }

    public void Refuse(Refusal r, SyntaxFile file, Syntax at)
    {
        Diags.Refuse(r, file.Source, file.Pos(at));
    }

    // An error at the declaration at
    public void Error(string code, string message, DeclRef at)
    {
        Diags.Error(code, message, File(at), Pos(at));
    }

    public void Refuse(Refusal r, DeclRef at)
    {
        Diags.Refuse(r, File(at), Pos(at));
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
// Declare reports into those of the compile (Compilation.Reports). The bind of a body reports into its own (Of), which are a part of what the bind gives, and the session adds them to the compile's
public sealed class Reports
{
    private readonly Compilation _c;
    public readonly Diagnostics Diags;
    public readonly List<HostUse> HostUses;
    public readonly HashSet<SourceFile> Libraries;

    public Reports(Compilation c, Diagnostics diags, List<HostUse> hostUses, HashSet<SourceFile> libraries)
    {
        _c = c;
        Diags = diags;
        HostUses = hostUses;
        Libraries = libraries;
    }

    /// <summary>空の報告の先 (body の bind が自分の結果に持つもの)。</summary>
    public static Reports Of(Compilation c) => new Reports(c, new Diagnostics(), new List<HostUse>(), new HashSet<SourceFile>());

    // An error at the syntax at, which is written in file
    public void Error(string code, string message, SyntaxFile file, Syntax at) => Diags.Error(code, message, file.Source, file.Pos(at));

    public void Refuse(Refusal r, SyntaxFile file, Syntax at) => Diags.Refuse(r, file.Source, file.Pos(at));

    // An error at the declaration at
    public void Error(string code, string message, DeclRef at) => Diags.Error(code, message, _c.File(at), _c.Pos(at));

    // A name written in the file from resolves to the type decl: a library's type named in a source of the program, or in a --ref declaration whose values
    // the program receives (a tuple a host method returns), makes the program use that library. A name a library writes uses nothing
    public void UseLibrary(SyntaxFile from, TypeDeclSym? decl)
    {
        if (decl == null || from.Source.IsLibrary) return;
        var file = _c.File(decl.Decl);
        if (file.IsLibrary) Libraries.Add(file);
    }

    // A tuple of count elements written in the file from is a value of the library's System.ValueTuple
    public void UseTuple(SyntaxFile from, int count) => UseLibrary(from, _c.Interner.TupleDecl(count));
}

// A type or a member of the host (a --ref declaration) that the program names: where it is written, how deep the name is nested in what is written around it
// (of two names at one position the outer one comes first), and the member (Sym) or the type (Type)
public sealed class HostUse
{
    public SourceFile File;
    public int Pos;
    public int Depth;
    public Symbol? Sym;
    public TypeSym? Type;

    public HostUse(SourceFile file, int pos, int depth, Symbol? sym, TypeSym? type)
    {
        File = file;
        Pos = pos;
        Depth = depth;
        Sym = sym;
        Type = type;
    }
}
