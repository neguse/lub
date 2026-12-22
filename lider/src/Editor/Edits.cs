// What the commands do to a text and its cursors (Lite XL's core/commands/doc.lua and findreplace.lua). Each works on every cursor of the doc.
namespace LiderEditor;

// A text that was cut or copied. IsLine: the whole line of a cursor that had nothing selected
record struct Clip(string Text, bool IsLine);

static class Edits
{
    public static void NewlineBelow(Doc doc)
    {
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var line = doc.GetSelectionIdx(idx, false).Line1;
            var text = doc.Lines[line - 1];
            doc.Insert(line, Str.Huge, $"\n{text.Slice(0, Str.IndentLength(text))}");
            doc.SetCursor(idx, line + 1, Str.Huge);
        }
    }

    public static void NewlineAbove(Doc doc)
    {
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var line = doc.GetSelectionIdx(idx, false).Line1;
            var text = doc.Lines[line - 1];
            doc.Insert(line, 1, $"{text.Slice(0, Str.IndentLength(text))}\n");
            doc.SetCursor(idx, line, Str.Huge);
        }
    }

    public static void Delete(DocView dv)
    {
        var doc = dv.Doc;
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            if (!doc.HasSelectionIdx(idx))
                continue;
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 == l2 && c1 == c2 && Str.BlankFrom(doc.Lines[l1 - 1], c1 - 1))
                doc.Remove(l1, c1, l1, Str.Huge);
            doc.DeleteToCursor(idx, Move.NextChar, dv);
        }
    }

    public static void Backspace(DocView dv)
    {
        var doc = dv.Doc;
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            if (!doc.HasSelectionIdx(idx))
                continue;
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            var before = l1 == l2 && c1 == c2 ? doc.GetText(l1, 1, l1, c1) : "";
            if (before.ByteCount() >= Doc.IndentSize && before.Replace(" ", "") == "")
                doc.DeleteToCursorLineCol(idx, 0, -Doc.IndentSize);
            else
                doc.DeleteToCursor(idx, Move.PreviousChar, dv);
        }
    }

    public static void SelectLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, _, l2, _, _) = doc.GetSelectionIdx(idx, true);
            AppendLineIfLastLine(doc, l2);
            doc.SetSelections(idx, l1, 1, l2 + 1, 1);
        }
    }

    public static void SelectWord(DocView dv)
    {
        var doc = dv.Doc;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, _, _, _) = doc.GetSelectionIdx(idx, true);
            var (sl, sc) = doc.Moved(Move.StartOfWord, dv, l1, c1);
            var (el, ec) = doc.Moved(Move.EndOfWord, dv, sl, sc);
            doc.SetSelections(idx, el, ec, sl, sc);
        }
    }

    public static void Indent(Doc doc, bool unindent)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            var (r1, rc1, r2, rc2) = doc.Indent(unindent, l1, c1, l2, c2);
            doc.SetSelections(idx, r1, rc1, r2, rc2);
        }
    }

    public static void DuplicateLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            AppendLineIfLastLine(doc, l2);
            doc.Insert(l2 + 1, 1, doc.GetText(l1, 1, l2 + 1, 1));
            var n = l2 - l1 + 1;
            doc.SetSelections(idx, l1 + n, c1, l2 + n, c2);
        }
    }

    public static void DeleteLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, _) = MultilineSelection(doc, idx);
            AppendLineIfLastLine(doc, l2);
            doc.Remove(l1, 1, l2 + 1, 1);
            doc.SetCursor(idx, l1, c1);
        }
    }

    public static void MoveLinesUp(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            AppendLineIfLastLine(doc, l2);
            if (l1 <= 1)
                continue;
            doc.Insert(l2 + 1, 1, $"{doc.Lines[l1 - 2]}\n");
            doc.Remove(l1 - 1, 1, l1, 1);
            doc.SetSelections(idx, l1 - 1, c1, l2 - 1, c2);
        }
    }

    public static void MoveLinesDown(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            AppendLineIfLastLine(doc, l2 + 1);
            if (l2 >= doc.Lines.Count)
                continue;
            var text = $"{doc.Lines[l2]}\n";
            doc.Remove(l2 + 1, 1, l2 + 2, 1);
            doc.Insert(l1, 1, text);
            doc.SetSelections(idx, l1 + 1, c1, l2 + 1, c2);
        }
    }

    public static void ToggleLineComments(Doc doc)
    {
        if (!doc.Highlighter.CSharp)
            return;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            var (r1, rc1, r2, rc2) = LineComment(doc, l1, c1, l2, c2);
            doc.SetSelections(idx, r1, rc1, r2, rc2);
        }
    }

    public static void ToggleBlockComments(Doc doc)
    {
        if (!doc.Highlighter.CSharp)
            return;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            if (l1 == l2 && c1 == c2)
            {
                c1 = 1;
                c2 = doc.LineSize(l2);
            }
            var (r1, rc1, r2, rc2) = BlockComment(doc, l1, c1, l2, c2);
            doc.SetSelections(idx, r1, rc1, r2, rc2);
        }
    }

    // Adds a cursor at the place, or takes it away if there is one
    public static void SplitCursor(Doc doc, int line, int col)
    {
        var there = 0;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, _, _, _) = doc.GetSelectionIdx(idx, true);
            if (l1 == line && c1 == col && doc.SelectionCount() > 1)
                there = idx;
        }
        if (there != 0)
            doc.RemoveSelection(there);
        else
            doc.AddSelection(line, col, line, col);
    }

    public static void MoveToPreviousChar(DocView dv)
    {
        var doc = dv.Doc;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 != l2 || c1 != c2)
                doc.SetCursor(idx, l1, c1);
            else
                doc.MoveToCursor(idx, Move.PreviousChar, dv);
        }
        doc.MergeCursors();
    }

    public static void MoveToNextChar(DocView dv)
    {
        var doc = dv.Doc;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 != l2 || c1 != c2)
                doc.SetCursor(idx, l2, c2);
            else
                doc.MoveToCursor(idx, Move.NextChar, dv);
        }
        doc.MergeCursors();
    }

    // If the selection ends at the start of the next line, ends it at the end of the previous line instead
    static (int L1, int C1, int L2, int C2) MultilineSelection(Doc doc, int idx)
    {
        var (a, b, c, d, _) = doc.GetSelectionIdx(idx, true);
        if (c > a && d == 1)
        {
            c--;
            d = doc.LineSize(c);
        }
        return (a, b, c, d);
    }

    static void AppendLineIfLastLine(Doc doc, int line)
    {
        if (line >= doc.Lines.Count)
            doc.Insert(line, Str.Huge, "\n");
    }

    public static void Newline(Doc doc)
    {
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            if (!doc.HasSelectionIdx(idx))
                continue;
            var (line, col, _, _, _) = doc.GetSelectionIdx(idx, false);
            var text = doc.Lines[line - 1];
            var indentLen = Str.IndentLength(text);
            var indent = Str.Slice(text, 0, indentLen);
            if (col <= indentLen)
                indent = Str.From(indent, indentLen + 1 - col);
            // Empties lines that contain only whitespace
            if (text != "" && Str.FirstInk(text) < 0)
                doc.Remove(line, 1, line, Str.Huge);
            doc.TextInput($"\n{indent}", idx);
        }
    }

    public static void JoinLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 == l2)
                l2++;
            var text = doc.GetText(l1, 1, l2, Str.Huge);
            // Turns the newline and the next line's indentation into one space (adds no space after a whitespace-only line)
            var parts = text.SplitBy("\n");
            var joined = parts[0];
            var prevBlank = Str.FirstInk(parts[0]) < 0;
            for (var i = 1; i < parts.Count; i++)
            {
                var part = Str.From(parts[i], Str.IndentLength(parts[i]));
                joined = $"{joined}{(prevBlank ? "" : " ")}{part}";
                prevBlank = Str.FirstInk(part) < 0;
            }
            doc.Insert(l1, 1, joined);
            doc.Remove(l1, joined.ByteCount() + 1, l2, Str.Huge);
            if (l1 != l2 || c1 != c2)
                doc.SetCursor(idx, l1, Str.Huge);
        }
    }

    static (int R1, int Rc1, int R2, int Rc2) LineComment(Doc doc, int line1, int col1, int line2, int col2)
    {
        var start = "// ";
        var startLen = start.ByteCount();
        var uncomment = true;
        var startOffset = Str.Huge;
        for (var line = line1; line <= line2; line++)
        {
            var text = doc.Lines[line - 1];
            var s = Str.FirstInk(text);
            if (s >= 0)
            {
                if (!Str.At(text, s, start))
                    uncomment = false;
                startOffset = Math.Min(startOffset, s + 1);
            }
        }
        for (var line = line1; line <= line2; line++)
        {
            var text = doc.Lines[line - 1];
            var s = Str.FirstInk(text);
            if (s >= 0 && uncomment)
                doc.Remove(line, s + 1, line, s + startLen + 1);
            else if (s >= 0)
                doc.Insert(line, startOffset, start);
        }
        var sign = uncomment ? -1 : 1;
        col1 += (col1 > startOffset ? startLen : 0) * sign;
        col2 += (col2 > startOffset ? startLen : 0) * sign;
        return (line1, col1, line2, col2);
    }

    static (int R1, int Rc1, int R2, int Rc2) BlockComment(Doc doc, int line1, int col1, int line2, int col2)
    {
        var open = "/*";
        var close = "*/";
        // Skips leading and trailing whitespace
        var head = doc.GetText(line1, col1, line1, Str.Huge);
        var ink = Str.FirstInk(head);
        col1 += ink >= 0 ? ink : 0;
        var tail = doc.GetText(line2, 1, line2, col2);
        var tl = tail.ByteCount();
        while (tl > 0 && Str.IsSpace(Str.Byte(tail, tl - 1)))
            tl--;
        col2 = tl + 1;
        if (Str.At(doc.Lines[line1 - 1], col1 - 1, open) && Str.At(doc.Lines[line2 - 1], col2 - 3, close))
        {
            var startLen = 2 + (Str.IsSpace(Str.Byte(doc.Lines[line1 - 1], col1 + 1)) ? 1 : 0);
            var stopLen = 2 + (Str.IsSpace(Str.Byte(doc.Lines[line2 - 1], col2 - 4)) ? 1 : 0);
            doc.Remove(line1, col1, line1, col1 + startLen);
            col2 -= line1 == line2 ? startLen : 0;
            doc.Remove(line2, col2 - stopLen, line2, col2);
            return (line1, col1, line2, col2 - stopLen);
        }
        doc.Insert(line1, col1, $"{open} ");
        col2 += line1 == line2 ? 3 : 0;
        doc.Insert(line2, col2, $" {close}");
        return (line1, col1, line2, col2 + 3);
    }

    // The selected texts of doc, one for each cursor. A cursor without a selection gives its whole line. delete takes them out of the doc
    public static List<Clip> CutOrCopy(Doc doc, bool delete)
    {
        var clips = Lists.Repeat(new Clip("", false), doc.SelectionCount());
        for (var idx = clips.Count; idx >= 1; idx--)
        {
            if (!doc.HasSelectionIdx(idx))
                continue;
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 != l2 || c1 != c2)
            {
                clips[idx - 1] = new Clip(doc.GetText(l1, c1, l2, c2), false);
                if (delete)
                    doc.DeleteToCursorLineCol(idx, 0, 0);
                continue;
            }
            clips[idx - 1] = new Clip(doc.Lines[l1 - 1], true);
            if (delete)
            {
                if (l1 < doc.Lines.Count)
                    doc.Remove(l1, 1, l1 + 1, 1);
                else if (doc.Lines.Count == 1)
                    doc.Remove(l1, 1, l1, Str.Huge);
                else
                    doc.Remove(l1 - 1, Str.Huge, l1, Str.Huge);
                doc.SetSelections(idx, l1, c1, l2, c2);
            }
        }
        if (delete)
            doc.MergeCursors();
        return clips;
    }

    static void InsertPaste(Doc doc, string value, bool wholeLine, int idx)
    {
        value = value.Replace("\r", "");
        if (wholeLine)
        {
            var (l1, c1, _, _, _) = doc.GetSelectionIdx(idx, false);
            doc.Insert(l1, 1, $"{value}\n");
            if (c1 == 1)
                doc.MoveToCursorBytes(idx, value.ByteCount() + 1);
        }
        else
            doc.TextInput(value, idx);
    }

    // Puts each clip at its cursor, or all of them at every cursor if there are not as many. They are lines only if all of them are
    public static void Paste(Doc doc, List<Clip> clips)
    {
        var lines = clips.All(clip => clip.IsLine);
        if (clips.Count == doc.SelectionCount())
        {
            for (var idx = 1; idx <= doc.SelectionCount(); idx++)
                InsertPaste(doc, clips[idx - 1].Text, lines, idx);
            return;
        }
        List<int> selections = [];
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            foreach (var clip in clips)
            {
                InsertPaste(doc, clip.Text, lines, idx);
                if (!lines)
                    AddSel(doc, idx, selections);
            }
            if (lines)
                AddSel(doc, idx, selections);
        }
        for (var i = 0; i + 3 < selections.Count; i += 4)
        {
            if (i == 0)
                doc.SetSelection(selections[0], selections[1], selections[2], selections[3]);
            else
                doc.AddSelection(selections[i], selections[i + 1], selections[i + 2], selections[i + 3]);
        }
    }

    static void AddSel(Doc doc, int idx, List<int> list)
    {
        var (a, b, c, d, _) = doc.GetSelectionIdx(idx, false);
        list.Add(a);
        list.Add(b);
        list.Add(c);
        list.Add(d);
    }

    // Adds a cursor on the line above (direction -1) or below (1) each cursor
    public static void AddCursors(DocView dv, int direction)
    {
        var doc = dv.Doc;
        List<int> lines = [];
        List<int> cols = [];
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, _, _, _) = doc.GetSelectionIdx(idx, false);
            if (l1 + direction >= 1 && l1 + direction <= doc.Lines.Count)
            {
                var (l, c) = doc.Moved(direction < 0 ? Move.PreviousLine : Move.NextLine, dv, l1, c1);
                lines.Add(l);
                cols.Add(c);
            }
        }
        if (direction < 0)
            for (var i = lines.Count - 1; i >= 0; i--)
                doc.AddSelection(lines[i], cols[i], lines[i], cols[i]);
        else
            for (var i = 0; i < lines.Count; i++)
                doc.AddSelection(lines[i], cols[i], lines[i], cols[i]);
        doc.MergeCursors();
    }

    public static bool HasUniqueSelection(Doc doc)
    {
        string? text = null;
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 == l2 && c1 == c2)
                return false;
            var s = doc.GetText(l1, c1, l2, c2);
            if (text != null && text != s)
                return false;
            text = s;
        }
        return text != null;
    }

    public static void SelectNext(Doc doc, bool reverse)
    {
        var (l1, c1, l2, c2) = doc.GetSelection(true);
        var text = doc.GetText(l1, c1, l2, c2);
        var line = reverse ? l1 : l2;
        var col = reverse ? c1 : c2;
        if (doc.Find(line, col, text, false, true, reverse) is { } found)
            doc.SetSelection(found.L2, found.C2, found.L1, found.C1);
    }

    static bool InSelection(int line, int col, int l1, int c1, int l2, int c2)
    {
        if (line < l1 || line > l2)
            return false;
        if (line == l1 && col <= c1)
            return false;
        if (line == l2 && col > c2)
            return false;
        return true;
    }

    static bool InAnySelection(Doc doc, int line, int col)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (InSelection(line, col, l1, c1, l2, c2))
                return true;
        }
        return false;
    }

    public static void SelectAddNext(DocView dv, bool all)
    {
        var doc = dv.Doc;
        var il1 = -1;
        var ic1 = -1;
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (il1 < 0)
            {
                il1 = l1;
                ic1 = c1;
            }
            var text = doc.GetText(l1, c1, l2, c2);
            while (true)
            {
                if (doc.Find(l2, c2, text, false, true, false) is not { } found)
                    break;
                l1 = found.L1;
                c1 = found.C1;
                l2 = found.L2;
                c2 = found.C2;
                if (l1 == il1 && c1 == ic1)
                    break;
                if (!InAnySelection(doc, l2, c2))
                {
                    doc.AddSelection(l2, c2, l1, c1);
                    if (!all)
                    {
                        dv.ScrollToMakeVisible(l2, c2);
                        return;
                    }
                }
                if (!all)
                    break;
            }
            if (all)
                break;
        }
    }

    // Replaces old with new within the selection (or the whole text if none) (case-sensitive)
    public static void Replace(Doc doc, string old, string other)
    {
        var any = false;
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            if (l1 != l2 || c1 != c2)
            {
                ReplaceRange(doc, idx, l1, c1, l2, c2, old, other);
                any = true;
            }
        }
        if (!any)
        {
            var (a, b, c, d, _) = doc.GetSelectionIdx(1, false);
            doc.SetSelection(a, b, c, d);
            ReplaceRange(doc, 1, 1, 1, doc.Lines.Count, doc.LineSize(doc.Lines.Count), old, other);
        }
    }

    static void ReplaceRange(Doc doc, int idx, int line1, int col1, int line2, int col2, string old, string other)
    {
        var oldText = doc.GetText(line1, col1, line2, col2);
        var newText = oldText.Replace(old, other);
        if (oldText == newText)
            return;
        doc.Insert(line2, col2, newText);
        doc.Remove(line1, col1, line2, col2);
        if (line1 == line2 && col1 == col2)
        {
            var (e1, e2) = doc.OffsetBytes(line1, col1, newText.ByteCount());
            doc.SetSelections(idx, line1, col1, e1, e2);
        }
    }
}
