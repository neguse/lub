using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public enum TokenKind
{
    // The end of the file, and the end of the expression of an interpolation hole (where the format or the closing brace starts)
    End,
    Ident,
    // A reserved word (an identifier spelled without @ and without escapes that Strings.IsKeyword names)
    Keyword,
    IntLit,
    FloatLit,
    StringLit,
    CharLit,
    Punct,
    // An interpolated string is a run of tokens: InterpStart, then text and holes, then InterpEnd.
    // A hole is InterpHoleOpen, the tokens of its expression (and of its alignment) up to an End, then an InterpFormat when it has a format
    InterpStart,
    InterpText,
    InterpHoleOpen,
    InterpFormat,
    InterpEnd,
}

// The tokens of one file in parallel arrays, in source order. Trivia (whitespace, comments, directives) is not a token.
// Nothing writes the arrays after the lexer has made them.
public sealed class TokenList
{
    public readonly int Count;
    // The arrays are as long as the lexer made them: the tokens are the first Count elements
    public readonly TokenKind[] Kind;
    // The byte offsets of the token in the file: Start inclusive, End exclusive
    public readonly int[] Start;
    public readonly int[] End;
    // Ident and Keyword: the name (without the verbatim @, escapes read). Punct: the operator. StringLit and InterpText: the value.
    // IntLit / FloatLit: the text without '_' (including the suffix). CharLit: the code unit, in decimal. InterpFormat: the format (empty when it is malformed)
    public readonly string[] Text;
    // `#nullable enable` is written in the file. It affects only the type notation for the C backend (a reference-type var local gets `?`); ranges within the file are not considered
    public readonly bool NullableEnabled;

    public TokenList(int count, TokenKind[] kind, int[] start, int[] end, string[] text, bool nullableEnabled)
    {
        Count = count;
        Kind = kind;
        Start = start;
        End = end;
        Text = text;
        NullableEnabled = nullableEnabled;
    }

    // Whether trivia stands between token i - 1 and token i
    public bool SpaceBefore(int i) => i > 0 && Start[i] != End[i - 1];
}

// The tokens a lexer and the lexers of its interpolation holes write, in source order, into arrays that grow as they fill
public sealed class TokenSink
{
    private int _count;
    private TokenKind[] _kind;
    private int[] _start;
    private int[] _end;
    private string[] _text;
    // A lexer read `#nullable enable`
    private bool _nullable;

    // bytes: the length of the text, from which the room for its tokens is guessed (code has a token for every five bytes or so)
    public TokenSink(int bytes)
    {
        int capacity = bytes / 4 + 16;
        _kind = new TokenKind[capacity];
        _start = new int[capacity];
        _end = new int[capacity];
        _text = new string[capacity];
    }

    public void Add(TokenKind kind, int start, int end, string text)
    {
        if (_count == _kind.Length) Grow();
        _kind[_count] = kind;
        _start[_count] = start;
        _end[_count] = end;
        _text[_count] = text;
        _count++;
    }

    private void Grow()
    {
        int capacity = _kind.Length * 2;
        var kind = new TokenKind[capacity];
        var start = new int[capacity];
        var end = new int[capacity];
        var text = new string[capacity];
        for (int i = 0; i < _count; i++)
        {
            kind[i] = _kind[i];
            start[i] = _start[i];
            end[i] = _end[i];
            text[i] = _text[i];
        }
        _kind = kind;
        _start = start;
        _end = end;
        _text = text;
    }

    public void NullableEnabled() => _nullable = true;

    public TokenList ToList() => new TokenList(_count, _kind, _start, _end, _text, _nullable);
}

public sealed class Lexer
{
    private readonly SourceFile _file;
    private readonly Utf8Bytes _b;
    private readonly Diagnostics _diags;
    private int _pos;
    private readonly int _end;
    private readonly TokenSink _out;

    public Lexer(SourceFile file, Diagnostics diags, int start, int end, TokenSink sink)
    {
        _file = file;
        _b = file.Bytes;
        _diags = diags;
        _pos = start;
        _end = end;
        _out = sink;
    }

    public int Position => _pos;

    // Reads the escape at pos (the `\`), with this lexer's end as the end of the literal
    public string EscapeAt(int pos)
    {
        _pos = pos;
        return Escape(pos);
    }

    private int Peek(int ahead)
    {
        int p = _pos + ahead;
        if (p >= _end) return -1;
        return _b[p];
    }

    private int NewLine(int p) => SourceFile.NewLineLength(_b, p, _end);

    // Inside the expression of an interpolation hole, the position after the comment, string, or character starting at p (p when it is none of them).
    // Brackets, quotes, and : inside them are not counted as hole delimiters. A // comment ends before the newline
    public static int SkipInHole(Utf8Bytes b, int p, int end)
    {
        int c = b[p];
        if (c == '/' && p + 1 < end && b[p + 1] == '/')
        {
            p += 2;
            while (p < end && SourceFile.NewLineLength(b, p, end) == 0) p++;
            return p;
        }
        if (c == '/' && p + 1 < end && b[p + 1] == '*')
        {
            p += 2;
            while (p + 1 < end && !(b[p] == '*' && b[p + 1] == '/')) p++;
            return p + 1 < end ? p + 2 : end;
        }
        if (c == '"' || c == '\'')
        {
            p++;
            while (p < end && b[p] != c)
            {
                if (b[p] == '\\') p++;
                p++;
            }
            return p < end ? p + 1 : end;
        }
        return p;
    }

