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
    // Result of Run. The tcs VM does not yet accept out on static methods of another class, so results are returned in fields (Doc.Translate turns them into out)
    public static int Line = 0;
    public static int Col = 0;
    // Results of the inner functions
    static int rl = 0;
    static int rc = 0;

    // Word separator characters (Lite XL's config.non_word_chars)
    const string NonWord = " \t\n/\\()\"':,.;<>~!@#$%^&*|+=[]{}`?-";

    static bool IsNonWord(int b)
    {
        if (b < 0 || b >= 0x80)
            return false;
        // TODO(tcs): $"{x}" writes a value
        // TODO(tcs): there is no char: a character is a string (s.Chars()), its number an int (s.CodeAt(at))
        return NonWord.Contains(((char)b).ToString());
    }

    // Movement from the tail of the command name ("previous-char" etc.) (None if none)
    public static Move Parse(string name)
    {
        switch (name)
        {
            case "previous-char": return Move.PreviousChar;
            case "next-char": return Move.NextChar;
            case "previous-word-start": return Move.PreviousWordStart;
            case "next-word-end": return Move.NextWordEnd;
            case "previous-block-start": return Move.PreviousBlockStart;
            case "next-block-end": return Move.NextBlockEnd;
            case "start-of-doc": return Move.StartOfDoc;
            case "end-of-doc": return Move.EndOfDoc;
            case "start-of-line": return Move.StartOfLine;
            case "end-of-line": return Move.EndOfLine;
            case "start-of-word": return Move.StartOfWord;
            case "start-of-indentation": return Move.StartOfIndentation;
            case "end-of-word": return Move.EndOfWord;
            case "previous-line": return Move.PreviousLine;
            case "next-line": return Move.NextLine;
            case "previous-page": return Move.PreviousPage;
            case "next-page": return Move.NextPage;
        }
        return Move.None;
    }

    // Puts (line, col) moved by move into Line and Col (clamps into range first, like Doc.position_offset)
    public static void Run(Doc doc, Move move, DocView? dvOrNull, int line, int col)
    {
        var (sl, sc) = doc.SanitizePosition(line, col);
        line = sl;
        col = sc;
        switch (move)
        {
            case Move.PreviousChar:
                PreviousChar(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.NextChar:
                NextChar(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.PreviousWordStart:
                PreviousWordStart(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.NextWordEnd:
                NextWordEnd(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.PreviousBlockStart:
                PreviousBlockStart(doc, line);
                Line = rl;
                Col = rc;
                return;
            case Move.NextBlockEnd:
                NextBlockEnd(doc, line);
                Line = rl;
                Col = rc;
                return;
            case Move.StartOfDoc:
                Line = 1;
                Col = 1;
                return;
            case Move.EndOfDoc:
                Line = doc.Lines.Count;
                Col = doc.LineSize(Line);
                return;
            case Move.StartOfLine:
                Line = line;
                Col = 1;
                return;
            case Move.EndOfLine:
                Line = line;
                Col = Str.Huge;
                return;
            case Move.StartOfWord:
                StartOfWord(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.EndOfWord:
                EndOfWord(doc, line, col);
                Line = rl;
                Col = rc;
                return;
            case Move.StartOfIndentation:
            {
                // Lite XL's ^%s* also includes the newline, so on a whitespace-only line it goes up to length + 1
                var s = doc.Lines[line - 1];
                var e = Str.FirstInk(s);
                if (e < 0)
                    e = Str.Len(s) + 1;
                Line = line;
                Col = col > e + 1 ? e + 1 : 1;
                return;
            }
            case Move.PreviousLine:
                if (line == 1 || dvOrNull is not { } d)
                {
                    Line = 1;
                    Col = 1;
                    return;
                }
                var (ml, mc) = d.MoveToLineOffset(line, col, -1);
                Line = ml;
                Col = mc;
                return;
            case Move.NextLine:
                if (line == doc.Lines.Count || dvOrNull is not { } dv)
                {
                    Line = doc.Lines.Count;
                    Col = Str.Huge;
                    return;
                }
                _ = dv.MoveToLineOffset(line, col, 1);
                Line = ml;
                Col = mc;
                return;
            case Move.PreviousPage:
            {
                var span = dvOrNull is { } dvNow ? dvNow.LastVisibleLine() - dvNow.FirstVisibleLine() : 0;
                Line = line - span;
                Col = 1;
                return;
            }
            case Move.NextPage:
            {
                if (line == doc.Lines.Count)
                {
                    Line = line;
                    Col = doc.LineSize(line);
                    return;
                }
                var span = dvOrNull is { } dvNow ? dvNow.LastVisibleLine() - dvNow.FirstVisibleLine() : 0;
                Line = line + span;
                Col = 1;
                return;
            }
        }
        Line = line;
        Col = col;
    }

    static void PreviousChar(Doc doc, int line, int col)
    {
        while (true)
        {
            var (nl, nc) = doc.OffsetBytes(line, col, -1);
            var moved = nl != line || nc != col;
            line = nl;
            col = nc;
            if (!moved)
                break;
            if (!Str.IsCont(doc.GetChar(line, col))) break;
        }
        rl = line;
        rc = col;
    }

    static void NextChar(Doc doc, int line, int col)
    {
        while (true)
        {
            var (nl, nc) = doc.OffsetBytes(line, col, 1);
            var moved = nl != line || nc != col;
            line = nl;
            col = nc;
            if (!moved)
                break;
            if (!Str.IsCont(doc.GetChar(line, col))) break;
        }
        rl = line;
        rc = col;
    }

    static void PreviousWordStart(Doc doc, int line, int col)
    {
        var prev = -1;
        while (line > 1 || col > 1)
        {
            var (pl, pc) = doc.OffsetBytes(line, col, -1);
            var ch = doc.GetChar(pl, pc);
            if ((prev >= 0 && prev != ch) || !IsNonWord(ch))
                break;
            prev = ch;
            line = pl;
            col = pc;
        }
        StartOfWord(doc, line, col);
    }

    static void NextWordEnd(Doc doc, int line, int col)
    {
        var prev = -1;
        var endLine = doc.Lines.Count;
        var endCol = doc.LineSize(endLine);
        while (line < endLine || col < endCol)
        {
            var ch = doc.GetChar(line, col);
            if ((prev >= 0 && prev != ch) || !IsNonWord(ch))
                break;
            var (nl, nc) = doc.OffsetBytes(line, col, 1);
            line = nl;
            col = nc;
            prev = ch;
        }
        EndOfWord(doc, line, col);
    }

    static void StartOfWord(Doc doc, int line, int col)
    {
        while (true)
        {
            var (l2, c2) = doc.OffsetBytes(line, col, -1);
            var ch = doc.GetChar(l2, c2);
            if (IsNonWord(ch) || (line == l2 && col == c2))
                break;
            line = l2;
            col = c2;
        }
        rl = line;
        rc = col;
    }

    static void EndOfWord(Doc doc, int line, int col)
    {
        while (true)
        {
            var (l2, c2) = doc.OffsetBytes(line, col, 1);
            var ch = doc.GetChar(line, col);
            if (IsNonWord(ch) || (line == l2 && col == c2))
                break;
            line = l2;
            col = c2;
        }
        rl = line;
        rc = col;
    }

    static bool Blank(Doc doc, int line)
    {
        return Str.FirstInk(doc.Lines[line - 1]) < 0;
    }

    static void PreviousBlockStart(Doc doc, int line)
    {
        while (true)
        {
            line--;
            if (line <= 1)
            {
                rl = 1;
                rc = 1;
                return;
            }
            if (Blank(doc, line - 1) && !Blank(doc, line))
            {
                rl = line;
                rc = Str.FirstInk(doc.Lines[line - 1]) + 1;
                return;
            }
        }
    }

    static void NextBlockEnd(Doc doc, int line)
    {
        while (true)
        {
            if (line >= doc.Lines.Count)
            {
                rl = doc.Lines.Count;
                rc = 1;
                return;
            }
            if (Blank(doc, line + 1) && !Blank(doc, line))
            {
                rl = line + 1;
                rc = doc.LineSize(line + 1);
                return;
            }
            line++;
        }
    }
}
