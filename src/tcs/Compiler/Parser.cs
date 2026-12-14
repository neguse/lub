using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Recursive-descent parser. Errors are pushed as diagnostics and parsing continues (no exceptions).
public sealed class Parser
{
    private readonly SourceFile _file;
    private readonly Diagnostics _diags;
    private readonly List<Token> _toks;
    private int _i;
    private int _errorsAtStart;

    public Parser(SourceFile file, Diagnostics diags, List<Token> tokens)
    {
        _file = file;
        _diags = diags;
        _toks = tokens;
    }

    public static Node ParseFile(SourceFile file, Diagnostics diags)
    {
        var lexer = new Lexer(file, diags, 0, file.Bytes.Length);
        var p = new Parser(file, diags, lexer.Tokenize());
        return p.CompilationUnit();
    }

    // ---- Token helpers ----

    private Token Cur => _toks[_i];

    private Token PeekTok(int n)
    {
        int j = _i + n;
        if (j >= _toks.Count) j = _toks.Count - 1;
        return _toks[j];
    }

    private bool IsP(string s) => Cur.Kind == TokenKind.Punct && Cur.Text == s;

    // `<...>(` (type arguments of a generic method)
    private bool IsGenericMethodStart()
    {
        int save = _i;
        SkipBalanced("<", ">");
        bool r = IsP("(");
        _i = save;
        return r;
    }

    private bool IsPredefTypeKeywordAt(int n)
    {
        var t = PeekTok(n);
        return t.Kind == TokenKind.Ident && t.IsKeyword && IsPredefTypeName(t.Text);
    }

    private bool IsPAt(int n, string s)
    {
        var t = PeekTok(n);
        return t.Kind == TokenKind.Punct && t.Text == s;
    }

    private bool IsKw(string s) => Cur.Kind == TokenKind.Ident && Cur.Text == s && Cur.IsKeyword;

    private bool IsKwAt(int n, string s)
    {
        var t = PeekTok(n);
        return t.Kind == TokenKind.Ident && t.Text == s && t.IsKeyword;
    }

    // A plain identifier, including contextual keywords (var, get, set, record, etc.)
    private bool IsIdent() => Cur.Kind == TokenKind.Ident && !Cur.IsKeyword;

    private bool IsIdentAt(int n)
    {
        var t = PeekTok(n);
        return t.Kind == TokenKind.Ident && !t.IsKeyword;
    }

    private bool IsContextual(string s) => Cur.Kind == TokenKind.Ident && !Cur.IsKeyword && Cur.Text == s;

    private Token Advance()
    {
        var t = Cur;
        if (_i < _toks.Count - 1) _i++;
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
        if (Cur.Kind == TokenKind.Ident && !Cur.IsKeyword) return Advance().Text;
        Error("CS1001", "Identifier expected");
        return "";
    }

    private void Error(string code, string message)
    {
        // Do not repeat errors at the same position
        if (_diags.ErrorCount > _errorsAtStart && _lastErrorPos == Cur.Pos) return;
        _lastErrorPos = Cur.Pos;
        _diags.Error(code, message, _file, Cur.Pos);
    }

    private int _lastErrorPos = -1;

    private void Unsupported(Refusal r, int pos)
    {
        // --ref uses only host declarations (bodies are neither bound nor emitted, so syntax outside the subset is accepted too)
        if (_file.IsRef) return;
        _diags.Refuse(r, _file, pos);
    }

    private Node N(NodeKind kind) => new Node(kind, _file, Cur.Pos);

    private Node NAt(NodeKind kind, int pos) => new Node(kind, _file, pos);

    private Node Done(Node n)
    {
        n.End = _i > 0 ? _toks[_i - 1].End : n.Pos;
        return n;
    }

    // ---- compilation unit ----

    // CompilationUnit: List = usings and members, List2 = top-level statements
    private Node CompilationUnit()
    {
        var unit = N(NodeKind.CompilationUnit);
        _errorsAtStart = _diags.ErrorCount;
        Usings(unit);
        // Top-level statements precede the namespace and type declarations of their file.
        // Like C#, only the first statement after a declaration is reported (CS8803)
        bool afterDeclaration = false;
        bool misplacedReported = false;
        while (Cur.Kind != TokenKind.End)
        {
            int before = _i;
            if (IsTopLevelStatementStart())
            {
                int pos = Cur.Pos;
                unit.Add2(Statement());
                // A token that starts no statement is only a syntax error, not a misplaced statement
                if (_i == before) Advance();
                else if (afterDeclaration && !misplacedReported)
                {
                    _diags.Error("CS8803", "Top-level statements must precede namespace and type declarations.", _file, pos);
                    misplacedReported = true;
                }
                continue;
            }
            var m = NamespaceMember();
            if (m != null)
            {
                unit.Add(m);
                afterDeclaration = true;
            }
            if (_i == before)
            {
                Error("CS1022", "Type or namespace definition, or end-of-file expected");
                Advance();
            }
        }
        return Done(unit);
    }