    // The position after removing the closing line's indentation (indent bytes) from the line start p of a multi-line raw string.
    // A whitespace-only line shorter than the indentation stops before the newline
    public static int SkipRawIndent(Utf8Bytes b, int p, int end, int indent)
    {
        int stop = p + indent;
        while (p < stop && p < end && (b[p] == ' ' || b[p] == '\t')) p++;
        return p;
    }

    // The tokens of a file
    public static TokenList Tokens(SourceFile file, Diagnostics diags)
    {
        var sink = new TokenSink(file.Bytes.Length);
        new Lexer(file, diags, 0, file.Bytes.Length, sink).Tokenize();
        return sink.ToList();
    }

    // Reads the tokens from the start to the end into the sink. The last is an End at the end
    public void Tokenize()
    {
        while (Next())
        {
        }
        CheckDirectivesClosed();
    }

    private void SkipTrivia()
    {
        bool lineStart = _pos == 0;
        while (_pos < _end)
        {
            int c = _b[_pos];
            int nl = NewLine(_pos);
            if (c == ' ' || c == '\t')
            {
                _pos++;
            }
            else if (nl > 0)
            {
                _pos += nl;
                lineStart = true;
            }
            else if (c == 0xEF && Peek(1) == 0xBB && Peek(2) == 0xBF)
            {
                _pos += 3;
            }
            else if (c == '/' && Peek(1) == '/')
            {
                while (_pos < _end && NewLine(_pos) == 0) _pos++;
            }
            else if (c == '/' && Peek(1) == '*')
            {
                int start = _pos;
                _pos += 2;
                while (_pos < _end && !(_b[_pos] == '*' && Peek(1) == '/')) _pos++;
                if (_pos >= _end) _diags.Error("CS1035", "End-of-file found, '*/' expected", _file, start);
                else _pos += 2;
            }
            else if (c == '#' && lineStart)
            {
                Directive();
            }
            else
            {
                break;
            }
        }
    }

    // State of conditional compilation (#define / #undef / #if / #elif / #else / #endif).
    // For each level, holds whether that level is active (_condActive) and whether a branch has already been taken (_condTaken)
    private readonly HashSet<string> _defines = new HashSet<string>();
    private readonly List<bool> _condActive = new List<bool>();
    private readonly List<bool> _condTaken = new List<bool>();
    private readonly List<int> _condPos = new List<int>();

    // Whether the first token of the file has been read (#define / #undef can only be written before it)
    private bool _sawToken;

    private bool Active() => _condActive.Count == 0 || _condActive[_condActive.Count - 1];

    private bool ParentActive() => _condActive.Count < 2 || _condActive[_condActive.Count - 2];

    // Processes a one-line directive. On entering an inactive branch, skips whole lines until the next directive line
    private void Directive()
    {
        DirectiveLine();
        while (_pos < _end && !Active())
        {
            int p = _pos;
            while (p < _end)
            {
                int n = _b[p] == ' ' || _b[p] == '\t' ? 1 : NewLine(p);
                if (n == 0) break;
                p += n;
            }
            if (p < _end && _b[p] == '#')
            {
                _pos = p;
                DirectiveLine();
            }
            else
            {
                _pos = p;
                while (_pos < _end && NewLine(_pos) == 0) _pos++;
            }
        }
    }

