// TinyC# highlighting: gives every token of a line a color (Style.Syntax).
// Joins adjacent tokens of the same color, and a token after a whitespace-only one, into one (Lite XL's push_token).
// The text has no newlines, so the newline at the end of a line is not a token.
using LiderCore;

namespace LiderEditor;

enum TokenColor { Normal, Symbol, Comment, Keyword, Type, Number, Literal, Text, Operator, Function }

// A piece of a line that is drawn in one color
record struct ColoredText(TokenColor Color, string Text);

// What is known of one line
class LineSyntax
{
    public required string Text;
    // What the previous line left open
    public required LineState Before;
    public List<ColoredText> Parts = [];
    // null until somebody asks for them
    public LineValues? Values = null;
}

// Makes the colors of the lines that are asked for, and finds the values in them, and remembers both.
// Of the lines in front of them it only needs what each leaves open, which it finds out in order from the edited line on
class Highlighter
{
    List<LineSyntax?> lines = [];
    public bool CSharp = false;
    // What each line leaves open. Right for the first `known` lines
    List<LineState> states = [];
    int known = 0;

    public void SetCSharp(bool on)
    {
        if (on == CSharp)
            return;
        CSharp = on;
        lines.Clear();
        known = 0;
    }

    public void InsertNotify(int line, int n)
    {
        known = Math.Min(known, line - 1);
        if (n > 0 && line - 1 <= lines.Count)
            lines = [.. lines.Take(line - 1), .. Lists.Repeat<LineSyntax?>(null, n), .. lines.Skip(line - 1)];
    }

    public void RemoveNotify(int line, int n)
    {
        known = Math.Min(known, line - 1);
        if (n > 0 && line < lines.Count)
            lines = [.. lines.Take(line), .. lines.Skip(line + n)];
    }

    // The parts of line number line (from 1) of a doc that has these texts
    public List<ColoredText> PartsOf(List<string> texts, int line) => SyntaxOf(texts, line).Parts;

    // The values in line number line (from 1)
    public LineValues ValuesOf(List<string> texts, int line)
    {
        var of = SyntaxOf(texts, line);
        var values = of.Values ?? LineValues.Of(CSharp ? of.Text : "", of.Before);
        of.Values = values;
        return values;
    }

    // The tokens of line number line (from 1) of a doc that has these texts
    public List<Token> TokensOf(List<string> texts, int line)
    {
        List<Token> tokens = [];
        _ = Lexer.Read(texts[line - 1], Before(texts, line), tokens);
        return tokens;
    }

    // Whether column col (from 1) of line number line (from 1) is within a comment, or behind one that goes on to the end of the line
    public bool IsInComment(List<string> texts, int line, int col)
    {
        var start = 0;
        foreach (var token in TokensOf(texts, line))
        {
            var end = start + token.Text.ByteCount();
            if (token.Kind == TokenKind.Comment && start < col - 1 && (col - 1 < end || col - 1 == end && !token.Text.EndsWith("*/")))
                return true;
            start = end;
        }
        return Before(texts, line) == LineState.Comment && start == 0;
    }

    LineSyntax SyntaxOf(List<string> texts, int line)
    {
        if (lines.Count != texts.Count)
            lines = [.. lines.Take(texts.Count), .. Lists.Repeat<LineSyntax?>(null, texts.Count - Math.Min(lines.Count, texts.Count))];
        var before = Before(texts, line);
        var text = texts[line - 1];
        if (lines[line - 1] is { } old && old.Before == before && old.Text == text)
            return old;
        var made = new LineSyntax { Text = text, Before = before };
        if (CSharp)
            CSharpSyntax.Color(text, before, made.Parts);
        else if (text != "")
            made.Parts.Add(new ColoredText(TokenColor.Normal, text));
        lines[line - 1] = made;
        return made;
    }

    // What the lines in front of line leave open
    LineState Before(List<string> texts, int line)
    {
        if (!CSharp)
            return LineState.Code;
        while (known < line - 1)
        {
            var after = Lexer.After(texts[known], known > 0 ? states[known - 1] : LineState.Code);
            if (known < states.Count)
                states[known] = after;
            else
                states.Add(after);
            known++;
        }
        return line > 1 ? states[line - 2] : LineState.Code;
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

    public static bool IsKeyword(string name) => keywords.Contains(name);
    // Whether the language has the word, so that it can be no name of the program
    public static bool IsReserved(string name) => keywords.Contains(name) || types.Contains(name) || literals.Contains(name);

    // Adds the colored parts of a line to parts. before is what the previous line left open
    public static void Color(string line, LineState before, List<ColoredText> parts)
    {
        List<Token> tokens = [];
        _ = Lexer.Read(line, before, tokens);
        for (var i = 0; i < tokens.Count; i++)
        {
            var called = i + 1 < tokens.Count && tokens[i + 1].Text == "(";
            Push(parts, ColorOf(tokens[i], called), tokens[i].Text);
        }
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
