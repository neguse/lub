using Common;

namespace Parse;

// A { ( or [ that is open: the line it stands on, by its number, and how far that line is indented.
record struct OpenBracket(TokenKind Kind, int Line, int Column);

// Finds the braces that are missing or too many by how far the lines are indented, before anything is parsed. The parsers see only braces that
// fit together, so one that is missing is one mistake and the rest of the file is read as it is meant. When the braces of a file fit together,
// how it is indented means nothing.
class Braces
{
    public required Lexed Source;
    List<Token> tokens = [];
    List<Mistake> mistakes = [];
    List<OpenBracket> open = [];
    int column = 0; // how far the line is indented that is read
    int first = 0; // the number of its first token in `tokens`

    public static Lexed Mend(Lexed source) => DoFit(source.Tokens) ? source : ByIndentation(source);

    // Also where they fit. In a file that has been cut off that means nothing.
    public static Lexed ByIndentation(Lexed source)
    {
        var braces = new Braces { Source = source };
        for (var i = 0; i < source.Tokens.Count; i++) braces.Read(i);
        return new Lexed(braces.tokens, braces.Docs(), source.LineStarts, [.. source.Mistakes, .. braces.mistakes]);
    }

    // Of a file that has been cut off: a } at its end for each { that is still open.
    public static Lexed Close(Lexed source)
    {
        var last = source.Tokens[source.Tokens.Count - 1];
        var open = source.Tokens.Count(token => token.Kind == TokenKind.OpenBrace) - source.Tokens.Count(token => token.Kind == TokenKind.CloseBrace);
        var tokens = source.Tokens.Take(source.Tokens.Count - 1);
        for (var i = 0; i < open; i++) tokens.Add(new Token(TokenKind.CloseBrace, last.Start, last.Start, false, ""));
        tokens.Add(last);
        return source with { Tokens = tokens };
    }

    static bool DoFit(List<Token> tokens)
    {
        var depth = 0;
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.OpenBrace) depth++;
            if (token.Kind == TokenKind.CloseBrace) depth--;
            if (depth < 0) return false;
        }
        return depth == 0;
    }

    void Read(int number)
    {
        var token = Source.Tokens[number];
        if (token.StartsLine)
        {
            column = Source.ColumnAt(token.Start);
            first = tokens.Count;
        }
        if (token.Kind == TokenKind.End) CloseTo(-1);
        else if (token.Kind == TokenKind.CloseBrace)
        {
            if (token.StartsLine) CloseTo(column);
            if (!Take(token)) return;
        }
        else if (token.StartsLine && token.Kind != TokenKind.OpenBrace && !IsLabel(Source.Tokens, number)) CloseTo(column - 1);
        if (token.Kind == TokenKind.CloseParen) CloseRound(token, TokenKind.OpenParen);
        if (token.Kind == TokenKind.CloseBracket) CloseRound(token, TokenKind.OpenBracket);
        if (token.Kind == TokenKind.OpenBrace || token.Kind == TokenKind.OpenParen || token.Kind == TokenKind.OpenBracket)
            open.Add(new OpenBracket(token.Kind, LineOf(token), column));
        tokens.Add(token);
    }

    // Many write the name of a loop further to the left than the loop.
    static bool IsLabel(List<Token> tokens, int number) =>
        number + 1 < tokens.Count && tokens[number].Kind == TokenKind.Name && tokens[number + 1].Kind == TokenKind.Colon;

    // Puts a } for each { whose line is indented further than `least`.
    void CloseTo(int least)
    {
        while (LastBrace() is { } last && open[last].Column > least)
        {
            Put(tokens.Count, TokenKind.CloseBrace, "expected }");
            open = open.Take(last);
        }
    }

    // A ) or ]. A { of the same line that opened behind its ( or [ is closed in front of it.
    void CloseRound(Token token, TokenKind opening)
    {
        var line = LineOf(token);
        var missing = 0;
        for (var i = open.Count - 1; i >= 0; i--)
        {
            if (open[i].Kind == opening)
            {
                for (var j = 0; j < missing; j++) Put(tokens.Count, TokenKind.CloseBrace, "expected }");
                open = open.Take(i);
                return;
            }
            if (open[i].Kind == TokenKind.OpenBrace)
            {
                if (open[i].Line != line) return;
                missing++;
            }
        }
    }

    int? LastBrace()
    {
        for (var i = open.Count - 1; i >= 0; i--)
            if (open[i].Kind == TokenKind.OpenBrace) return i;
        return null;
    }

    int LineOf(Token token) => Lines.At(Source.LineStarts, token.Start);

    // Whether the } has a {, or gets one. One that is too many is left out.
    bool Take(Token token)
    {
        if (LastBrace() is { } last && IsClosedBy(open[last], token))
        {
            open = open.Take(last);
            return true;
        }
        if (token.StartsLine && BodyStart() is { } start)
        {
            Put(start, TokenKind.OpenBrace, "expected {");
            return true;
        }
        mistakes.Add(new Mistake(token.Start, token.End, "this } closes nothing"));
        if (token.StartsLine || tokens.Count == 0 || tokens[tokens.Count - 1].Kind == TokenKind.CloseBrace) return false;
        tokens.Add(new Token(TokenKind.OpenBrace, token.Start, token.Start, false, ""));
        return true;
    }

    // At the beginning of a line it belongs to a { whose line is indented as far. Elsewhere to one on the same line, or on one before when the line
    // goes on with what stands there.
    bool IsClosedBy(OpenBracket brace, Token token)
    {
        if (token.StartsLine) return brace.Column == column;
        if (brace.Line == LineOf(token)) return true;
        var before = first > 0 ? tokens[first - 1].Kind : TokenKind.End;
        return before == TokenKind.Comma || before == TokenKind.OpenParen || before == TokenKind.OpenBracket;
    }

    // For a } at the beginning of a line: the number of the first token of what stands between it and the line it belongs to, which is the last one
    // that is indented no further. null when nothing stands between them.
    int? BodyStart()
    {
        int? start = null;
        for (var i = tokens.Count - 1; i >= 0; i--)
        {
            if (!tokens[i].StartsLine || IsLabel(tokens, i)) continue;
            if (Source.ColumnAt(tokens[i].Start) <= column) return start;
            start = i;
        }
        return null;
    }

    // A brace that is missing stands directly behind the token before it.
    void Put(int at, TokenKind kind, string text)
    {
        var place = at > 0 ? tokens[at - 1].End : 0;
        tokens.Insert(at, new Token(kind, place, place, false, ""));
        mistakes.Add(new Mistake(place, place, text));
    }

    // The comments of the declarations, by the new numbers of the tokens.
    Dictionary<int, string> Docs()
    {
        Dictionary<int, string> byStart = [];
        foreach (var (number, text) in Source.Docs.Pairs()) byStart[Source.Tokens[number].Start] = text;
        Dictionary<int, string> docs = [];
        for (var i = 0; i < tokens.Count; i++)
            if (tokens[i].End > tokens[i].Start && byStart.GetOrNull(tokens[i].Start) is { } text) docs[i] = text;
        return docs;
    }
}