    // #region / #endregion / #nullable / #pragma are skipped. #error / #warning / #line etc. are not in the subset
    private void DirectiveLine()
    {
        int start = _pos;
        while (_pos < _end && NewLine(_pos) == 0) _pos++;
        string line = _file.Slice(start, _pos).Trim();
        // Strip a trailing // comment
        var lb = new Utf8Bytes(line);
        int cut = lb.Length;
        for (int i = 0; i + 1 < lb.Length; i++)
        {
            if (lb[i] == '/' && lb[i + 1] == '/')
            {
                cut = i;
                break;
            }
        }
        int k = 1;
        while (k < cut && (lb[k] == ' ' || lb[k] == '\t')) k++;
        int nameStart = k;
        while (k < cut && IsIdentPart(lb[k])) k++;
        string name = lb.Slice(nameStart, k - nameStart).ToString();
        string rest = lb.Slice(k, cut - k).ToString().Trim();
        // Inside an inactive branch, only conditional directives are counted; other directives are not read
        if (!Active() && name != "if" && name != "elif" && name != "else" && name != "endif") return;
        if ((name == "define" || name == "undef") && _sawToken)
        {
            _diags.Error("CS1032", "Cannot define/undefine preprocessor symbols after first token in file", _file, start);
            return;
        }
        switch (name)
        {
            case "nullable":
                // Annotation context (TokenList.NullableEnabled)
                if (rest == "enable") _out.NullableEnabled();
                return;
            case "region":
            case "endregion":
            case "pragma":
                return;
            case "define":
                if (Active()) _defines.Add(rest);
                return;
            case "undef":
                if (Active()) _defines.Remove(rest);
                return;
            case "if":
                {
                    bool v = Active() && EvalCondition(rest, start);
                    _condActive.Add(v);
                    _condTaken.Add(v);
                    _condPos.Add(start);
                    return;
                }
            case "elif":
            case "else":
                {
                    int top = _condActive.Count - 1;
                    if (top < 0)
                    {
                        _diags.Error("CS1028", "Unexpected preprocessor directive", _file, start);
                        return;
                    }
                    bool v = ParentActive() && !_condTaken[top] && (name == "else" || EvalCondition(rest, start));
                    _condActive[top] = v;
                    if (v) _condTaken[top] = true;
                    return;
                }
            case "endif":
                if (_condActive.Count == 0)
                {
                    _diags.Error("CS1028", "Unexpected preprocessor directive", _file, start);
                    return;
                }
                _condActive.RemoveAt(_condActive.Count - 1);
                _condTaken.RemoveAt(_condTaken.Count - 1);
                _condPos.RemoveAt(_condPos.Count - 1);
                return;
        }
        // Semantic: the directive would have no effect, where C# changes diagnostics or positions with it
        _diags.Refuse(Refusal.Syntax("preprocessor directive '" + line + "'", Reason.Semantic), _file, start);
    }

    // #if not closed at end of file
    public void CheckDirectivesClosed()
    {
        if (_condPos.Count > 0) _diags.Error("CS1027", "#endif directive expected", _file, _condPos[_condPos.Count - 1]);
    }

    // #if expressions: || && == != ! ( ) true false and symbols
    private Utf8Bytes _pp = new Utf8Bytes("");
    private int _ppPos;
    private bool _ppError;

    private bool EvalCondition(string text, int at)
    {
        _pp = new Utf8Bytes(text);
        _ppPos = 0;
        _ppError = false;
        bool v = PpOr();
        PpSpace();
        if (_ppError || _ppPos < _pp.Length)
        {
            _diags.Error("CS1517", "Invalid preprocessor expression", _file, at);
            return false;
        }
        return v;
    }

    private void PpSpace()
    {
        while (_ppPos < _pp.Length && (_pp[_ppPos] == ' ' || _pp[_ppPos] == '\t' || _pp[_ppPos] == '\r')) _ppPos++;
    }

    private bool PpAccept(string op)
    {
        PpSpace();
        var ob = new Utf8Bytes(op);
        if (_ppPos + ob.Length > _pp.Length) return false;
        for (int i = 0; i < ob.Length; i++)
        {
            if (_pp[_ppPos + i] != ob[i]) return false;
        }
        // Distinguish != from !
        if (op == "!" && _ppPos + 1 < _pp.Length && _pp[_ppPos + 1] == '=') return false;
        _ppPos += ob.Length;
        return true;
    }

    private bool PpOr()
    {
        bool v = PpAnd();
        while (PpAccept("||"))
        {
            bool r = PpAnd();
            v = v || r;
        }
        return v;
    }

    private bool PpAnd()
    {
        bool v = PpEq();
        while (PpAccept("&&"))
        {
            bool r = PpEq();
            v = v && r;
        }
        return v;
    }

    private bool PpEq()
    {
        bool v = PpUnary();
        while (true)
        {
            if (PpAccept("=="))
            {
                bool r = PpUnary();
                v = v == r;
            }
            else if (PpAccept("!="))
            {
                bool r = PpUnary();
                v = v != r;
            }
            else return v;
        }
    }

    private bool PpUnary()
    {
        if (PpAccept("!")) return !PpUnary();
        if (PpAccept("("))
        {
            bool v = PpOr();
            if (!PpAccept(")")) _ppError = true;
            return v;
        }
        PpSpace();
        int s = _ppPos;
        while (_ppPos < _pp.Length && IsIdentPart(_pp[_ppPos])) _ppPos++;
        if (_ppPos == s)
        {
            _ppError = true;
            return false;
        }
        string id = _pp.Slice(s, _ppPos - s).ToString();
        if (id == "true") return true;
        if (id == "false") return false;
        return _defines.Contains(id);
    }

    private static bool IsIdentStart(int c) => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_' || c >= 0x80;

    private static bool IsIdentPart(int c) => IsIdentStart(c) || c >= '0' && c <= '9';

    // Whether the byte at p starts / continues an identifier. Among bytes 0x80 and above, the newlines U+0085 / U+2028 / U+2029 are not identifiers
    private bool IdentStartAt(int p) => p < _end && IsIdentStart(_b[p]) && (_b[p] < 0x80 || NewLine(p) == 0);

    private bool IdentPartAt(int p) => p < _end && IsIdentPart(_b[p]) && (_b[p] < 0x80 || NewLine(p) == 0);

