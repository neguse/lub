using Common;

namespace Parse;

// A mistake in a token, by its first byte and the one behind it.
record struct Mistake(int Start, int End, string Text);

// Docs holds the text of the `///` lines in front of a token, by the number of the token.
record struct Lexed(List<Token> Tokens, Dictionary<int, string> Docs, List<int> LineStarts, List<Mistake> Mistakes)
{
    // How far the line of a byte is indented, for a byte that is the first of its line behind the spaces.
    public int ColumnAt(int start) => start - LineStarts[Lines.At(LineStarts, start)];

    // The number of the first token on the line of token number `number`.
    public int FirstOfLine(int number)
    {
        var first = number;
        while (first > 0 && !Tokens[first].StartsLine) first--;
        return first;
    }
}

// A sign, and what is wrong with it when only C# has it. Then Kind is the one that comes nearest.
record struct Sign(TokenKind Kind, int Length, string? Wrong);

// Cuts the text of a file into tokens. A mistake in a token is reported here, and the token stands for what was meant.
class Lexer
{
    const int DeepestNesting = 100;

    public required string Text;
    public required List<byte> Source; // the bytes of Text
    public required WordTable Seen;
    int at = 0;
    bool startsLine = true;
    int holes = 0; // how many holes of $"..." the lexer stands in
    List<Token> tokens = [];
    Dictionary<int, string> docs = [];
    List<Mistake> mistakes = [];

    public static Lexed Read(string text)
    {
        var source = text.Utf8();
        var lexer = new Lexer { Text = text, Source = source, Seen = new WordTable { Text = text, Source = source } };
        var lineStarts = lexer.ReadLines();
        // The mark that some editors put in front of UTF-8.
        if (lexer.Byte(0) == 0xEF && lexer.Byte(1) == 0xBB && lexer.Byte(2) == 0xBF) lexer.at = 3;
        while (lexer.at < lexer.Source.Count) lexer.Next();
        lexer.Add(TokenKind.End, lexer.at);
        return new Lexed(lexer.tokens, lexer.docs, lineStarts, lexer.mistakes);
    }

    // 0 behind the last byte. A 0 in the text has been refused by AskCharacter.
    int Byte(int place)
    {
        if (place < Source.Count) return Source[place];
        return 0;
    }

    // The first byte of each line. All characters are asked on the way.
    List<int> ReadLines()
    {
        var source = Source;
        List<int> starts = [0];
        for (var i = 0; i < source.Count; i++)
        {
            int b = source[i];
            if (b >= ' ' && b < 0x80) continue;
            if (b == '\n') starts.Add(i + 1);
            else AskCharacter(i, b);
        }
        return starts;
    }

    // C# also ends a line, and with it a comment or a string, at a CR alone and at three characters that nobody sees. So these stand nowhere.
    void AskCharacter(int place, int b)
    {
        if (b < ' ' && b != '\t' && !(b == '\r' && Byte(place + 1) == '\n'))
            Refuse(place, place + 1, "a control character can not stand in a file; in a string write \\u and its number");
        else if (b == 0xC2 && Byte(place + 1) == 0x85 || b == 0xE2 && Byte(place + 1) == 0x80 && (Byte(place + 2) == 0xA8 || Byte(place + 2) == 0xA9))
            Refuse(place, place + (b == 0xC2 ? 2 : 3), "C# ends a line at this character; in a string write \\u0085, \\u2028 or \\u2029");
    }

    void Refuse(int start, int end, string text)
    {
        mistakes.Add(new Mistake(start, end, text));
    }

    void Add(TokenKind kind, int start)
    {
        AddText(kind, start, "");
    }

    void AddText(TokenKind kind, int start, string text)
    {
        tokens.Add(new Token(kind, start, at, startsLine, text));
        startsLine = false;
    }

    string Slice(int start, int end) => Text.Slice(start, end - start);

    // `pieces`, and behind them what stands from `from` up to here.
    string Joined(List<string> pieces, int from)
    {
        var last = Slice(from, at);
        if (pieces.Count == 0) return last;
        pieces.Add(last);
        return pieces.Join("");
    }

    static bool IsDigit(int b) => b >= '0' && b <= '9';
    static bool IsLetter(int b) => b >= 'a' && b <= 'z' || b >= 'A' && b <= 'Z' || b == '_';
    bool AtLineEnd() => at >= Source.Count || Byte(at) == '\n' || Byte(at) == '\r';

