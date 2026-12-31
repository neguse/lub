// View that draws a doc (a port of Lite XL's core/docview.lua and core/view.lua).
// Every open file has one, and the prompt has one for its text (Bar).
// Positions are px within the view. Scrolling is not animated (lider redraws only when something changes).
using LiderCore;
using Lub;

namespace LiderEditor;

// Selecting with the button held: where it began, and by what it goes
record struct Selecting(int Line, int Col, SelectBy By);

enum SelectBy { Character, Word, Line }

class DocView
{
    public required Doc Doc;
    public required Metrics Metrics;
    // Whether this is the text of a prompt (1 line, label in the gutter, no scrolling)
    public bool Bar = false;
    public string Label = "";

    // Where the prompt is within the view that it was opened from
    public float PosY = 0;
    // The size at which it was drawn last. lider tells errors and notices below that
    public float SizeX = 800;
    public float SizeY = 600;
    public float ScrollX = 0;
    public float ScrollY = 0;
    // The part of a px that Scroll has not scrolled yet
    float scrollRest = 0;

    // Selection at the last step (if it changes, scrolls so the cursor is visible)
    Selection seen = new Selection(-1, 0, 0, 0);
    // x before moving up or down (returns to the earlier column even after passing short lines)
    int xoLine = -1;
    int xoCol = 0;
    float xoOffset = 0;

    Selecting? selecting = null;

    // The composing text that stands selected at the cursors (null if there is none)
    Preedit? preedit = null;

    // Number of lines left empty above a line (where lider inserts lines that are not text). gaps[line] is above line line (from 1), gaps[line count + 1] is below the last line (0 where there is none).
    // gapsThrough[line] is the sum of gaps from line 1 to line line
    List<int> gaps = Lists.Repeat(0, 0);
    List<int> gapsThrough = Lists.Repeat(0, 0);
    // Goes up every time gaps changes (line heights change, so everything drawn is redrawn)
    public int GapsVersion = 0;

    // What it drew last
    public DrawList Drawn = new DrawList { Metrics = new Metrics { } };

    public float LineHeight()
    {
        return Math.Floor(Metrics.LineH * (Bar ? 1.2f : 1.0f));
    }

    public float GutterWidth()
    {
        if (Bar)
            return Metrics.Width(Label) + Style.PaddingX;
        return Math.Max(Metrics.Width($"{Doc.Lines.Count}"), Metrics.MinNumberWidth) + Style.PaddingX * 2;
    }

    public float GutterPadding()
    {
        return Bar ? 0 : Style.PaddingX * 2;
    }

    public float ContentOffsetX()
    {
        return DrawList.Round(-ScrollX);
    }

    public float ContentOffsetY()
    {
        return DrawList.Round(PosY - ScrollY);
    }

    // Top-left of line line (the left edge of the text)
    public float LineX()
    {
        return ContentOffsetX() + GutterWidth();
    }

    public float LineY(int line)
    {
        if (Bar)
            return ContentOffsetY() + (SizeY - LineHeight()) / 2;
        return ContentOffsetY() + Row(line) * LineHeight() + Style.PaddingY;
    }

    public void SetGaps(List<int> g)
    {
        var same = g.Count == gaps.Count;
        for (var i = 0; same && i < g.Count; i++)
            same = g[i] == gaps[i];
        if (same)
            return;
        gaps = Lists.Repeat(0, g.Count);
        gapsThrough = Lists.Repeat(0, g.Count);
        var sum = 0;
        for (var i = 0; i < g.Count; i++)
        {
            gaps[i] = g[i];
            if (i > 0)
                sum += g[i];
            gapsThrough[i] = sum;
        }
        GapsVersion++;
    }

    // Number of lines left empty above line line
    public int Gap(int line)
    {
        return line >= 1 && line < gaps.Count ? gaps[line] : 0;
    }

    // Which line from the top of the content the top edge of line line is at (including empty lines, from 0)
    public int Row(int line)
    {
        if (gapsThrough.Count == 0 || line < 1)
            return line - 1;
        return line - 1 + gapsThrough[Math.Min(line, gapsThrough.Count - 1)];
    }

