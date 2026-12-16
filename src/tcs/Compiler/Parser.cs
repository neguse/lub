using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Recursive-descent parser. Errors are pushed as diagnostics and parsing continues (no exceptions).
// A node is made once its children are read, from the index of its first token (first) to the token before the current one (Last).
// Every form the parser can read is a node, and it reports only malformed text: what the subset leaves out is refused by the table of the layer that reads the node
// (the declaration table, the binder's tables, the resolution of written types)
public sealed class Parser
{
    private readonly SourceFile _file;
    // Where the parser reports: the diagnostics of the parse, or while it reads ahead to see whether a form reads (Elements) a scratch of its own
    private Diagnostics _diags;
    private readonly TokenList _t;
    private int _i;
    // The last token the parser reads: the End of the file, or the End of the interpolation hole being read
    private int _stop;
    // How many errors the parser reported: its own state of recovery (no second error where one was just reported), and whether a read ahead read
    private int _errors;

    public Parser(SourceFile file, Diagnostics diags, TokenList tokens)
    {
        _file = file;
        _diags = diags;
        _t = tokens;
        _stop = tokens.Count - 1;
    }

    // The tokens and the tree of a file. It reads the text of the source and nothing else
    public static SyntaxFile Parse(SourceFile source)
    {
        var diags = new Diagnostics();
        var p = new Parser(source, diags, Lexer.Tokens(source, diags));
        var root = p.CompilationUnit();
        return new SyntaxFile(source, p._t, root, diags.Items);
    }

    // ---- Token helpers ----

    private TokenKind CurKind => _t.Kind[_i];

    private string CurText => _t.Text[_i];

    private int CurPos => _t.Start[_i];

    // The index of the token n ahead (the last token when that is past it)
    private int PeekTok(int n)
    {
        int j = _i;
        for (int k = 0; k < n && j < _stop; k++) j = After(j);
        return j;
    }

    // The index after the token at j. An interpolated string is one step, from its InterpStart past its InterpEnd:
    // only the parser of the string itself reads the tokens inside it
    private int After(int j)
    {
        if (_t.Kind[j] != TokenKind.InterpStart) return j + 1;
        int depth = 0;
        while (true)
        {
            if (_t.Kind[j] == TokenKind.InterpStart) depth++;
            else if (_t.Kind[j] == TokenKind.InterpEnd)
            {
                depth--;
                if (depth == 0) return j + 1;
            }
            j++;
        }
    }

    // An identifier or a reserved word
    private bool IsWord(int i) => _t.Kind[i] == TokenKind.Ident || _t.Kind[i] == TokenKind.Keyword;

    private bool IsP(string s) => CurKind == TokenKind.Punct && CurText == s;

    private bool IsPredefTypeKeywordAt(int n)
    {
        int t = PeekTok(n);
        return _t.Kind[t] == TokenKind.Keyword && IsPredefTypeName(_t.Text[t]);
    }

    private bool IsPAt(int n, string s)
    {
        int t = PeekTok(n);
        return _t.Kind[t] == TokenKind.Punct && _t.Text[t] == s;
    }

    private bool IsKw(string s) => CurKind == TokenKind.Keyword && CurText == s;

    private bool IsKwAt(int n, string s)
    {
        int t = PeekTok(n);
        return _t.Kind[t] == TokenKind.Keyword && _t.Text[t] == s;
    }

    // A plain identifier, including contextual keywords (var, get, set, record, etc.)
    private bool IsIdent() => CurKind == TokenKind.Ident;

    private bool IsIdentAt(int n)
    {
        return _t.Kind[PeekTok(n)] == TokenKind.Ident;
    }

    private bool IsContextual(string s) => CurKind == TokenKind.Ident && CurText == s;

    // The index of the current token, moving past it (never past the last token)
    private int Advance()
    {
        int t = _i;
        if (_i < _stop) _i = After(_i);
        return t;
    }

    private bool Accept(string s)
    {
        if (IsP(s))
        {
            Advance();
            return true;
        }
        return false;
    }

    private bool AcceptKw(string s)
    {
        if (IsKw(s))
        {
            Advance();
            return true;
        }
        return false;
    }

    private void Expect(string s)
    {
        if (IsP(s))
        {
            Advance();
            return;
        }
        Error("CS1003", "Syntax error, '" + s + "' expected");
    }

    private void ExpectKw(string s)
    {
        if (!AcceptKw(s)) Error("CS1003", "Syntax error, '" + s + "' expected");
    }

    private string ExpectIdent()
    {
        if (CurKind == TokenKind.Ident) return _t.Text[Advance()];
        Error("CS1001", "Identifier expected");
        return "";
    }

    private void Error(string code, string message)
    {
        // Do not repeat errors at the same position: the parser is recovering there from the one it reported
        if (_errors > 0 && _lastErrorPos == CurPos) return;
        _lastErrorPos = CurPos;
        Report(code, message, CurPos);
    }

    // An error at the byte offset pos
    private void Report(string code, string message, int pos)
    {
        _diags.Error(code, message, _file, pos);
        _errors++;
    }

    private int _lastErrorPos = -1;

    // The last token of the node being made: the token before the current one
    private int Last => _i - 1;

    // ---- compilation unit ----

    private CompilationUnitSyntax CompilationUnit()
    {
        int first = _i;
        var usings = Usings();
        List<MemberSyntax>? members = null;
        List<StmtSyntax>? statements = null;
        // Top-level statements precede the namespace and type declarations of their file.
        // Like C#, only the first statement after a declaration is reported (CS8803)
        bool afterDeclaration = false;
        bool misplacedReported = false;
        while (CurKind != TokenKind.End)
        {
            int before = _i;
            if (IsTopLevelStatementStart())
            {
                int pos = CurPos;
                statements = Add(statements, Statement());
                // A token that starts no statement is only a syntax error, not a misplaced statement
                if (_i == before) Advance();
                else if (afterDeclaration && !misplacedReported)
                {
                    Report("CS8803", "Top-level statements must precede namespace and type declarations.", pos);
                    misplacedReported = true;
                }
                continue;
            }
            var m = NamespaceMember();
            if (m != null)
            {
                members = Add(members, m);
                afterDeclaration = true;
            }
            if (_i == before)
            {
                Error("CS1022", "Type or namespace definition, or end-of-file expected");
                Advance();
            }
        }
        return new CompilationUnitSyntax(first, Last, usings, members, statements);
    }

    // The list with x added: a node's list that can be empty is null until something is added to it
    private static List<T> Add<T>(List<T>? list, T x)
    {
        if (list == null) list = new List<T>();
        list.Add(x);
        return list;
    }

    private List<UsingSyntax>? Usings()
    {
        List<UsingSyntax>? usings = null;
        while (IsKw("using") || IsContextual("global") && IsKwAt(1, "using"))
        {
            int first = _i;
            bool isGlobal = false;
            if (IsContextual("global"))
            {
                Advance();
                isGlobal = true;
            }
            Advance();
            // using static T;: static members and nested types of T can be looked up by name
            bool isStatic = AcceptKw("static");
            string alias = "";
            if (IsIdent() && IsPAt(1, "="))
            {
                // using X = A.B;
                alias = _t.Text[Advance()];
                Advance();
            }
            string name = QualifiedName();
            List<TypeSyntax>? args = null;
            if (alias != "" && Accept("<"))
            {
                while (true)
                {
                    args = Add(args, Type());
                    if (!Accept(",")) break;
                }
                Expect(">");
            }
            Expect(";");
            // global using applies to all files (--ref provides .NET's implicit usings)
            usings = Add(usings, new UsingSyntax(first, Last, alias, name, isStatic, isGlobal, args));
        }
        return usings;
    }

    private string QualifiedName()
    {
        var parts = new List<string>();
        parts.Add(ExpectIdent());
        while (IsP(".") && IsIdentAt(1))
        {
            Advance();
            parts.Add(ExpectIdent());
        }
        return string.Join(".", parts);
    }

    private MemberSyntax? NamespaceMember()
    {
        if (IsKw("namespace"))
        {
            int first = _i;
            Advance();
            string name = QualifiedName();
            List<MemberSyntax>? members = null;
            if (Accept(";"))
            {
                var fileUsings = Usings();
                while (CurKind != TokenKind.End)
                {
                    int before = _i;
                    var m = NamespaceMember();
                    if (m != null) members = Add(members, m);
                    if (_i == before)
                    {
                        Error("CS1022", "Type or namespace definition, or end-of-file expected");
                        Advance();
                    }
                }
                return new NamespaceSyntax(first, Last, name, true, fileUsings, members);
            }
            Expect("{");
            var usings = Usings();
            while (!IsP("}") && CurKind != TokenKind.End)
            {
                int before = _i;
                var m = NamespaceMember();
                if (m != null) members = Add(members, m);
                if (_i == before)
                {
                    Error("CS1022", "Type or namespace definition, or end-of-file expected");
                    Advance();
                }
            }
            Expect("}");
            // The optional ';' after the body belongs to the declaration, so it is not a top-level statement
            Accept(";");
            return new NamespaceSyntax(first, Last, name, false, usings, members);
        }
        int lead = _i;
        var attrs = Attributes();
        int head = _i;
        int mods = Modifiers();
        if (IsTypeDeclStart()) return TypeDecl(lead, head, mods, attrs);
        // A namespace holds no statement (top-level statements are written before the namespaces of their file): C# rejects it. It is read, and declares nothing
        if (CurKind != TokenKind.End)
        {
            Report("CS0116", "A namespace cannot directly contain members such as fields, methods or statements", CurPos);
            Statement();
        }
        return null;
    }

    // Whether it is a top-level statement (not a namespace or type declaration)
    private bool IsTopLevelStatementStart()
    {
        if (IsKw("namespace") || IsP("[")) return false;
        int save = _i;
        Modifiers();
        bool typeDecl = IsTypeDeclStart();
        _i = save;
        return !typeDecl;
    }

    private bool IsTypeDeclStart()
    {
        if (IsKw("class") || IsKw("struct") || IsKw("interface") || IsKw("enum")) return true;
        if (IsContextual("record")) return true;
        if (IsKw("delegate")) return true;
        return false;
    }

    private List<AttributeSyntax>? Attributes()
    {
        List<AttributeSyntax>? result = null;
        while (IsP("["))
        {
            Advance();
            // Attribute target (`[return: X]`, `[field: X]`; return is a reserved word)
            if (IsWord(_i) && IsPAt(1, ":"))
            {
                Advance();
                Advance();
            }
            while (true)
            {
                int first = _i;
                // global:: does not affect name matching
                if (IsContextual("global") && IsPAt(1, "::"))
                {
                    Advance();
                    Advance();
                }
                string name = QualifiedName();
                List<ExprSyntax>? args = null;
                if (Accept("("))
                {
                    while (!IsP(")") && CurKind != TokenKind.End)
                    {
                        if (IsIdent() && (IsPAt(1, "=") || IsPAt(1, ":")))
                        {
                            Advance();
                            Advance();
                        }
                        args = Add(args, Expression());
                        if (!Accept(",")) break;
                    }
                    Expect(")");
                }
                result = Add(result, new AttributeSyntax(first, Last, name, args));
                if (!Accept(",")) break;
                // One comma may follow the last attribute
                if (IsP("]")) break;
            }
            Expect("]");
        }
        return result;
    }

    private int Modifiers()
    {
        int mods = 0;
        while (true)
        {
            int m = 0;
            if (IsWord(_i))
            {
                string t = CurText;
                if (CurKind == TokenKind.Keyword)
                {
                    switch (t)
                    {
                        case "public": m = Mods.Public; break;
                        case "private": m = Mods.Private; break;
                        case "protected": m = Mods.Protected; break;
                        case "internal": m = Mods.Internal; break;
                        case "static": m = Mods.Static; break;
                        case "readonly": m = Mods.Readonly; break;
                        case "const": m = Mods.Const; break;
                        case "sealed": m = Mods.Sealed; break;
                        case "abstract": m = Mods.Abstract; break;
                        case "override": m = Mods.Override; break;
                        case "virtual": m = Mods.Virtual; break;
                        case "new": m = IsPAt(1, "(") ? 0 : Mods.New; break;
                        case "extern": m = Mods.Extern; break;
                        case "unsafe": m = Mods.Unsafe; break;
                        case "volatile": m = Mods.Volatile; break;
                        case "implicit": m = Mods.Implicit; break;
                        case "explicit": m = Mods.Explicit; break;
                        case "event": m = Mods.Event; break;
                        case "ref":
                            // Declaration of a ref struct (a struct whose lifetime is checked)
                            if (IsKwAt(1, "struct") || _t.Text[PeekTok(1)] == "partial" && IsKwAt(2, "struct")) m = Mods.Ref;
                            break;
                    }
                }
                else if (t == "partial" && (IsKwAt(1, "class") || IsKwAt(1, "struct") || IsKwAt(1, "interface") || IsIdentAt(1) && _t.Text[PeekTok(1)] == "record" || IsKwAt(1, "void")
                    // partial method (`partial bool M();`, `partial Task<int> M();`)
                    || IsPredefTypeKeywordAt(1) || IsIdentAt(1) && _t.Text[PeekTok(1)] != "record" && (IsIdentAt(2) || IsPAt(2, "<"))))
                {
                    m = Mods.Partial;
                }
                else if (t == "async" && !IsPAt(1, "=") && !IsPAt(1, ";") && !IsPAt(1, "("))
                {
                    m = Mods.Async;
                }
                else if (t == "required" && IsIdentAt(1))
                {
                    m = Mods.Required;
                }
                else if (t == "file" && (IsKwAt(1, "class") || IsKwAt(1, "struct")))
                {
                    m = Mods.Private;
                }
            }
            if (m == 0) break;
            // `file` shares the Private bit, so only the same modifier written twice is a duplicate
            if ((mods & m) != 0 && CurText != "file") Error("CS1004", "Duplicate '" + CurText + "' modifier");
            mods |= m;
            Advance();
        }
        return mods;
    }