    void GoToLineEnd()
    {
        var source = Source;
        var end = at;
        while (end < source.Count && source[end] != '\n' && source[end] != '\r') end++;
        at = end;
    }

    bool StandsHere(int first, int second, int third) => Byte(at) == first && Byte(at + 1) == second && Byte(at + 2) == third;

    // One token, or one piece of what stands between two.
    void Next()
    {
        var b = Byte(at);
        if (IsLetter(b) || b >= 0x80)
        {
            Word();
            return;
        }
        switch (b)
        {
            case ' ': Spaces(); break;
            case '\n':
                at++;
                startsLine = true;
                break;
            case '"':
                if (StandsHere('"', '"', '"')) RawString();
                else String();
                break;
            case '\'': Character(); break;
            case '$':
                if (Byte(at + 1) == '"' && !(Byte(at + 2) == '"' && Byte(at + 3) == '"')) Interpolation();
                else Prefix();
                break;
            case '@': Prefix(); break;
            default:
                if (IsDigit(b)) Number();
                else if (b < ' ') at++;
                else if (b == '/' && Byte(at + 1) == '/') LineComment();
                else if (b == '/' && Byte(at + 1) == '*') BlockComment();
                else if (b == '#' && startsLine) Directive();
                else ReadSign();
                break;
        }
    }

    void Spaces()
    {
        var source = Source;
        var end = at + 1;
        while (end < source.Count && source[end] == ' ') end++;
        at = end;
    }

    void LineComment()
    {
        var start = at;
        GoToLineEnd();
        if (!startsLine || Byte(start + 2) != '/' || Byte(start + 3) == '/') return;
        var line = Slice(Byte(start + 3) == ' ' ? start + 4 : start + 3, at);
        docs[tokens.Count] = docs.GetOrNull(tokens.Count) is { } before ? $"{before}\n{line}" : line;
    }

    void BlockComment()
    {
        var start = at;
        at += 2;
        while (at < Source.Count && !(Byte(at) == '*' && Byte(at + 1) == '/'))
        {
            if (Byte(at) == '\n') startsLine = true;
            at++;
        }
        if (at < Source.Count) at += 2;
        else Refuse(start, start + 2, "this comment has no end; write */");
    }

    void Directive()
    {
        var start = at;
        GoToLineEnd();
        Refuse(start, at, "there are no lines with #; write a const bool and if");
    }

    void Word()
    {
        var source = Source;
        var start = at;
        var end = start;
        var key = 0L;
        var isEnglish = true;
        while (end < source.Count)
        {
            int b = source[end];
            if (b >= 0x80) isEnglish = false;
            else if (!IsLetter(b) && !IsDigit(b)) break;
            key = WordTable.NextKey(key, b);
            end++;
        }
        at = end;
        var word = Seen.Read(start, end, key);
        if (!isEnglish) Refuse(start, end, "outside of strings and comments there are only the letters a to z, digits and signs");
        AddText(word.Kind, start, word.Text);
    }

    // ---- Numbers

    // digits, digits.digits, digits e digits, 0x digits, and behind them f or L. One with a mistake is read as 0. Whether a whole number fits is up
    // to the parser, which knows of a minus in front.
    void Number()
    {
        var start = at;
        var isHex = Byte(at) == '0' && (Byte(at + 1) == 'x' || Byte(at + 1) == 'X');
        var isReal = false;
        var isOldExponent = false;
        if (isHex) at += 2;
        var areDigits = Digits(isHex);
        if (!isHex && Byte(at) == '.' && IsDigit(Byte(at + 1)))
        {
            isReal = true;
            at++;
            areDigits = Digits(false) && areDigits;
        }
        if (!isHex && (Byte(at) == 'e' || Byte(at) == 'E') && (IsDigit(Byte(at + 1)) || Byte(at + 1) == '+' || Byte(at + 1) == '-'))
        {
            isReal = true;
            isOldExponent = Byte(at) == 'E' || Byte(at + 1) == '+';
            at += IsDigit(Byte(at + 1)) ? 1 : 2;
            areDigits = Digits(false) && areDigits;
        }
        var suffixStart = at;
        while (IsLetter(Byte(at)) || IsDigit(Byte(at))) at++;
        var suffix = at == suffixStart ? "" : Slice(suffixStart, at);
        var kind = isReal || suffix == "f" ? TokenKind.RealLiteral : TokenKind.IntegerLiteral;
        var isFloat = suffix == "f";
        var mistake = !areDigits ? "a _ in a number stands between two digits"
            : isHex && Byte(start + 1) == 'X' ? "a number in base 16 begins with 0x"
            : isOldExponent ? "an exponent is written e9 or e-9"
            : WrongSuffix(suffix, isReal) is { } wrong ? wrong
            : kind == TokenKind.IntegerLiteral || IsFinite(Slice(start, suffixStart), isFloat) ? ""
            : isFloat ? "this number does not fit into a float"
            : "this number does not fit into a double";
        if (mistake != "") Refuse(start, at, mistake);
        AddText(kind, start, mistake == "" ? Slice(start, at) : isReal ? "0.0" : "0");
    }

