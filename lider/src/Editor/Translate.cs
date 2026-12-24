// Cursor movement (Lite XL's core/doc/translate.lua, and the line and page moves of DocView.translate).

namespace LiderEditor;

enum Move
{
    None,
    PreviousChar,
    NextChar,
    PreviousWordStart,
    NextWordEnd,
    PreviousBlockStart,
    NextBlockEnd,
    StartOfDoc,
    EndOfDoc,
    StartOfLine,
    EndOfLine,
    StartOfWord,
    StartOfIndentation,
    EndOfWord,
    PreviousLine,
    NextLine,
    PreviousPage,
    NextPage,
}

static class Translate
{
    // Word separator characters (Lite XL's config.non_word_chars)
    const string NonWord = " \t\n/\\()\"':,.;<>~!@#$%^&*|+=[]{}`?-";

    static bool IsNonWord(int b)
    {
        for (var i = 0; i < NonWord.ByteCount(); i++)
            if (NonWord.ByteAt(i) == b)
                return true;
        return false;
    }

    // Movement from the tail of the command name ("previous-char" etc.) (None if none)
    public static Move Parse(string name)
    {
        foreach (var move in Enum.GetValues<Move>())
            if (move != Move.None && NameOf(move) == name)
                return move;
        return Move.None;
    }

    public static string NameOf(Move move) => move switch
    {
        Move.None => "",
        Move.PreviousChar => "previous-char",
        Move.NextChar => "next-char",
        Move.PreviousWordStart => "previous-word-start",
        Move.NextWordEnd => "next-word-end",
        Move.PreviousBlockStart => "previous-block-start",
        Move.NextBlockEnd => "next-block-end",
        Move.StartOfDoc => "start-of-doc",
        Move.EndOfDoc => "end-of-doc",
        Move.StartOfLine => "start-of-line",
        Move.EndOfLine => "end-of-line",
        Move.StartOfWord => "start-of-word",
        Move.StartOfIndentation => "start-of-indentation",
        Move.EndOfWord => "end-of-word",
        Move.PreviousLine => "previous-line",
        Move.NextLine => "next-line",
        Move.PreviousPage => "previous-page",
        Move.NextPage => "next-page",
    };

    // (line, col) moved by move (clamps into range first, like Doc.position_offset)
    public static (int L, int C) Run(Doc doc, Move move, DocView? view, int line, int col)
    {
        var (l, c) = doc.SanitizePosition(line, col);
        return move switch
        {
            Move.None => (l, c),
            Move.PreviousChar => doc.PreviousPosition(l, c),
            Move.NextChar => doc.NextPosition(l, c),
            Move.PreviousWordStart => PreviousWordStart(doc, l, c),
            Move.NextWordEnd => NextWordEnd(doc, l, c),
            Move.PreviousBlockStart => PreviousBlockStart(doc, l),
            Move.NextBlockEnd => NextBlockEnd(doc, l),
            Move.StartOfDoc => (1, 1),
            Move.EndOfDoc => (doc.Lines.Count, doc.LineSize(doc.Lines.Count)),
            Move.StartOfLine => (l, 1),
            Move.EndOfLine => (l, Str.Huge),
            Move.StartOfWord => StartOfWord(doc, l, c),
            Move.EndOfWord => EndOfWord(doc, l, c),
            Move.StartOfIndentation => StartOfIndentation(doc, l, c),
            Move.PreviousLine => l == 1 || view is not { } v ? (1, 1) : v.MoveToLineOffset(l, c, -1),
            Move.NextLine => l == doc.Lines.Count || view is not { } v ? (doc.Lines.Count, Str.Huge) : v.MoveToLineOffset(l, c, 1),
            Move.PreviousPage => (l - VisibleSpan(view), 1),
            Move.NextPage => l == doc.Lines.Count ? (l, doc.LineSize(l)) : (l + VisibleSpan(view), 1),
        };
    }

    static int VisibleSpan(DocView? view) => view is { } v ? v.LastVisibleLine() - v.FirstVisibleLine() : 0;

    // The first non-blank column, or the start of the line if the position is there already.
    // Lite XL's ^%s* also includes the newline, so on a whitespace-only line it goes up to length + 1
    static (int L, int C) StartOfIndentation(Doc doc, int line, int col)
    {
        var ink = Str.FirstInk(doc.Lines[line - 1]);
        var first = ink < 0 ? doc.LineSize(line) + 1 : ink + 1;
        return (line, col > first ? first : 1);
    }

    static (int L, int C) PreviousWordStart(Doc doc, int line, int col)
    {
        var prev = -1;
        while (line > 1 || col > 1)
        {
            var (l, c) = doc.PreviousPosition(line, col);
            var ch = doc.GetChar(l, c);
            if ((prev >= 0 && prev != ch) || !IsNonWord(ch))
                break;
            prev = ch;
            line = l;
            col = c;
        }
        return StartOfWord(doc, line, col);
    }

    static (int L, int C) NextWordEnd(Doc doc, int line, int col)
    {
        var prev = -1;
        var endLine = doc.Lines.Count;
        var endCol = doc.LineSize(endLine);
        while (line < endLine || col < endCol)
        {
            var ch = doc.GetChar(line, col);
            if ((prev >= 0 && prev != ch) || !IsNonWord(ch))
                break;
            var (l, c) = doc.NextPosition(line, col);
            line = l;
            col = c;
            prev = ch;
        }
        return EndOfWord(doc, line, col);
    }

    static (int L, int C) StartOfWord(Doc doc, int line, int col)
    {
        while (true)
        {
            var (l, c) = doc.PreviousPosition(line, col);
            if ((line == l && col == c) || IsNonWord(doc.GetChar(l, c)))
                return (line, col);
            line = l;
            col = c;
        }
    }

    static (int L, int C) EndOfWord(Doc doc, int line, int col)
    {
        while (true)
        {
            var (l, c) = doc.NextPosition(line, col);
            if ((line == l && col == c) || IsNonWord(doc.GetChar(line, col)))
                return (line, col);
            line = l;
            col = c;
        }
    }

    static bool Blank(Doc doc, int line) => Str.FirstInk(doc.Lines[line - 1]) < 0;

    static (int L, int C) PreviousBlockStart(Doc doc, int line)
    {
        for (var l = line - 1; l > 1; l--)
            if (Blank(doc, l - 1) && !Blank(doc, l))
                return (l, Str.FirstInk(doc.Lines[l - 1]) + 1);
        return (1, 1);
    }

    static (int L, int C) NextBlockEnd(Doc doc, int line)
    {
        for (var l = line; l < doc.Lines.Count; l++)
            if (Blank(doc, l + 1) && !Blank(doc, l))
                return (l + 1, doc.LineSize(l + 1));
        return (doc.Lines.Count, 1);
    }
}
