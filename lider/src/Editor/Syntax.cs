// TinyC# highlighting: gives every token of a line a color (Style.Syntax).
// Joins adjacent tokens of the same color, and a token after a whitespace-only one, into one (Lite XL's push_token).
// The text has no newlines, so the newline at the end of a line is not a token.
using LiderCore;

namespace LiderEditor;

enum TokenColor { Normal, Symbol, Comment, Keyword, Type, Number, Literal, Text, Operator, Function }

// A piece of a line that is drawn in one color
record struct ColoredText(TokenColor Color, string Text);

// The colors of one line
class LineColors
{
    public required string Text;
    // What the previous line left open, and what this one leaves open
    public required LineState Before;
    public LineState After = LineState.Code;
    public List<ColoredText> Parts = [];
}

// Rebuilds the colors of each doc line as far as needed and remembers them.
// Lines from the edited one onward are marked for rebuilding, and when requested they are rebuilt in order from the previous line's state
class Highlighter
{
    List<LineColors?> lines = [];
    public bool CSharp = false;
    // For lines from here on, the previous line's state may have changed
    int firstInvalid = 1;

    public void SetCSharp(bool on)
    {
        if (on == CSharp)
            return;
        CSharp = on;
        Reset();
    }

    public void Reset()
    {
        lines.Clear();
        firstInvalid = 1;
    }

    public void InsertNotify(int line, int n)
    {
        firstInvalid = Math.Min(firstInvalid, line);
        for (var i = 0; i < n && line - 1 <= lines.Count; i++)
            lines.Insert(Math.Min(line - 1, lines.Count), null);
    }

    public void RemoveNotify(int line, int n)
    {
        firstInvalid = Math.Min(firstInvalid, line);
        for (var i = 0; i < n && line < lines.Count; i++)
            lines.RemoveAt(line);
    }

    // The parts of line number line (from 1) of a doc that has these texts
    public List<ColoredText> PartsOf(List<string> texts, int line)
    {
        while (lines.Count < texts.Count)
            lines.Add(null);
        while (lines.Count > texts.Count)
            lines.RemoveAt(lines.Count - 1);
        for (var i = Math.Max(1, firstInvalid); i <= line; i++)
            lines[i - 1] = Colored(texts[i - 1], i > 1 && lines[i - 2] is { } previous ? previous.After : LineState.Code, lines[i - 1]);
        firstInvalid = Math.Max(firstInvalid, line + 1);
        return lines[line - 1] is { } found ? found.Parts : [];
    }

    LineColors Colored(string text, LineState before, LineColors? old)
    {
        if (old is { } o && o.Before == before && o.Text == text)
            return o;
        var made = new LineColors { Text = text, Before = before };
        if (CSharp)
            made.After = CSharpSyntax.Color(text, before, made.Parts);
        else if (text != "")
            made.Parts.Add(new ColoredText(TokenColor.Normal, text));
        return made;
    }
}

static class CSharpSyntax
{
    static readonly HashSet<string> keywords = [
        "break", "case", "class", "const", "continue", "default", "else", "enum", "for", "foreach", "if", "in", "interface", "is", "namespace", "new",
        "operator", "public", "readonly", "return", "static", "struct", "switch", "this", "throw", "using", "while",
        "not", "or", "record", "required", "union", "with", "internal", "partial", "where",
    ];
    static readonly HashSet<string> types = ["bool", "byte", "double", "float", "int", "long", "string", "var", "void"];
    static readonly HashSet<string> literals = ["true", "false", "null"];
    const string Operators = "+-=/*^%<>!~|&?:";

    // Adds the colored parts of a line to parts. before is what the previous line left open; returns what this one leaves open
    public static LineState Color(string line, LineState before, List<ColoredText> parts)
    {
        List<Token> tokens = [];
        var after = Lexer.Read(line, before, tokens);
        for (var i = 0; i < tokens.Count; i++)
        {
            var called = i + 1 < tokens.Count && tokens[i + 1].Text == "(";
            Push(parts, ColorOf(tokens[i], called), tokens[i].Text);
        }
        return after;
    }

    static TokenColor ColorOf(Token token, bool called) => token.Kind switch
    {
        TokenKind.Space => TokenColor.Normal,
        TokenKind.Comment => TokenColor.Comment,
        TokenKind.Text => TokenColor.Text,
        TokenKind.Number => TokenColor.Number,
        TokenKind.Name => keywords.Contains(token.Text) ? TokenColor.Keyword
            : types.Contains(token.Text) ? TokenColor.Type
            : literals.Contains(token.Text) ? TokenColor.Literal
            : called ? TokenColor.Function : TokenColor.Symbol,
        TokenKind.Mark => Operators.Contains(token.Text) ? TokenColor.Operator : TokenColor.Normal,
    };

    static void Push(List<ColoredText> parts, TokenColor color, string text)
    {
        if (parts.Count > 0 && (parts[parts.Count - 1].Color == color || Str.FirstInk(parts[parts.Count - 1].Text) < 0))
            parts[parts.Count - 1] = new ColoredText(color, $"{parts[parts.Count - 1].Text}{text}");
        else
            parts.Add(new ColoredText(color, text));
    }
}