    // lead is the first token of the attributes, head the first token after them
    private TypeDeclSyntax TypeDecl(int lead, int head, int mods, List<AttributeSyntax>? attrs)
    {
        int kind = DeclKinds.Class;
        string name = "";
        List<TypeParamSyntax>? typeParams = null;
        if (IsKw("delegate"))
        {
            // The return type, the name, the type parameters and the parameters
            Advance();
            mods |= Mods.Delegate;
            var ret = Type();
            name = ExpectIdent();
            if (Accept("<"))
            {
                while (true)
                {
                    AcceptKw("in");
                    AcceptKw("out");
                    int tp = _i;
                    string tpName = ExpectIdent();
                    typeParams = Add(typeParams, new TypeParamSyntax(tp, Last, tpName, 0));
                    if (!Accept(",")) break;
                }
                Expect(">");
            }
            var plist = ParamList();
            var delegateConstraints = Constraints(typeParams);
            Expect(";");
            return new TypeDeclSyntax(lead, Last, head, mods, attrs, kind, name, typeParams, null, null, delegateConstraints, null, ret, plist);
        }
        if (IsContextual("record"))
        {
            Advance();
            if (AcceptKw("struct")) kind = DeclKinds.RecordStruct;
            else
            {
                AcceptKw("class");
                kind = DeclKinds.RecordClass;
            }
        }
        else if (AcceptKw("class")) kind = DeclKinds.Class;
        else if (AcceptKw("struct")) kind = DeclKinds.Struct;
        else if (AcceptKw("interface")) kind = DeclKinds.Interface;
        else if (AcceptKw("enum")) kind = DeclKinds.Enum;
        name = ExpectIdent();
        if (IsP("<"))
        {
            Advance();
            while (true)
            {
                // Variance (in / out) can be written only on interface type arguments. It is kept on the type parameter (Mods.In / Mods.Out):
                // the runtime has no variance, so a type test to a variant interface is left out (SubsetChecks)
                int vpos = CurPos;
                int variance = 0;
                if (AcceptKw("in")) variance = Mods.In;
                else if (AcceptKw("out")) variance = Mods.Out;
                if (variance != 0 && kind != DeclKinds.Interface) Report("CS1960", "Invalid variance modifier. Only interface and delegate type parameters can be specified as variant", vpos);
                int tp = _i;
                string tpName = ExpectIdent();
                typeParams = Add(typeParams, new TypeParamSyntax(tp, Last, tpName, variance));
                if (!Accept(",")) break;
            }
            Expect(">");
        }
        ParamListSyntax? positional = null;
        if (IsP("(")) positional = ParamList();
        List<TypeSyntax>? bases = null;
        if (Accept(":"))
        {
            while (true)
            {
                var bt = Type();
                // Arguments to a record's base are included in the inheritance (ClassInheritance) diagnostic
                if (IsP("(")) SkipBalanced("(", ")");
                bases = Add(bases, bt);
                if (!Accept(",")) break;
            }
        }
        var constraints = Constraints(typeParams);
        List<MemberSyntax>? members = null;
        if (kind == DeclKinds.Enum)
        {
            Expect("{");
            while (!IsP("}") && CurKind != TokenKind.End)
            {
                Attributes();
                int em = _i;
                string emName = ExpectIdent();
                ExprSyntax? value = null;
                if (Accept("=")) value = Expression();
                members = Add(members, new EnumMemberSyntax(em, Last, emName, value));
                if (!Accept(",")) break;
            }
            Expect("}");
            Accept(";");
            return new TypeDeclSyntax(lead, Last, head, mods, attrs, kind, name, typeParams, positional, bases, constraints, members, null, null);
        }
        if (Accept(";")) return new TypeDeclSyntax(lead, Last, head, mods, attrs, kind, name, typeParams, positional, bases, constraints, members, null, null);
        Expect("{");
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int before = _i;
            var m = Member(name);
            if (m != null) members = Add(members, m);
            if (_i == before)
            {
                Error("CS1519", "Invalid token '" + CurText + "' in class, record, struct, or interface member declaration");
                Advance();
            }
        }
        Expect("}");
        Accept(";");
        return new TypeDeclSyntax(lead, Last, head, mods, attrs, kind, name, typeParams, positional, bases, constraints, members, null, null);
    }

    // where T : A, B, class, struct, new(): each clause whose name is a type parameter (the clauses of another name are reported and dropped)
    private List<ConstraintSyntax>? Constraints(List<TypeParamSyntax>? typeParams)
    {
        List<ConstraintSyntax>? result = null;
        while (IsContextual("where"))
        {
            int first = _i;
            Advance();
            string name = ExpectIdent();
            Expect(":");
            bool found = false;
            if (typeParams != null)
            {
                foreach (var tp in typeParams)
                {
                    if (tp.Name == name) found = true;
                }
            }
            if (!found) Error("CS0699", "'" + name + "' does not define type parameter");
            int flags = 0;
            List<TypeSyntax>? types = null;
            while (true)
            {
                if (IsKw("class"))
                {
                    Advance();
                    Accept("?");
                    flags |= 1;
                }
                else if (IsKw("struct"))
                {
                    Advance();
                    flags |= 2;
                }
                else if (IsKw("new") && IsPAt(1, "("))
                {
                    Advance();
                    Advance();
                    Expect(")");
                    flags |= 4;
                }
                else if (IsContextual("notnull") || IsContextual("unmanaged") || IsKw("default"))
                {
                    Advance();
                }
                else types = Add(types, Type());
                if (!Accept(",")) break;
            }
            if (found) result = Add(result, new ConstraintSyntax(first, Last, name, flags, types));
        }
        return result;
    }

    private void SkipBalanced(string open, string close)
    {
        int depth = 0;
        while (CurKind != TokenKind.End)
        {
            if (IsP(open)) depth++;
            else if (IsP(close))
            {
                depth--;
                if (depth == 0)
                {
                    Advance();
                    return;
                }
            }
            Advance();
        }
    }

    // An event, from its type: `event D A = x, B;` declares each name with its initial value, `event D E { add { } remove { } }` and `event D I.E { ... }`
    // declare one, with its accessors. Null when its name is missing: the member is incomplete (Declared)
    private EventSyntax? Event(int lead, int head, int mods)
    {
        var type = Type();
        var iface = ExplicitInterface();
        var vars = new List<VarDeclaratorSyntax>();
        int nameTok = _i;
        string name = ExpectIdent();
        AccessorSyntax? add = null;
        AccessorSyntax? remove = null;
        if (IsP("{"))
        {
            vars.Add(new VarDeclaratorSyntax(nameTok, Last, name, null));
            Advance();
            while (!IsP("}") && CurKind != TokenKind.End)
            {
                Attributes();
                int amods = Modifiers();
                int accFirst = _i;
                string keyword = CurText;
                if (!IsContextual("add") && !IsContextual("remove"))
                {
                    Error("CS1055", "An add or remove accessor expected");
                    Advance();
                    continue;
                }
                Advance();
                var accBody = AccessorBody();
                var acc = new AccessorSyntax(accFirst, Last, amods, keyword, accBody);
                if (keyword == "add") add = acc;
                else remove = acc;
            }
            Expect("}");
        }
        else
        {
            ExprSyntax? init = null;
            if (Accept("=")) init = VariableInitializer();
            vars.Add(new VarDeclaratorSyntax(nameTok, Last, name, init));
            while (Accept(","))
            {
                int v = _i;
                string vName = ExpectIdent();
                ExprSyntax? vInit = null;
                if (Accept("=")) vInit = VariableInitializer();
                vars.Add(new VarDeclaratorSyntax(v, Last, vName, vInit));
            }
            Expect(";");
        }
        return name != "" ? new EventSyntax(lead, Last, head, mods, type, iface, vars, add, remove) : null;
    }

    // The interface an explicit implementation names before the name of the member (`I.M`, `I<U>.F`, `A.I.M`, `I.this[...]`): the names before the last `.`.
    // Null when the member names none
    private TypeNameSyntax? ExplicitInterface()
    {
        if (!IsIdent() || !IsInterfaceName()) return null;
        int first = _i;
        TypeNameSyntax? iface = null;
        while (true)
        {
            iface = SimpleTypeName(false, first, iface, false);
            Advance();
            if (IsKw("this") || !IsIdent() || !IsInterfaceName()) return iface;
        }
    }

    // Whether the current name, with its type arguments, is followed by `.` and a name or `this`: it is a name of the interface an explicit implementation names
    private bool IsInterfaceName()
    {
        int save = _i;
        Advance();
        if (IsP("<")) SkipBalanced("<", ">");
        bool r = IsP(".") && (IsIdentAt(1) || IsKwAt(1, "this"));
        _i = save;
        return r;
    }

    // An indexer, from its `this` (iface: the interface an explicit implementation names): its parameters in brackets, and its accessors or its expression body,
    // which is a get accessor whose body is the expression
    private IndexerSyntax Indexer(int lead, int head, int mods, TypeSyntax type, TypeNameSyntax? iface)
    {
        int thisTok = Advance();
        var ps = Params("[", "]");
        AccessorSyntax? getter = null;
        AccessorSyntax? setter = null;
        if (Accept("=>"))
        {
            int getFirst = _i;
            var value = Expression();
            getter = new AccessorSyntax(getFirst, Last, 0, "get", new BodySyntax(value.First, value.Last, null, value));
            Expect(";");
        }
        else PropertyAccessors(out getter, out setter);
        return new IndexerSyntax(lead, Last, head, mods, thisTok, type, iface, ps, getter, setter);
    }

    // The accessors of a property or an indexer in braces: get, and set or init
    private void PropertyAccessors(out AccessorSyntax? getter, out AccessorSyntax? setter)
    {
        getter = null;
        setter = null;
        Expect("{");
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            Attributes();
            int amods = Modifiers();
            int accFirst = _i;
            string keyword = CurText;
            bool isGet = IsContextual("get");
            if (!isGet && !IsContextual("set") && !IsContextual("init"))
            {
                Error("CS1014", "A get or set accessor expected");
                Advance();
                continue;
            }
            Advance();
            var accBody = AccessorBody();
            var acc = new AccessorSyntax(accFirst, Last, amods, keyword, accBody);
            if (isGet) getter = acc;
            else setter = acc;
        }
        Expect("}");
    }

    // The body of an accessor after its keyword: a block, an expression body, or none (`;`)
    private BodySyntax? AccessorBody()
    {
        if (IsP("{"))
        {
            var block = Block();
            return new BodySyntax(block.First, block.Last, block, null);
        }
        if (Accept("=>"))
        {
            var arrow = Expression();
            Expect(";");
            return new BodySyntax(arrow.First, arrow.Last, null, arrow);
        }
        Expect(";");
        return null;
    }

    // A member of the type ownerName, or null for a member that is incomplete (Declared)
    private MemberSyntax? Member(string ownerName)
    {
        int lead = _i;
        var attrs = Attributes();
        int head = _i;
        int mods = Modifiers();
        if (IsTypeDeclStart() && !(IsKw("delegate") && IsPAt(1, "(")))
        {
            return TypeDecl(lead, head, mods, attrs);
        }
        // constructor
        if (IsIdent() && CurText == ownerName && IsPAt(1, "("))
        {
            string name = _t.Text[Advance()];
            var ps = Params();
            CtorInitSyntax? init = null;
            if (IsP(":"))
            {
                // The position of the initializer is the `:` (same as Roslyn's ConstructorInitializer)
                int colon = _i;
                Advance();
                string keyword = "";
                if (AcceptKw("this")) keyword = "this";
                else if (AcceptKw("base")) keyword = "base";
                else Error("CS1018", "Keyword 'this' or 'base' expected");
                var args = Arguments();
                init = new CtorInitSyntax(colon, Last, keyword, args);
            }
            var body = MethodBody();
            return new CtorSyntax(lead, Last, head, mods, name, ps, init, body);
        }
        if (IsP("~"))
        {
            int tilde = Advance();
            string name = ExpectIdent();
            var ps = Params();
            var body = MethodBody();
            return new DestructorSyntax(lead, Last, head, mods, tilde, name, ps, body);
        }
        // A conversion operator (`implicit operator T(S s)`), which the declarations refuse: its operator is the keyword written before `operator`
        if ((mods & (Mods.Implicit | Mods.Explicit)) != 0 && IsKw("operator"))
        {
            Advance();
            var target = Type();
            var cps = Params();
            var cbody = MethodBody();
            return new OperatorSyntax(lead, Last, head, mods, target, (mods & Mods.Implicit) != 0 ? "implicit" : "explicit", cps, cbody);
        }
        if ((mods & Mods.Event) != 0) return Event(lead, head, mods);
        TypeSyntax type;
        if (IsKw("ref"))
        {
            // A ref return (`ref T M()`, `ref readonly T P`)
            int reference = Advance();
            bool isReadonly = AcceptKw("readonly");
            var referenced = Type();
            type = new RefTypeSyntax(reference, Last, isReadonly, referenced);
        }
        else type = Type();
        if (IsKw("operator"))
        {
            Advance();
            int ot = Advance();
            string op = _t.Text[ot];
            if (op == ">" && IsP(">") && !_t.SpaceBefore(_i))
            {
                Advance();
                op = ">>";
            }
            var ps = Params();
            var body = MethodBody();
            return new OperatorSyntax(lead, Last, head, mods, type, op, ps, body);
        }
        if (IsKw("this") && IsPAt(1, "[")) return Indexer(lead, head, mods, type, null);
        // An explicit interface implementation (`I.M`) names the interface before the name of the member
        var iface = ExplicitInterface();
        if (iface != null && IsKw("this")) return Indexer(lead, head, mods, type, iface);
        int nameTok = _i;
        // A member whose name is missing after its type is incomplete, as in C#: what follows is read as the member it would be, and it declares nothing (Declared)
        string memberName = ExpectIdent();
        if (IsP("(") || IsP("<"))
        {
            List<TypeParamSyntax>? typeParams = null;
            if (Accept("<"))
            {
                while (true)
                {
                    int tp = _i;
                    string tpName = ExpectIdent();
                    typeParams = Add(typeParams, new TypeParamSyntax(tp, Last, tpName, 0));
                    if (!Accept(",")) break;
                }
                Expect(">");
            }
            var ps = Params();
            var constraints = Constraints(typeParams);
            var body = MethodBody();
            return Declared(memberName, new MethodSyntax(lead, Last, head, mods, attrs, type, iface, memberName, typeParams, ps, constraints, body));
        }
        if (IsP("{") || IsP("=>"))
        {
            if (IsP("=>"))
            {
                // Expression-bodied property: a get accessor whose body is the expression
                Advance();
                int getFirst = _i;
                var value = Expression();
                var get = new AccessorSyntax(getFirst, Last, 0, "get", new BodySyntax(value.First, value.Last, null, value));
                Expect(";");
                return Declared(memberName, new PropertySyntax(lead, Last, head, mods, type, iface, memberName, get, null, null, true));
            }
            PropertyAccessors(out var getter, out var setter);
            ExprSyntax? init = null;
            if (Accept("="))
            {
                init = VariableInitializer();
                Expect(";");
            }
            return Declared(memberName, new PropertySyntax(lead, Last, head, mods, type, iface, memberName, getter, setter, init, false));
        }
        // field
        var vars = new List<VarDeclaratorSyntax>();
        ExprSyntax? firstInit = null;
        if (Accept("=")) firstInit = VariableInitializer();
        vars.Add(new VarDeclaratorSyntax(nameTok, Last, memberName, firstInit));
        while (Accept(","))
        {
            int v = _i;
            string vName = ExpectIdent();
            ExprSyntax? vInit = null;
            if (Accept("=")) vInit = VariableInitializer();
            vars.Add(new VarDeclaratorSyntax(v, Last, vName, vInit));
        }
        Expect(";");
        return Declared(memberName, new FieldSyntax(lead, Last, head, mods, attrs, type, vars));
    }

    // The member m, or null when its name is missing: the member is incomplete, and nothing declares or binds it
    private static MemberSyntax? Declared(string name, MemberSyntax m) => name != "" ? m : null;

    private ExprSyntax VariableInitializer()
    {
        if (IsP("{"))
        {
            // Array initializer `int[] a = { 1, 2 }`
            int first = _i;
            Advance();
            List<ExprSyntax>? elems = null;
            while (!IsP("}") && CurKind != TokenKind.End)
            {
                elems = Add(elems, VariableInitializer());
                if (!Accept(",")) break;
            }
            Expect("}");
            return new ArrayInitSyntax(first, Last, elems);
        }
        return Expression();
    }

    // Body of a method, a constructor or an operator: a block, an expression body, none (`;`), or a missing one (BodySyntax)
    private BodySyntax? MethodBody()
    {
        if (IsP("{"))
        {
            var block = Block();
            return new BodySyntax(block.First, block.Last, block, null);
        }
        if (Accept("=>"))
        {
            // A deconstruction assignment as an expression body (`=> (X, Y) = (x, y);`) is read the same as a statement body
            if (IsP("(") && IsDeconstructionStart())
            {
                int first = _i;
                var da = DeconstructTargets();
                Expect("=");
                var value = Expression();
                var stmts = new List<StmtSyntax>();
                stmts.Add(new DeconstructSyntax(da.First, Last, false, da.Targets, value));
                Expect(";");
                var block = new BlockSyntax(first, Last, stmts);
                return new BodySyntax(block.First, block.Last, block, null);
            }
            var arrow = Expression();
            Expect(";");
            return new BodySyntax(arrow.First, arrow.Last, null, arrow);
        }
        if (Accept(";")) return null;
        // Neither a body nor the `;` of a member without one: the body is missing, which is the error, and the member is not one declared without a body
        Error("CS1003", "Syntax error, ';' expected");
        return new BodySyntax(_i, Last, null, null);
    }

    // The parameters in parentheses (null when there is none)
    private List<ParamSyntax>? Params() => Params("(", ")");

    // The parameters between open and close (null when there is none)
    private List<ParamSyntax>? Params(string open, string close)
    {
        List<ParamSyntax>? result = null;
        Expect(open);
        if (!IsP(close) && CurKind != TokenKind.End)
        {
            // No trailing comma: a parameter follows every comma
            while (true)
            {
                int lead = _i;
                var pattrs = Attributes();
                int head = _i;
                int mods = 0;
                int scoped = -1;
                while (true)
                {
                    if (AcceptKw("out")) mods |= Mods.Out;
                    else if (AcceptKw("ref")) mods |= Mods.Ref;
                    else if (AcceptKw("in")) mods |= Mods.In;
                    else if (AcceptKw("this")) mods |= Mods.This;
                    else if (AcceptKw("params")) mods |= Mods.Params;
                    else if (AcceptKw("readonly")) mods |= Mods.Readonly;
                    else if (IsContextual("scoped") && (IsIdentAt(1) || IsKwAt(1, "ref") || IsKwAt(1, "in") || IsKwAt(1, "out"))) scoped = Advance();
                    else break;
                }
                var type = Type();
                if (scoped >= 0) type = new ScopedTypeSyntax(scoped, Last, type);
                string name = ExpectIdent();
                ExprSyntax? value = null;
                if (Accept("=")) value = Expression();
                result = Add(result, new ParamSyntax(lead, Last, head, mods, pattrs, type, name, value));
                if (!Accept(",")) break;
            }
        }
        Expect(close);
        return result;
    }

    // A parameter list in parentheses as a node (of a record, of a delegate)
    private ParamListSyntax ParamList()
    {
        int first = _i;
        var ps = Params();
        return new ParamListSyntax(first, Last, ps);
    }

    // ---- Types ----

    private static bool IsPredefTypeName(string s)
    {
        switch (s)
        {
            case "int":
            case "float":
            case "bool":
            case "string":
            case "char":
            case "byte":
            case "void":
            case "object":
            case "double":
            case "long":
            case "uint":
            case "short":
            case "ushort":
            case "sbyte":
            case "ulong":
            case "decimal":
                return true;
        }
        return false;
    }

    public TypeSyntax Type()
    {
        var t = TryType(false);
        if (t != null) return t;
        Error("CS1031", "Type expected");
        return new PredefTypeSyntax(_i, _i - 1, "?");
    }

    // When speculative = true, no diagnostics are reported; if it cannot be read as a type, returns null and restores the position
    private TypeSyntax? TryType(bool speculative)
    {
        int save = _i;
        TypeSyntax? t = null;
        if (IsP("("))
        {
            // Tuple type
            int first = _i;
            Advance();
            var elems = new List<ParamSyntax>();
            while (true)
            {
                var et = TryType(speculative);
                if (et == null)
                {
                    _i = save;
                    return null;
                }
                string elemName = "";
                if (IsIdent()) elemName = _t.Text[Advance()];
                elems.Add(new ParamSyntax(et.First, Last, SyntaxNodes.At(et), 0, null, et, elemName, null));
                if (!Accept(",")) break;
            }
            if (!IsP(")") || elems.Count < 2)
            {
                _i = save;
                return null;
            }
            Advance();
            t = new TupleTypeSyntax(first, Last, elems);
        }
        else if (CurKind == TokenKind.Keyword && IsPredefTypeName(CurText))
        {
            int first = _i;
            string name = _t.Text[Advance()];
            t = new PredefTypeSyntax(first, Last, name);
        }
        else if (IsIdent())
        {
            int first = _i;
            // global::X is looked up from the global namespace (Rooted on the innermost type name)
            bool rooted = false;
            if (IsContextual("global") && IsPAt(1, "::") && IsIdentAt(2))
            {
                Advance();
                Advance();
                rooted = true;
            }
            TypeNameSyntax? alias = null;
            if (!rooted && IsPAt(1, "::") && IsIdentAt(2))
            {
                // A name qualified with a using alias (`S::Socket`): its qualifier is the alias, followed by `::` (TypeNames.AliasQualifier)
                int a = _i;
                string aliasName = _t.Text[Advance()];
                alias = new TypeNameSyntax(a, Last, a, aliasName, null, null, false);
                Advance();
            }
            var name = SimpleTypeName(speculative, first, alias, rooted);
            if (name == null)
            {
                _i = save;
                return null;
            }
            while (IsP(".") && IsIdentAt(1))
            {
                Advance();
                var q = SimpleTypeName(speculative, first, name, false);
                if (q == null)
                {
                    _i = save;
                    return null;
                }
                name = q;
            }
            t = name;
        }
        else
        {
            return null;
        }
        // C# reads void without a suffix (it is valid only as a return type), so `void? F()` and `void[] F()` are syntax errors at the suffix
        if (t is PredefTypeSyntax pt && pt.Name == "void") return t;
        // Suffixes: ? and []
        while (true)
        {
            // As in C#, a nullable type takes no second ?, so `int? ?` is a syntax error at the second ?
            if (IsP("?") && t is NullableTypeSyntax) break;
            if (IsP("?") && !speculative)
            {
                Advance();
                t = new NullableTypeSyntax(t.First, Last, t);
            }
            else if (IsP("?") && speculative)
            {
                // Distinguish from the expression `a ? b : c`: as in C#, the ? is the conditional operator only when its operand can follow.
                // An identifier (`T? name`) and [ (`T?[]`) can start an operand, but are read as following a nullable type
                int nx = PeekTok(1);
                bool ok = _t.Kind[nx] == TokenKind.Ident || _t.Kind[nx] == TokenKind.Punct && _t.Text[nx] == "[" || !CanStartExpression(_t.Kind[nx], _t.Text[nx]);
                if (!ok) break;
                Advance();
                t = new NullableTypeSyntax(t.First, Last, t);
            }
            else if (IsP("[") && IsPAt(1, "]"))
            {
                Advance();
                Advance();
                t = new ArrayTypeSyntax(t.First, Last, t, false, SyntaxNodes.At(t));
            }
            else if (IsP("[") && IsPAt(1, ","))
            {
                // Multidimensional array type. Reported as TCS1001 when the type is resolved (type arguments are read by lookahead, so it is not reported here)
                SkipBalanced("[", "]");
                t = new ArrayTypeSyntax(t.First, Last, t, true, SyntaxNodes.At(t));
            }
            else break;
        }
        return t;
    }

    // Whether C# can read the token as the first token of an expression
    private static bool CanStartExpression(TokenKind kind, string text)
    {
        switch (kind)
        {
            case TokenKind.End:
                return false;
            case TokenKind.Ident:
                return true;
            case TokenKind.Keyword:
                if (IsPredefTypeName(text)) return text != "void";
                switch (text)
                {
                    case "true":
                    case "false":
                    case "null":
                    case "this":
                    case "base":
                    case "new":
                    case "typeof":
                    case "default":
                    case "sizeof":
                    case "checked":
                    case "unchecked":
                    case "delegate":
                    case "stackalloc":
                    case "throw":
                    case "ref":
                    case "static":
                        return true;
                }
                return false;
            case TokenKind.Punct:
                switch (text)
                {
                    case "(":
                    case "[":
                    case "+":
                    case "-":
                    case "!":
                    case "~":
                    case "++":
                    case "--":
                    case "&":
                    case "*":
                    case "^":
                    case "..":
                    case "::":
                        return true;
                }
                return false;
            default:
                return true;
        }
    }

    // A name of a type, with its type arguments: the name after qualifier (null for the first), from first (where the qualified name starts)
    private TypeNameSyntax? SimpleTypeName(bool speculative, int first, TypeNameSyntax? qualifier, bool rooted)
    {
        int nameTok = Advance();
        string name = _t.Text[nameTok];
        List<TypeSyntax>? args = null;
        // A generic type without type arguments (`typeof(X<>)`, `typeof(D<,>)`). It can only be written inside typeof, and typeof is outside the subset
        if (IsP("<") && (IsPAt(1, ">") || IsPAt(1, ",")))
        {
            Advance();
            while (IsP(",")) Advance();
            Expect(">");
            return new TypeNameSyntax(first, Last, nameTok, name, qualifier, null, rooted);
        }
        if (IsP("<"))
        {
            int save = _i;
            Advance();
            bool ok = true;
            while (true)
            {
                var arg = TryType(true);
                if (arg == null)
                {
                    ok = false;
                    break;
                }
                args = Add(args, arg);
                if (!Accept(",")) break;
            }
            if (ok && IsP(">")) Advance();
            // `List<int x = ...`: the `>` before the name of a declaration is missing. C# reads the type with its type arguments, and the declaration after it
            else if (ok && IsIdent() && (IsPAt(1, "=") || IsPAt(1, ";") || IsPAt(1, ",")))
            {
                if (!speculative) Error("CS1003", "Syntax error, '>' expected");
            }
            else ok = false;
            if (!ok)
            {
                if (speculative) return null;
                _i = save;
                args = null;
                Error("CS1003", "Syntax error, '>' expected");
            }
        }
        return new TypeNameSyntax(first, Last, nameTok, name, qualifier, args, rooted);
    }

    // ---- Statements ----

    private BlockSyntax Block()
    {
        int first = _i;
        List<StmtSyntax>? stmts = null;
        Expect("{");
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int before = _i;
            stmts = Add(stmts, Statement());
            if (_i == before)
            {
                Error("CS1513", "} expected");
                Advance();
            }
        }
        Expect("}");
        return new BlockSyntax(first, Last, stmts);
    }

    private StmtSyntax Statement()
    {
        int first = _i;
        if (IsP("{")) return Block();
        if (IsP(";"))
        {
            Advance();
            return new EmptySyntax(first, Last);
        }
        if (CurKind == TokenKind.Keyword)
        {
            switch (CurText)
            {
                case "if": return IfStatement();
                case "while":
                    {
                        Advance();
                        Expect("(");
                        var cond = Expression();
                        Expect(")");
                        var body = EmbeddedStatement();
                        return new WhileSyntax(first, Last, cond, body);
                    }
                case "do":
                    {
                        Advance();
                        var body = EmbeddedStatement();
                        ExpectKw("while");
                        Expect("(");
                        var cond = Expression();
                        Expect(")");
                        Expect(";");
                        return new DoSyntax(first, Last, body, cond);
                    }
                case "for": return ForStatement();
                case "foreach": return ForeachStatement(first, false);
                case "break":
                    {
                        Advance();
                        Expect(";");
                        return new BreakSyntax(first, Last);
                    }
                case "continue":
                    {
                        Advance();
                        Expect(";");
                        return new ContinueSyntax(first, Last);
                    }
                case "return":
                    {
                        Advance();
                        ExprSyntax? value = null;
                        if (!IsP(";")) value = Expression();
                        Expect(";");
                        return new ReturnSyntax(first, Last, value);
                    }
                case "switch":
                    if (!IsSwitchExpressionStatement()) return SwitchStatement();
                    break;
                case "throw":
                    {
                        Advance();
                        ExprSyntax? value = null;
                        if (!IsP(";")) value = Expression();
                        Expect(";");
                        return new ThrowSyntax(first, Last, value);
                    }
                case "try": return TryStatement();
                case "goto": return GotoStatement();
                case "lock":
                    {
                        Advance();
                        Expect("(");
                        var value = Expression();
                        Expect(")");
                        var body = EmbeddedStatement();
                        return new LockSyntax(first, Last, value, body);
                    }
                case "using": return UsingStatement(first, false);
                case "fixed": return FixedStatement();
                case "unsafe":
                    if (!IsPAt(1, "{")) break;
                    {
                        Advance();
                        var block = Block();
                        return new UnsafeSyntax(first, Last, block);
                    }
                case "checked":
                case "unchecked":
                    {
                        if (!IsPAt(1, "{")) break;
                        bool isChecked = CurText == "checked";
                        Advance();
                        var block = Block();
                        return new CheckedBlockSyntax(first, Last, isChecked, block);
                    }
                case "case":
                case "default":
                    if (CurText == "default" && !IsPAt(1, ":")) break;
                    return LabelOutsideSwitch();
                case "const":
                    {
                        Advance();
                        var decl = LocalDeclaration(true);
                        Expect(";");
                        return decl;
                    }
            }
        }
        // A labeled statement (`done: ...`, a goto target)
        if (CurKind == TokenKind.Ident && IsPAt(1, ":"))
        {
            string label = _t.Text[Advance()];
            Advance();
            var labeled = IsP("}") ? new EmptySyntax(_i, Last) : Statement();
            return new LabeledSyntax(first, Last, label, labeled);
        }
        // A local (or a local function) of the type `ref T`, `ref readonly T`, `scoped T` or `scoped ref T`
        if (IsContextual("scoped") && (IsIdentAt(1) || IsKwAt(1, "ref")) || IsKw("ref") && !IsPAt(1, "("))
        {
            int save = _i;
            var type = RefOrScopedType();
            if (type != null)
            {
                var decl = LocalDeclarationAfter(first, type, false);
                if (decl is LocalFunctionSyntax) return decl;
                Expect(";");
                return decl;
            }
            _i = save;
        }
        if (IsContextual("yield") && (IsKwAt(1, "return") || IsKwAt(1, "break")))
        {
            Advance();
            bool isBreak = _t.Text[Advance()] == "break";
            ExprSyntax? value = null;
            if (!isBreak && !IsP(";")) value = Expression();
            Expect(";");
            return new YieldSyntax(first, Last, isBreak, value);
        }
        // `await using` and `await foreach` dispose and enumerate asynchronously
        if (IsContextual("await") && IsKwAt(1, "using"))
        {
            Advance();
            return UsingStatement(first, true);
        }
        if (IsContextual("await") && IsKwAt(1, "foreach"))
        {
            Advance();
            return ForeachStatement(first, true);
        }
        // A statement that starts with `await` is an await expression (not the declaration of a local of a type named await)
        if (IsContextual("await"))
        {
            var awaited = Expression();
            Expect(";");
            return new ExprStmtSyntax(first, Last, awaited);
        }
        // static / async / unsafe local function (skip the modifiers and read the declaration).
        // A local variable takes none of these modifiers (C# has no static local), so each is CS0106 there
        if ((IsKw("static") || IsKw("unsafe") || IsContextual("async")) && !IsPAt(1, "."))
        {
            int save = _i;
            var modifiers = new List<int>();
            while (IsKw("static") || IsKw("unsafe") || IsContextual("async")) modifiers.Add(Advance());
            if (IsLocalDeclarationStart())
            {
                var decl = LocalDeclaration(false);
                if (decl is LocalDeclSyntax)
                {
                    foreach (var m in modifiers) Report("CS0106", "The modifier '" + _t.Text[m] + "' is not valid for this item", _t.Start[m]);
                }
                return decl;
            }
            _i = save;
        }
        // Local function / declaration / expression
        if (IsContextual("var") && IsPAt(1, "("))
        {
            // var (a, (b, c)) = ...: a deconstruction assignment that declares every name with var
            Advance();
            var da = VarDeconstructTargets();
            Expect("=");
            var value = Expression();
            Expect(";");
            return new DeconstructSyntax(da.First, Last, true, da.Targets, value);
        }
        if (IsP("(") && IsDeconstructionStart())
        {
            var da = DeconstructTargets();
            Expect("=");
            var value = Expression();
            Expect(";");
            return new DeconstructSyntax(da.First, Last, false, da.Targets, value);
        }
        if (IsLocalDeclarationStart())
        {
            var decl = LocalDeclaration(false);
            if (decl is LocalFunctionSyntax) return decl;
            Expect(";");
            return decl;
        }
        var e = Expression();
        Expect(";");
        return new ExprStmtSyntax(first, Last, e);
    }

    private bool IsSwitchExpressionStatement() => false;

    // The ( ... , ... ) = form (deconstruction assignment)
    private bool IsDeconstructionStart()
    {
        int depth = 0;
        int j = _i;
        bool comma = false;
        while (j <= _stop)
        {
            if (_t.Kind[j] == TokenKind.End) return false;
            string t = _t.Text[j];
            if (_t.Kind[j] == TokenKind.Punct)
            {
                if (t == "(") depth++;
                else if (t == "," && depth == 1) comma = true;
                else if (t == ")")
                {
                    depth--;
                    if (depth == 0)
                    {
                        int nx = After(j);
                        return comma && _t.Kind[nx] == TokenKind.Punct && _t.Text[nx] == "=";
                    }
                }
                else if (t == ";" || t == "{" || t == "}") return false;
            }
            j = After(j);
        }
        return false;
    }

    // List of deconstruction targets: expressions, typed declarations (int x / var x), _, nested ( ... ). The node has no value
    private DeconstructSyntax DeconstructTargets()
    {
        int first = _i;
        List<Syntax>? targets = null;
        Expect("(");
        if (!IsP(")") && CurKind != TokenKind.End)
        {
            // No trailing comma: a target follows every comma
            while (true)
            {
                int t = _i;
                if (IsP("(") && IsNestedTargetList())
                {
                    targets = Add(targets, (Syntax)DeconstructTargets());
                }
                else if (IsIdent() && CurText == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                {
                    Advance();
                    targets = Add(targets, (Syntax)new DiscardPatternSyntax(t, Last));
                }
                else if (IsOutDeclaration())
                {
                    var type = Type();
                    string name = ExpectIdent();
                    targets = Add(targets, (Syntax)new DeclPatternSyntax(t, Last, t, type, name));
                }
                else targets = Add(targets, (Syntax)Expression());
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        return new DeconstructSyntax(first, Last, false, targets, null);
    }

    // The var (a, b) form (Roslyn's declaration expression, not tuple syntax): each name is declared with the type var
    private DeconstructSyntax VarDeconstructTargets()
    {
        int first = _i;
        List<Syntax>? targets = null;
        Expect("(");
        if (!IsP(")") && CurKind != TokenKind.End)
        {
            // No trailing comma: a target follows every comma
            while (true)
            {
                int t = _i;
                if (IsP("(")) targets = Add(targets, (Syntax)VarDeconstructTargets());
                else if (IsIdent() && CurText == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                {
                    Advance();
                    targets = Add(targets, (Syntax)new DiscardPatternSyntax(t, Last));
                }
                else if (IsIdent())
                {
                    // The type var is not written at the name: it has no token
                    var varType = new TypeNameSyntax(t, t - 1, t, "var", null, null, false);
                    string name = _t.Text[Advance()];
                    targets = Add(targets, (Syntax)new DeclPatternSyntax(t, Last, t, varType, name));
                }
                else
                {
                    // A target that is missing is an expression the parser could not read, as in the form without var
                    Error("CS1001", "Identifier expected");
                    targets = Add(targets, (Syntax)new MissingSyntax(t, Last));
                }
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        return new DeconstructSyntax(first, Last, true, targets, null);
    }

    // Whether it is a nested deconstruction target ((a, b), c) (rather than a parenthesized expression)
    private bool IsNestedTargetList()
    {
        int depth = 0;
        int j = _i;
        bool comma = false;
        while (j <= _stop)
        {
            if (_t.Kind[j] == TokenKind.End) return false;
            string t = _t.Text[j];
            if (_t.Kind[j] == TokenKind.Punct)
            {
                if (t == "(") depth++;
                else if (t == ")")
                {
                    depth--;
                    if (depth == 0) return comma;
                }
                else if (t == "," && depth == 1) comma = true;
            }
            j = After(j);
        }
        return false;
    }

    // `case e:` or `default:` outside a switch, which C# reads as a section of a switch whose `switch (...) {` is missing: reported where it would end,
    // after the token before the label. The labels are read and dropped, and the statements after them are those of the block they are in
    private EmptySyntax LabelOutsideSwitch()
    {
        int first = _i;
        Report("CS1003", "Syntax error, 'switch' expected", first > 0 ? _t.End[first - 1] : CurPos);
        while (IsKw("case") || IsKw("default") && IsPAt(1, ":"))
        {
            if (AcceptKw("default"))
            {
                Expect(":");
                continue;
            }
            Advance();
            Pattern(PatternConstant.Conditional);
            if (IsContextual("when"))
            {
                Advance();
                Expression();
            }
            Expect(":");
        }
        return new EmptySyntax(first, Last);
    }

    // `try { } catch (T x) when (e) { } finally { }`
    private TrySyntax TryStatement()
    {
        int first = _i;
        Advance();
        var block = Block();
        List<CatchSyntax>? catches = null;
        while (IsKw("catch"))
        {
            int c = _i;
            Advance();
            TypeSyntax? type = null;
            string name = "";
            if (Accept("("))
            {
                type = Type();
                if (IsIdent()) name = _t.Text[Advance()];
                Expect(")");
            }
            ExprSyntax? filter = null;
            if (IsContextual("when"))
            {
                Advance();
                Expect("(");
                filter = Expression();
                Expect(")");
            }
            var handler = Block();
            catches = Add(catches, new CatchSyntax(c, Last, type, name, filter, handler));
        }
        BlockSyntax? final = null;
        if (AcceptKw("finally")) final = Block();
        return new TrySyntax(first, Last, block, catches, final);
    }

    // `goto L;`, `goto case e;`, `goto default;`
    private GotoSyntax GotoStatement()
    {
        int first = _i;
        Advance();
        string label = "";
        ExprSyntax? value = null;
        if (AcceptKw("case")) value = Expression();
        else if (!AcceptKw("default")) label = ExpectIdent();
        Expect(";");
        return new GotoSyntax(first, Last, label, value);
    }

    // `using (T x = e) s`, `using (e) s` and `using T x = e;`, from first (the `await` of `await using`, or the `using`)
    private UsingStmtSyntax UsingStatement(int first, bool isAwait)
    {
        Advance();
        LocalDeclSyntax? decl = null;
        ExprSyntax? value = null;
        if (Accept("("))
        {
            int start = _i;
            if (IsLocalDeclarationStart()) decl = LocalDeclarationOf(start, Type(), false);
            else value = Expression();
            Expect(")");
            var body = EmbeddedStatement();
            return new UsingStmtSyntax(first, Last, isAwait, decl, value, body);
        }
        int declFirst = _i;
        decl = LocalDeclarationOf(declFirst, Type(), false);
        Expect(";");
        return new UsingStmtSyntax(first, Last, isAwait, decl, null, null);
    }

    // `fixed (T* p = e, q = f) s`
    private FixedSyntax FixedStatement()
    {
        int first = _i;
        Advance();
        Expect("(");
        int decl = _i;
        var type = Type();
        while (IsP("*"))
        {
            Advance();
            type = new PointerTypeSyntax(type.First, Last, type);
        }
        var vars = LocalDeclarationOf(decl, type, false);
        Expect(")");
        var body = EmbeddedStatement();
        return new FixedSyntax(first, Last, vars, body);
    }

    private bool IsLocalDeclarationStart()
    {
        if (!(IsWord(_i) || IsP("("))) return false;
        if (CurKind == TokenKind.Keyword && !IsPredefTypeName(CurText)) return false;
        int save = _i;
        var t = TryType(true);
        bool result = false;
        if (t != null && IsIdent())
        {
            int nx = PeekTok(1);
            string next = _t.Text[nx];
            result = _t.Kind[nx] == TokenKind.Punct && (next == "=" || next == ";" || next == "," || next == "(");
            if (_t.Kind[nx] == TokenKind.Keyword && next == "in") result = true;
            // Generic local function (`T M<T>(T a) => a;`)
            if (!result && _t.Kind[nx] == TokenKind.Punct && next == "<")
            {
                Advance();
                SkipBalanced("<", ">");
                result = IsP("(");
            }
        }
        _i = save;
        return result;
    }

    private StmtSyntax LocalDeclaration(bool isConst)
    {
        int first = _i;
        var type = Type();
        return LocalDeclarationAfter(first, type, isConst);
    }

    // `scoped`, `ref` and `ref readonly` and the type after them, when what follows them reads as a local declaration (null: it does not)
    private TypeSyntax? RefOrScopedType()
    {
        int scoped = IsContextual("scoped") ? Advance() : -1;
        int reference = IsKw("ref") ? Advance() : -1;
        bool isReadonly = reference >= 0 && AcceptKw("readonly");
        if (!IsLocalDeclarationStart()) return null;
        var type = Type();
        if (reference >= 0) type = new RefTypeSyntax(reference, Last, isReadonly, type);
        if (scoped >= 0) type = new ScopedTypeSyntax(scoped, Last, type);
        return type;
    }

    // A local declaration, or a local function, from first, whose type is read
    private StmtSyntax LocalDeclarationAfter(int first, TypeSyntax type, bool isConst)
    {
        int nameTok = _i;
        string name = ExpectIdent();
        List<TypeParamSyntax>? localTypeParams = null;
        if (IsP("<"))
        {
            // Type arguments of a generic local function
            Advance();
            while (true)
            {
                int tp = _i;
                string tpName = ExpectIdent();
                localTypeParams = Add(localTypeParams, new TypeParamSyntax(tp, Last, tpName, 0));
                if (!Accept(",")) break;
            }
            Expect(">");
        }
        if (IsP("("))
        {
            int head = _i;
            var ps = Params();
            var constraints = Constraints(localTypeParams);
            var body = MethodBody();
            var function = new MethodSyntax(first, Last, head, 0, null, type, null, name, localTypeParams, ps, constraints, body);
            return new LocalFunctionSyntax(first, Last, nameTok, function);
        }
        return Declarators(first, type, nameTok, name, isConst);
    }

    // The declaration of the locals of the type written from first, whose declarators start at the current token, where a local function cannot be declared
    // (in a for, a using, a fixed). Parameters after the first name are reported where they start (as C# reads them, they are arguments of the declarator),
    // and they are read with the body a local function would have
    private LocalDeclSyntax LocalDeclarationOf(int first, TypeSyntax type, bool isConst)
    {
        int nameTok = _i;
        string name = ExpectIdent();
        if (IsP("("))
        {
            Error("CS1528", "Expected ; or = (cannot specify constructor arguments in declaration)");
            Params();
            if (IsP("=>") || IsP("{")) MethodBody();
        }
        return Declarators(first, type, nameTok, name, isConst);
    }

    // The declarators of a local declaration from first, whose first name (at nameTok) is read
    private LocalDeclSyntax Declarators(int first, TypeSyntax type, int nameTok, string name, bool isConst)
    {
        var vars = new List<VarDeclaratorSyntax>();
        ExprSyntax? firstInit = null;
        if (Accept("=")) firstInit = VariableInitializer();
        vars.Add(new VarDeclaratorSyntax(nameTok, Last, name, firstInit));
        while (Accept(","))
        {
            int v = _i;
            string vName = ExpectIdent();
            ExprSyntax? vInit = null;
            if (Accept("=")) vInit = VariableInitializer();
            vars.Add(new VarDeclaratorSyntax(v, Last, vName, vInit));
        }
        return new LocalDeclSyntax(first, Last, isConst, type, vars);
    }

    private StmtSyntax EmbeddedStatement() => Statement();

    private IfSyntax IfStatement()
    {
        int first = _i;
        Advance();
        Expect("(");
        var cond = Expression();
        Expect(")");
        var then = EmbeddedStatement();
        StmtSyntax? otherwise = null;
        if (AcceptKw("else")) otherwise = EmbeddedStatement();
        return new IfSyntax(first, Last, cond, then, otherwise);
    }

    // Init is a local declaration or a statement of each expression
    private ForSyntax ForStatement()
    {
        int first = _i;
        Advance();
        Expect("(");
        List<StmtSyntax>? init = null;
        if (!IsP(";"))
        {
            int decl = _i;
            if (IsLocalDeclarationStart()) init = Add(init, (StmtSyntax)LocalDeclarationOf(decl, Type(), false));
            else
            {
                while (true)
                {
                    int es = _i;
                    var e = Expression();
                    init = Add(init, (StmtSyntax)new ExprStmtSyntax(es, Last, e));
                    if (!Accept(",")) break;
                }
            }
        }
        Expect(";");
        ExprSyntax? cond = null;
        if (!IsP(";")) cond = Expression();
        Expect(";");
        List<ExprSyntax>? updates = null;
        if (!IsP(")"))
        {
            while (true)
            {
                updates = Add(updates, Expression());
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        var body = EmbeddedStatement();
        return new ForSyntax(first, Last, init, cond, updates, body);
    }

    // From first: the `await` of `await foreach`, or the `foreach`
    private ForeachSyntax ForeachStatement(int first, bool isAwait)
    {
        Advance();
        Expect("(");
        TypeSyntax? type = null;
        string name = "";
        bool isVar = false;
        List<TargetSyntax>? targets = null;
        if (IsContextual("var") && IsPAt(1, "(") || IsP("(") && IsNestedTargetList())
        {
            // foreach (var (a, b) in ...) / foreach ((int a, int b) in ...): each name has its type (null for var)
            if (IsContextual("var"))
            {
                Advance();
                isVar = true;
            }
            Advance();
            while (true)
            {
                int t = _i;
                TypeSyntax? targetType = null;
                string targetName;
                if (IsIdent() && (IsPAt(1, ",") || IsPAt(1, ")"))) targetName = _t.Text[Advance()];
                else
                {
                    targetType = Type();
                    targetName = ExpectIdent();
                }
                targets = Add(targets, new TargetSyntax(t, Last, targetType, targetName));
                if (!Accept(",")) break;
            }
            Expect(")");
        }
        else
        {
            type = Type();
            name = ExpectIdent();
        }
        ExpectKw("in");
        var collection = Expression();
        Expect(")");
        var body = EmbeddedStatement();
        return new ForeachSyntax(first, Last, type, name, isVar, targets, collection, body, isAwait);
    }

    private SwitchSyntax SwitchStatement()
    {
        int first = _i;
        Advance();
        Expect("(");
        var value = Expression();
        Expect(")");
        Expect("{");
        List<SwitchSectionSyntax>? sections = null;
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int sec = _i;
            var labels = new List<SwitchLabelSyntax>();
            while (IsKw("case") || IsKw("default") && IsPAt(1, ":"))
            {
                if (AcceptKw("default"))
                {
                    int dl = _i;
                    Expect(":");
                    labels.Add(new DefaultLabelSyntax(dl, Last));
                    continue;
                }
                int cl = _i;
                Advance();
                var pattern = Pattern(PatternConstant.Conditional);
                ExprSyntax? when = null;
                if (IsContextual("when"))
                {
                    Advance();
                    when = Expression();
                }
                Expect(":");
                labels.Add(new CaseLabelSyntax(cl, Last, pattern, when));
            }
            if (labels.Count == 0)
            {
                Error("CS1513", "case or default expected");
                Advance();
                continue;
            }
            List<StmtSyntax>? stmts = null;
            while (!IsKw("case") && !(IsKw("default") && IsPAt(1, ":")) && !IsP("}") && CurKind != TokenKind.End)
            {
                int before = _i;
                stmts = Add(stmts, Statement());
                if (_i == before) Advance();
            }
            sections = Add(sections, new SwitchSectionSyntax(sec, Last, labels, stmts));
        }
        Expect("}");
        return new SwitchSyntax(first, Last, value, sections);
    }

    // ---- Expressions ----

    public ExprSyntax Expression()
    {
        return AssignmentExpression();
    }

    private static bool IsAssignOp(string s)
    {
        switch (s)
        {
            case "=":
            case "+=":
            case "-=":
            case "*=":
            case "/=":
            case "%=":
            case "&=":
            case "|=":
            case "^=":
            case "<<=":
            case "??=":
                return true;
        }
        return false;
    }

    private ExprSyntax AssignmentExpression()
    {
        if (IsLambdaStart()) return Lambda();
        var left = ConditionalExpression();
        if (CurKind == TokenKind.Punct)
        {
            string op = CurText;
            // `>>=` is an adjacent `>` and `>=`
            if (op == ">" && IsPAt(1, ">=") && !_t.SpaceBefore(PeekTok(1)))
            {
                Advance();
                Advance();
                var value = AssignmentExpression();
                return new AssignSyntax(left.First, Last, ">>=", left, value);
            }
            if (IsAssignOp(op))
            {
                Advance();
                var value = AssignmentExpression();
                return new AssignSyntax(left.First, Last, op, left, value);
            }
        }
        return left;
    }

    // Inside the when of a switch expression arm (the => in `when b => 1` is the arm separator, not a lambda)
    private bool _inArmGuard;

    private bool IsLambdaStart()
    {
        if (IsContextual("async") && (IsIdentAt(1) || IsPAt(1, "("))) return false;
        if (IsIdent() && IsPAt(1, "=>")) return !_inArmGuard;
        if (IsKw("static") && (IsPAt(1, "(") || IsIdentAt(1))) return true;
        if (!IsP("(")) return false;
        // The matching ) is followed by =>
        int depth = 0;
        int j = _i;
        while (j <= _stop)
        {
            if (_t.Kind[j] == TokenKind.End) return false;
            string t = _t.Text[j];
            if (_t.Kind[j] == TokenKind.Punct)
            {
                if (t == "(") depth++;
                else if (t == ")")
                {
                    depth--;
                    if (depth == 0)
                    {
                        int nx = After(j);
                        return _t.Kind[nx] == TokenKind.Punct && _t.Text[nx] == "=>";
                    }
                }
                else if (t == ";" || t == "{" || t == "}") return false;
            }
            j = After(j);
        }
        return false;
    }

    private ExprSyntax Lambda()
    {
        int first = _i;
        bool isStatic = AcceptKw("static");
        List<ParamSyntax>? ps = null;
        bool missing = false;
        if (IsIdent())
        {
            int p = _i;
            string name = _t.Text[Advance()];
            ps = Add(ps, new ParamSyntax(p, Last, p, 0, null, null, name, null));
        }
        else
        {
            Expect("(");
            if (!IsP(")") && CurKind != TokenKind.End)
            {
                // No trailing comma: a parameter follows every comma
                while (true)
                {
                    int p = _i;
                    int mods = 0;
                    if (AcceptKw("out")) mods |= Mods.Out;
                    if (AcceptKw("ref")) mods |= Mods.Ref;
                    // The type is optional: a parameter that does not start with a type is a name alone, so a missing parameter is a missing name (CS1001, as in C#)
                    TypeSyntax? type = null;
                    if (IsP("(") || IsPredefTypeKeywordAt(0) || IsIdent() && !IsPAt(1, ",") && !IsPAt(1, ")")) type = Type();
                    string name = ExpectIdent();
                    if (type == null && name == "") missing = true;
                    ps = Add(ps, new ParamSyntax(p, Last, p, mods, null, type, name, null));
                    if (!Accept(",")) break;
                }
            }
            Expect(")");
        }
        Expect("=>");
        BlockSyntax? block = null;
        ExprSyntax? value = null;
        if (IsP("{")) block = Block();
        else value = Expression();
        // A lambda with a parameter that is missing (`(x,) => x`) has no parameter list to match a delegate with: it is an expression the parser kept nothing of, as a missing argument is
        if (missing) return new MissingSyntax(first, Last);
        return new LambdaSyntax(first, Last, isStatic, ps, value, block);
    }

    private ExprSyntax ConditionalExpression()
    {
        var cond = NullCoalescing();
        if (IsP("?"))
        {
            Advance();
            var whenTrue = Expression();
            Expect(":");
            var whenFalse = Expression();
            return new ConditionalSyntax(cond.First, Last, cond, whenTrue, whenFalse);
        }
        return cond;
    }

    private ExprSyntax NullCoalescing()
    {
        var left = BinaryExpression(0);
        if (IsP("??"))
        {
            Advance();
            var right = NullCoalescing();
            return new BinarySyntax(left.First, Last, "??", left, right);
        }
        return left;
    }

    // Binary operator precedence (higher binds tighter). 0 means not a binary operator
    private int BinaryPrecedence(out string op)
    {
        op = "";
        if (CurKind == TokenKind.Keyword)
        {
            if (CurText == "is" || CurText == "as")
            {
                op = CurText;
                return 7;
            }
            return 0;
        }
        if (CurKind != TokenKind.Punct) return 0;
        op = CurText;
        switch (op)
        {
            case "||": return 1;
            case "&&": return 2;
            case "|": return 3;
            case "^": return 4;
            case "&": return 5;
            case "==":
            case "!=":
                return 6;
            case "<":
            case "<=":
            case ">=":
                return 7;
            case ">":
                if (IsPAt(1, ">") && !_t.SpaceBefore(PeekTok(1)))
                {
                    if (IsPAt(2, "=") && !_t.SpaceBefore(PeekTok(2))) return 0;
                    op = ">>";
                    return 8;
                }
                if (IsPAt(1, ">=") && !_t.SpaceBefore(PeekTok(1))) return 0;
                return 7;
            case "<<": return 8;
            case "+":
            case "-":
                return 9;
            case "*":
            case "/":
            case "%":
                return 10;
        }
        return 0;
    }

    private ExprSyntax BinaryExpression(int minPrec)
    {
        // The operands of a binary operator are ranges or unary expressions: a range is tested here, so that a unary operand is read with no call more
        var left = IsP("..") ? Range(_i, null) : UnaryExpression();
        if (IsP("..")) left = Range(left.First, left);
        while (true)
        {
            int prec = BinaryPrecedence(out var op);
            if (prec == 0 || prec <= minPrec) break;
            if (op == "is")
            {
                Advance();
                int right = CurPos;
                var pattern = Pattern(PatternConstant.AboveRelational);
                // A type alone outside parentheses is a type test, not a pattern
                bool typeTest = pattern is TypePatternSyntax && _t.Start[SyntaxNodes.At(pattern)] == right;
                left = new IsSyntax(left.First, Last, left, pattern, typeTest);
                continue;
            }
            if (op == "as")
            {
                Advance();
                var type = Type();
                left = new AsSyntax(left.First, Last, left, type);
                continue;
            }
            if (op == ">>")
            {
                Advance();
                Advance();
            }
            else Advance();
            var r = BinaryExpression(prec);
            left = new BinarySyntax(left.First, Last, op, left, r);
        }
        return left;
    }

    // A range from first, from its `..` on: `a..b`, `..b`, `a..`, `..` (left is null without it). Its operands are unary expressions
    private RangeSyntax Range(int first, ExprSyntax? left)
    {
        int op = Advance();
        ExprSyntax? right = null;
        if (CanStartExpression(CurKind, CurText) && !IsP("..")) right = UnaryExpression();
        return new RangeSyntax(first, Last, left, op, right);
    }

    private ExprSyntax UnaryExpression()
    {
        if (CurKind == TokenKind.Punct)
        {
            int first = _i;
            string op = CurText;
            if (op == "+" || op == "-" || op == "!" || op == "~")
            {
                Advance();
                var operand = UnaryExpression();
                return new UnarySyntax(first, Last, op, operand);
            }
            if (op == "++" || op == "--")
            {
                Advance();
                var operand = UnaryExpression();
                return new PrefixSyntax(first, Last, op, operand);
            }
            if (op == "(" && IsCast(false))
            {
                Advance();
                var type = Type();
                Expect(")");
                var value = UnaryExpression();
                return new CastSyntax(first, Last, type, value);
            }
            if (op == "^" || op == "&" || op == "*")
            {
                Advance();
                var operand = UnaryExpression();
                return new UnarySyntax(first, Last, op, operand);
            }
        }
        if (IsContextual("await"))
        {
            int first = _i;
            Advance();
            var operand = UnaryExpression();
            return new AwaitSyntax(first, Last, operand);
        }
        return PostfixExpression(PrimaryExpression());
    }

    // In a pattern `(int)` and `(A)` may also be a parenthesized type pattern (`is (int) or (A)`),
    // so there even a type-only `(int)` is a cast only when the token after `)` starts its operand
    private bool IsCast(bool inPattern)
    {
        int save = _i;
        Advance();
        var t = TryType(true);
        bool result = false;
        if (t != null && IsP(")"))
        {
            int nx = PeekTok(1);
            var nk = _t.Kind[nx];
            string next = _t.Text[nx];
            bool onlyType = t is PredefTypeSyntax || t is NullableTypeSyntax n && n.Elem is PredefTypeSyntax || t is ArrayTypeSyntax;
            if (onlyType && !inPattern)
            {
                result = true;
            }
            else if (nk == TokenKind.Keyword) result = next != "is" && next != "as";
            else if (nk == TokenKind.Ident) result = !inPattern || next != "and" && next != "or" && next != "when";
            else if (onlyType && nk == TokenKind.Punct && (next == "+" || next == "-" || next == "&" || next == "*"))
            {
                // After a type-only `(int)` these are the unary operators of the operand (`(int)-1`)
                result = true;
            }
            else if (nk == TokenKind.IntLit || nk == TokenKind.FloatLit || nk == TokenKind.StringLit || nk == TokenKind.CharLit || nk == TokenKind.InterpStart)
            {
                result = true;
            }
            else if (nk == TokenKind.Punct && (next == "(" || next == "!" || next == "~"))
            {
                result = true;
            }
        }
        _i = save;
        return result;
    }

    private ExprSyntax PrimaryExpression()
    {
        // A query expression (`from x in xs ...`)
        if (IsContextual("from") && IsIdentAt(1) && (IsKwAt(2, "in") || IsIdentAt(2) && IsKwAt(3, "in"))) return Query();
        // global::X.Y in an expression is the name X.Y, which lookup reads after its `global::` (SyntaxFile.AliasQualifier)
        if (IsContextual("global") && IsPAt(1, "::") && IsIdentAt(2))
        {
            Advance();
            Advance();
        }
        else if (IsIdent() && IsPAt(1, "::") && IsIdentAt(2))
        {
            // A name qualified with a using alias (`S::Socket.Create()`), which lookup reads after its alias (SyntaxFile.AliasQualifier)
            Advance();
            Advance();
        }
        int first = _i;
        string text = CurText;
        switch (CurKind)
        {
            case TokenKind.IntLit:
                Advance();
                return new IntLiteralSyntax(first, Last, text);
            case TokenKind.FloatLit:
                Advance();
                return new FloatLiteralSyntax(first, Last, text);
            case TokenKind.StringLit:
                Advance();
                return new StringLiteralSyntax(first, Last, text);
            case TokenKind.CharLit:
                Advance();
                return new CharLiteralSyntax(first, Last, int.Parse(text));
            case TokenKind.InterpStart:
                return InterpolatedString();
            case TokenKind.Punct:
                if (text == "(") return ParenOrTuple();
                if (text == "[") return CollectionExpression();
                break;
            case TokenKind.Keyword:
                return KeywordPrimary();
            case TokenKind.Ident:
                {
                    Advance();
                    var args = TypeArgumentsInExpression();
                    return new NameSyntax(first, Last, text, args, false);
                }
        }
        Error("CS1525", "Invalid expression term '" + text + "'");
        // A token that ends a statement or a list, separates its elements or starts a block is after the missing expression: it is left to what reads the construct around it,
        // so a list goes on past `,` and a body starts at `{`
        if (CurKind != TokenKind.End && !IsP(";") && !IsP(",") && !IsP(")") && !IsP("]") && !IsP("}") && !IsP("{")) Advance();
        return new MissingSyntax(first, Last);
    }

    // `from T x in e` and the clauses that follow it, up to its select or group, with the continuations after `into`
    private QuerySyntax Query()
    {
        int first = _i;
        var clauses = new List<QueryClauseSyntax>();
        while (true)
        {
            int c = _i;
            string k = CurText;
            TypeSyntax? type = null;
            string name = "";
            string into = "";
            var exprs = new List<ExprSyntax>();
            bool ends = false;
            if (IsContextual("from") || IsContextual("join"))
            {
                Advance();
                if (!(IsIdent() && IsKwAt(1, "in"))) type = Type();
                name = ExpectIdent();
                ExpectKw("in");
                exprs.Add(Expression());
                if (k == "join")
                {
                    ExpectContextual("on");
                    exprs.Add(Expression());
                    ExpectContextual("equals");
                    exprs.Add(Expression());
                    if (IsContextual("into"))
                    {
                        Advance();
                        into = ExpectIdent();
                    }
                }
            }
            else if (IsContextual("let"))
            {
                Advance();
                name = ExpectIdent();
                Expect("=");
                exprs.Add(Expression());
            }
            else if (IsContextual("where") || IsContextual("select"))
            {
                Advance();
                exprs.Add(Expression());
                ends = k == "select";
            }
            else if (IsContextual("orderby"))
            {
                Advance();
                while (true)
                {
                    exprs.Add(Expression());
                    if (IsContextual("ascending") || IsContextual("descending")) Advance();
                    if (!Accept(",")) break;
                }
            }
            else if (IsContextual("group"))
            {
                Advance();
                exprs.Add(Expression());
                ExpectContextual("by");
                exprs.Add(Expression());
                ends = true;
            }
            else if (IsContextual("into") && clauses.Count > 0)
            {
                Advance();
                name = ExpectIdent();
            }
            else
            {
                Error("CS0742", "A query body must end with a select clause or a group clause");
                break;
            }
            clauses.Add(new QueryClauseSyntax(c, Last, k, type, name, exprs, into));
            if (ends && !IsContextual("into")) break;
        }
        return new QuerySyntax(first, Last, clauses);
    }

    private void ExpectContextual(string s)
    {
        if (IsContextual(s)) Advance();
        else Error("CS1003", "Syntax error, '" + s + "' expected");
    }

    // `<` in an expression: type arguments if it can be read as type arguments and is followed by a token allowed by the C# rules (null when it is not)
    private List<TypeSyntax>? TypeArgumentsInExpression()
    {
        if (!IsP("<")) return null;
        int save = _i;
        Advance();
        var args = new List<TypeSyntax>();
        while (true)
        {
            var a = TryType(true);
            if (a == null)
            {
                _i = save;
                return null;
            }
            args.Add(a);
            if (!Accept(",")) break;
        }
        if (!IsP(">"))
        {
            _i = save;
            return null;
        }
        int nx = PeekTok(1);
        bool ok = false;
        if (_t.Kind[nx] == TokenKind.Punct)
        {
            switch (_t.Text[nx])
            {
                case "(":
                case ")":
                case "]":
                case "}":
                case ":":
                case ";":
                case ",":
                case ".":
                case "?":
                case "==":
                case "!=":
                case "|":
                case "^":
                case "&&":
                case "||":
                case "&":
                case "[":
                    ok = true;
                    break;
            }
        }
        else if (_t.Kind[nx] == TokenKind.End) ok = true;
        if (!ok)
        {
            _i = save;
            return null;
        }
        Advance();
        return args;
    }

    private ExprSyntax KeywordPrimary()
    {
        int first = _i;
        string k = CurText;
        switch (k)
        {
            case "true":
            case "false":
                Advance();
                return new BoolLiteralSyntax(first, Last, k == "true");
            case "null":
                Advance();
                return new NullLiteralSyntax(first, Last);
            case "this":
                Advance();
                return new ThisSyntax(first, Last);
            case "base":
                Advance();
                return new BaseSyntax(first, Last);
            case "default":
                {
                    // default(T), and the target-typed default without a type
                    Advance();
                    TypeSyntax? type = null;
                    if (Accept("("))
                    {
                        type = Type();
                        Expect(")");
                    }
                    return new DefaultSyntax(first, Last, type);
                }
            case "new": return NewExpression();
            case "typeof":
            case "sizeof":
                {
                    Advance();
                    Expect("(");
                    var type = Type();
                    Expect(")");
                    if (k == "sizeof") return new SizeofSyntax(first, Last, type);
                    return new TypeofSyntax(first, Last, type);
                }
            case "checked":
            case "unchecked":
                {
                    Advance();
                    Expect("(");
                    var inner = Expression();
                    Expect(")");
                    return new CheckedSyntax(first, Last, k == "checked", inner);
                }
            case "ref":
                {
                    Advance();
                    AcceptKw("readonly");
                    var value = UnaryExpression();
                    return new RefExprSyntax(first, Last, value);
                }
            case "throw":
                {
                    Advance();
                    var value = NullCoalescing();
                    return new ThrowExprSyntax(first, Last, value);
                }
            case "delegate":
                {
                    Advance();
                    ParamListSyntax? ps = null;
                    if (IsP("(")) ps = ParamList();
                    var block = Block();
                    return new AnonymousMethodSyntax(first, Last, ps, block);
                }
            case "stackalloc":
                {
                    Advance();
                    TypeSyntax? elem = null;
                    ExprSyntax? length = null;
                    if (!IsP("[")) elem = Type();
                    // `stackalloc T[] { ... }`: the element type was read as an array type
                    if (elem is ArrayTypeSyntax array && !array.MultiDim) elem = array.Elem;
                    else
                    {
                        Expect("[");
                        if (!IsP("]")) length = Expression();
                        Expect("]");
                    }
                    ArrayInitSyntax? init = null;
                    if (IsP("{")) init = ArrayInitializer();
                    return new StackallocSyntax(first, Last, elem, length, init);
                }
        }
        if (IsPredefTypeName(k))
        {
            // A predefined type is an expression only as the receiver of a member (`int.Parse`): elsewhere it is no expression, as C# reads it
            if (!IsPAt(1, ".") || k == "void")
            {
                Error("CS1525", "Invalid expression term '" + k + "'");
                Advance();
                return new MissingSyntax(first, Last);
            }
            Advance();
            return new NameSyntax(first, Last, k, null, true);
        }
        // A keyword that starts no expression starts what follows it (a statement, a declaration, `else`): the missing expression is before it
        Error("CS1525", "Invalid expression term '" + k + "'");
        return new MissingSyntax(first, Last);
    }

    private ExprSyntax NewExpression()
    {
        int first = _i;
        Advance();
        if (IsP("[") && IsPAt(1, "]"))
        {
            Advance();
            Advance();
            var implicitInit = ArrayInitializer();
            return new NewArraySyntax(first, Last, null, null, implicitInit);
        }
        if (IsP("("))
        {
            // new (int, string)[2]: an array of a tuple element type
            int saveTuple = _i;
            var tupleType = TryType(true);
            bool tupleArray = tupleType is TupleTypeSyntax && IsP("[");
            _i = saveTuple;
            if (!tupleArray)
            {
                var targetArgs = Arguments();
                ExprSyntax? targetInit = null;
                if (IsP("{")) targetInit = ObjectOrCollectionInitializer();
                return new NewSyntax(first, Last, null, targetArgs, targetInit, true);
            }
        }
        if (IsP("{"))
        {
            // An anonymous type: `Name = e`, or an expression whose name the member takes
            int brace = Advance();
            List<Syntax>? members = null;
            while (!IsP("}") && CurKind != TokenKind.End)
            {
                int m = _i;
                if (IsIdent() && IsPAt(1, "="))
                {
                    string name = _t.Text[Advance()];
                    Advance();
                    var value = Expression();
                    members = Add(members, (Syntax)new MemberInitSyntax(m, Last, name, value));
                }
                else members = Add(members, (Syntax)Expression());
                if (!Accept(",")) break;
            }
            Expect("}");
            return new AnonymousObjectSyntax(first, Last, brace, members);
        }
        // Arrays: new T[n] / new T[] { ... }
        var type = TryType(true);
        if (type == null)
        {
            // A creation without the type it makes is an expression the parser could not read (not a target-typed `new()`)
            Error("CS1031", "Type expected");
            return new MissingSyntax(first, Last);
        }
        // `new T` needs an argument list or an initializer after it, so a ? right before one is the nullable suffix (`new int?()`), not a conditional
        if (IsP("?") && (IsPAt(1, "(") || IsPAt(1, "{")))
        {
            Advance();
            type = new NullableTypeSyntax(type.First, Last, type);
        }
        if (IsP("[") && !IsPAt(1, "]"))
        {
            var elem = type;
            Advance();
            var length = Expression();
            if (IsP(","))
            {
                // new T[n, m]: the element type is the multidimensional array type, which is refused where it is resolved (at the comma)
                elem = new ArrayTypeSyntax(elem.First, _i, elem, true, _i);
                while (!IsP("]") && CurKind != TokenKind.End) Advance();
            }
            Expect("]");
            while (IsP("[") && IsPAt(1, "]"))
            {
                Advance();
                Advance();
                elem = new ArrayTypeSyntax(elem.First, Last, elem, false, SyntaxNodes.At(elem));
            }
            // The length can only be written in the first [] (new int[3][1] is a C# error)
            if (IsP("[") && !IsPAt(1, ",")) Error("CS0178", "Invalid rank specifier: expected ',' or ']'");
            ArrayInitSyntax? init = null;
            if (IsP("{")) init = ArrayInitializer();
            return new NewArraySyntax(first, Last, elem, length, init);
        }
        if (type is ArrayTypeSyntax array)
        {
            // new T[,] { ... }: the element type is the multidimensional array type, which is refused where it is resolved
            var elem = array.MultiDim ? type : array.Elem;
            var init = ArrayInitializer();
            return new NewArraySyntax(first, Last, elem, null, init);
        }
        List<ArgSyntax>? args = null;
        bool parens = false;
        if (IsP("("))
        {
            args = Arguments();
            parens = true;
        }
        ExprSyntax? objectInit = null;
        if (IsP("{")) objectInit = ObjectOrCollectionInitializer();
        else if (!parens) Error("CS1526", "A new expression requires an argument list or an initializer");
        return new NewSyntax(first, Last, type, args, objectInit, parens);
    }

    private ArrayInitSyntax ArrayInitializer()
    {
        int first = _i;
        List<ExprSyntax>? elems = null;
        Expect("{");
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            elems = Add(elems, VariableInitializer());
            if (!Accept(",")) break;
        }
        Expect("}");
        return new ArrayInitSyntax(first, Last, elems);
    }

    // `{ X = 1, [k] = v }` (an object initializer) or `{ a, { k, v } }` (a collection initializer)
    private ExprSyntax ObjectOrCollectionInitializer()
    {
        int first = _i;
        Expect("{");
        // `{ = 2 }` is an object initializer whose first member has no name
        bool isObject = IsP("}") || IsIdent() && IsPAt(1, "=") || IsP("[") || IsP("=");
        List<Syntax>? members = null;
        List<ExprSyntax>? elems = null;
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int m = _i;
            if (isObject)
            {
                if (IsP("["))
                {
                    Advance();
                    var key = Expression();
                    Expect("]");
                    Expect("=");
                    var value = IsP("{") ? ObjectOrCollectionInitializer() : Expression();
                    members = Add(members, (Syntax)new IndexInitSyntax(m, Last, key, value));
                }
                else
                {
                    // A member without its name (`= 2`) is no expression, as C# reads it: the assignment is read, and names no member
                    string name = "";
                    if (IsP("=")) Error("CS1525", "Invalid expression term '='");
                    else name = ExpectIdent();
                    Expect("=");
                    var value = IsP("{") ? ObjectOrCollectionInitializer() : Expression();
                    members = Add(members, (Syntax)new MemberInitSyntax(m, Last, name, value));
                }
            }
            else
            {
                if (IsP("{"))
                {
                    Advance();
                    List<ExprSyntax>? pair = null;
                    if (!IsP("}") && CurKind != TokenKind.End)
                    {
                        // No trailing comma: the braces hold the arguments of one Add call, and an argument follows every comma
                        do pair = Add(pair, Expression());
                        while (Accept(","));
                    }
                    Expect("}");
                    elems = Add(elems, (ExprSyntax)new ArrayInitSyntax(m, Last, pair));
                }
                else elems = Add(elems, Expression());
            }
            if (!Accept(",")) break;
        }
        Expect("}");
        if (isObject) return new ObjectInitSyntax(first, Last, members);
        return new CollectionInitSyntax(first, Last, elems);
    }

    private CollectionExprSyntax CollectionExpression()
    {
        int first = _i;
        Advance();
        List<ExprSyntax>? elems = null;
        while (!IsP("]") && CurKind != TokenKind.End)
        {
            if (IsP(".."))
            {
                int spread = Advance();
                var value = Expression();
                elems = Add(elems, (ExprSyntax)new SpreadSyntax(spread, Last, value));
            }
            else elems = Add(elems, Expression());
            if (!Accept(",")) break;
        }
        Expect("]");
        return new CollectionExprSyntax(first, Last, elems);
    }

    private ExprSyntax ParenOrTuple()
    {
        int first = _i;
        Advance();
        string firstName = TupleElementName();
        var firstElem = Expression();
        if (IsP(",") || firstName != "")
        {
            var elems = new List<ExprSyntax>();
            var names = new List<string>();
            elems.Add(firstElem);
            names.Add(firstName);
            while (Accept(","))
            {
                names.Add(TupleElementName());
                elems.Add(Expression());
            }
            Expect(")");
            return new TupleSyntax(first, Last, elems, names);
        }
        Expect(")");
        return new ParenSyntax(first, Last, firstElem);
    }

    // Tuple element name (name: expr)
    private string TupleElementName()
    {
        if (IsIdent() && IsPAt(1, ":") && !IsPAt(2, ":"))
        {
            string name = _t.Text[Advance()];
            Advance();
            return name;
        }
        return "";
    }

    // The arguments in parentheses (null when there is none)
    private List<ArgSyntax>? Arguments()
    {
        // Inside arguments is outside the arm's when (the lambda in `when xs.Any(x => x > 0) => 1`)
        bool saveGuard = _inArmGuard;
        _inArmGuard = false;
        var args = ArgumentList();
        _inArmGuard = saveGuard;
        return args;
    }

    // An argument: an expression, or for out a declaration (`out var x`, `out int x`) or a discard
    private List<ArgSyntax>? ArgumentList()
    {
        List<ArgSyntax>? args = null;
        Expect("(");
        if (!IsP(")") && CurKind != TokenKind.End)
        {
            // No trailing comma: an argument follows every comma
            while (true)
            {
                int first = _i;
                string argName = "";
                if (IsIdent() && IsPAt(1, ":") && !IsPAt(2, ":"))
                {
                    argName = _t.Text[Advance()];
                    Advance();
                }
                int mods = 0;
                Syntax value;
                if (AcceptKw("out"))
                {
                    mods = Mods.Out;
                    int d = _i;
                    if (IsIdent() && CurText == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                    {
                        Advance();
                        value = new DiscardPatternSyntax(d, Last);
                    }
                    else if (IsOutDeclaration())
                    {
                        var type = Type();
                        string name = ExpectIdent();
                        value = new DeclPatternSyntax(d, Last, d, type, name);
                    }
                    else value = Expression();
                }
                else
                {
                    if (AcceptKw("ref")) mods = Mods.Ref;
                    else if (AcceptKw("in")) mods = Mods.In;
                    value = Expression();
                }
                args = Add(args, new ArgSyntax(first, Last, argName, mods, value));
                if (Accept(",")) continue;
                // `Use(1 2)`: the `,` between two arguments is missing. C# reads the next argument after it
                if (IsP(")") || _i == first || !CanStartExpression(CurKind, CurText)) break;
                Error("CS1003", "Syntax error, ',' expected");
            }
        }
        Expect(")");
        return args;
    }

    private bool IsOutDeclaration()
    {
        int save = _i;
        var t = TryType(true);
        bool result = t != null && IsIdent() && (IsPAt(1, ",") || IsPAt(1, ")"));
        _i = save;
        return result;
    }

    private ExprSyntax PostfixExpression(ExprSyntax e)
    {
        while (true)
        {
            if (IsP("."))
            {
                Advance();
                string name = IsWord(_i) ? _t.Text[Advance()] : "";
                if (name == "") Error("CS1001", "Identifier expected");
                var args = TypeArgumentsInExpression();
                e = new MemberAccessSyntax(e.First, Last, e, name, args, false);
            }
            else if (IsP("?") && IsPAt(1, "[") && !_t.SpaceBefore(PeekTok(1)))
            {
                Advance();
                Advance();
                var indices = new List<ExprSyntax>();
                while (true)
                {
                    indices.Add(Expression());
                    if (!Accept(",")) break;
                }
                Expect("]");
                e = new IndexSyntax(e.First, Last, e, indices, true);
            }
            else if (IsP("?."))
            {
                Advance();
                if (IsP("["))
                {
                    Advance();
                    var indices = new List<ExprSyntax>();
                    while (true)
                    {
                        indices.Add(Expression());
                        if (!Accept(",")) break;
                    }
                    Expect("]");
                    e = new IndexSyntax(e.First, Last, e, indices, true);
                    continue;
                }
                string name = ExpectIdent();
                var args = TypeArgumentsInExpression();
                e = new MemberAccessSyntax(e.First, Last, e, name, args, true);
            }
            else if (IsP("("))
            {
                var args = Arguments();
                e = new CallSyntax(e.First, Last, e, args);
            }
            else if (IsP("["))
            {
                Advance();
                var indices = new List<ExprSyntax>();
                while (true)
                {
                    indices.Add(Expression());
                    if (!Accept(",")) break;
                }
                Expect("]");
                e = new IndexSyntax(e.First, Last, e, indices, false);
            }
            else if (IsP("++") || IsP("--"))
            {
                string op = _t.Text[Advance()];
                e = new PostfixSyntax(e.First, Last, op, e);
            }
            else if (IsP("!"))
            {
                // Right after an expression `!` is always the null-forgiving `x!` (`!=` is its own token), whatever follows it.
                // It affects only the type: the tree keeps no node of it, and SyntaxFile.NullForgiving finds it after the expression
                var written = ForgivenNode(e);
                if (written != null) Report("CS8715", "Duplicate null suppression operator ('!')", _t.Start[SyntaxNodes.At(written)]);
                Advance();
            }
            else if (IsKw("switch"))
            {
                e = SwitchExpression(e);
            }
            else if (IsKw("with"))
            {
                break;
            }
            else if (IsContextual("with") && IsPAt(1, "{"))
            {
                Advance();
                var init = ObjectOrCollectionInitializer();
                e = new WithSyntax(e.First, Last, e, init);
            }
            else break;
        }
        return e;
    }

    // The expression, looking through parentheses, that a null-forgiving `!` read already is written after (SyntaxFile.NullForgivingNode)
    private Syntax? ForgivenNode(Syntax e)
    {
        var n = e;
        while (true)
        {
            int next = n.Last + 1;
            if (n.Last >= n.First && next < _i && _t.Kind[next] == TokenKind.Punct && _t.Text[next] == "!") return n;
            if (n is ParenSyntax p) n = p.Inner;
            else return null;
        }
    }

    private SwitchExprSyntax SwitchExpression(ExprSyntax governing)
    {
        Advance();
        Expect("{");
        List<SwitchArmSyntax>? arms = null;
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int arm = _i;
            var pattern = Pattern(PatternConstant.Coalescing);
            ExprSyntax? when = null;
            if (IsContextual("when"))
            {
                Advance();
                _inArmGuard = true;
                when = Expression();
                _inArmGuard = false;
            }
            Expect("=>");
            var value = Expression();
            arms = Add(arms, new SwitchArmSyntax(arm, Last, pattern, when, value));
            if (!Accept(",")) break;
        }
        Expect("}");
        return new SwitchExprSyntax(governing.First, Last, governing, arms);
    }

    // The tokens of an interpolated string are InterpStart, text, holes and InterpEnd (TokenKind). A hole is read as if the tokens up to its End were a file
    // of their own: the parser stops at that End, and starts the hole without the state of what it is inside (the guard of a switch arm, the last error)
    private InterpolatedSyntax InterpolatedString()
    {
        int start = _i;
        int end = After(start) - 1;
        List<InterpPartSyntax>? parts = null;
        int j = start + 1;
        while (j < end)
        {
            if (_t.Kind[j] == TokenKind.InterpText)
            {
                if (_t.Text[j] != "") parts = Add(parts, (InterpPartSyntax)new InterpTextSyntax(j, j, _t.Text[j]));
                j++;
                continue;
            }
            // InterpHoleOpen
            int open = j;
            int close = j + 1;
            while (_t.Kind[close] != TokenKind.End) close = After(close);
            int saveStop = _stop;
            int saveError = _lastErrorPos;
            bool saveGuard = _inArmGuard;
            _i = j + 1;
            _stop = close;
            _lastErrorPos = -1;
            _inArmGuard = false;
            var e = Expression();
            ExprSyntax? align = null;
            if (Accept(",")) align = Expression();
            if (CurKind != TokenKind.End) Report("CS1003", "Syntax error in interpolation hole", CurPos);
            _stop = saveStop;
            _lastErrorPos = saveError;
            _inArmGuard = saveGuard;
            j = close + 1;
            string format = "";
            if (_t.Kind[j] == TokenKind.InterpFormat)
            {
                format = _t.Text[j];
                j++;
            }
            parts = Add(parts, (InterpPartSyntax)new InterpHoleSyntax(open, j - 1, e, align, format));
        }
        _i = end + 1;
        return new InterpolatedSyntax(start, end, parts);
    }

    // ---- pattern ----

    // PatOr / PatAnd: A, B. PatNot: A. PatRel: Text = operator, A = expression.
    // PatConst: A = expression. PatType: A = type. PatDecl: A = type, Text = name. PatVar: Text. PatDiscard.
    // PatProp: A = type (may be null), List = PropSubs (Text = name, A = pattern), Text = name (when given)
    public PatternSyntax Pattern(PatternConstant constant) => OrPattern(constant);

    // The loosest expression that a constant in a pattern is read as. It depends on where the pattern stands:
    // after `is` the constant ends before a relational or looser operator (`x is 1 == y` is `(x is 1) == y`),
    // a switch expression arm reads up to `??` and leaves out the conditional operator,
    // and a case label, parentheses and a property pattern read a whole conditional expression (`case 1 | 2:`)
    public enum PatternConstant
    {
        AboveRelational,
        Coalescing,
        Conditional,
    }

    private PatternSyntax OrPattern(PatternConstant constant)
    {
        var left = AndPattern(constant);
        while (IsContextual("or"))
        {
            Advance();
            var right = AndPattern(constant);
            left = new OrPatternSyntax(left.First, Last, left, right);
        }
        return left;
    }

    private PatternSyntax AndPattern(PatternConstant constant)
    {
        var left = NotPattern(constant);
        while (IsContextual("and"))
        {
            Advance();
            var right = NotPattern(constant);
            left = new AndPatternSyntax(left.First, Last, left, right);
        }
        return left;
    }

    private PatternSyntax NotPattern(PatternConstant constant)
    {
        if (IsContextual("not"))
        {
            int first = _i;
            Advance();
            var inner = NotPattern(constant);
            return new NotPatternSyntax(first, Last, inner);
        }
        return PrimaryPattern(constant);
    }

    private PatternSyntax PrimaryPattern(PatternConstant constant)
    {
        int first = _i;
        if (IsP("<") || IsP("<=") || IsP(">") || IsP(">="))
        {
            string op = _t.Text[Advance()];
            var value = BinaryExpression(8);
            return new RelPatternSyntax(first, Last, op, value);
        }
        // A cast (`(int)3`) and parentheses followed by an operator of the constant (`("a") + "b"`, `(1 + 2) * 3`) start a constant expression, read at the end
        if (IsP("(") && !IsCast(true) && !IsConstantOperatorAfterParen(constant))
        {
            // Parenthesized pattern or tuple constant
            int save = _i;
            Advance();
            var inner = Pattern(PatternConstant.Conditional);
            if (Accept(")")) return inner;
            _i = save;
            // Tuple pattern (`(1, 2)`, `(Sum: var s, Count: var c)`)
            return Elements(first, false);
        }
        if (IsP("[")) return Elements(first, true);
        if (IsP("{")) return PropertyPattern(null);
        if (IsIdent() && CurText == "_")
        {
            Advance();
            return new DiscardPatternSyntax(first, Last);
        }
        if (IsContextual("var") && IsIdentAt(1))
        {
            Advance();
            string name = _t.Text[Advance()];
            return new VarPatternSyntax(first, Last, name);
        }
        // A type or a constant expression
        if (CurKind == TokenKind.Ident || CurKind == TokenKind.Keyword && IsPredefTypeName(CurText))
        {
            int save = _i;
            var type = TryType(true);
            if (type != null)
            {
                if (IsIdent() && !IsContextual("and") && !IsContextual("or") && !IsContextual("when"))
                {
                    string name = _t.Text[Advance()];
                    return new DeclPatternSyntax(type.First, Last, SyntaxNodes.At(type), type, name);
                }
                if (IsP("{")) return PropertyPattern(type);
                // A nullable type is no constant, so it is a type whatever follows (`x is int? == true`)
                if (type is NullableTypeSyntax || IsTypePatternEnd(constant)) return new TypePatternSyntax(type.First, Last, type, ConstantReading(type));
            }
            _i = save;
        }
        ExprSyntax constantValue;
        if (constant == PatternConstant.Conditional) constantValue = ConditionalExpression();
        else if (constant == PatternConstant.Coalescing) constantValue = NullCoalescing();
        else constantValue = BinaryExpression(RelationalPrec);
        return new ConstPatternSyntax(first, Last, constantValue);
    }

    // A tuple pattern or a list pattern (list), from its open bracket on, with its subpatterns.
    // The name of a tuple element (`Sum:`) is not kept, and a slice of a list (`..`, `.. p`) is its pattern or a discard.
    // Brackets whose elements do not read as patterns are skipped, and the pattern has no subpatterns: what reading them reported is dropped
    private PatternSyntax Elements(int first, bool list)
    {
        string open = list ? "[" : "(";
        string close = list ? "]" : ")";
        // The elements are read ahead into a scratch: they read as patterns when reading them reports no error, and else what reading them reported is dropped
        var kept = _diags;
        _diags = new Diagnostics();
        int errors = _errors;
        int lastError = _lastErrorPos;
        Advance();
        List<PatternSyntax>? elems = null;
        while (!IsP(close) && CurKind != TokenKind.End)
        {
            if (IsIdent() && IsPAt(1, ":"))
            {
                Advance();
                Advance();
            }
            if (IsP(".."))
            {
                int slice = _i;
                Advance();
                elems = Add(elems, IsP(",") || IsP(close) ? new DiscardPatternSyntax(slice, Last) : Pattern(PatternConstant.Conditional));
            }
            else elems = Add(elems, Pattern(PatternConstant.Conditional));
            if (!Accept(",")) break;
        }
        var read = _diags;
        _diags = kept;
        if (IsP(close) && _errors == errors)
        {
            foreach (var d in read.Items) _diags.Add(d);
            Advance();
            return new ElementsPatternSyntax(first, Last, list, elems);
        }
        _errors = errors;
        _lastErrorPos = lastError;
        _i = first;
        SkipBalanced(open, close);
        return new ElementsPatternSyntax(first, Last, list, null);
    }

    // The tokens of a type pattern read as the expression of a constant: a name, a qualified name, a predefined type (null for another type, which is no expression).
    // A qualified name is the member access an expression of the same tokens reads as, and `global::` is dropped
    private static ExprSyntax? ConstantReading(TypeSyntax t)
    {
        if (t is TypeNameSyntax name) return NameReading(name);
        if (t is PredefTypeSyntax predef) return new NameSyntax(predef.First, predef.Last, predef.Name, null, true);
        return null;
    }

    private static ExprSyntax NameReading(TypeNameSyntax t)
    {
        if (t.Qualifier == null) return new NameSyntax(t.NameToken, t.Last, t.Name, t.Args, false);
        var receiver = NameReading(t.Qualifier);
        return new MemberAccessSyntax(receiver.First, t.Last, receiver, t.Name, t.Args, false);
    }

    // The precedence of the relational operators in BinaryPrecedence
    private const int RelationalPrec = 7;

    // Whether the current token is an operator that continues a constant pattern's expression
    private bool IsConstantOperator(PatternConstant constant)
    {
        if (IsP("?")) return constant == PatternConstant.Conditional;
        if (IsP("??")) return constant != PatternConstant.AboveRelational;
        return BinaryPrecedence(out _) > (constant == PatternConstant.AboveRelational ? RelationalPrec : 0);
    }

    // Whether the `)` that closes the current `(` is followed by an operator that a constant pattern's expression takes.
    // C# reads parentheses holding a constant as a parenthesized expression, so such an operator continues it instead of ending the pattern
    private bool IsConstantOperatorAfterParen(PatternConstant constant)
    {
        int save = _i;
        SkipBalanced("(", ")");
        bool result = IsConstantOperator(constant);
        _i = save;
        return result;
    }

    // `&&` and `||` end a type only where they also end a constant (`x is A && y`). Elsewhere they continue a constant that starts with a name (`case K && true:`)
    private bool IsTypePatternEnd(PatternConstant constant)
    {
        if (CurKind == TokenKind.End) return true;
        if (CurKind == TokenKind.Punct)
        {
            switch (CurText)
            {
                case ")":
                case ":":
                case "=>":
                case ",":
                case "}":
                case "?":
                case ";":
                    return true;
                case "&&":
                case "||":
                    return constant == PatternConstant.AboveRelational;
            }
            return false;
        }
        if (IsContextual("and") || IsContextual("or") || IsContextual("when")) return true;
        return false;
    }

    // `T { A: p, B.C: q } x`, from the type when there is one
    private PropertyPatternSyntax PropertyPattern(TypeSyntax? type)
    {
        int first = type != null ? type.First : _i;
        Expect("{");
        List<SubpatternSyntax>? subs = null;
        while (!IsP("}") && CurKind != TokenKind.End)
        {
            int sub = _i;
            string name = ExpectIdent();
            while (IsP(".") && IsIdentAt(1))
            {
                Advance();
                name = name + "." + _t.Text[Advance()];
            }
            Expect(":");
            var pattern = Pattern(PatternConstant.Conditional);
            subs = Add(subs, new SubpatternSyntax(sub, Last, name, pattern));
            if (!Accept(",")) break;
        }
        Expect("}");
        string designation = "";
        if (IsIdent() && !IsContextual("and") && !IsContextual("or") && !IsContextual("when")) designation = _t.Text[Advance()];
        return new PropertyPatternSyntax(first, Last, type, subs, designation);
    }
}