    private static bool IsDigit(int c) => c >= '0' && c <= '9';

    // Reads the trivia and the token (or the run of tokens of an interpolated string) after it. False when it was the End
    private bool Next()
    {
        SkipTrivia();
        if (_pos >= _end)
        {
            _out.Add(TokenKind.End, _pos, _pos, "");
            return false;
        }
        Token();
        _sawToken = true;
        return true;
    }

    private void Token()
    {
        int start = _pos;
        int c = _b[_pos];
        // One check for both forms, so a verbatim identifier takes every first character a plain one does (a Unicode escape included)
        bool verbatim = c == '@';
        int first = verbatim ? _pos + 1 : _pos;
        if (IdentStartAt(first) || IsUnicodeEscape(first))
        {
            _pos = first;
            Ident(start, verbatim);
        }
        else if (IsDigit(c) || c == '.' && Peek(1) >= 0 && IsDigit(Peek(1))) Number(start);
        else if (c == '"' && Peek(1) == '"' && Peek(2) == '"') RawString(start);
        else if (c == '"') StringLiteral(start, false);
        else if (c == '@' && Peek(1) == '"')
        {
            _pos++;
            StringLiteral(start, true);
        }
        else if (c == '$' && RawInterpDollars() > 0) RawInterp(start, RawInterpDollars());
        else if (c == '$' && Peek(1) == '"') Interp(start, 1, false);
        else if (c == '$' && Peek(1) == '@' && Peek(2) == '"') Interp(start, 2, true);
        else if (c == '@' && Peek(1) == '$' && Peek(2) == '"') Interp(start, 2, true);
        else if (c == '\'') CharLiteral(start);
        else Punct(start);
    }

    // The number of $ that start a raw interpolated string here ($ followed by three or more "), or 0
    private int RawInterpDollars()
    {
        int dollars = 0;
        while (Peek(dollars) == '$') dollars++;
        return Peek(dollars) == '"' && Peek(dollars + 1) == '"' && Peek(dollars + 2) == '"' ? dollars : 0;
    }

    // \uXXXX or \UXXXXXXXX (Unicode escape in an identifier)
    private bool IsUnicodeEscape(int p)
    {
        if (p + 1 >= _end || _b[p] != '\\') return false;
        int n = _b[p + 1] == 'u' ? 4 : _b[p + 1] == 'U' ? 8 : 0;
        if (n == 0 || p + 2 + n > _end) return false;
        for (int i = 0; i < n; i++)
        {
            if (HexValue(_b[p + 2 + i]) < 0) return false;
        }
        return true;
    }

    private void Ident(int start, bool verbatim)
    {
        // An identifier containing escapes becomes the unescaped string (it never becomes a keyword)
        var parts = new List<string>();
        int run = _pos;
        bool escaped = false;
        while (_pos < _end)
        {
            if (IdentPartAt(_pos)) _pos++;
            else if (IsUnicodeEscape(_pos))
            {
                if (_pos > run) parts.Add(_file.Slice(run, _pos));
                parts.Add(Escape(start));
                run = _pos;
                escaped = true;
            }
            else break;
        }
        if (_pos > run) parts.Add(_file.Slice(run, _pos));
        string text = string.Join("", parts);
        _out.Add(!verbatim && !escaped && Strings.IsKeyword(text) ? TokenKind.Keyword : TokenKind.Ident, start, _pos, text);
    }

    private void Number(int start)
    {
        bool isFloat = false;
        int c = _b[_pos];
        if (c == '0' && (Peek(1) == 'x' || Peek(1) == 'X' || Peek(1) == 'b' || Peek(1) == 'B'))
        {
            _pos += 2;
            while (_pos < _end && IdentPartAt(_pos)) _pos++;
            CheckSeparators(start, true);
            _out.Add(TokenKind.IntLit, start, _pos, StripUnderscore(_file.Slice(start, _pos)));
            return;
        }
        while (_pos < _end && (IsDigit(_b[_pos]) || _b[_pos] == '_')) _pos++;
        if (_pos < _end && _b[_pos] == '.' && Peek(1) >= 0 && IsDigit(Peek(1)))
        {
            isFloat = true;
            _pos++;
            while (_pos < _end && (IsDigit(_b[_pos]) || _b[_pos] == '_')) _pos++;
        }
        if (_pos < _end && (_b[_pos] == 'e' || _b[_pos] == 'E'))
        {
            int save = _pos;
            _pos++;
            if (_pos < _end && (_b[_pos] == '+' || _b[_pos] == '-')) _pos++;
            if (_pos < _end && IsDigit(_b[_pos]))
            {
                isFloat = true;
                while (_pos < _end && IsDigit(_b[_pos])) _pos++;
            }
            else
            {
                _pos = save;
            }
        }
        while (_pos < _end && IdentPartAt(_pos))
        {
            int s = _b[_pos];
            if (s == 'f' || s == 'F' || s == 'd' || s == 'D' || s == 'm' || s == 'M') isFloat = true;
            _pos++;
        }
        var kind = isFloat ? TokenKind.FloatLit : TokenKind.IntLit;
        CheckSeparators(start, false);
        _out.Add(kind, start, _pos, StripUnderscore(_file.Slice(start, _pos)));
    }

