namespace Formatting;

enum CommentKind { Line, Doc, Block, DocBlock }

// Lines of `///` that follow each other are one comment, together with the line break behind them.
record struct Comment(CommentKind Kind, int Start, int End)
{
    public bool IsBlock() => Kind == CommentKind.Block || Kind == CommentKind.DocBlock;
}

// The comments between two tokens, and the white space around them. Of their own text only the indentation of the lines changes.
class Comments
{
    public required Spacer Spacer;
    public required Layout Layout;
    public required int Token; // the one behind them
    public required int Start; // the bytes between the two tokens
    public required int End;
    List<Comment> comments = [];
    int begin = 0; // the column in which they begin
    // What has been written, how many lines that is, and the column in which it ends.
    public List<string> Pieces = [];
    public int Lines = 0;
    public int Column = 0;
    int place = 0; // the column in which the comment before begins
    int lastBreak = 0; // the number of the piece behind the last line break between them
    bool isAtLineStart = false; // only white space stands in front of it on its line

    public void Read()
    {
        var at = Start;
        while (at < End)
        {
            if (Layout.At(at) == '/')
            {
                var comment = new Comment(KindOf(at), at, EndOf(at));
                comments.Add(comment);
                at = comment.End;
            }
            else at++;
        }
    }

    CommentKind KindOf(int start)
    {
        if (Layout.At(start + 1) == '/') return IsDocLine(start) ? CommentKind.Doc : CommentKind.Line;
        var isDoc = Layout.At(start + 2) == '*' && Layout.At(start + 3) != '*' && Layout.At(start + 3) != '/';
        return isDoc ? CommentKind.DocBlock : CommentKind.Block;
    }

    int EndOf(int start)
    {
        var at = start;
        if (Layout.At(start + 1) == '*')
        {
            at += 4;
            while (Layout.At(at - 2) != '*' || Layout.At(at - 1) != '/') at++;
            return at;
        }
        if (IsDocLine(start))
        {
            while (IsDocLine(Layout.PastSpaces(at))) at = Layout.NextLine(at, End);
            return at;
        }
        while (at < End && Layout.At(at) != '\r' && Layout.At(at) != '\n') at++;
        return at;
    }

    bool IsDocLine(int at) => Layout.At(at) == '/' && Layout.At(at + 1) == '/' && Layout.At(at + 2) == '/' && Layout.At(at + 3) != '/';

    // Whether a line ends between the two tokens, but for the lines of a comment.
    public bool HasLineEnd()
    {
        var at = Start;
        foreach (var comment in comments)
        {
            if (Layout.CountLines(at, comment.Start) > 0) return true;
            at = comment.End;
        }
        return Layout.CountLines(at, End) > 0;
    }

    // Whether anything about them is not as it should be, though the token behind them stands where it should.
    public bool IsCrooked(int lines)
    {
        if (lines == 0) return Layout.Has(Start, comments[0].Start, '\t');
        var spaces = 0; // in front of the first comment on its line
        var at = Start;
        foreach (var comment in comments)
        {
            var line = Layout.LineStart(at, comment.Start);
            if (Layout.HasSpace(at, line)) return true;
            if (line > at || at == Start && Token == 0)
            {
                spaces = comment.Start - line;
                if (Layout.Has(line, comment.Start, '\t') || spaces != Spacer.SpacesAt(comment.Start)) return true;
            }
            if (comment.Kind == CommentKind.Doc && !IsStraight(comment, spaces)) return true;
            at = comment.End;
        }
        var last = Layout.LineStart(at, End);
        return Layout.HasSpace(at, last) || last > at && Layout.Has(last, End, '\t');
    }

    // Whether the lines behind its first one begin in that column.
    bool IsStraight(Comment comment, int column)
    {
        var line = Layout.NextLine(comment.Start, comment.End);
        while (line < comment.End)
        {
            if (Layout.Width(line, Layout.PastSpaces(line), 0) != column) return false;
            line = Layout.NextLine(line, comment.End);
        }
        return true;
    }