    // Steps over digits with _ between them. false when there is none, or when a _ stands at one of their ends.
    bool Digits(bool isHex)
    {
        var first = Byte(at);
        var last = 0;
        while (IsDigit(Byte(at)) || Byte(at) == '_' || isHex && (Byte(at) >= 'a' && Byte(at) <= 'f' || Byte(at) >= 'A' && Byte(at) <= 'F'))
        {
            last = Byte(at);
            at++;
        }
        return last != 0 && last != '_' && first != '_';
    }

    static string? WrongSuffix(string suffix, bool isReal) => suffix switch
    {
        "" or "f" => null,
        "L" => isReal ? "L stands only behind a whole number" : null,
        "l" => "the suffix of a long is L",
        "F" => "the suffix of a float is f",
        "d" or "D" => "a double has no suffix; write 1.0",
        "m" or "M" => "there is no decimal; write a double or a long",
        "u" or "U" or "ul" or "UL" or "uL" or "Ul" or "lu" or "LU" or "lU" or "Lu" => "there are no numbers without a sign; write an int or a long",
        _ => "this is no number",
    };

    static bool IsFinite(string digits, bool isFloat)
    {
        var text = digits.Replace("_", "");
        if (isFloat) return text.ToFloatOrNull() is { } f && float.IsFinite(f);
        return text.ToDoubleOrNull() is { } d && double.IsFinite(d);
    }

    // ---- Characters and strings

    void Character()
    {
        var start = at;
        at++;
        var known = mistakes.Count;
        var code = AtLineEnd() || Byte(at) == '\'' ? 0 : Byte(at) == '\\' ? Escape() : WholeCharacter();
        if (mistakes.Count > known)
        {
            while (!AtLineEnd() && Byte(at) != '\'') at++;
            if (!AtLineEnd()) at++;
        }
        else if (at > start + 1 && Byte(at) == '\'') at++;
        else
        {
            while (!AtLineEnd() && Byte(at) != '\'') at++;
            while (Byte(at) == '\'') at++;
            Refuse(start, at, "between two ' stands one character; a string is written with \"");
        }
        if (code > 0xFFFF) Refuse(start, at, "a character above \\uFFFF can not stand between two '; write its number");
        AddText(TokenKind.CharacterLiteral, start, Texts.CharOf(code));
    }

    // The number of the character that begins here, and a step over all its bytes.
    int WholeCharacter()
    {
        var first = Byte(at);
        var count = first < 0x80 ? 1 : first < 0xE0 ? 2 : first < 0xF0 ? 3 : 4;
        var code = count == 1 ? first : first & (0xFF >>> (count + 1));
        for (var i = 1; i < count; i++) code = code << 6 | Byte(at + i) & 0x3F;
        at += count;
        return code;
    }

    // The number of the character that a \ stands for.
    int Escape()
    {
        var start = at;
        var letter = Byte(at + 1);
        at += 2;
        switch (letter)
        {
            case '\\' or '"' or '\'': return letter;
            case '0': return 0;
            case 'n': return '\n';
            case 'r': return '\r';
            case 't': return '\t';
            case 'u': return EscapedNumber(start, 4);
            case 'U': return EscapedNumber(start, 8);
            default:
                at = start + 1;
                if (!AtLineEnd()) Refuse(start, at, "behind \\ stands one of \\ \" ' 0 n r t, u with 4 digits or U with 8 digits");
                return '\\';
        }
    }