    public float ColX(int line, int col)
    {
        return LineX() + ColXOffset(line, col);
    }

    // Where something was removed from the text last (the top left of the line there)
    public Vec2 RemovedAt() => new Vec2(ColX(Doc.RemovedLine, Doc.RemovedCol), LineY(Doc.RemovedLine));

    public float ScrollableSize()
    {
        if (Bar)
            return 0;
        return LineHeight() * Row(Doc.Lines.Count + 1) - LineHeight() + SizeY;
    }

    // The first line whose bottom edge is below the scroll position
    public int FirstVisibleLine()
    {
        var lh = LineHeight();
        if (Bar)
            return 1;
        var top = ScrollY - Style.PaddingY;
        var lo = 1;
        var hi = Doc.Lines.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if ((Row(mid) + 1) * lh > top)
                hi = mid;
            else
                lo = mid + 1;
        }
        return lo;
    }

    // The last line whose top edge is above the bottom edge of the view
    public int LastVisibleLine()
    {
        var lh = LineHeight();
        if (Bar)
            return 1;
        return LastLineAbove(ScrollY + SizeY - Style.PaddingY, lh);
    }

    // The last line whose top edge (from the top of the content, including empty lines) is at most bottom (0 if none)
    int LastLineAbove(float bottom, float lh)
    {
        var lo = 0;
        var hi = Doc.Lines.Count;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (Row(mid) * lh <= bottom)
                lo = mid;
            else
                hi = mid - 1;
        }
        return lo;
    }

    // In front of each color that is written in numbers stands a square of that color. It takes the room of two characters, but is none of the text
    public const int SquareCells = 2;
    const float SquarePx = 11;

    // The left edge of the room of the square in front of the color
    public float SquareX(int line, CodeValue color) => ColX(line, color.Start + 1) - SquareCells * Metrics.CellW;

    // Width (px) of line line before column col. The newline at the end of the line counts as 1 column
    public float ColXOffset(int line, int col)
    {
        if (line < 1 || line > Doc.Lines.Count)
            return 0;
        var s = Doc.Lines[line - 1];
        var cells = Doc.ValuesOf(line).Colors.Where(color => color.Start < col).Count * SquareCells;
        if (col > 1)
            cells += Str.Columns(s.Slice(0, Str.CharStart(s, Math.Min(col - 1, s.ByteCount()))), Style.TabSize);
        if (col > Doc.LineSize(line))
            cells++;
        return cells * Metrics.CellW;
    }

    // Column at x px on line line (the next column if right of the middle of the character)
    public int XOffsetCol(int line, float x)
    {
        var s = Doc.Lines[line - 1];
        var colors = Doc.ValuesOf(line).Colors;
        var xoffset = 0.0f;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            foreach (var color in colors)
                if (color.Start == at)
                    xoffset += SquareCells * Metrics.CellW;
            var w = (s.ByteAt(at) == '\t' ? Style.TabSize : Cells.OfCode(s.CodeAt(at))) * Metrics.CellW;
            if (xoffset + w >= x)
                return (x <= xoffset + w / 2 ? at : s.NextAt(at)) + 1;
            xoffset += w;
        }
        // 1 column for the newline
        var end = s.ByteCount() + 1;
        return xoffset + Metrics.CellW / 2 < x && x <= xoffset + Metrics.CellW ? end + 1 : end;
    }

    // The line at y px (null if there is none, as between lines that are kept apart)
    public int? LineAt(float y)
    {
        var line = LastLineAbove(y - ContentOffsetY() - Style.PaddingY, LineHeight());
        return line > 0 && y < LineY(line) + LineHeight() ? line : null;
    }

    public (int Line, int Col) ResolvePixelPosition(float x, float y)
    {
        // The last line whose top edge is at most y (within empty lines, the line above)
        var l = LastLineAbove(y - ContentOffsetY() - Style.PaddingY, LineHeight());
        l = Math.Max(1, Math.Min(l, Doc.Lines.Count));
        return (l, XOffsetCol(l, x - LineX()));
    }

    public (int L, int C) MoveToLineOffset(int line, int col, int offset)
    {
        if (xoLine != line || xoCol != col)
            xoOffset = ColXOffset(line, col);
        xoLine = line + offset;
        xoCol = XOffsetCol(line + offset, xoOffset);
        return (xoLine, xoCol);
    }

    // Takes the size at which the text is drawn. The cursor stays in sight if it was
    public void Resize(float w, float h)
    {
        var wasSeen = IsCursorSeen();
        SizeX = w;
        SizeY = h;
        if (wasSeen && !IsCursorSeen())
            ScrollToMakeVisible(Doc.Selected().Line1, Doc.Selected().Col1);
    }

    bool IsCursorSeen()
    {
        var cursor = Doc.Selected();
        var x = ColX(cursor.Line1, cursor.Col1);
        var y = LineY(cursor.Line1);
        return x >= GutterWidth() && x < SizeX && y >= 0 && y + LineHeight() <= SizeY;
    }

    // Whether the line can be seen, with one above it and one below it
    public bool IsSeen(int line) => line > FirstVisibleLine() && line < LastVisibleLine();

    // Scrolls so that the line is in the middle, unless it can be seen already
    public void ScrollToLine(int line)
    {
        if (Bar || IsSeen(line))
            return;
        ScrollY = Math.Max(0, LineY(line) - ContentOffsetY() - SizeY / 2);
    }

    // Scrolls so that the line is at the top
    public void ScrollToTop(int line)
    {
        ScrollY = Row(line) * LineHeight();
    }

    // Scrolls by notches of the wheel (positive is up; fractions are allowed).
    // The scroll stays at whole px and the fraction carries over to the next call (lider shifts the panel texture by the scrolled amount, so fractional px would blur the text)
    public void Scroll(float notches)
    {
        var px = scrollRest + notches * -Style.WheelScroll;
        var whole = px >= 0 ? Math.Floor(px) : -Math.Floor(-px);
        scrollRest = px - whole;
        ScrollY += whole;
    }

    public void ScrollToMakeVisible(int line, int col)
    {
        if (Bar)
            return;
        var ly = LineY(line) - ContentOffsetY();
        var lh = LineHeight();
        var overscroll = Math.Min(lh * 2, SizeY);
        ScrollY = Math.Max(Math.Min(ScrollY, ly - lh), ly - SizeY + overscroll);
        var gw = GutterWidth();
        var xoffset = ColXOffset(line, col);
        var xmargin = 3 * Metrics.CellW;
        var xsup = xoffset + gw + xmargin;
        var xinf = xoffset - xmargin;
        var scrollW = ScrollableSize() > SizeY ? Style.ScrollbarSize : 0;
        var sizeX = Math.Max(0, SizeX - scrollW);
        // Lite XL keeps the horizontal scroll as long as the cursor is visible, but then the start of a line stays cut off even after leaving a line longer than the window, so
        // it returns to the left edge if the cursor is visible without scrolling
        if (xsup <= sizeX)
            ScrollX = 0;
        else if (xsup > ScrollX + sizeX)
            ScrollX = xsup - sizeX;
        else if (xinf < ScrollX)
            ScrollX = Math.Max(0, xinf);
    }

    // Everything of it that decides how it is drawn
    public string Look() =>
        $"{Doc.ChangeId()};{Doc.Selections.Select(at => $"{at}").Join(",")};{(int)Math.Floor(ScrollX)};{(int)Math.Floor(ScrollY)};{GapsVersion};{Metrics.LineNumbers}{Metrics.MinNumberWidth}";

    // Follows the cursor if it has the keys (active) and the selection changed, and keeps the scroll within the text
    public void Step(bool active)
    {
        if (seen != Doc.Selected())
        {
            seen = Doc.Selected();
            if (active && preedit == null)
                ScrollToMakeVisible(seen.Line1, seen.Col1);
        }
        ScrollY = Bar ? 0 : Math.Max(Math.Min(ScrollY, ScrollableSize() - SizeY), 0);
        ScrollX = Bar ? 0 : Math.Max(ScrollX, 0);
    }

    // Everything is selected now, and the view stays where it is
    public void SelectAll()
    {
        Doc.SetSelection(1, 1, Str.Huge, Str.Huge);
        seen = Doc.Selected();
    }

    // Puts other lines in the place of the text, as Doc.TakeOver does. The line with the cursor stays where it is seen, or the first one that is seen
    public void TakeOver(List<string> lines)
    {
        var ink = Ink.Make(Doc.Lines, lines);
        var first = FirstVisibleLine();
        var line = Doc.Selected().Line1;
        if (line < first || line > LastVisibleLine())
            line = first;
        var (to, _) = ink.Moved(line, Str.IndentLength(Doc.Lines[line - 1]) + 1);
        _ = Doc.TakeOver(ink);
        seen = Doc.Selected();
        ScrollY += (to - line) * LineHeight();
    }

    // Puts the composing text at the cursors in place of the one that stood there (null takes that away)
    public void Compose(Preedit? now)
    {
        if (now == null && preedit == null)
            return;
        preedit = now;
        // Nothing of it was typed yet, so nothing counts as removed
        Doc.Quiet = true;
        Doc.ImeTextEditing(now is { } text ? text.Text : "");
        Doc.Quiet = false;
        var (line, col1, _, col2) = Doc.GetSelection(true);
        ScrollToMakeVisible(line, Math.Min(col1, col2) + (now is { } shown ? shown.From : 0));
    }

    // Where the clause that is being converted stands (the whole composing text if there is none)
    public Area PreeditArea()
    {
        var (line, col1, _, col2) = Doc.GetSelection(true);
        var from = Math.Min(col1, col2);
        var to = Math.Max(col1, col2);
        if (preedit is { } p && p.Length > 0)
        {
            from += p.From;
            to = from + p.Length;
        }
        var left = ColXOffset(line, from);
        return new Area(LineX() + left, LineY(line), ColXOffset(line, to) - left, LineHeight());
    }

    // The mouse moves to (x, y) px while the button is held. columns selects the same columns of every line in between
    public void Drag(float x, float y, bool columns)
    {
        if (selecting is not { } from)
            return;
        var (line, col) = ResolvePixelPosition(x, y);
        if (columns)
        {
            var top = Math.Min(line, from.Line);
            Doc.Selections = [];
            for (var i = top; i <= Math.Max(line, from.Line); i++)
                Doc.SetSelections(i - top + 1, i, Math.Min(col, Doc.LineSize(i)), i, Math.Min(from.Col, Doc.LineSize(i)));
            return;
        }
        var (line1, col1, line2, col2) = Widened(from.By, line, col, from.Line, from.Col);
        Doc.SetSelection(line1, col1, line2, col2);
    }

    // The selection from the one place to the other, with the whole of the words or lines at its ends
    (int R1, int Rc1, int R2, int Rc2) Widened(SelectBy by, int line1, int col1, int line2, int col2)
    {
        if (by == SelectBy.Character)
            return (line1, col1, line2, col2);
        var swap = line2 < line1 || (line2 == line1 && col2 <= col1);
        if (swap)
        {
            var l = line1;
            var c = col1;
            line1 = line2;
            col1 = col2;
            line2 = l;
            col2 = c;
        }
        if (by == SelectBy.Word)
        {
            var (a, b) = Doc.Moved(Move.StartOfWord, this, line1, col1);
            var (e, f) = Doc.Moved(Move.EndOfWord, this, line2, col2);
            line1 = a;
            col1 = b;
            line2 = e;
            col2 = f;
        }
        else
        {
            col1 = 1;
            col2 = Str.Huge;
        }
        if (swap)
        {
            return (line2, col2, line1, col1);
        }
        return (line1, col1, line2, col2);
    }

    // Selects from here on while the button is held
    public void StartSelecting(int line, int col, SelectBy by)
    {
        selecting = new Selecting(line, col, by);
    }

    // The button went down. In the gutter, selects the line and returns true. extend selects up to the line instead
    public bool PressGutter(float x, float y, int clicks, bool extend)
    {
        if (x > GutterWidth())
            return false;
        var line = ResolvePixelPosition(x, y).Line;
        if (extend)
        {
            var (sline, _, sline2, _) = Doc.GetSelection(true);
            if (line > sline)
                Doc.SetSelection(sline, 1, line, Doc.LineSize(line));
            else
                Doc.SetSelection(line, 1, sline2, Doc.LineSize(sline2));
        }
        else if (clicks == 1)
            Doc.SetSelection(line, 1, line, 1);
        else if (clicks == 2)
            Doc.SetSelection(line, 1, line, Doc.LineSize(line));
        return true;
    }

    // The button went up
    public void Release()
    {
        selecting = null;
    }

    // Drawing ------------------------------------------------------------------

    // active tells whether it has the keys
    public void Draw(DrawList list, bool active)
    {
        list.Rect(0, PosY, SizeX, SizeY, Bar ? Style.Bar : Style.Background);
        var minline = FirstVisibleLine();
        var maxline = LastVisibleLine();
        var gw = GutterWidth();
        var gpad = GutterPadding();
        for (var i = minline; i <= maxline; i++)
            DrawLineGutter(list, i, LineY(i), gw - gpad);
        var x = LineX();
        list.PushClip(gw, PosY, SizeX - gw, SizeY);
        for (var i = minline; i <= maxline; i++)
        {
            Mark(list, i);
            DrawLineBody(list, i, x, LineY(i), active);
        }
        Mark(list, Doc.GetSelection(false).Line1);
        if (active)
            DrawCursors(list, minline, maxline);
        Mark(list, 0);
        list.PopClip();
        DrawScrollbar(list);
    }

    // What comes next draws this line of the text. The line of the input field is none of it
    void Mark(DrawList list, int line)
    {
        if (!Bar)
            list.Line = line;
    }

    void DrawLineGutter(DrawList list, int line, float y, float width)
    {
        var lh = LineHeight();
        if (Bar)
        {
            var yoffset = (lh - Metrics.LineH) / 2;
            list.PushClip(0, PosY, GutterWidth(), SizeY);
            _ = list.Text(Label, Style.PaddingX, y + yoffset, Style.Text);
            list.PopClip();
            return;
        }
        if (!Metrics.LineNumbers)
            return;
        var color = Style.LineNumber;
        for (var idx = 1; idx <= Doc.SelectionCount(); idx++)
        {
            var (l1, _, l2, _, _) = Doc.GetSelectionIdx(idx, true);
            if (line >= l1 && line <= l2)
            {
                color = Style.LineNumber2;
                break;
            }
        }
        _ = list.TextIn(new Area(Style.PaddingX, y, width, lh), $"{line}", color, Align.Right);
    }

    void DrawLineBody(DrawList list, int line, float x, float y, bool active)
    {
        var lh = LineHeight();
        if (!Bar && active)
        {
            for (var idx = 1; idx <= Doc.SelectionCount(); idx++)
            {
                var l1 = Doc.GetSelectionIdx(idx, false).Line1;
                if (l1 == line)
                {
                    list.Rect(x + ScrollX, y, SizeX, lh, Style.LineHighlight);
                    break;
                }
            }
        }
        for (var idx = 1; idx <= Doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = Doc.GetSelectionIdx(idx, true);
            if (line < l1 || line > l2)
                continue;
            if (l1 != line)
                c1 = 1;
            if (l2 != line)
                c2 = Doc.LineSize(line) + 1;
            var x1 = x + ColXOffset(line, c1);
            var x2 = x + ColXOffset(line, c2);
            if (x1 != x2)
                list.Rect(x1, y, x2 - x1, lh, Style.Selection);
        }
        DrawLineText(list, line, x, y);
    }

    void DrawLineText(DrawList list, int line, float x, float y)
    {
        var tx = x;
        var ty = y + (LineHeight() - Metrics.LineH) / 2;
        var values = Doc.ValuesOf(line);
        var at = 0;
        foreach (var part in Doc.Highlighter.PartsOf(Doc.Lines, line))
        {
            var rest = part.Text;
            foreach (var color in values.Colors)
            {
                if (color.Start < at || color.Start >= at + rest.ByteCount())
                    continue;
                if (color.Start > at)
                    tx = list.Text(rest.Slice(0, color.Start - at), tx, ty, Style.Syntax(part.Color));
                DrawSquare(list, values.ColorOf(color), tx, y);
                tx += SquareCells * Metrics.CellW;
                rest = rest.Slice(color.Start - at);
                at = color.Start;
            }
            tx = list.Text(rest, tx, ty, Style.Syntax(part.Color));
            at += rest.ByteCount();
            if (tx > SizeX)
                break;
        }
    }

    // The square in the room that begins at x. What a color lets through is seen on a light and a dark half
    void DrawSquare(DrawList list, Color color, float x, float y)
    {
        var left = DrawList.Round(x) + 1;
        var top = y + Math.Floor((LineHeight() - SquarePx) / 2);
        var inner = SquarePx - 2;
        list.Rect(left, top, SquarePx, SquarePx, Style.SquareEdge);
        if (color.A < 1)
        {
            list.Rect(left + 1, top + 1, inner, inner, Style.SquareLight);
            list.Rect(left + 1, top + 1, 4, 4, Style.SquareDark);
            list.Rect(left + 5, top + 5, inner - 4, inner - 4, Style.SquareDark);
        }
        list.Rect(left + 1, top + 1, inner, inner, Style.Of(color));
    }

    void DrawCaret(DrawList list, float x, float y)
    {
        // The cursor of a window view is not turned into a command; only its position is recorded (lider draws it outside the texture and slides it)
        if (!Bar)
        {
            list.Carets.Add(new Vec2(x, y));
            return;
        }
        list.Rect(x, y, Style.CaretWidth, LineHeight(), Style.Caret);
    }

    void DrawCursors(DrawList list, int minline, int maxline)
    {
        for (var idx = 1; idx <= Doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = Doc.GetSelectionIdx(idx, false);
            if (l1 < minline || l1 > maxline)
                continue;
            if (preedit is { } composing)
                DrawPreedit(list, composing, l1, c1, l2, c2);
            else
                DrawCaret(list, ColX(l1, c1), LineY(l1));
        }
    }

    // Underlines the composing text, and its clause thicker
    void DrawPreedit(DrawList list, Preedit composing, int line1, int col1, int line2, int col2)
    {
        var x = LineX();
        var y = LineY(line1);
        var lh = LineHeight();
        var x1 = ColXOffset(line1, col1);
        var x2 = ColXOffset(line2, col2);
        list.Rect(x + Math.Min(x1, x2), y + lh - 1, Math.Abs(x1 - x2), 1, Style.Text);
        var from = Math.Min(col1, col2) + composing.From;
        var to = from + composing.Length;
        x1 = ColXOffset(line1, from);
        if (from != to)
        {
            x2 = ColXOffset(line1, to);
            list.Rect(x + Math.Min(x1, x2), y + lh - Style.CaretWidth, Math.Abs(x1 - x2), Style.CaretWidth, Style.Caret);
        }
        DrawCaret(list, x + x1, y);
    }

    void DrawScrollbar(DrawList list)
    {
        var sz = ScrollableSize();
        if (sz <= SizeY)
            return;
        var along = Math.Max(20, SizeY * SizeY / sz);
        var y = PosY + ScrollY * (SizeY - along) / (sz - SizeY);
        list.Rect(SizeX - Style.ScrollbarSize, y, Style.ScrollbarSize, along, Style.Scrollbar);
    }
}