    // A run of digit separators `_` goes between two digits of one digit sequence, or right after the 0x / 0b prefix and before a digit.
    // StripUnderscore drops them, so a separator elsewhere would silently make another valid spelling (`1_.25f` would read as `1.25f`)
    private void CheckSeparators(int start, bool prefixed)
    {
        for (int i = start; i < _pos; i++)
        {
            if (_b[i] != '_') continue;
            bool afterPrefix = prefixed && i == start + 2;
            int j = i;
            while (j < _pos && _b[j] == '_') j++;
            if (!afterPrefix && !IsDigitOf(_b[i - 1], prefixed) || j >= _pos || !IsDigitOf(_b[j], prefixed))
            {
                _diags.Error("CS1013", "Invalid number", _file, start);
                return;
            }
            i = j;
        }
    }

    // A binary literal's digits are checked by the binder, so 0x and 0b literals both take hex digits here
    private static bool IsDigitOf(int c, bool prefixed) => prefixed ? HexValue(c) >= 0 : IsDigit(c);

    private static string StripUnderscore(string s)
    {
        if (!s.Contains("_")) return s;
        return s.Replace("_", "");
    }

    private void StringLiteral(int start, bool verbatim)
    {
        _pos++;
        var parts = new List<string>();
        int run = _pos;
        while (true)
        {
            if (_pos >= _end)
            {
                _diags.Error("CS1010", "Newline in constant", _file, start);
                break;
            }
            int c = _b[_pos];
            if (c == '"')
            {
                if (verbatim && Peek(1) == '"')
                {
                    parts.Add(_file.Slice(run, _pos + 1));
                    _pos += 2;
                    run = _pos;
                    continue;
                }
                parts.Add(_file.Slice(run, _pos));
                _pos++;
                break;
            }
            if (!verbatim && NewLine(_pos) > 0)
            {
                _diags.Error("CS1010", "Newline in constant", _file, start);
                break;
            }
            if (!verbatim && c == '\\')
            {
                parts.Add(_file.Slice(run, _pos));
                parts.Add(Escape(start));
                run = _pos;
                continue;
            }
            _pos++;
        }
        _out.Add(TokenKind.StringLit, start, _pos, string.Join("", parts));
    }

    // Raw interpolated string. Holes are enclosed by as many { } as there are $
    private void RawInterp(int start, int dollars)
    {
        _pos += dollars;
        var r = RawLiteral(start);
        RawInterpolation(start, r, dollars);
    }

    // raw string literal ("""...""")
    private void RawString(int start)
    {
        var r = RawLiteral(start);
        var parts = new List<string>();
        int i = SkipRawIndent(_b, r.ContentStart, r.ContentEnd, r.Indent);
        int run = i;
        while (i < r.ContentEnd)
        {
            int nl = SourceFile.NewLineLength(_b, i, r.ContentEnd);
            if (nl == 0)
            {
                i++;
                continue;
            }
            i += nl;
            parts.Add(_file.Slice(run, i));
            i = SkipRawIndent(_b, i, r.ContentEnd, r.Indent);
            run = i;
        }
        parts.Add(_file.Slice(run, r.ContentEnd));
        _out.Add(TokenKind.StringLit, start, _pos, string.Join("", parts));
    }

    // The content of a raw string: ContentStart to ContentEnd, and the indentation (in bytes) removed from the start of each line of it (0 on one line)
    private readonly record struct RawSpan(int ContentStart, int ContentEnd, int Indent);

    // Reads the delimiters of a raw string and advances _pos past the closing delimiter.
    // When whitespace and a newline follow the opening delimiter it is the multi-line form: everything up to that newline, the newline before the closing, and the closing line are removed from the content, and the byte count of the closing line's indentation is the indentation.
    // The form is decided only by what follows the opening delimiter, and a newline inside an interpolation hole does not change it. Newlines in the content are kept as the bytes written
    private RawSpan RawLiteral(int start)
    {
        int quotes = 0;
        while (_pos < _end && _b[_pos] == '"')
        {
            quotes++;
            _pos++;
        }
        int contentStart = _pos;
        int contentEnd = -1;
        while (_pos < _end)
        {
            if (_b[_pos] == '"')
            {
                int run = 0;
                while (_pos + run < _end && _b[_pos + run] == '"') run++;
                if (run >= quotes)
                {
                    contentEnd = _pos;
                    _pos += run;
                    break;
                }
                _pos += run;
                continue;
            }
            _pos++;
        }
        if (contentEnd < 0)
        {
            _diags.Error("CS8997", "Unterminated raw string literal", _file, start);
            contentEnd = _end;
        }
        int p = contentStart;
        while (p < contentEnd && (_b[p] == ' ' || _b[p] == '\t')) p++;
        int openNl = SourceFile.NewLineLength(_b, p, contentEnd);
        if (openNl == 0) return new RawSpan(contentStart, contentEnd, 0);
        int first = p + openNl;
        int lastNl = -1;
        int lastLine = first;
        int i = first;
        while (i < contentEnd)
        {
            int nl = SourceFile.NewLineLength(_b, i, contentEnd);
            if (nl == 0)
            {
                i++;
                continue;
            }
            lastNl = i;
            i += nl;
            lastLine = i;
        }
        return new RawSpan(first, lastNl < 0 ? first : lastNl, contentEnd - lastLine);
    }