    int EscapedNumber(int start, int count)
    {
        var code = 0L;
        for (var i = 0; i < count; i++)
        {
            var digit = HexDigit(Byte(at));
            if (digit < 0)
            {
                Refuse(start, at, $"here stand {count} digits in base 16");
                return 0;
            }
            code = code * 16 + digit;
            at++;
        }
        if (code > 0x10FFFF || code >= 0xD800 && code <= 0xDFFF)
        {
            Refuse(start, at, "there is no character with this number; one above \\uFFFF is written \\U0001F44D");
            return 0;
        }
        return (int)code;
    }

    // The value of a digit in base 16, or -1.
    public static int HexDigit(int b) =>
        IsDigit(b) ? b - '0' : b >= 'a' && b <= 'f' ? b - 'a' + 10 : b >= 'A' && b <= 'F' ? b - 'A' + 10 : -1;

    void String()
    {
        var start = at;
        List<string> pieces = [];
        at++;
        var from = at;
        while (!AtLineEnd() && Byte(at) != '"')
        {
            if (Byte(at) == '\\')
            {
                pieces.Add(Slice(from, at));
                pieces.Add(Texts.CharOf(Escape()));
                from = at;
            }
            else at++;
        }
        var text = Joined(pieces, from);
        if (!AtLineEnd()) at++;
        else if (holes == 0) Refuse(start, at, "a string ends with \" on the line where it begins");
        AddString(start, text);
    }

    void AddString(int start, string text)
    {
        if (Byte(at) == 'u' && Byte(at + 1) == '8')
        {
            at += 2;
            Refuse(start, at, "there is no u8; write \"text\".Utf8()");
        }
        AddText(TokenKind.StringLiteral, start, text);
    }

    // """text""" on one line, or lines between a """ that ends its line and one that begins its own. The spaces in front of that one are taken
    // away from every line.
    void RawString()
    {
        var start = at;
        var quotes = Quotes();
        // With more than three of them C# reads up to as many. Where they do not come again, three were meant.
        var ending = 3;
        for (var i = at; quotes > 3 && i < Source.Count && ending == 3; i++)
            if (QuotesFrom(i) >= quotes) ending = quotes;
        var text = "";
        var firstLine = at;
        while (Byte(at) == ' ' || Byte(at) == '\t') at++;
        if (AtLineEnd()) text = RawLines(start, quotes, ending);
        else
        {
            at = firstLine;
            while (!AtLineEnd() && QuotesFrom(at) < ending) at++;
            text = Slice(firstLine, at);
            if (AtLineEnd())
            {
                Refuse(firstLine, at, "behind the first \"\"\" of a string of several lines stands nothing; without them, write \"\"\" at the end of this line");
                text = $"{text}{RawLines(start, quotes, ending)}";
            }
            else if (Quotes() != 3 || quotes != 3) Refuse(start, at, "a raw string stands between three \" and three \"");
        }
        AddString(start, text);
    }

    // Steps over the " that stand here and counts them.
    int Quotes()
    {
        var count = QuotesFrom(at);
        at += count;
        return count;
    }

    int QuotesFrom(int start)
    {
        var end = start;
        while (Byte(end) == '"') end++;
        return end - start;
    }

    // The text of the lines. `ending`: how many " end the string.
    string RawLines(int start, int quotes, int ending)
    {
        List<int> lines = [];
        while (at < Source.Count)
        {
            var end = at;
            at += Byte(at) == '\r' && Byte(at + 1) == '\n' ? 2 : 1;
            var line = at;
            while (Byte(at) == ' ' || Byte(at) == '\t') at++;
            if (QuotesFrom(at) >= ending)
            {
                var close = at;
                if (Quotes() != 3 || quotes != 3) Refuse(start, start + quotes, "a raw string stands between three \" and three \"");
                else if (lines.Count == 0) Refuse(start, start + quotes, "between the two \"\"\" stands at least one line");
                else return lines.Select(first => RawLine(first, end, line, close - line)).Join("");
                return "";
            }
            lines.Add(line);
            while (!AtLineEnd() && QuotesFrom(at) < ending) at++;
            if (!AtLineEnd())
            {
                Refuse(at, at + 3, "the \"\"\" that ends this string stands on a line of its own");
                _ = Quotes();
                return "";
            }
        }
        Refuse(start, at, "this string has no end; write \"\"\" on a line of its own");
        return "";
    }