    // Using: Text = name
    private void Usings(Node into)
    {
        while (IsKw("using") || IsContextual("global") && IsKwAt(1, "using"))
        {
            int pos = Cur.Pos;
            bool isGlobal = false;
            if (IsContextual("global"))
            {
                Advance();
                Unsupported(Refusal.Syntax("global using", Reason.Semantic), pos);
                isGlobal = true;
            }
            Advance();
            // using static T; (Value = 1): static members and nested types of T can be looked up by name
            bool isStatic = AcceptKw("static");
            Node? alias = null;
            if (IsIdent() && IsPAt(1, "="))
            {
                // using X = A.B;  (D = alias)
                alias = N(NodeKind.Name);
                alias.Text = Advance().Text;
                Advance();
            }
            var u = NAt(NodeKind.Using, pos);
            u.D = alias;
            u.Text = QualifiedName();
            if (isStatic) u.Value = 1;
            // global using (Flags = 1) applies to all files (--ref provides .NET's implicit usings)
            if (isGlobal) u.Flags = 1;
            if (alias != null && IsP("<"))
            {
                Unsupported(Refusal.Syntax("generic using alias", Reason.Semantic), Cur.Pos);
                SkipBalanced("<", ">");
            }
            Expect(";");
            into.Add(Done(u));
        }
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

    // Namespace: Text = name, List = members, file-scoped if Value = 1
    private Node? NamespaceMember()
    {
        if (IsKw("namespace"))
        {
            var ns = N(NodeKind.Namespace);
            Advance();
            ns.Text = QualifiedName();
            if (Accept(";"))
            {
                ns.Value = 1;
                Usings(ns);
                while (Cur.Kind != TokenKind.End)
                {
                    int before = _i;
                    var m = NamespaceMember();
                    if (m != null) ns.Add(m);
                    if (_i == before)
                    {
                        Error("CS1022", "Type or namespace definition, or end-of-file expected");
                        Advance();
                    }
                }
                return Done(ns);
            }
            Expect("{");
            Usings(ns);
            while (!IsP("}") && Cur.Kind != TokenKind.End)
            {
                int before = _i;
                var m = NamespaceMember();
                if (m != null) ns.Add(m);
                if (_i == before)
                {
                    Error("CS1022", "Type or namespace definition, or end-of-file expected");
                    Advance();
                }
            }
            Expect("}");
            // The optional ';' after the body belongs to the declaration, so it is not a top-level statement
            Accept(";");
            return Done(ns);
        }
        var attrs = Attributes();
        int pos = Cur.Pos;
        int mods = Modifiers();
        if (IsTypeDeclStart()) return TypeDecl(pos, mods, attrs);
        // Top-level statements are not in the subset
        if (Cur.Kind != TokenKind.End)
        {
            // Semantic: C# rejects a statement here
            Unsupported(Refusal.Syntax("top-level statement", Reason.Semantic), Cur.Pos);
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

    // Attribute: Text = name, List = argument expressions
    private List<Node>? Attributes()
    {
        List<Node>? result = null;
        while (IsP("["))
        {
            Advance();
            // Attribute target (`[return: X]`, `[field: X]`; return is a reserved word)
            if (Cur.Kind == TokenKind.Ident && IsPAt(1, ":"))
            {
                Advance();
                Advance();
            }
            while (true)
            {
                var a = N(NodeKind.Attribute);
                // global:: does not affect name matching
                if (IsContextual("global") && IsPAt(1, "::"))
                {
                    Advance();
                    Advance();
                }
                a.Text = QualifiedName();
                if (Accept("("))
                {
                    while (!IsP(")") && Cur.Kind != TokenKind.End)
                    {
                        if (IsIdent() && (IsPAt(1, "=") || IsPAt(1, ":")))
                        {
                            Advance();
                            Advance();
                        }
                        a.Add(Expression());
                        if (!Accept(",")) break;
                    }
                    Expect(")");
                }
                if (result == null) result = new List<Node>();
                result.Add(Done(a));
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
            if (Cur.Kind == TokenKind.Ident)
            {
                string t = Cur.Text;
                if (Cur.IsKeyword)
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
                            if (IsKwAt(1, "struct") || PeekTok(1).Text == "partial" && IsKwAt(2, "struct"))
                            {
                                // Semantic: the escape rules of a ref struct are not checked, so C# programs it rejects would pass
                                Unsupported(Refusal.Syntax("RefStructDeclaration", Reason.Semantic), Cur.Pos);
                                Advance();
                                continue;
                            }
                            break;
                    }
                }
                else if (t == "partial" && (IsKwAt(1, "class") || IsKwAt(1, "struct") || IsKwAt(1, "interface") || IsIdentAt(1) && PeekTok(1).Text == "record" || IsKwAt(1, "void")
                    // partial method (`partial bool M();`, `partial Task<int> M();`)
                    || IsPredefTypeKeywordAt(1) || IsIdentAt(1) && PeekTok(1).Text != "record" && (IsIdentAt(2) || IsPAt(2, "<"))))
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
            if ((mods & m) != 0 && Cur.Text != "file") Error("CS1004", "Duplicate '" + Cur.Text + "' modifier");
            mods |= m;
            Advance();
        }
        return mods;
    }

    // TypeDecl: Value = DeclKinds, Text = name, Flags = modifiers, List = members, List2 = type argument names (Name),
    // List3 = base types, A = positional parameters of a record (a Node holding the list of Params in List), D = attributes (List)
    private Node TypeDecl(int pos, int mods, List<Node>? attrs)
    {
        var d = NAt(NodeKind.TypeDecl, pos);
        d.Flags = mods;
        if (attrs != null)
        {
            var holder = NAt(NodeKind.Attribute, pos);
            holder.List = attrs;
            d.D = holder;
        }
        if (IsKw("delegate"))
        {
            Unsupported(Refusal.Declaration("DelegateDeclaration", Reason.Semantic), Cur.Pos);
            Advance();
            d.Value = DeclKinds.Class;
            d.Text = "";
            // Return type, name, parameters (names are kept for the out-parameter diagnostic and type-checking diagnostics)
            int save = _i;
            var ret = TryType(true);
            if (ret != null && IsIdent())
            {
                d.Text = ExpectIdent();
                d.Flags |= Mods.Delegate;
                // C = return type, List2 = type argument names (treated as a delegate type outside the declaration)
                d.C = ret;
                if (Accept("<"))
                {
                    while (true)
                    {
                        AcceptKw("in");
                        AcceptKw("out");
                        var tp = N(NodeKind.Name);
                        tp.Text = ExpectIdent();
                        d.Add2(Done(tp));
                        if (!Accept(",")) break;
                    }
                    Expect(">");
                }
                if (IsP("("))
                {
                    var plist = N(NodeKind.Param);
                    ParamList(plist);
                    d.B = plist;
                }
            }
            else _i = save;
            while (!IsP(";") && Cur.Kind != TokenKind.End) Advance();
            Accept(";");
            return Done(d);
        }
        if (IsContextual("record"))
        {
            Advance();
            if (AcceptKw("struct")) d.Value = DeclKinds.RecordStruct;
            else
            {
                AcceptKw("class");
                d.Value = DeclKinds.RecordClass;
            }
        }
        else if (AcceptKw("class")) d.Value = DeclKinds.Class;
        else if (AcceptKw("struct")) d.Value = DeclKinds.Struct;
        else if (AcceptKw("interface")) d.Value = DeclKinds.Interface;
        else if (AcceptKw("enum")) d.Value = DeclKinds.Enum;
        d.Text = ExpectIdent();
        if (IsP("<"))
        {
            Advance();
            while (true)
            {
                // Variance (in / out) can be written only on interface type arguments. It is kept in the Flags of the type parameter (Mods.In / Mods.Out):
                // the runtime has no variance, so a type test to a variant interface is left out (SubsetChecks)
                int vpos = Cur.Pos;
                int variance = 0;
                if (AcceptKw("in")) variance = Mods.In;
                else if (AcceptKw("out")) variance = Mods.Out;
                if (variance != 0 && d.Value != DeclKinds.Interface) _diags.Error("CS1960", "Invalid variance modifier. Only interface and delegate type parameters can be specified as variant", _file, vpos);
                var tp = N(NodeKind.Name);
                tp.Flags = variance;
                tp.Text = ExpectIdent();
                d.Add2(Done(tp));
                if (!Accept(",")) break;
            }
            Expect(">");
        }
        if (IsP("("))
        {
            var plist = N(NodeKind.Param);
            ParamList(plist);
            d.A = plist;
        }
        if (Accept(":"))
        {
            while (true)
            {
                var bt = Type();
                // Arguments to a record's base are included in the inheritance (ClassInheritance) diagnostic
                if (IsP("(")) SkipBalanced("(", ")");
                d.Add3(bt);
                if (!Accept(",")) break;
            }
        }
        Constraints(d.List2);
        if (d.Value == DeclKinds.Enum)
        {
            Expect("{");
            while (!IsP("}") && Cur.Kind != TokenKind.End)
            {
                Attributes();
                var em = N(NodeKind.EnumMember);
                em.Text = ExpectIdent();
                if (Accept("=")) em.A = Expression();
                d.Add(Done(em));
                if (!Accept(",")) break;
            }
            Expect("}");
            Accept(";");
            return Done(d);
        }
        if (Accept(";")) return Done(d);
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            int before = _i;
            var m = Member(d);
            if (m != null) d.Add(m);
            if (_i == before)
            {
                Error("CS1519", "Invalid token '" + Cur.Text + "' in class, record, struct, or interface member declaration");
                Advance();
            }
        }
        Expect("}");
        Accept(";");
        return Done(d);
    }

    // where T : A, B, class, struct, new(). Constraint types go into the List of the type argument's Name,
    // and class / struct / new() go into bits of Value (1 / 2 / 4)
    private void Constraints(List<Node>? typeParams)
    {
        while (IsContextual("where"))
        {
            Advance();
            string name = ExpectIdent();
            Expect(":");
            Node? target = null;
            if (typeParams != null)
            {
                foreach (var tp in typeParams)
                {
                    if (tp.Text == name) target = tp;
                }
            }
            if (target == null) Error("CS0699", "'" + name + "' does not define type parameter");
            while (true)
            {
                if (IsKw("class"))
                {
                    Advance();
                    Accept("?");
                    if (target != null) target.Value |= 1;
                }
                else if (IsKw("struct"))
                {
                    Advance();
                    if (target != null) target.Value |= 2;
                }
                else if (IsKw("new") && IsPAt(1, "("))
                {
                    Advance();
                    Advance();
                    Expect(")");
                    if (target != null) target.Value |= 4;
                }
                else if (IsContextual("notnull") || IsContextual("unmanaged") || IsKw("default"))
                {
                    Advance();
                }
                else
                {
                    var ct = Type();
                    if (target != null) target.Add(ct);
                }
                if (!Accept(",")) break;
            }
        }
    }

    private void SkipBalanced(string open, string close)
    {
        int depth = 0;
        while (Cur.Kind != TokenKind.End)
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

    private static string ExpressionSyntaxName(string keyword)
    {
        switch (keyword)
        {
            case "sizeof": return "SizeOfExpression";
            case "stackalloc": return "StackAllocArrayCreationExpression";
            case "delegate": return "AnonymousMethodExpression";
            case "throw": return "ThrowExpression";
            case "ref": return "RefExpression";
        }
        return keyword;
    }

    private Node? Member(Node owner)
    {
        var attrs = Attributes();
        int pos = Cur.Pos;
        int mods = Modifiers();
        if (IsTypeDeclStart() && !(IsKw("delegate") && IsPAt(1, "(")))
        {
            return TypeDecl(pos, mods, attrs);
        }
        // constructor
        if (IsIdent() && Cur.Text == owner.Text && IsPAt(1, "("))
        {
            var c = NAt(NodeKind.Ctor, pos);
            c.Flags = mods;
            c.Text = Advance().Text;
            ParamList(c);
            if (IsP(":"))
            {
                // The position of the initializer is the `:` (same as Roslyn's ConstructorInitializer)
                var init = N(NodeKind.Call);
                Advance();
                if (AcceptKw("this")) init.Text = "this";
                else if (AcceptKw("base")) init.Text = "base";
                else Error("CS1018", "Keyword 'this' or 'base' expected");
                Arguments(init);
                c.D = Done(init);
            }
            MethodBody(c);
            return Done(c);
        }
        if (IsP("~"))
        {
            // Runtime: the GC has no finalization
            Unsupported(Refusal.Syntax("DestructorDeclaration", Reason.Runtime), Cur.Pos);
            Advance();
            ExpectIdent();
            var dummy = NAt(NodeKind.Method, pos);
            ParamList(dummy);
            MethodBody(dummy);
            return null;
        }
        if ((mods & (Mods.Implicit | Mods.Explicit)) != 0 && IsKw("operator"))
        {
            Unsupported(Refusal.Declaration("ConversionOperatorDeclaration", Reason.Semantic), pos);
            Advance();
            Type();
            var dummy = NAt(NodeKind.OperatorDecl, pos);
            ParamList(dummy);
            MethodBody(dummy);
            return null;
        }
        if (mods != 0 && (mods & Mods.Event) != 0)
        {
            // Runtime: a delegate is one closure, with no multicast
            Unsupported(Refusal.Declaration("EventDeclaration", Reason.Runtime), pos);
            // Field form (`event D E;`, `event D E = x;`) or the form with an add / remove block
            while (!IsP(";") && !IsP("}") && Cur.Kind != TokenKind.End)
            {
                if (IsP("{"))
                {
                    SkipBalanced("{", "}");
                    return null;
                }
                if (IsP("(")) SkipBalanced("(", ")");
                else Advance();
            }
            Accept(";");
            return null;
        }
        // ref return (outside the subset; the type is read without ref)
        if (IsKw("ref"))
        {
            // Runtime: IL has no managed references
            Unsupported(Refusal.Syntax("RefType", Reason.Runtime), Cur.Pos);
            Advance();
            AcceptKw("readonly");
        }
        var type = Type();
        if (IsKw("operator"))
        {
            var op = NAt(NodeKind.OperatorDecl, pos);
            op.Flags = mods;
            op.A = type;
            Advance();
            var ot = Advance();
            op.Text = ot.Text;
            if (ot.Text == ">" && IsP(">") && !Cur.SpaceBefore)
            {
                Advance();
                op.Text = ">>";
            }
            else if (ot.Kind == TokenKind.Ident)
            {
                op.Text = ot.Text;
            }
            ParamList(op);
            MethodBody(op);
            return Done(op);
        }
        if (IsKw("this") && IsPAt(1, "["))
        {
            bool structOwner = owner.Value == DeclKinds.Struct || owner.Value == DeclKinds.RecordStruct;
            Unsupported(Refusal.Declaration(structOwner ? "StructMember(IndexerDeclaration)" : "member: IndexerDeclaration", Reason.Semantic), Cur.Pos);
            Advance();
            SkipBalanced("[", "]");
            if (IsP("{")) SkipBalanced("{", "}");
            else
            {
                while (!IsP(";") && Cur.Kind != TokenKind.End) Advance();
                Accept(";");
            }
            return null;
        }
        // Explicit interface implementation (I.M)
        int namePos = Cur.Pos;
        string name = ExpectIdent();
        // The interface name may have qualifiers and type arguments (`I<U>.F`, `A.I.M`, `IDictionary<int, T>.this[...]`)
        int ifaceSave = _i;
        if (IsP("<"))
        {
            SkipBalanced("<", ">");
            if (!IsP(".")) _i = ifaceSave;
        }
        if (IsP(".") && (IsIdentAt(1) || IsKwAt(1, "this")))
        {
            Unsupported(Refusal.Declaration("ExplicitInterfaceImplementation", Reason.Semantic), namePos);
            string iface = name;
            while (IsP(".") && (IsIdentAt(1) || IsKwAt(1, "this")))
            {
                Advance();
                if (IsKw("this"))
                {
                    // Explicitly implemented indexer: skip it
                    Advance();
                    if (IsP("[")) SkipBalanced("[", "]");
                    if (IsP("{")) SkipBalanced("{", "}");
                    else
                    {
                        while (!IsP(";") && Cur.Kind != TokenKind.End) Advance();
                        Accept(";");
                    }
                    return null;
                }
                name = ExpectIdent();
                if (IsP("<") && !IsGenericMethodStart())
                {
                    SkipBalanced("<", ">");
                }
                if (IsP(".")) iface = iface + "." + name;
            }
            // Use a name that does not collide with an ordinary member of the same name (it cannot be used in calls; the declaration is outside the subset)
            name = iface + "." + name;
        }
        if (IsP("(") || IsP("<"))
        {
            var m = NAt(NodeKind.Method, pos);
            m.Flags = mods;
            m.A = type;
            m.Text = name;
            if (attrs != null)
            {
                var holder = NAt(NodeKind.Attribute, pos);
                holder.List = attrs;
                m.D = holder;
            }
            if (Accept("<"))
            {
                while (true)
                {
                    var tp = N(NodeKind.Name);
                    tp.Text = ExpectIdent();
                    m.Add2(Done(tp));
                    if (!Accept(",")) break;
                }
                Expect(">");
            }
            ParamList(m);
            Constraints(m.List2);
            MethodBody(m);
            return Done(m);
        }
        if (IsP("{") || IsP("=>") && !(mods != 0 && false))
        {
            if (IsP("=>"))
            {
                // Expression-bodied property
                var p = NAt(NodeKind.Property, pos);
                p.Flags = mods;
                p.A = type;
                p.Text = name;
                // Value = 1: expression-bodied property (the form without an accessor list)
                p.Value = 1;
                Advance();
                var get = N(NodeKind.Accessor);
                get.Text = "get";
                get.B = Expression();
                p.B = Done(get);
                Expect(";");
                return Done(p);
            }
            var prop = NAt(NodeKind.Property, pos);
            prop.Flags = mods;
            prop.A = type;
            prop.Text = name;
            Advance();
            while (!IsP("}") && Cur.Kind != TokenKind.End)
            {
                Attributes();
                int amods = Modifiers();
                var acc = N(NodeKind.Accessor);
                acc.Flags = amods;
                acc.Text = Cur.Text;
                if (IsContextual("get")) prop.B = acc;
                else if (IsContextual("set") || IsContextual("init")) prop.C = acc;
                else
                {
                    Error("CS1014", "A get or set accessor expected");
                    Advance();
                    continue;
                }
                Advance();
                if (IsP("{")) acc.A = Block();
                else if (Accept("=>"))
                {
                    acc.B = Expression();
                    Expect(";");
                }
                else Expect(";");
                Done(acc);
            }
            Expect("}");
            if (Accept("="))
            {
                prop.D = VariableInitializer();
                Expect(";");
            }
            return Done(prop);
        }
        // field
        var f = NAt(NodeKind.Field, pos);
        f.Flags = mods;
        f.A = type;
        if (attrs != null)
        {
            var holder = NAt(NodeKind.Attribute, pos);
            holder.List = attrs;
            f.D = holder;
        }
        var first = NAt(NodeKind.VarDeclarator, namePos);
        first.Text = name;
        if (Accept("=")) first.A = VariableInitializer();
        f.Add(Done(first));
        while (Accept(","))
        {
            var v = N(NodeKind.VarDeclarator);
            v.Text = ExpectIdent();
            if (Accept("=")) v.A = VariableInitializer();
            f.Add(Done(v));
        }
        Expect(";");
        return Done(f);
    }

    private Node VariableInitializer()
    {
        if (IsP("{"))
        {
            // Array initializer `int[] a = { 1, 2 }`
            var init = N(NodeKind.ArrayInit);
            Advance();
            while (!IsP("}") && Cur.Kind != TokenKind.End)
            {
                init.Add(VariableInitializer());
                if (!Accept(",")) break;
            }
            Expect("}");
            return Done(init);
        }
        return Expression();
    }

    // Body of a method / ctor: B = Block, C = expression body
    private void MethodBody(Node m)
    {
        if (IsP("{")) m.B = Block();
        else if (Accept("=>"))
        {
            // A deconstruction assignment as an expression body (`=> (X, Y) = (x, y);`) is read the same as a statement body
            if (IsP("(") && IsDeconstructionStart())
            {
                var block = N(NodeKind.Block);
                var da = DeconstructTargets();
                Expect("=");
                da.A = Expression();
                block.Add(Done(da));
                Expect(";");
                m.B = Done(block);
                return;
            }
            m.C = Expression();
            Expect(";");
        }
        else Expect(";");
    }

    // Param: Text = name, A = type (may be null in a lambda), B = default value, Flags = out / ref / in / this / params
    private void ParamList(Node into)
    {
        Expect("(");
        if (!IsP(")") && Cur.Kind != TokenKind.End)
        {
            // No trailing comma: a parameter follows every comma
            while (true)
            {
                var pattrs = Attributes();
                var p = N(NodeKind.Param);
                // Attributes go in D (the compliance check looks at caller info attributes)
                if (pattrs != null)
                {
                    var holder = NAt(NodeKind.Attribute, p.Pos);
                    holder.List = pattrs;
                    p.D = holder;
                }
                while (true)
                {
                    if (AcceptKw("out")) p.Flags |= Mods.Out;
                    else if (AcceptKw("ref")) p.Flags |= Mods.Ref;
                    else if (AcceptKw("in")) p.Flags |= Mods.In;
                    else if (AcceptKw("this")) p.Flags |= Mods.This;
                    else if (AcceptKw("params")) p.Flags |= Mods.Params;
                    else if (AcceptKw("readonly")) p.Flags |= Mods.Readonly;
                    else if (IsContextual("scoped") && IsIdentAt(1)) Advance();
                    else break;
                }
                p.A = Type();
                p.Text = ExpectIdent();
                if (Accept("=")) p.B = Expression();
                into.Add(Done(p));
                if (!Accept(",")) break;
            }
        }
        Expect(")");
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

    public Node Type()
    {
        var t = TryType(false);
        if (t != null) return t;
        Error("CS1031", "Type expected");
        var err = N(NodeKind.PredefType);
        err.Text = "?";
        return err;
    }

    // When speculative = true, no diagnostics are reported; if it cannot be read as a type, returns null and restores the position
    private Node? TryType(bool speculative)
    {
        int save = _i;
        Node? t = null;
        if (IsP("("))
        {
            // Tuple type
            var tt = N(NodeKind.TupleType);
            Advance();
            while (true)
            {
                var et = TryType(speculative);
                if (et == null)
                {
                    _i = save;
                    return null;
                }
                var elem = NAt(NodeKind.Param, et.Pos);
                elem.A = et;
                if (IsIdent()) elem.Text = Advance().Text;
                tt.Add(elem);
                if (!Accept(",")) break;
            }
            if (!IsP(")") || tt.Count < 2)
            {
                _i = save;
                return null;
            }
            Advance();
            t = Done(tt);
        }
        else if (Cur.Kind == TokenKind.Ident && Cur.IsKeyword && IsPredefTypeName(Cur.Text))
        {
            t = N(NodeKind.PredefType);
            t.Text = Advance().Text;
            Done(t);
        }
        else if (IsIdent())
        {
            // global::X is looked up from the global namespace (Value = 1 on the innermost TypeName)
            bool rooted = false;
            if (IsContextual("global") && IsPAt(1, "::") && IsIdentAt(2))
            {
                Advance();
                Advance();
                rooted = true;
            }
            Node? alias = null;
            if (!rooted && IsPAt(1, "::") && IsIdentAt(2))
            {
                // A name qualified with a using alias (`S::Socket`, outside the subset). Read the same as `S.Socket`
                if (!speculative) Unsupported(Refusal.Declaration("AliasQualifiedName", Reason.Semantic), Cur.Pos);
                alias = N(NodeKind.TypeName);
                alias.Text = Advance().Text;
                Done(alias);
                Advance();
            }
            t = SimpleTypeName(speculative);
            if (t == null)
            {
                _i = save;
                return null;
            }
            if (rooted) t.Value = 1;
            if (alias != null) t.A = alias;
            while (IsP(".") && IsIdentAt(1))
            {
                Advance();
                var q = SimpleTypeName(speculative);
                if (q == null)
                {
                    _i = save;
                    return null;
                }
                q.A = t;
                t = q;
            }
        }
        else
        {
            return null;
        }
        // C# reads void without a suffix (it is valid only as a return type), so `void? F()` and `void[] F()` are syntax errors at the suffix
        if (t.Kind == NodeKind.PredefType && t.Text == "void") return t;
        // Suffixes: ? and []
        while (true)
        {
            // As in C#, a nullable type takes no second ?, so `int? ?` is a syntax error at the second ?
            if (IsP("?") && t.Kind == NodeKind.NullableType) break;
            if (IsP("?") && !speculative)
            {
                var n = NAt(NodeKind.NullableType, t.Pos);
                Advance();
                n.A = t;
                t = Done(n);
            }
            else if (IsP("?") && speculative)
            {
                // Distinguish from the expression `a ? b : c`: as in C#, the ? is the conditional operator only when its operand can follow.
                // An identifier (`T? name`) and [ (`T?[]`) can start an operand, but are read as following a nullable type
                var nx = PeekTok(1);
                bool ok = nx.Kind == TokenKind.Ident && !nx.IsKeyword || nx.Kind == TokenKind.Punct && nx.Text == "[" || !CanStartExpression(nx);
                if (!ok) break;
                var n = NAt(NodeKind.NullableType, t.Pos);
                Advance();
                n.A = t;
                t = Done(n);
            }
            else if (IsP("[") && IsPAt(1, "]"))
            {
                var a = NAt(NodeKind.ArrayType, t.Pos);
                Advance();
                Advance();
                a.A = t;
                t = Done(a);
            }
            else if (IsP("[") && IsPAt(1, ","))
            {
                // Multidimensional array type (Value = 2). Reported as TCS1001 when the type is resolved (type arguments are read by lookahead, so it is not reported here)
                var a = NAt(NodeKind.ArrayType, t.Pos);
                SkipBalanced("[", "]");
                a.A = t;
                a.Value = 2;
                t = Done(a);
            }
            else break;
        }
        return t;
    }

    // Whether C# can read the token as the first token of an expression
    private static bool CanStartExpression(Token t)
    {
        switch (t.Kind)
        {
            case TokenKind.End:
                return false;
            case TokenKind.Ident:
                if (!t.IsKeyword) return true;
                if (IsPredefTypeName(t.Text)) return t.Text != "void";
                switch (t.Text)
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
                switch (t.Text)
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

    // TypeName: Text = name, List = type arguments, A = qualifier (the outer name)
    private Node? SimpleTypeName(bool speculative)
    {
        var n = N(NodeKind.TypeName);
        n.Text = Advance().Text;
        // A generic type without type arguments (`typeof(X<>)`, `typeof(D<,>)`). It can only be written inside typeof, and typeof is outside the subset
        if (IsP("<") && (IsPAt(1, ">") || IsPAt(1, ",")))
        {
            Advance();
            while (IsP(",")) Advance();
            Expect(">");
            return Done(n);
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
                n.Add(arg);
                if (!Accept(",")) break;
            }
            if (ok && IsP(">")) Advance();
            else if (ok && IsP(">="))
            {
                ok = false;
            }
            else ok = false;
            if (!ok)
            {
                if (speculative) return null;
                _i = save;
                n.List = null;
                Error("CS1003", "Syntax error, '>' expected");
            }
        }
        return Done(n);
    }

    // ---- Statements ----

    // Block: List = statements
    private Node Block()
    {
        var b = N(NodeKind.Block);
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            int before = _i;
            b.Add(Statement());
            if (_i == before)
            {
                Error("CS1513", "} expected");
                Advance();
            }
        }
        Expect("}");
        return Done(b);
    }

    private Node Statement()
    {
        int pos = Cur.Pos;
        if (IsP("{")) return Block();
        if (IsP(";"))
        {
            var e = N(NodeKind.Empty);
            Advance();
            return Done(e);
        }
        if (Cur.Kind == TokenKind.Ident && Cur.IsKeyword)
        {
            switch (Cur.Text)
            {
                case "if": return IfStatement();
                case "while":
                    {
                        // While: A = condition, B = body
                        var w = N(NodeKind.While);
                        Advance();
                        Expect("(");
                        w.A = Expression();
                        Expect(")");
                        w.B = EmbeddedStatement();
                        return Done(w);
                    }
                case "do":
                    {
                        // DoWhile: A = condition, B = body
                        var d = N(NodeKind.DoWhile);
                        Advance();
                        d.B = EmbeddedStatement();
                        ExpectKw("while");
                        Expect("(");
                        d.A = Expression();
                        Expect(")");
                        Expect(";");
                        return Done(d);
                    }
                case "for": return ForStatement();
                case "foreach": return ForeachStatement();
                case "break":
                    {
                        var b = N(NodeKind.Break);
                        Advance();
                        Expect(";");
                        return Done(b);
                    }
                case "continue":
                    {
                        var c = N(NodeKind.Continue);
                        Advance();
                        Expect(";");
                        return Done(c);
                    }
                case "return":
                    {
                        // Return: A = value
                        var r = N(NodeKind.Return);
                        Advance();
                        if (!IsP(";")) r.A = Expression();
                        Expect(";");
                        return Done(r);
                    }
                case "switch":
                    if (!IsSwitchExpressionStatement()) return SwitchStatement();
                    break;
                case "throw":
                case "try":
                case "goto":
                case "lock":
                case "using":
                case "fixed":
                case "unsafe":
                case "checked":
                case "unchecked":
                case "yield":
                    if (Cur.Text == "checked" || Cur.Text == "unchecked")
                    {
                        if (IsPAt(1, "(")) break;
                    }
                    return UnsupportedStatement(Cur.Text);
                case "const":
                    {
                        Advance();
                        var decl = LocalDeclaration(true);
                        Expect(";");
                        return decl;
                    }
            }
        }
        // A labeled statement (`done: ...`, a goto target): report the label and read the statement
        if (Cur.Kind == TokenKind.Ident && !Cur.IsKeyword && IsPAt(1, ":"))
        {
            Unsupported(Refusal.Syntax("LabeledStatement", Reason.Semantic), pos);
            Advance();
            Advance();
            if (IsP("}")) return Done(N(NodeKind.Empty));
            return Statement();
        }
        // scoped local (a lifetime annotation for ref structs)
        if (IsContextual("scoped") && (IsIdentAt(1) || IsKwAt(1, "ref")))
        {
            // Runtime: IL has no managed references
            Unsupported(Refusal.Syntax("ScopedType", Reason.Runtime), pos);
            Advance();
            return Statement();
        }
        if (IsContextual("yield") && (IsKwAt(1, "return") || IsKwAt(1, "break"))) return UnsupportedStatement("yield");
        if (IsContextual("await")) return UnsupportedStatement("await");
        // ref local (outside the subset; the type is read without ref)
        if (IsKw("ref") && !IsPAt(1, "("))
        {
            int save = _i;
            int refPos = Cur.Pos;
            Advance();
            AcceptKw("readonly");
            if (IsLocalDeclarationStart())
            {
                // Runtime: IL has no managed references
                Unsupported(Refusal.Syntax("RefType", Reason.Runtime), refPos);
                var decl = LocalDeclaration(false);
                Expect(";");
                return decl;
            }
            _i = save;
        }
        // static / async local function (skip the modifiers and report it the same as the declaration).
        // A local variable takes neither modifier (C# has no static local), so each is CS0106 there
        if ((IsKw("static") || IsContextual("async")) && !IsPAt(1, "."))
        {
            int save = _i;
            var modifiers = new List<Token>();
            while (IsKw("static") || IsContextual("async")) modifiers.Add(Advance());
            if (IsLocalDeclarationStart())
            {
                var decl = LocalDeclaration(false);
                if (decl.Kind == NodeKind.LocalDecl)
                {
                    foreach (var m in modifiers) _diags.Error("CS0106", "The modifier '" + m.Text + "' is not valid for this item", _file, m.Pos);
                }
                return decl;
            }
            _i = save;
        }
        // Local function / declaration / expression
        if (IsContextual("var") && IsPAt(1, "("))
        {
            // var (a, (b, c)) = ...: a deconstruction assignment that declares every name with var
            var varTok = Cur;
            Advance();
            var da = VarDeconstructTargets(varTok);
            Expect("=");
            da.A = Expression();
            Expect(";");
            return Done(da);
        }
        if (IsP("(") && IsDeconstructionStart())
        {
            var da = DeconstructTargets();
            Expect("=");
            da.A = Expression();
            Expect(";");
            return Done(da);
        }
        if (IsLocalDeclarationStart())
        {
            var decl = LocalDeclaration(false);
            if (decl.Kind == NodeKind.Unsupported) return decl;
            Expect(";");
            return decl;
        }
        var es = N(NodeKind.ExprStmt);
        es.A = Expression();
        Expect(";");
        return Done(es);
    }

    private bool IsSwitchExpressionStatement() => false;

    // The ( ... , ... ) = form (deconstruction assignment)
    private bool IsDeconstructionStart()
    {
        int depth = 0;
        int j = _i;
        bool comma = false;
        while (j < _toks.Count)
        {
            var t = _toks[j];
            if (t.Kind == TokenKind.End) return false;
            if (t.Kind == TokenKind.Punct)
            {
                if (t.Text == "(") depth++;
                else if (t.Text == "," && depth == 1) comma = true;
                else if (t.Text == ")")
                {
                    depth--;
                    if (depth == 0)
                    {
                        var nx = _toks[j + 1];
                        return comma && nx.Kind == TokenKind.Punct && nx.Text == "=";
                    }
                }
                else if (t.Text == ";" || t.Text == "{" || t.Text == "}") return false;
            }
            j++;
        }
        return false;
    }

    // List of deconstruction targets: expressions, typed declarations (int x / var x), _, nested ( ... )
    private Node DeconstructTargets()
    {
        var n = N(NodeKind.DeconstructAssign);
        Expect("(");
        if (!IsP(")") && Cur.Kind != TokenKind.End)
        {
            // No trailing comma: a target follows every comma
            while (true)
            {
                if (IsP("(") && IsNestedTargetList())
                {
                    n.Add(DeconstructTargets());
                }
                else if (IsIdent() && Cur.Text == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                {
                    var d = N(NodeKind.PatDiscard);
                    Advance();
                    n.Add(Done(d));
                }
                else if (IsOutDeclaration())
                {
                    var d = N(NodeKind.PatDecl);
                    d.A = Type();
                    d.Text = ExpectIdent();
                    n.Add(Done(d));
                }
                else n.Add(Expression());
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        return Done(n);
    }

    // The var (a, b) form (Roslyn's declaration expression, not tuple syntax) has Text = "var"
    private Node VarDeconstructTargets(Token varTok)
    {
        var n = N(NodeKind.DeconstructAssign);
        n.Text = "var";
        Expect("(");
        if (!IsP(")") && Cur.Kind != TokenKind.End)
        {
            // No trailing comma: a target follows every comma
            while (true)
            {
                if (IsP("(")) n.Add(VarDeconstructTargets(varTok));
                else if (IsIdent() && Cur.Text == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                {
                    var d = N(NodeKind.PatDiscard);
                    Advance();
                    n.Add(Done(d));
                }
                else
                {
                    var d = N(NodeKind.PatDecl);
                    var vt = N(NodeKind.TypeName);
                    vt.Text = "var";
                    d.A = vt;
                    d.Text = ExpectIdent();
                    n.Add(Done(d));
                }
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        return Done(n);
    }

    // Whether it is a nested deconstruction target ((a, b), c) (rather than a parenthesized expression)
    private bool IsNestedTargetList()
    {
        int depth = 0;
        int j = _i;
        bool comma = false;
        while (j < _toks.Count)
        {
            var t = _toks[j];
            if (t.Kind == TokenKind.End) return false;
            if (t.Kind == TokenKind.Punct)
            {
                if (t.Text == "(") depth++;
                else if (t.Text == ")")
                {
                    depth--;
                    if (depth == 0) return comma;
                }
                else if (t.Text == "," && depth == 1) comma = true;
            }
            j++;
        }
        return false;
    }

    // Names of statements outside the subset (matching Roslyn's SyntaxKind names)
    private string StatementSyntaxName(string what)
    {
        switch (what)
        {
            case "using": return IsPAt(1, "(") ? "UsingStatement" : "UsingDeclaration";
            case "yield": return IsKwAt(1, "break") ? "YieldBreakStatement" : "YieldReturnStatement";
            case "await": return "AwaitExpression";
            case "try": return "TryStatement";
            case "throw": return "ThrowStatement";
            case "goto": return "GotoStatement";
            case "lock": return "LockStatement";
            case "fixed": return "FixedStatement";
            case "unsafe": return "UnsafeStatement";
            case "checked": return "CheckedStatement";
            case "unchecked": return "UncheckedStatement";
        }
        return what;
    }

    // Exceptions, tasks, monitors and pointers are not in the runtime (no exceptions: where .NET throws, the program faults). The others are not implemented
    private static Reason StatementReason(string what)
    {
        switch (what)
        {
            case "await":
            case "try":
            case "throw":
            case "lock":
            case "fixed":
            case "unsafe":
                return Reason.Runtime;
        }
        return Reason.Semantic;
    }

    private Node UnsupportedStatement(string what)
    {
        var u = N(NodeKind.Unsupported);
        u.Text = what;
        Unsupported(Refusal.Syntax(StatementSyntaxName(what), StatementReason(what)), Cur.Pos);
        // The try block is read (syntax outside the subset inside it is reported too). It is not kept in the tree
        if (what == "try" && IsPAt(1, "{"))
        {
            Advance();
            Block();
            while (IsKw("catch"))
            {
                Advance();
                if (IsP("(")) SkipBalanced("(", ")");
                if (IsContextual("when"))
                {
                    Advance();
                    if (IsP("(")) SkipBalanced("(", ")");
                }
                if (!IsP("{")) break;
                Block();
            }
            if (IsKw("finally"))
            {
                Advance();
                if (IsP("{")) Block();
            }
            return Done(u);
        }
        // Skip to the end of the statement
        int depth = 0;
        while (Cur.Kind != TokenKind.End)
        {
            if (IsP("{")) depth++;
            else if (IsP("}"))
            {
                if (depth == 0) break;
                depth--;
                if (depth == 0)
                {
                    Advance();
                    if (IsKw("catch") || IsKw("finally"))
                    {
                        while (!IsP("{") && Cur.Kind != TokenKind.End) Advance();
                        continue;
                    }
                    break;
                }
            }
            else if (IsP(";") && depth == 0)
            {
                Advance();
                break;
            }
            Advance();
        }
        return Done(u);
    }

    private bool IsLocalDeclarationStart()
    {
        if (!(Cur.Kind == TokenKind.Ident || IsP("("))) return false;
        if (Cur.Kind == TokenKind.Ident && Cur.IsKeyword && !IsPredefTypeName(Cur.Text)) return false;
        int save = _i;
        var t = TryType(true);
        bool result = false;
        if (t != null && IsIdent())
        {
            var nx = PeekTok(1);
            result = nx.Kind == TokenKind.Punct && (nx.Text == "=" || nx.Text == ";" || nx.Text == "," || nx.Text == "(");
            if (nx.Kind == TokenKind.Ident && nx.Text == "in" && nx.IsKeyword) result = true;
            // Generic local function (`T M<T>(T a) => a;`)
            if (!result && nx.Kind == TokenKind.Punct && nx.Text == "<")
            {
                Advance();
                SkipBalanced("<", ">");
                result = IsP("(");
            }
        }
        _i = save;
        return result;
    }

    // LocalDecl: A = type, List = VarDeclarator, Flags = const
    private Node LocalDeclaration(bool isConst)
    {
        var d = N(NodeKind.LocalDecl);
        if (isConst) d.Flags = Mods.Const;
        d.A = Type();
        int namePos = Cur.Pos;
        string name = ExpectIdent();
        List<Node>? localTypeParams = null;
        if (IsP("<"))
        {
            // Type arguments of a generic local function (Name in List2)
            localTypeParams = new List<Node>();
            Advance();
            while (true)
            {
                var tp = N(NodeKind.Name);
                tp.Text = ExpectIdent();
                localTypeParams.Add(Done(tp));
                if (!Accept(",")) break;
            }
            Expect(">");
        }
        if (IsP("("))
        {
            // local function
            Unsupported(Refusal.Syntax("LocalFunctionStatement", Reason.Semantic), namePos);
            var dummy = N(NodeKind.Method);
            dummy.Text = name;
            dummy.A = d.A;
            dummy.List2 = localTypeParams;
            ParamList(dummy);
            Constraints(dummy.List2);
            MethodBody(dummy);
            var u = NAt(NodeKind.Unsupported, namePos);
            u.Text = "local function";
            // The body is bound only for the subset check (it is not emitted)
            u.A = dummy;
            return Done(u);
        }
        var first = NAt(NodeKind.VarDeclarator, namePos);
        first.Text = name;
        if (Accept("=")) first.A = VariableInitializer();
        d.Add(Done(first));
        while (Accept(","))
        {
            var v = N(NodeKind.VarDeclarator);
            v.Text = ExpectIdent();
            if (Accept("=")) v.A = VariableInitializer();
            d.Add(Done(v));
        }
        return Done(d);
    }

    private Node EmbeddedStatement() => Statement();

    // If: A = condition, B = then, C = else
    private Node IfStatement()
    {
        var n = N(NodeKind.If);
        Advance();
        Expect("(");
        n.A = Expression();
        Expect(")");
        n.B = EmbeddedStatement();
        if (AcceptKw("else")) n.C = EmbeddedStatement();
        return Done(n);
    }

    // For: List = initializers (LocalDecl or ExprStmt), A = condition, List2 = update expressions, B = body
    private Node ForStatement()
    {
        var n = N(NodeKind.For);
        Advance();
        Expect("(");
        if (!IsP(";"))
        {
            if (IsLocalDeclarationStart()) n.Add(LocalDeclaration(false));
            else
            {
                while (true)
                {
                    var es = N(NodeKind.ExprStmt);
                    es.A = Expression();
                    n.Add(Done(es));
                    if (!Accept(",")) break;
                }
            }
        }
        Expect(";");
        if (!IsP(";")) n.A = Expression();
        Expect(";");
        if (!IsP(")"))
        {
            while (true)
            {
                n.Add2(Expression());
                if (!Accept(",")) break;
            }
        }
        Expect(")");
        n.B = EmbeddedStatement();
        return Done(n);
    }

    // Foreach: A = type, Text = variable name, B = collection, C = body. List = deconstruction names (var (k, v))
    private Node ForeachStatement()
    {
        var n = N(NodeKind.Foreach);
        Advance();
        Expect("(");
        if (IsContextual("var") && IsPAt(1, "(") || IsP("(") && IsNestedTargetList())
        {
            // foreach (var (a, b) in ...) / foreach ((int a, int b) in ...): the type is in A of each Name (null for var). The var form has Text = "(var)"
            if (IsContextual("var"))
            {
                Advance();
                n.Text = "(var)";
            }
            Advance();
            while (true)
            {
                var nm = N(NodeKind.Name);
                if (IsIdent() && (IsPAt(1, ",") || IsPAt(1, ")"))) nm.Text = Advance().Text;
                else
                {
                    nm.A = Type();
                    nm.Text = ExpectIdent();
                }
                n.Add(Done(nm));
                if (!Accept(",")) break;
            }
            Expect(")");
        }
        else
        {
            n.A = Type();
            n.Text = ExpectIdent();
        }
        ExpectKw("in");
        n.B = Expression();
        Expect(")");
        n.C = EmbeddedStatement();
        return Done(n);
    }

    // Switch: A = expression, List = SwitchSection. SwitchSection: List = labels, List2 = statements.
    // CaseLabel: A = pattern, B = when. DefaultLabel
    private Node SwitchStatement()
    {
        var n = N(NodeKind.Switch);
        Advance();
        Expect("(");
        n.A = Expression();
        Expect(")");
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            var sec = N(NodeKind.SwitchSection);
            while (IsKw("case") || IsKw("default") && IsPAt(1, ":"))
            {
                if (AcceptKw("default"))
                {
                    var dl = N(NodeKind.DefaultLabel);
                    Expect(":");
                    sec.Add(Done(dl));
                    continue;
                }
                var cl = N(NodeKind.CaseLabel);
                Advance();
                cl.A = Pattern(PatternConstant.Conditional);
                if (IsContextual("when"))
                {
                    Advance();
                    cl.B = Expression();
                }
                Expect(":");
                sec.Add(Done(cl));
            }
            if (sec.Count == 0)
            {
                Error("CS1513", "case or default expected");
                Advance();
                continue;
            }
            while (!IsKw("case") && !(IsKw("default") && IsPAt(1, ":")) && !IsP("}") && Cur.Kind != TokenKind.End)
            {
                int before = _i;
                sec.Add2(Statement());
                if (_i == before) Advance();
            }
            n.Add(Done(sec));
        }
        Expect("}");
        return Done(n);
    }

    // ---- Expressions ----

    public Node Expression()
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

    // Assign: Text = operator, A = left side, B = right side
    private Node AssignmentExpression()
    {
        if (IsLambdaStart()) return Lambda();
        var left = ConditionalExpression();
        if (Cur.Kind == TokenKind.Punct)
        {
            string op = Cur.Text;
            // `>>=` is an adjacent `>` and `>=`
            if (op == ">" && IsPAt(1, ">=") && !PeekTok(1).SpaceBefore)
            {
                var a = NAt(NodeKind.Assign, left.Pos);
                Advance();
                Advance();
                a.Text = ">>=";
                a.A = left;
                a.B = AssignmentExpression();
                return Done(a);
            }
            if (IsAssignOp(op))
            {
                var a = NAt(NodeKind.Assign, left.Pos);
                Advance();
                a.Text = op;
                a.A = left;
                if (op == "=" && IsKw("ref")) Unsupported(Refusal.Syntax("ref assignment", Reason.Runtime), Cur.Pos);
                a.B = AssignmentExpression();
                return Done(a);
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
        while (j < _toks.Count)
        {
            var t = _toks[j];
            if (t.Kind == TokenKind.End) return false;
            if (t.Kind == TokenKind.Punct)
            {
                if (t.Text == "(") depth++;
                else if (t.Text == ")")
                {
                    depth--;
                    if (depth == 0)
                    {
                        var nx = _toks[j + 1];
                        return nx.Kind == TokenKind.Punct && nx.Text == "=>";
                    }
                }
                else if (t.Text == ";" || t.Text == "{" || t.Text == "}") return false;
            }
            j++;
        }
        return false;
    }

    // Lambda: List = Params, A = expression body, B = Block
    private Node Lambda()
    {
        var l = N(NodeKind.Lambda);
        if (AcceptKw("static")) l.Flags |= Mods.Static;
        if (IsIdent())
        {
            var p = N(NodeKind.Param);
            p.Text = Advance().Text;
            l.Add(Done(p));
        }
        else
        {
            Expect("(");
            if (!IsP(")") && Cur.Kind != TokenKind.End)
            {
                // No trailing comma: a parameter follows every comma
                while (true)
                {
                    var p = N(NodeKind.Param);
                    if (AcceptKw("out")) p.Flags |= Mods.Out;
                    if (AcceptKw("ref")) p.Flags |= Mods.Ref;
                    // The type is optional: a parameter that does not start with a type is a name alone, so a missing parameter is a missing name (CS1001, as in C#)
                    if (IsP("(") || IsPredefTypeKeywordAt(0) || IsIdent() && !IsPAt(1, ",") && !IsPAt(1, ")")) p.A = Type();
                    p.Text = ExpectIdent();
                    l.Add(Done(p));
                    if (!Accept(",")) break;
                }
            }
            Expect(")");
        }
        Expect("=>");
        if (IsP("{")) l.B = Block();
        else l.A = Expression();
        return Done(l);
    }

    // Conditional: A = condition, B = true branch, C = false branch
    private Node ConditionalExpression()
    {
        var cond = NullCoalescing();
        if (IsP("?"))
        {
            var c = NAt(NodeKind.Conditional, cond.Pos);
            Advance();
            c.A = cond;
            c.B = Expression();
            Expect(":");
            c.C = Expression();
            return Done(c);
        }
        return cond;
    }

    private Node NullCoalescing()
    {
        var left = BinaryExpression(0);
        if (IsP("??"))
        {
            var b = NAt(NodeKind.Binary, left.Pos);
            Advance();
            b.Text = "??";
            b.A = left;
            b.B = NullCoalescing();
            return Done(b);
        }
        return left;
    }

    // Binary operator precedence (higher binds tighter). 0 means not a binary operator
    private int BinaryPrecedence(out string op)
    {
        op = "";
        if (Cur.Kind == TokenKind.Ident && Cur.IsKeyword)
        {
            if (Cur.Text == "is" || Cur.Text == "as")
            {
                op = Cur.Text;
                return 7;
            }
            return 0;
        }
        if (Cur.Kind != TokenKind.Punct) return 0;
        op = Cur.Text;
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
                if (IsPAt(1, ">") && !PeekTok(1).SpaceBefore)
                {
                    if (IsPAt(2, "=") && !PeekTok(2).SpaceBefore) return 0;
                    op = ">>";
                    return 8;
                }
                if (IsPAt(1, ">=") && !PeekTok(1).SpaceBefore) return 0;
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

    // Binary: Text = operator, A, B. Is: A = expression, B = pattern, Value = 1 for a type test (`x is T`). As: A = expression, B = type
    private Node BinaryExpression(int minPrec)
    {
        var left = UnaryExpression();
        while (true)
        {
            int prec = BinaryPrecedence(out var op);
            if (prec == 0 || prec <= minPrec) break;
            if (op == "is")
            {
                var isn = NAt(NodeKind.Is, left.Pos);
                Advance();
                isn.A = left;
                int right = Cur.Pos;
                isn.B = Pattern(PatternConstant.AboveRelational);
                // A type alone outside parentheses is a type test, not a pattern
                if (isn.B.Kind == NodeKind.PatType && isn.B.Pos == right) isn.Value = 1;
                left = Done(isn);
                continue;
            }
            if (op == "as")
            {
                var asn = NAt(NodeKind.As, left.Pos);
                Advance();
                asn.A = left;
                asn.B = Type();
                left = Done(asn);
                continue;
            }
            var b = NAt(NodeKind.Binary, left.Pos);
            if (op == ">>")
            {
                Advance();
                Advance();
            }
            else Advance();
            b.Text = op;
            b.A = left;
            b.B = BinaryExpression(prec);
            left = Done(b);
        }
        return left;
    }

    // Unary: Text = operator, A. PreIncDec: Text, A. Cast: A = type, B = expression
    private Node UnaryExpression()
    {
        if (Cur.Kind == TokenKind.Punct)
        {
            string op = Cur.Text;
            if (op == "+" || op == "-" || op == "!" || op == "~")
            {
                var u = N(NodeKind.Unary);
                Advance();
                u.Text = op;
                u.A = UnaryExpression();
                return Done(u);
            }
            if (op == "++" || op == "--")
            {
                var u = N(NodeKind.PreIncDec);
                Advance();
                u.Text = op;
                u.A = UnaryExpression();
                return Done(u);
            }
            if (op == "(" && IsCast(false))
            {
                var c = N(NodeKind.Cast);
                Advance();
                c.A = Type();
                Expect(")");
                c.B = UnaryExpression();
                return Done(c);
            }
            if (op == "^" || op == "&" || op == "*")
            {
                // Runtime: pointers are not in IL. Semantic: no Index (`^1`)
                Unsupported(Refusal.Syntax("unary '" + op + "'", op == "^" ? Reason.Semantic : Reason.Runtime), Cur.Pos);
                Advance();
                return UnaryExpression();
            }
        }
        if (IsContextual("await"))
        {
            // Runtime: one thread and no tasks
            Unsupported(Refusal.Syntax("AwaitExpression", Reason.Runtime), Cur.Pos);
            Advance();
            return UnaryExpression();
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
            var nx = PeekTok(1);
            bool onlyType = t.Kind == NodeKind.PredefType || t.Kind == NodeKind.NullableType && t.A!.Kind == NodeKind.PredefType || t.Kind == NodeKind.ArrayType;
            if (onlyType && !inPattern)
            {
                result = true;
            }
            else if (nx.Kind == TokenKind.Ident)
            {
                if (nx.IsKeyword) result = nx.Text != "is" && nx.Text != "as";
                else result = !inPattern || nx.Text != "and" && nx.Text != "or" && nx.Text != "when";
            }
            else if (onlyType && nx.Kind == TokenKind.Punct && (nx.Text == "+" || nx.Text == "-" || nx.Text == "&" || nx.Text == "*"))
            {
                // After a type-only `(int)` these are the unary operators of the operand (`(int)-1`)
                result = true;
            }
            else if (nx.Kind == TokenKind.IntLit || nx.Kind == TokenKind.FloatLit || nx.Kind == TokenKind.StringLit || nx.Kind == TokenKind.CharLit || nx.Kind == TokenKind.InterpString)
            {
                result = true;
            }
            else if (nx.Kind == TokenKind.Punct && (nx.Text == "(" || nx.Text == "!" || nx.Text == "~"))
            {
                result = true;
            }
        }
        _i = save;
        return result;
    }

    private Node PrimaryExpression()
    {
        // A query expression (`from x in xs ...`) is sugar lowered to Select / Where calls, which tcs does not lower. Skip to the end of the expression
        if (IsContextual("from") && IsIdentAt(1) && (IsKwAt(2, "in") || IsIdentAt(2) && IsKwAt(3, "in")))
        {
            Unsupported(Refusal.Syntax("QueryExpression", Reason.Semantic), Cur.Pos);
            var q = N(NodeKind.Unsupported);
            int depth = 0;
            while (Cur.Kind != TokenKind.End)
            {
                if (IsP("(") || IsP("[") || IsP("{")) depth++;
                else if (IsP(")") || IsP("]") || IsP("}"))
                {
                    if (depth == 0) break;
                    depth--;
                }
                else if (depth == 0 && (IsP(";") || IsP(","))) break;
                Advance();
            }
            return Done(q);
        }
        // global::X.Y in an expression is read the same as X.Y (hiding a namespace with the same name as a user type is not handled)
        if (IsContextual("global") && IsPAt(1, "::") && IsIdentAt(2))
        {
            Advance();
            Advance();
        }
        else if (IsIdent() && IsPAt(1, "::") && IsIdentAt(2))
        {
            // A name qualified with a using alias (`S::Socket.Create()`, outside the subset)
            Unsupported(Refusal.Declaration("AliasQualifiedName", Reason.Semantic), Cur.Pos);
            Advance();
            Advance();
        }
        var t = Cur;
        switch (t.Kind)
        {
            case TokenKind.IntLit:
                {
                    var n = N(NodeKind.IntLit);
                    n.Text = Advance().Text;
                    return Done(n);
                }
            case TokenKind.FloatLit:
                {
                    var n = N(NodeKind.FloatLit);
                    n.Text = Advance().Text;
                    return Done(n);
                }
            case TokenKind.StringLit:
                {
                    var n = N(NodeKind.StringLit);
                    n.Text = Advance().Text;
                    return Done(n);
                }
            case TokenKind.CharLit:
                {
                    var n = N(NodeKind.CharLit);
                    n.Value = Advance().Value;
                    return Done(n);
                }
            case TokenKind.InterpString:
                return InterpolatedString(Advance());
            case TokenKind.Punct:
                if (t.Text == "(") return ParenOrTuple();
                if (t.Text == "[") return CollectionExpression();
                break;
            case TokenKind.Ident:
                if (t.IsKeyword) return KeywordPrimary();
                {
                    // Name: Text = name, List = type arguments
                    var n = N(NodeKind.Name);
                    n.Verbatim = t.Verbatim;
                    n.Text = Advance().Text;
                    TypeArgumentsInExpression(n);
                    return Done(n);
                }
        }
        Error("CS1525", "Invalid expression term '" + t.Text + "'");
        var err = N(NodeKind.Unsupported);
        if (Cur.Kind != TokenKind.End && !IsP(";") && !IsP(")") && !IsP("}")) Advance();
        return Done(err);
    }

    // `<` in an expression: type arguments if it can be read as type arguments and is followed by a token allowed by the C# rules
    private void TypeArgumentsInExpression(Node n)
    {
        if (!IsP("<")) return;
        int save = _i;
        Advance();
        var args = new List<Node>();
        while (true)
        {
            var a = TryType(true);
            if (a == null)
            {
                _i = save;
                return;
            }
            args.Add(a);
            if (!Accept(",")) break;
        }
        if (!IsP(">"))
        {
            _i = save;
            return;
        }
        var nx = PeekTok(1);
        bool ok = false;
        if (nx.Kind == TokenKind.Punct)
        {
            switch (nx.Text)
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
        else if (nx.Kind == TokenKind.End) ok = true;
        if (!ok)
        {
            _i = save;
            return;
        }
        Advance();
        n.List = args;
    }

    private Node KeywordPrimary()
    {
        string k = Cur.Text;
        switch (k)
        {
            case "true":
            case "false":
                {
                    var n = N(NodeKind.BoolLit);
                    n.Value = k == "true" ? 1 : 0;
                    Advance();
                    return Done(n);
                }
            case "null":
                {
                    var n = N(NodeKind.NullLit);
                    Advance();
                    return Done(n);
                }
            case "this":
                {
                    var n = N(NodeKind.This);
                    Advance();
                    return Done(n);
                }
            case "base":
                {
                    // Semantic: user types have no base types
                    Unsupported(Refusal.Syntax("BaseMemberAccess", Reason.Semantic), Cur.Pos);
                    var n = N(NodeKind.This);
                    Advance();
                    return Done(n);
                }
            case "default":
                {
                    // DefaultLit: A = type (default(T)), target-typed if null
                    var n = N(NodeKind.DefaultLit);
                    Advance();
                    if (Accept("("))
                    {
                        n.A = Type();
                        Expect(")");
                    }
                    return Done(n);
                }
            case "new": return NewExpression();
            case "typeof":
                {
                    var n = N(NodeKind.Typeof);
                    // Runtime: no reflection, no Type objects
                    Unsupported(Refusal.Syntax("TypeOfExpression", Reason.Runtime), Cur.Pos);
                    Advance();
                    Expect("(");
                    n.A = Type();
                    Expect(")");
                    return Done(n);
                }
            case "checked":
            case "unchecked":
                {
                    // Checked: checked if Value = 1, A = expression
                    var n = N(NodeKind.Checked);
                    n.Value = k == "checked" ? 1 : 0;
                    Advance();
                    Expect("(");
                    n.A = Expression();
                    Expect(")");
                    return Done(n);
                }
            case "sizeof":
            case "stackalloc":
            case "delegate":
            case "throw":
            case "ref":
                {
                    // A ref expression (`ref x`, `ref a[0]`) comes along with a ref type (RefType), so it is left to the ref return and ref local diagnostics
                    // Runtime: sizeof and stackalloc are of pointers, throw of exceptions. Semantic: no anonymous methods (lambdas are)
                    if (k != "ref") Unsupported(Refusal.Syntax("expression: " + ExpressionSyntaxName(k), k == "delegate" ? Reason.Semantic : Reason.Runtime), Cur.Pos);
                    var n = N(NodeKind.Unsupported);
                    Advance();
                    if (k == "ref")
                    {
                        AcceptKw("readonly");
                        UnaryExpression();
                        return Done(n);
                    }
                    // Element type and length of stackalloc T[n] { ... }
                    if (k == "stackalloc")
                    {
                        if (!IsP("[")) TryType(true);
                        if (IsP("[")) SkipBalanced("[", "]");
                    }
                    if (IsP("(")) SkipBalanced("(", ")");
                    if (IsP("{")) SkipBalanced("{", "}");
                    if (k == "throw") UnaryExpression();
                    return Done(n);
                }
        }
        if (IsPredefTypeName(k))
        {
            // int.Parse etc.: treated as a Name
            var n = N(NodeKind.Name);
            n.Text = Advance().Text;
            n.Value = 1;
            return Done(n);
        }
        Error("CS1525", "Invalid expression term '" + k + "'");
        var err = N(NodeKind.Unsupported);
        Advance();
        return Done(err);
    }

    // New: A = type (target-typed if null), List = arguments (Arg), B = initializer. Value = 1 if there were argument parentheses
    // NewArray: A = element type (null for new[]), B = length, C = ArrayInit
    private Node NewExpression()
    {
        var n = N(NodeKind.New);
        Advance();
        if (IsP("[") && IsPAt(1, "]"))
        {
            var na = N(NodeKind.NewArray);
            na.Pos = n.Pos;
            Advance();
            Advance();
            na.C = ArrayInitializer();
            return Done(na);
        }
        if (IsP("("))
        {
            // new (int, string)[2]: an array of a tuple element type
            int saveTuple = _i;
            var tupleType = TryType(true);
            if (tupleType != null && tupleType.Kind == NodeKind.TupleType && IsP("["))
            {
                _i = saveTuple;
            }
            else
            {
                _i = saveTuple;
                Arguments(n);
                n.Value = 1;
                if (IsP("{")) n.B = ObjectOrCollectionInitializer();
                return Done(n);
            }
        }
        if (IsP("{"))
        {
            Unsupported(Refusal.Syntax("AnonymousObjectCreationExpression", Reason.Semantic), Cur.Pos);
            SkipBalanced("{", "}");
            // Value = 3: anonymous type (binding does not inspect the type)
            n.Value = 3;
            return Done(n);
        }
        // Arrays: new T[n] / new T[] { ... }
        var type = TryType(true);
        if (type == null)
        {
            Error("CS1031", "Type expected");
            return Done(n);
        }
        // `new T` needs an argument list or an initializer after it, so a ? right before one is the nullable suffix (`new int?()`), not a conditional
        if (IsP("?") && (IsPAt(1, "(") || IsPAt(1, "{")))
        {
            var nullable = NAt(NodeKind.NullableType, type.Pos);
            Advance();
            nullable.A = type;
            type = Done(nullable);
        }
        if (IsP("[") && !IsPAt(1, "]"))
        {
            var na = NAt(NodeKind.NewArray, n.Pos);
            na.A = type;
            Advance();
            na.B = Expression();
            if (IsP(","))
            {
                // new T[n, m]: the element type is the multidimensional array type, which is refused where it is resolved (at the comma)
                var md = N(NodeKind.ArrayType);
                md.A = na.A;
                md.Value = 2;
                na.A = Done(md);
                while (!IsP("]") && Cur.Kind != TokenKind.End) Advance();
            }
            Expect("]");
            while (IsP("[") && IsPAt(1, "]"))
            {
                var at = NAt(NodeKind.ArrayType, na.A.Pos);
                at.A = na.A;
                na.A = at;
                Advance();
                Advance();
            }
            // The length can only be written in the first [] (new int[3][1] is a C# error)
            if (IsP("[") && !IsPAt(1, ",")) Error("CS0178", "Invalid rank specifier: expected ',' or ']'");
            if (IsP("{")) na.C = ArrayInitializer();
            return Done(na);
        }
        if (type.Kind == NodeKind.ArrayType)
        {
            var na = NAt(NodeKind.NewArray, n.Pos);
            // new T[,] { ... }: the element type is the multidimensional array type, which is refused where it is resolved
            na.A = type.Value == 2 ? type : type.A;
            na.C = ArrayInitializer();
            return Done(na);
        }
        n.A = type;
        if (IsP("("))
        {
            Arguments(n);
            n.Value = 1;
        }
        if (IsP("{")) n.B = ObjectOrCollectionInitializer();
        else if (n.Value == 0) Error("CS1526", "A new expression requires an argument list or an initializer");
        return Done(n);
    }

    // ArrayInit: List = elements
    private Node ArrayInitializer()
    {
        var init = N(NodeKind.ArrayInit);
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            init.Add(VariableInitializer());
            if (!Accept(",")) break;
        }
        Expect("}");
        return Done(init);
    }

    // ObjectInit: List = MemberInit (Text = name, A = value) or IndexInit (A = key, B = value)
    // CollectionInit: List = element expressions or {k, v} ArrayInits
    private Node ObjectOrCollectionInitializer()
    {
        int pos = Cur.Pos;
        Expect("{");
        bool isObject = IsP("}") || IsIdent() && IsPAt(1, "=") || IsP("[");
        var init = NAt(isObject ? NodeKind.ObjectInit : NodeKind.CollectionInit, pos);
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            if (isObject)
            {
                if (IsP("["))
                {
                    var ii = N(NodeKind.IndexInit);
                    Advance();
                    ii.A = Expression();
                    Expect("]");
                    Expect("=");
                    ii.B = IsP("{") ? ObjectOrCollectionInitializer() : Expression();
                    init.Add(Done(ii));
                }
                else
                {
                    var mi = N(NodeKind.MemberInit);
                    mi.Text = ExpectIdent();
                    Expect("=");
                    mi.A = IsP("{") ? ObjectOrCollectionInitializer() : Expression();
                    init.Add(Done(mi));
                }
            }
            else
            {
                if (IsP("{"))
                {
                    var pair = N(NodeKind.ArrayInit);
                    Advance();
                    if (!IsP("}") && Cur.Kind != TokenKind.End)
                    {
                        // No trailing comma: the braces hold the arguments of one Add call, and an argument follows every comma
                        do pair.Add(Expression());
                        while (Accept(","));
                    }
                    Expect("}");
                    init.Add(Done(pair));
                }
                else init.Add(Expression());
            }
            if (!Accept(",")) break;
        }
        Expect("}");
        return Done(init);
    }

    // CollectionExpr: List = elements
    private Node CollectionExpression()
    {
        var n = N(NodeKind.CollectionExpr);
        Advance();
        while (!IsP("]") && Cur.Kind != TokenKind.End)
        {
            if (IsP(".."))
            {
                Unsupported(Refusal.Syntax("SpreadElement", Reason.Semantic), Cur.Pos);
                Advance();
            }
            n.Add(Expression());
            if (!Accept(",")) break;
        }
        Expect("]");
        return Done(n);
    }

    // Paren: A. Tuple: List = elements, List2 = element names (Name; Text is empty for unnamed elements)
    private Node ParenOrTuple()
    {
        var pos = Cur.Pos;
        Advance();
        string firstName = TupleElementName();
        var first = Expression();
        if (IsP(",") || firstName != "")
        {
            var t = NAt(NodeKind.Tuple, pos);
            t.Add(first);
            var nm = NAt(NodeKind.Name, pos);
            nm.Text = firstName;
            t.Add2(nm);
            while (Accept(","))
            {
                var nm2 = N(NodeKind.Name);
                nm2.Text = TupleElementName();
                t.Add2(nm2);
                t.Add(Expression());
            }
            Expect(")");
            return Done(t);
        }
        Expect(")");
        var p = NAt(NodeKind.Paren, pos);
        p.A = first;
        return Done(p);
    }

    // Tuple element name (name: expr)
    private string TupleElementName()
    {
        if (IsIdent() && IsPAt(1, ":") && !IsPAt(2, ":"))
        {
            string name = Advance().Text;
            Advance();
            return name;
        }
        return "";
    }

    // Arg: A = expression, Flags = out / ref / in. For out var x, A = a PatDecl as the DeclarationExpr (A = type, Text = name)
    private void Arguments(Node into)
    {
        // Inside arguments is outside the arm's when (the lambda in `when xs.Any(x => x > 0) => 1`)
        bool saveGuard = _inArmGuard;
        _inArmGuard = false;
        ArgumentList(into);
        _inArmGuard = saveGuard;
    }

    private void ArgumentList(Node into)
    {
        Expect("(");
        if (!IsP(")") && Cur.Kind != TokenKind.End)
        {
            // No trailing comma: an argument follows every comma
            while (true)
            {
                var a = N(NodeKind.Arg);
                if (IsIdent() && IsPAt(1, ":") && !IsPAt(2, ":"))
                {
                    // Semantic: arguments bind by position, so named ones in another order would differ from .NET
                    Unsupported(Refusal.Syntax("NamedArgument", Reason.Semantic), Cur.Pos);
                    Advance();
                    Advance();
                }
                if (AcceptKw("out"))
                {
                    a.Flags = Mods.Out;
                    if (IsIdent() && Cur.Text == "_" && (IsPAt(1, ",") || IsPAt(1, ")")))
                    {
                        var d = N(NodeKind.PatDiscard);
                        Advance();
                        a.A = Done(d);
                    }
                    else if (IsOutDeclaration())
                    {
                        var d = N(NodeKind.PatDecl);
                        d.A = Type();
                        d.Text = ExpectIdent();
                        a.A = Done(d);
                    }
                    else a.A = Expression();
                }
                else
                {
                    if (AcceptKw("ref")) a.Flags = Mods.Ref;
                    else if (AcceptKw("in")) a.Flags = Mods.In;
                    a.A = Expression();
                }
                into.Add(Done(a));
                if (!Accept(",")) break;
            }
        }
        Expect(")");
    }

    private bool IsOutDeclaration()
    {
        int save = _i;
        var t = TryType(true);
        bool result = t != null && IsIdent() && (IsPAt(1, ",") || IsPAt(1, ")"));
        _i = save;
        return result;
    }

    // Member: A = expression, Text = name, List = type arguments, ?. if Value = 1
    // Call: A = callee, List = Args. Index: A = expression, List = indices, ?[ if Value = 1
    // PostIncDec: Text, A
    private Node PostfixExpression(Node e)
    {
        while (true)
        {
            if (IsP("."))
            {
                Advance();
                var m = NAt(NodeKind.Member, e.Pos);
                m.A = e;
                m.Text = Cur.Kind == TokenKind.Ident ? Advance().Text : "";
                if (m.Text == "") Error("CS1001", "Identifier expected");
                TypeArgumentsInExpression(m);
                e = Done(m);
            }
            else if (IsP("?") && IsPAt(1, "[") && !PeekTok(1).SpaceBefore)
            {
                var ix = NAt(NodeKind.Index, e.Pos);
                ix.Value = 1;
                ix.A = e;
                Advance();
                Advance();
                while (true)
                {
                    ix.Add(Expression());
                    if (!Accept(",")) break;
                }
                Expect("]");
                e = Done(ix);
            }
            else if (IsP("?."))
            {
                Advance();
                if (IsP("["))
                {
                    var ix = NAt(NodeKind.Index, e.Pos);
                    ix.Value = 1;
                    ix.A = e;
                    Advance();
                    while (true)
                    {
                        ix.Add(Expression());
                        if (!Accept(",")) break;
                    }
                    Expect("]");
                    e = Done(ix);
                    continue;
                }
                var m = NAt(NodeKind.Member, e.Pos);
                m.A = e;
                m.Value = 1;
                m.Text = ExpectIdent();
                TypeArgumentsInExpression(m);
                e = Done(m);
            }
            else if (IsP("("))
            {
                var c = NAt(NodeKind.Call, e.Pos);
                c.A = e;
                Arguments(c);
                e = Done(c);
            }
            else if (IsP("["))
            {
                var ix = NAt(NodeKind.Index, e.Pos);
                ix.A = e;
                Advance();
                while (true)
                {
                    if (IsP("^"))
                    {
                        Unsupported(Refusal.Syntax("IndexExpression", Reason.Semantic), Cur.Pos);
                        Advance();
                    }
                    ix.Add(Expression());
                    if (IsP(".."))
                    {
                        Unsupported(Refusal.Syntax("RangeExpression", Reason.Semantic), Cur.Pos);
                        Advance();
                        if (!IsP("]")) Expression();
                    }
                    if (!Accept(",")) break;
                }
                Expect("]");
                e = Done(ix);
            }
            else if (IsP("++") || IsP("--"))
            {
                var p = NAt(NodeKind.PostIncDec, e.Pos);
                p.Text = Advance().Text;
                p.A = e;
                e = Done(p);
            }
            else if (IsP("!"))
            {
                // Right after an expression `!` is always the null-forgiving `x!` (`!=` is its own token), whatever follows it.
                // It affects only the type, so the tree keeps only that it is written
                var written = e.NullForgivingNode();
                if (written != null) _diags.Error("CS8715", "Duplicate null suppression operator ('!')", _file, written.Pos);
                Advance();
                e.NullForgiving = true;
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
                // With: a Call with Text = "with", A = expression, B = ObjectInit
                var w = NAt(NodeKind.Call, e.Pos);
                w.Text = "with";
                w.A = e;
                Advance();
                w.B = ObjectOrCollectionInitializer();
                e = Done(w);
            }
            else break;
        }
        return e;
    }

    // SwitchExpr: A = expression, List = SwitchArms (A = pattern, B = when, C = value)
    private Node SwitchExpression(Node governing)
    {
        var s = NAt(NodeKind.SwitchExpr, governing.Pos);
        s.A = governing;
        Advance();
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            var arm = N(NodeKind.SwitchArm);
            arm.A = Pattern(PatternConstant.Coalescing);
            if (IsContextual("when"))
            {
                Advance();
                _inArmGuard = true;
                arm.B = Expression();
                _inArmGuard = false;
            }
            Expect("=>");
            arm.C = Expression();
            s.Add(Done(arm));
            if (!Accept(",")) break;
        }
        Expect("}");
        return Done(s);
    }

    // InterpString: List = StringLits (Text = value) and InterpHoles (A = expression, Text = format, B = alignment)
    private Node InterpolatedString(Token t)
    {
        if (t.RawDollars > 0) return RawInterpolatedString(t);
        var n = NAt(NodeKind.InterpString, t.Pos);
        var b = _file.Bytes;
        int i = t.ContentStart;
        int end = t.ContentEnd;
        var text = new List<string>();
        int run = i;
        while (i < end)
        {
            int c = b[i];
            if (c == '{' && i + 1 < end && b[i + 1] == '{')
            {
                text.Add(_file.Slice(run, i + 1));
                i += 2;
                run = i;
                continue;
            }
            if (c == '}' && i + 1 < end && b[i + 1] == '}')
            {
                text.Add(_file.Slice(run, i + 1));
                i += 2;
                run = i;
                continue;
            }
            // A `\` that ends the content ends the file too: the literal is already reported as unclosed, and C# does not report the `\` as well
            if (!t.Verbatim && c == '\\' && i + 1 < end)
            {
                text.Add(_file.Slice(run, i));
                var sub = new Lexer(_file, _diags, i, end);
                text.Add(sub.EscapeAt(i));
                i = sub.Position;
                run = i;
                continue;
            }
            if (t.Verbatim && c == '"' && i + 1 < end && b[i + 1] == '"')
            {
                text.Add(_file.Slice(run, i + 1));
                i += 2;
                run = i;
                continue;
            }
            if (c == '{')
            {
                text.Add(_file.Slice(run, i));
                FlushText(n, text, t.Pos);
                int holeStart = i + 1;
                int depth = 1;
                int j = holeStart;
                int formatAt = -1;
                int parens = 0;
                while (j < end)
                {
                    int d = b[j];
                    // Inside the format, everything up to `}` is literal text (escapes are skipped)
                    if (formatAt >= 0)
                    {
                        if (d == '}') break;
                        if (!t.Verbatim && d == '\\' || t.Verbatim && d == '"') j++;
                        j++;
                        continue;
                    }
                    // Do not count inside comments, strings, and characters
                    int skipped = Lexer.SkipInHole(b, j, end);
                    if (skipped > j)
                    {
                        j = skipped;
                        continue;
                    }
                    if (d == '(' || d == '[') parens++;
                    else if (d == ')' || d == ']') parens--;
                    else if (d == '{') depth++;
                    else if (d == '}')
                    {
                        depth--;
                        if (depth == 0) break;
                    }
                    else if (d == ':' && depth == 1 && parens == 0 && formatAt < 0) formatAt = j;
                    j++;
                }
                if (j >= end)
                {
                    MissingHoleClose(i);
                    run = end;
                    break;
                }
                n.Add(InterpHole(holeStart, formatAt, j));
                i = j + 1;
                run = i;
                continue;
            }
            i++;
        }
        text.Add(_file.Slice(run, end));
        FlushText(n, text, t.Pos);
        n.End = t.End;
        return n;
    }

    // Raw interpolated string: there are no escapes; a hole starts with as many { as there are $ and ends with the same number of }.
    // Extra { are kept as literal { characters. For multi-line strings, the indentation is removed from the start of each line of the literal parts (a newline inside a hole does not make a line)
    private Node RawInterpolatedString(Token t)
    {
        var n = NAt(NodeKind.InterpString, t.Pos);
        var b = _file.Bytes;
        int end = t.ContentEnd;
        int i = Lexer.SkipRawIndent(b, t.ContentStart, end, t.RawIndent);
        int dollars = t.RawDollars;
        var text = new List<string>();
        int run = i;
        while (i < end)
        {
            int c = b[i];
            int nl = SourceFile.NewLineLength(b, i, end);
            if (nl > 0)
            {
                i += nl;
                text.Add(_file.Slice(run, i));
                i = Lexer.SkipRawIndent(b, i, end, t.RawIndent);
                run = i;
                continue;
            }
            if (c == '{')
            {
                int braces = 0;
                while (i + braces < end && b[i + braces] == '{') braces++;
                if (braces < dollars)
                {
                    i += braces;
                    continue;
                }
                // Extra { are literal characters
                text.Add(_file.Slice(run, i + braces - dollars));
                FlushText(n, text, t.Pos);
                int holeStart = i + braces;
                int j = holeStart;
                int depth = 0;
                int formatAt = -1;
                while (j < end)
                {
                    int d = b[j];
                    // Do not count inside comments, strings, and characters in the expression
                    int skipped = formatAt < 0 ? Lexer.SkipInHole(b, j, end) : j;
                    if (skipped > j)
                    {
                        j = skipped;
                        continue;
                    }
                    if (d == '(' || d == '[') depth++;
                    else if (d == ')' || d == ']') depth--;
                    else if (d == ':' && depth == 0 && formatAt < 0) formatAt = j;
                    else if (d == '}')
                    {
                        int closes = 0;
                        while (j + closes < end && b[j + closes] == '}') closes++;
                        if (closes >= dollars) break;
                        j += closes;
                        continue;
                    }
                    j++;
                }
                if (j >= end)
                {
                    MissingHoleClose(i);
                    run = end;
                    break;
                }
                n.Add(InterpHole(holeStart, formatAt, j));
                i = j + dollars;
                run = i;
                continue;
            }
            i++;
        }
        text.Add(_file.Slice(run, end));
        FlushText(n, text, t.Pos);
        n.End = t.End;
        return n;
    }

    // The expression, alignment, and format of a hole (from holeStart to close, the position of the closing }; formatAt is the position of the : of the format, or -1 when there is none).
    // As in C#, the alignment is the expression after the , that follows the expression read, so a , inside the expression (an initializer, type arguments) does not become an alignment
    private Node InterpHole(int holeStart, int formatAt, int close)
    {
        var hole = NAt(NodeKind.InterpHole, holeStart);
        var lexer = new Lexer(_file, _diags, holeStart, formatAt >= 0 ? formatAt : close);
        var sub = new Parser(_file, _diags, lexer.Tokenize());
        hole.A = sub.Expression();
        if (sub.Accept(",")) hole.B = sub.Expression();
        if (sub.Cur.Kind != TokenKind.End) _diags.Error("CS1003", "Syntax error in interpolation hole", _file, sub.Cur.Pos);
        if (formatAt >= 0)
        {
            // As in C#, a : with nothing after it and a format that ends in whitespace are errors.
            // A format reported here is left out of the hole, so the binder does not report it a second time
            if (formatAt + 1 == close) _diags.Error("CS8089", "Empty format specifier.", _file, formatAt);
            else if (EndsInWhitespace(_file.Bytes, formatAt + 1, close)) _diags.Error("CS8088", "A format specifier may not contain trailing whitespace.", _file, formatAt);
            else hole.Text = _file.Slice(formatAt + 1, close);
        }
        return Done(hole);
    }

    // Whether the last character of the non-empty text from start to end is a C# whitespace or newline character:
    // space, tab, vertical tab, form feed, U+001A, U+FEFF, the space separators (Zs), and CR, LF, U+0085, U+2028, U+2029.
    // The lead byte of a UTF-8 sequence is compared too, so the tail of another character does not match
    private static bool EndsInWhitespace(Utf8Bytes b, int start, int end)
    {
        int c = b[end - 1];
        if (c == ' ' || c == '\t' || c == 0x0B || c == 0x0C || c == 0x1A || c == '\r' || c == '\n') return true;
        if (end - start >= 2 && b[end - 2] == 0xC2) return c == 0x85 || c == 0xA0;
        if (end - start < 3) return false;
        int lead = b[end - 3];
        int mid = b[end - 2];
        if (lead == 0xE1) return mid == 0x9A && c == 0x80;
        if (lead == 0xE2) return mid == 0x80 && (c >= 0x80 && c <= 0x8A || c == 0xA8 || c == 0xA9 || c == 0xAF) || mid == 0x81 && c == 0x9F;
        if (lead == 0xE3) return mid == 0x80 && c == 0x80;
        if (lead == 0xEF) return mid == 0xBB && c == 0xBF;
        return false;
    }

    // The hole does not close before the end of the content (also when a comment runs to the end of the line containing the closing })
    private void MissingHoleClose(int pos) =>
        _diags.Error("CS8076", "Missing close delimiter '}' for interpolated expression started with '{'", _file, pos);

    private void FlushText(Node n, List<string> text, int pos)
    {
        string s = string.Join("", text);
        text.Clear();
        if (s == "") return;
        var lit = NAt(NodeKind.StringLit, pos);
        lit.Text = s;
        n.Add(lit);
    }

    // ---- pattern ----

    // PatOr / PatAnd: A, B. PatNot: A. PatRel: Text = operator, A = expression.
    // PatConst: A = expression. PatType: A = type. PatDecl: A = type, Text = name. PatVar: Text. PatDiscard.
    // PatProp: A = type (may be null), List = PropSubs (Text = name, A = pattern), Text = name (when given)
    public Node Pattern(PatternConstant constant) => OrPattern(constant);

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

    private Node OrPattern(PatternConstant constant)
    {
        var left = AndPattern(constant);
        while (IsContextual("or"))
        {
            var o = NAt(NodeKind.PatOr, left.Pos);
            Advance();
            o.A = left;
            o.B = AndPattern(constant);
            left = Done(o);
        }
        return left;
    }

    private Node AndPattern(PatternConstant constant)
    {
        var left = NotPattern(constant);
        while (IsContextual("and"))
        {
            var a = NAt(NodeKind.PatAnd, left.Pos);
            Advance();
            a.A = left;
            a.B = NotPattern(constant);
            left = Done(a);
        }
        return left;
    }

    private Node NotPattern(PatternConstant constant)
    {
        if (IsContextual("not"))
        {
            var n = N(NodeKind.PatNot);
            Advance();
            n.A = NotPattern(constant);
            return Done(n);
        }
        return PrimaryPattern(constant);
    }

    private Node PrimaryPattern(PatternConstant constant)
    {
        if (IsP("<") || IsP("<=") || IsP(">") || IsP(">="))
        {
            var r = N(NodeKind.PatRel);
            r.Text = Advance().Text;
            r.A = BinaryExpression(8);
            return Done(r);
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
            // Tuple pattern (`(1, 2)`, `(Sum: var s, Count: var c)`). Skipped (pattern variables inside it are not declared)
            Unsupported(Refusal.Declaration("TuplePattern", Reason.Semantic), Cur.Pos);
            var c = N(NodeKind.PatDiscard);
            SkipBalanced("(", ")");
            return Done(c);
        }
        if (IsP("["))
        {
            Unsupported(Refusal.Declaration("ListPattern", Reason.Semantic), Cur.Pos);
            SkipBalanced("[", "]");
            return Done(N(NodeKind.PatDiscard));
        }
        if (IsP("{")) return PropertyPattern(null);
        if (IsIdent() && Cur.Text == "_")
        {
            var d = N(NodeKind.PatDiscard);
            Advance();
            return Done(d);
        }
        if (IsContextual("var") && IsIdentAt(1))
        {
            var v = N(NodeKind.PatVar);
            Advance();
            v.Text = Advance().Text;
            return Done(v);
        }
        // A type or a constant expression
        if (Cur.Kind == TokenKind.Ident && (!Cur.IsKeyword || IsPredefTypeName(Cur.Text)))
        {
            int save = _i;
            var type = TryType(true);
            if (type != null)
            {
                if (IsIdent() && !IsContextual("and") && !IsContextual("or") && !IsContextual("when"))
                {
                    var d = NAt(NodeKind.PatDecl, type.Pos);
                    d.A = type;
                    d.Text = Advance().Text;
                    return Done(d);
                }
                if (IsP("{")) return PropertyPattern(type);
                // A nullable type is no constant, so it is a type whatever follows (`x is int? == true`)
                if ((type.Kind == NodeKind.NullableType || IsTypePatternEnd(constant)) && LooksLikeType(type))
                {
                    var tp = NAt(NodeKind.PatType, type.Pos);
                    tp.A = type;
                    return Done(tp);
                }
            }
            _i = save;
        }
        var cp = N(NodeKind.PatConst);
        cp.A = constant switch
        {
            PatternConstant.Conditional => ConditionalExpression(),
            PatternConstant.Coalescing => NullCoalescing(),
            _ => BinaryExpression(RelationalPrec),
        };
        return Done(cp);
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

    // Decides whether to read it as a type pattern: the shape of a type name (the Binder decides for shapes identical to a constant Member access)
    private bool LooksLikeType(Node t) => true;

    // `&&` and `||` end a type only where they also end a constant (`x is A && y`). Elsewhere they continue a constant that starts with a name (`case K && true:`)
    private bool IsTypePatternEnd(PatternConstant constant)
    {
        if (Cur.Kind == TokenKind.End) return true;
        if (Cur.Kind == TokenKind.Punct)
        {
            switch (Cur.Text)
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

    private Node PropertyPattern(Node? type)
    {
        var p = N(NodeKind.PatProp);
        if (type != null) p.Pos = type.Pos;
        p.A = type;
        Expect("{");
        while (!IsP("}") && Cur.Kind != TokenKind.End)
        {
            var sub = N(NodeKind.PropSub);
            sub.Text = ExpectIdent();
            while (IsP(".") && IsIdentAt(1))
            {
                Advance();
                sub.Text = sub.Text + "." + Advance().Text;
            }
            Expect(":");
            sub.A = Pattern(PatternConstant.Conditional);
            p.Add(Done(sub));
            if (!Accept(",")) break;
        }
        Expect("}");
        if (IsIdent() && !IsContextual("and") && !IsContextual("or") && !IsContextual("when")) p.Text = Advance().Text;
        return Done(p);
    }
}