    // Writes them so that the token behind them comes to stand behind so many spaces, if it begins a line.
    public void Write(int lines, int spaces)
    {
        var isFirst = Token == 0;
        var hasRule = Spacer.BreaksAt(Token) != null;
        // Where no rule says where the token stands, the comments keep their distance to it.
        var text = Layout.PastSpaces(Layout.LineStart(Start, End));
        var aside = lines == 0 ? 0 : Math.Max(0, spaces - Layout.WidthHere(text, End));
        begin = isFirst ? 0 : Spacer.ColumnBehind(Token - 1);
        Column = begin;
        isAtLineStart = isFirst;
        var at = Start;
        place = begin;
        Comment? before = null;
        foreach (var comment in comments)
        {
            var isNext = before is { } one && one.Kind == comment.Kind && !comment.IsBlock() && Layout.CountLines(at, comment.Start) == 1;
            var isAtStart = isFirst && at == Start;
            // C# goes by the rules between two tokens in front of a doc comment as well, if no less than three characters stand there.
            var breaks = !isFirst && at == Start && (comment.Kind == CommentKind.Doc || comment.Kind == CommentKind.DocBlock) && comment.Start - at > 2 && Layout.CountLines(at, comment.Start) > 0 ? Spacer.BreaksBehind(Token - 1) : 0;
            WriteSpace(at, comment.Start, breaks, isNext ? place : isAtStart ? 0 : hasRule ? Spacer.SpacesAt(comment.Start) : aside);
            place = Column;
            WriteComment(comment);
            at = comment.End;
            before = comment;
        }
        var isAtEdge = isFirst || Spacer.IsEnd(Token);
        // C# begins a line behind a comment that it writes anew, in a $"..." too.
        var least = !isAtEdge && hasRule && !Spacer.IsInText(Token) && before is { } last && last.IsBlock() ? 1 : 0;
        WriteSpace(at, End, least, isAtEdge ? 0 : spaces);
        // More lines are wanted than there were. They stand in front of the comments, but not between a comment and the line that it stands on.
        var isOnLine = Layout.LineStart(Start, comments[0].Start) > Start;
        for (var i = Lines; i < lines; i++) Pieces.Insert(isOnLine ? 0 : lastBreak, Spacer.LineBreak);
    }

    // What stands between the two places, with so many line breaks at least. What comes behind it stands in that column, if it begins a line.
    void WriteSpace(int from, int to, int least, int column)
    {
        var lines = Math.Max(Layout.CountLines(from, to), least);
        for (var i = 0; i < lines; i++) Pieces.Add(Spacer.LineBreak);
        Lines += lines;
        if (lines > 0)
        {
            Column = 0;
            lastBreak = Pieces.Count;
        }
        isAtLineStart = isAtLineStart || lines > 0;
        // C# counts a tab behind a comment as if it stood where the comment begins.
        Indent(isAtLineStart ? column : Layout.Width(from, to, place));
    }

    void Indent(int wanted)
    {
        var spaces = Math.Max(0, wanted);
        Pieces.Add(Lists.Repeat(" ", spaces).Join(""));
        Column += spaces;
    }

    void WriteComment(Comment comment)
    {
        var column = Column;
        var line = Layout.LineStart(Start, comment.Start);
        var first = line > Start ? 0 : begin;
        var way = column - first - Layout.Width(line, comment.Start, first);
        var written = comment.Start;
        line = Layout.NextLine(written, comment.End);
        while (line < comment.End && (way != 0 || !comment.IsBlock()))
        {
            Pieces.Add(Spacer.Text.Slice(written, line - written));
            Column = 0;
            written = Layout.PastSpaces(line);
            var isEmpty = Layout.At(written) == '\r' || Layout.At(written) == '\n';
            if (!isEmpty) Indent(comment.IsBlock() ? Layout.Width(line, written, 0) + way : column);
            line = Layout.NextLine(line, comment.End);
        }
        Pieces.Add(Spacer.Text.Slice(written, comment.End - written));
        Lines += Layout.CountLines(comment.Start, comment.End);
        line = Layout.LineStart(written, comment.End);
        Column = line > written ? Layout.Width(line, comment.End, 0) : Column + Layout.Width(written, comment.End, Column);
        isAtLineStart = line == comment.End;
        if (isAtLineStart) lastBreak = Pieces.Count;
    }
}