    // The line that begins at `line`, with the end of the line as it stands in the file, but not beyond `end`. The `width` bytes at `spaces` are
    // those that stand in front of the closing quotes.
    string RawLine(int line, int end, int spaces, int width)
    {
        var from = line;
        while (from < line + width && Byte(from) == Byte(spaces + from - line)) from++;
        if (from < line + width && Byte(from) != '\r' && Byte(from) != '\n')
            Refuse(line, from + 1, "a line of this string begins with the same spaces and tabs as the \"\"\" that ends it");
        var next = from;
        while (next < end && Byte(next) != '\n') next++;
        return Slice(from, Math.Min(next + 1, end));
    }

    // $"...", @"..." and @name of C#.
    void Prefix()
    {
        var start = at;
        var isVerbatim = false;
        while (Byte(at) == '$' || Byte(at) == '@')
        {
            if (Byte(at) == '@') isVerbatim = true;
            at++;
        }
        if (Byte(at) == '"' && !isVerbatim)
        {
            Refuse(start, at, "there is no $ in front of \"\"\"; write $\"...\" for each line");
            RawString();
        }
        else if (Byte(at) == '"')
        {
            at++;
            while (at < Source.Count && (Byte(at) != '"' || Byte(at + 1) == '"')) at += Byte(at) == '"' ? 2 : 1;
            if (at < Source.Count) at++;
            Refuse(start, start + 2, "there is no @\"...\"; write \"\"\"");
            AddText(TokenKind.StringLiteral, start, "");
        }
        else if (IsLetter(Byte(at)))
        {
            var word = at;
            while (IsLetter(Byte(at)) || IsDigit(Byte(at))) at++;
            Refuse(start, at, "a name has no @; take another word");
            AddText(TokenKind.Name, start, Slice(word, at));
        }
        else
        {
            Refuse(start, at, "this sign is not in the language");
            Add(TokenKind.Wrong, start);
        }
    }

    // ---- $"..."

    // What is still open inside of a hole when the line ends is reported once, by the string on the outside.
    void Interpolation()
    {
        var start = at;
        var known = mistakes.Count;
        at += 2;
        Add(TokenKind.InterpolationStart, start);
        InterpolationText();
        while (Byte(at) == '{' && Hole()) InterpolationText();
        var end = at;
        if (Byte(at) == '"') at++;
        Add(TokenKind.InterpolationEnd, end);
        if (holes == 0 && mistakes.Count == known && (end == at || Slice(start, at).Contains("\n"))) Refuse(start, at, "$\"...\" ends on the line where it begins");
    }

    void InterpolationText()
    {
        var start = at;
        List<string> pieces = [];
        var copied = at; // what stands in front of it is in `pieces`
        while (!AtLineEnd() && Byte(at) != '"' && (Byte(at) != '{' || Byte(at + 1) == '{'))
        {
            var from = at;
            var b = Byte(at);
            if (b == '\\')
            {
                pieces.Add(Slice(copied, at));
                var code = Escape();
                if (code == '{' || code == '}') Refuse(from, at, "in $\"...\" a brace is written {{ or }}");
                pieces.Add(Texts.CharOf(code));
                copied = at;
            }
            else
            {
                at++;
                if (b == '}' && Byte(at) != '}') Refuse(from, at, "in $\"...\" a brace is written {{ or }}");
                else if (b == '{' || b == '}')
                {
                    pieces.Add(Slice(copied, at));
                    at++;
                    copied = at;
                }
            }
        }
        if (at > start) AddText(TokenKind.InterpolationText, start, Joined(pieces, copied));
    }

    // {value} or {value:format}. false when the line ends before the }.
    bool Hole()
    {
        var start = at;
        at++;
        Add(TokenKind.HoleStart, start);
        if (holes == DeepestNesting)
        {
            while (!AtLineEnd()) at++;
            Refuse(start, at, "this is nested too deeply");
            return false;
        }
        holes++;
        var open = 0;
        while ((!AtLineEnd() || GoesOnBelow()) && (open > 0 || Byte(at) != '}'))
        {
            var b = Byte(at);
            if (b == '(' || b == '[' || b == '{') open++;
            if ((b == ')' || b == ']' || b == '}') && open > 0) open--;
            if (b == ':' && open == 0 && Byte(at + 1) != ':') Format();
            else Next();
        }
        holes--;
        if (AtLineEnd()) return false;
        at++;
        Add(TokenKind.HoleEnd, at - 1);
        return true;
    }

