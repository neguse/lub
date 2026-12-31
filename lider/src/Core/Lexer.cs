// Splits the lines of TinyC# source into tokens (docs/tcs/language.md chapter 3).
// Source that is being typed is wrong most of the time, so anything is accepted: what is no token of the language becomes a Mark, one character at a time.

namespace LiderCore;

enum TokenKind { Space, Comment, Text, Number, Name, Mark }

record struct Token(TokenKind Kind, string Text);

// What a line leaves open for the next one: a /* */ or a """ """
enum LineState { Code, Comment, RawText }

static class Lexer
{
    // Adds the tokens of line to tokens. state is what the line before left open; returns what this one leaves open
    public static LineState Read(string line, LineState state, List<Token> tokens)
    {
        var at = 0;
        while (at < line.ByteCount())
        {
            var open = state;
            var from = at;
            if (state == LineState.Code)
            {
                if (Has(line, at, "/*"))
                {
                    open = LineState.Comment;
                    from = at + 2;
                }
                else if (Has(line, at, "\"\"\""))
                {
                    open = LineState.RawText;
                    from = at + 3;
                }
            }
            if (open == LineState.Code)
            {
                var (kind, end) = TokenAt(line, at);
                tokens.Add(new Token(kind, line.Slice(at, end - at)));
                at = end;
                continue;
            }
            var close = open == LineState.Comment ? "*/" : "\"\"\"";
            var of = open == LineState.Comment ? TokenKind.Comment : TokenKind.Text;
            if (line.IndexOrNull(close, from) is not { } closing)
            {
                tokens.Add(new Token(of, line.Slice(at)));
                return open;
            }
            var stop = closing + close.ByteCount();
            tokens.Add(new Token(of, line.Slice(at, stop - at)));
            state = LineState.Code;
            at = stop;
        }
        return state;
    }

    // Whether nothing in line can open or close a /* */ or a """ """. True for most lines, and seen in far less time than it takes to read the tokens
    public static bool IsPlain(string line, LineState state) => state switch
    {
        LineState.Code => !line.Contains("/*") && !line.Contains("\"\"\""),
        LineState.Comment => !line.Contains("*/"),
        LineState.RawText => !line.Contains("\"\"\""),
    };

    // What line leaves open
    public static LineState After(string line, LineState state) => IsPlain(line, state) ? state : Read(line, state, []);

    public static bool IsDigit(int b) => b >= '0' && b <= '9';

    // Whether the byte can stand in a name
    public static bool IsNameByte(int b) => (b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || b == '_' || IsDigit(b);

    // Position behind the name characters from byte at onward
    public static int NameEnd(string s, int at)
    {
        while (at < s.ByteCount() && IsNameByte(s.ByteAt(at)))
            at++;
        return at;
    }

    // Position of the first of the name characters in front of byte at
    public static int NameStart(string s, int at)
    {
        while (at > 0 && IsNameByte(s.ByteAt(at - 1)))
            at--;
        return at;
    }

    // The name that byte at of s is in, or that ends there ("" if there is none), and where it starts
    public static (int Start, string Name) NameAround(string s, int at)
    {
        var start = NameStart(s, at);
        return (start, s.Slice(start, NameEnd(s, at) - start));
    }

    // Whether s has the ASCII text part at byte at
    static bool Has(string s, int at, string part)
    {
        for (var i = 0; i < part.ByteCount(); i++)
            if (at + i >= s.ByteCount() || s.ByteAt(at + i) != part.ByteAt(i))
                return false;
        return true;
    }

    // The token at byte at that ends on the line, and the position behind it
    static (TokenKind Kind, int End) TokenAt(string line, int at)
    {
        var b = line.ByteAt(at);
        if (IsSpace(b))
        {
            var end = at + 1;
            while (end < line.ByteCount() && IsSpace(line.ByteAt(end)))
                end++;
            return (TokenKind.Space, end);
        }
        if (Has(line, at, "//"))
            return (TokenKind.Comment, line.ByteCount());
        if (b == '"' || b == '\'' || Has(line, at, "$\""))
            return (TokenKind.Text, QuotedEnd(line, at));
        if (IsDigit(b))
            return (TokenKind.Number, NumberEnd(line, at));
        if (IsNameByte(b))
            return (TokenKind.Name, NameEnd(line, at));
        return (TokenKind.Mark, line.NextAt(at));
    }

    static bool IsSpace(int b) => b == ' ' || b == '\t' || b == '\r';

    // Position behind the closing quote of the "…", $"…" or '…' that starts at byte at (the end of the line if it is not closed)
    static int QuotedEnd(string line, int at)
    {
        var filled = line.ByteAt(at) == '$';
        var i = filled ? at + 1 : at;
        var quote = line.ByteAt(i);
        i++;
        while (i < line.ByteCount() && line.ByteAt(i) != quote)
        {
            if (filled && line.ByteAt(i) == '{')
                i = HoleEnd(line, i);
            else
                i += line.ByteAt(i) == '\\' ? 2 : 1;
        }
        return Math.Min(i + 1, line.ByteCount());
    }

    // Position behind the { } of a $"…" that starts at byte at. The strings in it have quotes of their own
    static int HoleEnd(string line, int at)
    {
        if (Has(line, at, "{{"))
            return at + 2;
        var depth = 0;
        var i = at;
        while (i < line.ByteCount())
        {
            var b = line.ByteAt(i);
            if (b == '"' || b == '\'' || Has(line, i, "$\""))
            {
                i = QuotedEnd(line, i);
                continue;
            }
            i++;
            if (b == '{')
                depth++;
            else if (b == '}')
                depth--;
            if (depth == 0)
                break;
        }
        return i;
    }

    static int NumberEnd(string line, int at)
    {
        if (Has(line, at, "0x"))
            return NameEnd(line, at + 2);
        var i = Digits(line, at);
        if (Has(line, i, ".") && i + 1 < line.ByteCount() && IsDigit(line.ByteAt(i + 1)))
            i = Digits(line, i + 1);
        if (Has(line, i, "e"))
        {
            var power = Has(line, i + 1, "-") ? i + 2 : i + 1;
            if (power < line.ByteCount() && IsDigit(line.ByteAt(power)))
                i = Digits(line, power);
        }
        return Has(line, i, "f") || Has(line, i, "L") ? i + 1 : i;
    }

    static int Digits(string line, int at)
    {
        while (at < line.ByteCount() && (IsDigit(line.ByteAt(at)) || line.ByteAt(at) == '_'))
            at++;
        return at;
    }
}