    // The position after the `\` at p and the byte it escapes. A `\` that is the last byte escapes nothing, so the result never passes end
    private static int EscapedEnd(int p, int end) => p + 2 <= end ? p + 2 : end;

    // _pos points at '\'. Returns the string value of the escape read and advances _pos
    private string Escape(int litStart)
    {
        int at = _pos;
        int c = Peek(1);
        _pos = EscapedEnd(_pos, _end);
        switch (c)
        {
            case 'n': return "\n";
            case 't': return "\t";
            case 'r': return "\r";
            case '0': return char.ConvertFromUtf32(0);
            case '\\': return "\\";
            case '"': return "\"";
            case '\'': return "'";
            case 'a': return char.ConvertFromUtf32(7);
            case 'b': return char.ConvertFromUtf32(8);
            case 'f': return char.ConvertFromUtf32(12);
            case 'v': return char.ConvertFromUtf32(11);
            case 'e': return char.ConvertFromUtf32(27);
            case 'u':
                return CodePoint(HexDigits(4, litStart), litStart);
            case 'U':
                return CodePoint(HexDigits(8, litStart), litStart);
            case 'x':
                {
                    int v = 0;
                    int n = 0;
                    while (n < 4 && _pos < _end && HexValue(_b[_pos]) >= 0)
                    {
                        v = v * 16 + HexValue(_b[_pos]);
                        _pos++;
                        n++;
                    }
                    return char.ConvertFromUtf32(v);
                }
        }
        _diags.Error("CS1009", "Unrecognized escape sequence", _file, at);
        return "";
    }

    private int HexDigits(int count, int litStart)
    {
        int v = 0;
        for (int i = 0; i < count; i++)
        {
            int h = _pos < _end ? HexValue(_b[_pos]) : -1;
            if (h < 0)
            {
                _diags.Error("CS1009", "Unrecognized escape sequence", _file, litStart);
                return 0;
            }
            v = v * 16 + h;
            _pos++;
        }
        return v;
    }

    public static int HexValue(int c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }

    // Reads characters up to the closing quote, as Roslyn does: an unescaped quote always closes the literal, and a newline or the end of the file
    // ends it unclosed without becoming its content. The count of characters read decides between empty (CS1011), one, and too many (CS1012)
    private void CharLiteral(int start)
    {
        _pos++;
        int count = 0;
        int value = 0;
        while (true)
        {
            if (_pos >= _end || NewLine(_pos) > 0)
            {
                _diags.Error("CS1010", "Newline in constant", _file, start);
                break;
            }
            if (_b[_pos] == '\'')
            {
                _pos++;
                break;
            }
            int c = CharLiteralChar(start);
            if (count == 0) value = c;
            count++;
        }
        if (count == 0) _diags.Error("CS1011", "Empty character literal", _file, start);
        else if (count > 1) _diags.Error("CS1012", "Too many characters in character literal", _file, start);
        // Runtime: a char is one UTF-8 byte
        else if (value < 0) _diags.Refuse(Refusal.Syntax("NonAsciiCharLiteral", Reason.Runtime), _file, start);
        _out.Add(TokenKind.CharLit, start, _pos, (value < 0 ? 0 : value).ToString());
    }

    // Reads one character of a char literal (an escape, or one UTF-8 sequence) and returns its byte, or -1 when it is not a single ASCII byte
    private int CharLiteralChar(int litStart)
    {
        if (_b[_pos] == '\\')
        {
            var u = new Utf8Bytes(Escape(litStart));
            return u.Length == 1 ? u[0] : -1;
        }
        int c = _b[_pos];
        _pos++;
        while (_pos < _end && _b[_pos] >= 0x80 && _b[_pos] < 0xC0) _pos++;
        return c < 0x80 ? c : -1;
    }