    // Whether the hole ends on one of the next lines, which C# allows: a } and a " stand there, and nothing in front of them that ends a
    // statement. Steps to where it goes on.
    bool GoesOnBelow()
    {
        var end = at;
        while (end < Source.Count && Byte(end) != '}' && Byte(end) != '{' && Byte(end) != ';' && Byte(end) != '"') end++;
        if (Byte(end) != '}') return false;
        while (end < Source.Count && Byte(end) != '\n' && Byte(end) != '"') end++;
        if (Byte(end) != '"') return false;
        while (Byte(at) == '\r' || Byte(at) == '\n' || Byte(at) == ' ' || Byte(at) == '\t') at++;
        return true;
    }

    void Format()
    {
        var start = at;
        at++;
        while (!AtLineEnd() && Byte(at) != '}' && Byte(at) != '"') at++;
        AddText(TokenKind.HoleFormat, start, Slice(start + 1, at));
    }

    // ---- Signs

    void ReadSign()
    {
        var start = at;
        var sign = SignAt(Byte(at), Byte(at + 1), Byte(at + 2));
        at += sign.Length;
        if (sign.Wrong is { } wrong) Refuse(start, at, wrong);
        Add(sign.Kind, start);
    }

    static Sign One(TokenKind kind) => new Sign(kind, 1, null);
    static Sign Two(TokenKind kind) => new Sign(kind, 2, null);

    // The longest sign that begins with these three bytes.
    static Sign SignAt(int a, int b, int c) => a switch
    {
        '{' => One(TokenKind.OpenBrace),
        '}' => One(TokenKind.CloseBrace),
        '[' => One(TokenKind.OpenBracket),
        ']' => One(TokenKind.CloseBracket),
        '(' => One(TokenKind.OpenParen),
        ')' => One(TokenKind.CloseParen),
        ',' => One(TokenKind.Comma),
        ';' => One(TokenKind.Semicolon),
        '~' => One(TokenKind.Tilde),
        '.' => b == '.' ? Two(TokenKind.DotDot) : One(TokenKind.Dot),
        ':' => b == ':' ? new Sign(TokenKind.Dot, 2, "there is no ::; a type has a name of one word that no other has") : One(TokenKind.Colon),
        '?' => b != '?' ? One(TokenKind.Question)
            : c == '=' ? new Sign(TokenKind.Equal, 3, "there is no ??=; write if (x == null) x = y;")
            : Two(TokenKind.QuestionQuestion),
        '=' => b == '=' ? Two(TokenKind.EqualEqual) : b == '>' ? Two(TokenKind.Arrow) : One(TokenKind.Equal),
        '!' => b == '=' ? Two(TokenKind.ExclamationEqual) : One(TokenKind.Exclamation),
        '<' => b == '<' ? (c == '=' ? new Sign(TokenKind.LessLessEqual, 3, null) : Two(TokenKind.LessLess))
            : b == '=' ? Two(TokenKind.LessEqual)
            : One(TokenKind.Less),
        '>' => b == '=' ? Two(TokenKind.GreaterEqual) : One(TokenKind.Greater),
        '+' => b == '+' ? Two(TokenKind.PlusPlus) : b == '=' ? Two(TokenKind.PlusEqual) : One(TokenKind.Plus),
        '-' => b == '-' ? Two(TokenKind.MinusMinus)
            : b == '=' ? Two(TokenKind.MinusEqual)
            : b == '>' ? new Sign(TokenKind.Dot, 2, "there is no ->; write a point")
            : One(TokenKind.Minus),
        '*' => b == '=' ? Two(TokenKind.StarEqual) : One(TokenKind.Star),
        '/' => b == '=' ? Two(TokenKind.SlashEqual) : One(TokenKind.Slash),
        '%' => b == '=' ? Two(TokenKind.PercentEqual) : One(TokenKind.Percent),
        '&' => b == '&' ? Two(TokenKind.AmpersandAmpersand) : b == '=' ? Two(TokenKind.AmpersandEqual) : One(TokenKind.Ampersand),
        '|' => b == '|' ? Two(TokenKind.BarBar) : b == '=' ? Two(TokenKind.BarEqual) : One(TokenKind.Bar),
        '^' => b == '=' ? Two(TokenKind.CaretEqual) : One(TokenKind.Caret),
        _ => new Sign(TokenKind.Wrong, 1, "this sign is not in the language"),
    };
}