    // Finds where the interpolated string ends, then gives its tokens
    private void Interp(int start, int prefix, bool verbatim)
    {
        _pos += prefix + 1;
        int contentStart = _pos;
        int depth = 0;
        int parens = 0;
        // A hole's format (after the `:` in `{x:F2}`) has escapes, like string literal text
        bool inFormat = false;
        while (true)
        {
            if (_pos >= _end)
            {
                _diags.Error("CS1010", "Newline in constant", _file, start);
                break;
            }
            int c = _b[_pos];
            if (inFormat)
            {
                if (c == '}')
                {
                    inFormat = false;
                    depth = 0;
                    _pos++;
                    continue;
                }
                if (!verbatim && c == '\\' || verbatim && c == '"' && Peek(1) == '"')
                {
                    _pos = EscapedEnd(_pos, _end);
                    continue;
                }
                if (c == '"' || !verbatim && NewLine(_pos) > 0) break;
                _pos++;
                continue;
            }
            if (depth == 0)
            {
                if (c == '"')
                {
                    if (verbatim && Peek(1) == '"')
                    {
                        _pos += 2;
                        continue;
                    }
                    break;
                }
                if (!verbatim && c == '\\')
                {
                    _pos = EscapedEnd(_pos, _end);
                    continue;
                }
                if (c == '{')
                {
                    if (Peek(1) == '{')
                    {
                        _pos += 2;
                        continue;
                    }
                    depth = 1;
                    parens = 0;
                    _pos++;
                    continue;
                }
                if (!verbatim && NewLine(_pos) > 0)
                {
                    _diags.Error("CS1010", "Newline in constant", _file, start);
                    break;
                }
                _pos++;
                continue;
            }
            // Inside a hole (quotes and brackets inside comments, strings, and characters are not counted)
            int skipped = SkipInHole(_b, _pos, _end);
            if (skipped > _pos)
            {
                _pos = skipped;
                continue;
            }
            if (c == '{') depth++;
            else if (c == '}') depth--;
            else if (c == '(' || c == '[') parens++;
            else if (c == ')' || c == ']') parens--;
            else if (c == ':' && depth == 1 && parens == 0)
            {
                inFormat = true;
                _pos++;
                continue;
            }
            _pos++;
        }
        int contentEnd = _pos;
        if (_pos < _end) _pos++;
        Interpolation(start, contentStart, contentEnd, verbatim);
    }

    // The tokens of the interpolated string from start to _pos whose content is contentStart to contentEnd: InterpStart, its text and holes, InterpEnd.
    // A text token covers the bytes from the start of the content or the end of a hole to the next hole or the end of the content, and has their value.
    // A hole whose closing brace is missing ends the content: a text token without value covers the rest
    private void Interpolation(int start, int contentStart, int contentEnd, bool verbatim)
    {
        _out.Add(TokenKind.InterpStart, start, contentStart, "");
        var b = _b;
        int i = contentStart;
        int segment = contentStart;
        var text = new List<string>();
        int run = i;
        while (i < contentEnd)
        {
            int c = b[i];
            if (c == '{' && i + 1 < contentEnd && b[i + 1] == '{' || c == '}' && i + 1 < contentEnd && b[i + 1] == '}')
            {
                text.Add(_file.Slice(run, i + 1));
                i += 2;
                run = i;
                continue;
            }
            // A `\` that ends the content ends the file too: the literal is already reported as unclosed, and C# does not report the `\` as well
            if (!verbatim && c == '\\' && i + 1 < contentEnd)
            {
                text.Add(_file.Slice(run, i));
                var escape = new Lexer(_file, _diags, i, contentEnd, _out);
                text.Add(escape.EscapeAt(i));
                i = escape.Position;
                run = i;
                continue;
            }
            if (verbatim && c == '"' && i + 1 < contentEnd && b[i + 1] == '"')
            {
                text.Add(_file.Slice(run, i + 1));
                i += 2;
                run = i;
                continue;
            }
            if (c == '{')
            {
                text.Add(_file.Slice(run, i));
                Text(segment, i, text);
                int holeStart = i + 1;
                int depth = 1;
                int j = holeStart;
                int formatAt = -1;
                int parens = 0;
                while (j < contentEnd)
                {
                    int d = b[j];
                    // Inside the format, everything up to `}` is literal text (escapes are skipped)
                    if (formatAt >= 0)
                    {
                        if (d == '}') break;
                        if (!verbatim && d == '\\' || verbatim && d == '"') j++;
                        j++;
                        continue;
                    }
                    // Do not count inside comments, strings, and characters
                    int skipped = SkipInHole(b, j, contentEnd);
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
                if (j >= contentEnd)
                {
                    MissingHoleClose(i, contentEnd);
                    segment = contentEnd;
                    run = contentEnd;
                    break;
                }
                Hole(i, holeStart, formatAt, j);
                i = j + 1;
                run = i;
                segment = i;
                continue;
            }
            i++;
        }
        text.Add(_file.Slice(run, contentEnd));
        Text(segment, contentEnd, text);
        _out.Add(TokenKind.InterpEnd, contentEnd, _pos, "");
    }

    // The tokens of a raw interpolated string from start to _pos: there are no escapes; a hole starts with as many { as there are $ and ends with the same number of }.
    // Extra { are kept as literal { characters. For multi-line strings, the indentation is removed from the start of each line of the literal parts (a newline inside a hole does not make a line)
    private void RawInterpolation(int start, RawSpan r, int dollars)
    {
        _out.Add(TokenKind.InterpStart, start, r.ContentStart, "");
        var b = _b;
        int end = r.ContentEnd;
        int i = SkipRawIndent(b, r.ContentStart, end, r.Indent);
        int segment = r.ContentStart;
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
                i = SkipRawIndent(b, i, end, r.Indent);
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
                int open = i + braces - dollars;
                text.Add(_file.Slice(run, open));
                Text(segment, open, text);
                int holeStart = i + braces;
                int j = holeStart;
                int depth = 0;
                int formatAt = -1;
                while (j < end)
                {
                    int d = b[j];
                    // Do not count inside comments, strings, and characters in the expression
                    int skipped = formatAt < 0 ? SkipInHole(b, j, end) : j;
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
                    MissingHoleClose(i, end);
                    segment = end;
                    run = end;
                    break;
                }
                Hole(open, holeStart, formatAt, j);
                i = j + dollars;
                run = i;
                segment = i;
                continue;
            }
            i++;
        }
        text.Add(_file.Slice(run, end));
        Text(segment, end, text);
        _out.Add(TokenKind.InterpEnd, end, _pos, "");
    }

    // The text token from start to end with the value of the pieces read, when the range is not empty
    private void Text(int start, int end, List<string> pieces)
    {
        if (end > start) _out.Add(TokenKind.InterpText, start, end, string.Join("", pieces));
        pieces.Clear();
    }

    // A hole whose braces start at open, from holeStart to close (the position of the closing }; formatAt is the position of the : of the format, or -1 when there is none).
    // A lexer of its own reads the expression and the alignment, so a hole starts with no directive state and ends with an End
    private void Hole(int open, int holeStart, int formatAt, int close)
    {
        _out.Add(TokenKind.InterpHoleOpen, open, holeStart, "");
        new Lexer(_file, _diags, holeStart, formatAt >= 0 ? formatAt : close, _out).Tokenize();
        if (formatAt < 0) return;
        // As in C#, a : with nothing after it and a format that ends in whitespace are errors.
        // A format reported here is left empty, so the binder does not report it a second time
        string format = "";
        if (formatAt + 1 == close) _diags.Error("CS8089", "Empty format specifier.", _file, formatAt);
        else if (EndsInWhitespace(_b, formatAt + 1, close)) _diags.Error("CS8088", "A format specifier may not contain trailing whitespace.", _file, formatAt);
        else format = _file.Slice(formatAt + 1, close);
        _out.Add(TokenKind.InterpFormat, formatAt, close, format);
    }

    // The hole at pos does not close before the end of the content (also when a comment runs to the end of the line containing the closing }).
    // The rest of the content, from pos to end, is a text token without value
    private void MissingHoleClose(int pos, int end)
    {
        _diags.Error("CS8076", "Missing close delimiter '}' for interpolated expression started with '{'", _file, pos);
        _out.Add(TokenKind.InterpText, pos, end, "");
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

    // The character of an escape's code point. Unpaired surrogates (which cannot be UTF-8) and out-of-range values are rejected
    private string CodePoint(int v, int litStart)
    {
        if (v >= 0xD800 && v <= 0xDFFF)
        {
            // Runtime: strings are UTF-8, which has no encoding of a lone surrogate
            _diags.Refuse(Refusal.Syntax("LoneSurrogateLiteral", Reason.Runtime), _file, litStart);
            return "";
        }
        if (v < 0 || v > 0x10FFFF)
        {
            _diags.Error("CS1009", "Unrecognized escape sequence", _file, litStart);
            return "";
        }
        return char.ConvertFromUtf32(v);
    }

    private void Punct(int start)
    {
        int c = _b[_pos];
        int c1 = Peek(1);
        int c2 = Peek(2);
        int len = 1;
        switch (c)
        {
            case '+':
                if (c1 == '+' || c1 == '=') len = 2;
                break;
            case '-':
                if (c1 == '-' || c1 == '=' || c1 == '>') len = 2;
                break;
            case '*':
            case '/':
            case '%':
            case '^':
            case '!':
                if (c1 == '=') len = 2;
                break;
            case '=':
                if (c1 == '=' || c1 == '>') len = 2;
                break;
            case '<':
                if (c1 == '<') len = c2 == '=' ? 3 : 2;
                else if (c1 == '=') len = 2;
                break;
            case '>':
                // `>>` is formed by the parser from two adjacent `>` (to distinguish it from generic closing brackets)
                if (c1 == '=') len = 2;
                break;
            case '&':
                if (c1 == '&' || c1 == '=') len = 2;
                break;
            case '|':
                if (c1 == '|' || c1 == '=') len = 2;
                break;
            case '?':
                if (c1 == '?') len = c2 == '=' ? 3 : 2;
                else if (c1 == '.' && !(c2 >= '0' && c2 <= '9')) len = 2;
                break;
            case ':':
                if (c1 == ':') len = 2;
                break;
            case '.':
                if (c1 == '.') len = 2;
                break;
            case '(':
            case ')':
            case '{':
            case '}':
            case '[':
            case ']':
            case ';':
            case ',':
            case '~':
                break;
            default:
                _diags.Error("CS1056", "Unexpected character", _file, start);
                break;
        }
        _pos += len;
        _out.Add(TokenKind.Punct, start, _pos, _file.Slice(start, _pos));
    }
}
