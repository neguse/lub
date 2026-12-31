// Text, selections, and undo of an open file (a port of Lite XL's core/doc/init.lua).
// Lines count from 1, and columns count from 1 by byte position. Lines do not hold the newline, and the column at the end of a line (before the newline) is the length + 1.
// A selection is a sequence of 4 numbers (line1, col1, line2, col2), and there can be several. line1 and col1 are the cursor side.
// As in Lite XL, undo merges edits within 0.3 seconds into one.
using Lub;
using LiderCore;

namespace LiderEditor;

// One entry of the undo stack (Kind: 0 = selection, 1 = insert, 2 = remove)
class UndoEdit
{
    public required int Kind;
    public required float Time;
    // Edits with the same number are undone together, and with nothing else. Those with 0 go by the time
    public required int Step;
    // The number of the text (Doc.ChangeId) that undoing it brings back
    public required int Back;
    public required int A;
    public required int B;
    public required int C;
    public required int D;
    public string Text = "";
    public List<int> Sel = [];
}

// A selection. Line1 and Col1 are the cursor side
record struct Selection(int Line1, int Col1, int Line2, int Col2);

// A part of a line that is written anew over and over (Doc.Rewrite)
class Grip
{
    public required int Line;
    public required int Col;
    // What stood there when it was taken, and what stands there now
    public required string Was;
    public required string Now;
    // What stands before and behind it in Doc.ContentAsIs
    public required string Before;
    public required string Behind;
    // What could be redone when it was taken
    public required List<UndoEdit> Redo;
}

class Doc
{
    public const int UndoSelection = 0;
    public const int UndoInsert = 1;
    public const int UndoRemove = 2;
    public const float UndoMergeSeconds = 0.3f;

    public List<string> Lines = [""];
    public List<int> Selections = [1, 1, 1, 1];
    public int LastSelection = 1;
    public List<UndoEdit> UndoStack = [];
    public List<UndoEdit> RedoStack = [];
    // The number of the text as it is, that of the saved text, and the last one that was given
    int changeId = 1;
    int cleanChangeId = 1;
    int lastChangeId = 1;
    // The step of the edits that are made now (UndoEdit.Step), and the last one that was given
    int step = 0;
    int lastStep = 0;
    // What is written anew now, and the steps that were made that way
    Grip? grip = null;
    HashSet<int> pulls = [];
    public bool NewFile = false;
    // The full path of the file ("" for a doc without a name)
    public string Path = "";
    public bool Crlf = false;
    public Highlighter Highlighter = new Highlighter { };
    // Number of saves (also counts copying in external changes)
    public int Saves = 0;
    // Number of times something was removed from the text, the last place removed, and the first character that stood there
    public int Removed = 0;
    public int RemovedLine = 1;
    public int RemovedCol = 1;
    public string RemovedLetter = "";
    // Not counted as a removal while the composing text is being replaced
    public bool Quiet = false;
    // What the file at Path had in it when it was read or written last (null if it was not yet)
    public string? OnDisk = null;
    // The file when FollowDisk looked at it last, and when it read it
    FileStat seen = new FileStat(IoKind.Missing, 0, 0);
    FileStat followed = new FileStat(IoKind.Missing, 0, 0);
    // The text of a prompt (no newlines)
    public bool SingleLine = false;

    // The doc of the file at path, a full path. If the file does not exist, a new doc with only the name
    public static Doc Open(string path)
    {
        var doc = new Doc { NewFile = !Paths.Exists(path) };
        doc.SetPath(path);
        if (doc.NewFile)
            return doc;
        doc.OnDisk = Io.LoadText(path).Text;
        // The lines come without the CR of a CRLF file, and saving puts it back
        var (lines, crlf) = SplitFile(doc.OnDisk ?? "");
        doc.Lines = lines;
        doc.Crlf = crlf;
        return doc;
    }

    void SetPath(string path)
    {
        Path = path;
        Highlighter.SetCSharp(path.EndsWith(".cs") || path.EndsWith(".csx"));
    }

    // Splits the file contents into lines (does not create an empty line after the last newline), and tells whether it found CRLF
    public static (List<string> Lines, bool Crlf) SplitFile(string text)
    {
        var crlf = false;
        List<string> lines = [];
        foreach (var part in text.SplitBy("\n"))
        {
            var line = part;
            if (line.EndsWith("\r"))
            {
                line = line.Slice(0, line.ByteCount() - 1);
                crlf = true;
            }
            lines.Add(line);
        }
        if (lines.Count > 1 && lines[lines.Count - 1] == "" && text.EndsWith("\n"))
            lines.RemoveAt(lines.Count - 1);
        return (lines, crlf);
    }

    // The whole text (in the saved form, with a newline after every line)
    public string Content()
    {
        var nl = Crlf ? "\r\n" : "\n";
        return $"{Lines.Join(nl)}{nl}";
    }

    // The whole text with the line ends that it has in the file, so that nothing is different there but what was edited
    public string ContentAsIs()
    {
        // While a number is pulled it is asked for in every frame
        if (grip is { } taken)
            return $"{taken.Before}{taken.Now}{taken.Behind}";
        if (OnDisk is not { } disk)
            return Content();
        var map = LineDiff.Match(SplitFile(disk).Lines, Lines);
        HashSet<int> kept = [.. map];
        var rows = disk.SplitBy("\n");
        var isClosed = disk == "" || disk.EndsWith("\n");
        List<string> parts = [];
        // The first line of the file behind those that were passed
        var next = 0;
        for (var i = 0; i < Lines.Count; i++)
        {
            // A line that was edited stands in the place of one of the file, but one that was added does not
            var from = map[i] >= 0 || kept.Contains(next) ? map[i] : next;
            var isCrlf = from >= 0 && from < rows.Count - 1 ? rows[from].EndsWith("\r") : Crlf;
            parts.Add(isCrlf && (isClosed || i < Lines.Count - 1) ? $"{Lines[i]}\r" : Lines[i]);
            next = from >= 0 ? from + 1 : next;
        }
        return $"{parts.Join("\n")}{(isClosed ? "\n" : "")}";
    }

    // Whether writing text to the file at path, a full path, takes away something that was not read into this doc
    public bool Overwrites(string path, string text)
    {
        if (Io.Stat(path).Kind != IoKind.File)
            return false;
        var file = Io.LoadText(path);
        return file.Status != IoStatus.Ready || (file.Text != text && (path != Path || file.Text != OnDisk));
    }

    // The content was written as text to the file at path, a full path, which is the file of the doc from now on
    public void SavedAs(string path, string text)
    {
        SetPath(path);
        OnDisk = text;
        NewFile = false;
        Clean();
        Saves++;
    }

    // Keeps a doc without edits the same as its file: takes the text over when another program wrote it. Treated the same as a save. Called every frame
    public void FollowDisk()
    {
        if (Path == "" || HasEdits() || grip != null)
            return;
        var now = Io.Stat(Path);
        // Who writes a file mostly empties it first. Half a text would throw the cursor out of its place, so a file is read when it stands still
        var isStill = now == seen;
        seen = now;
        if (!isStill || now == followed || now.Kind != IoKind.File)
            return;
        var file = Io.LoadText(Path);
        if (file.Status != IoStatus.Ready || file.Text is not { } text)
            return;
        followed = now;
        if (text == OnDisk)
            return;
        OnDisk = text;
        NewFile = false;
        var (lines, crlf) = SplitFile(text);
        Crlf = crlf;
        if (!TakeOver(Ink.Make(Lines, lines)))
            return;
        Clean();
        Saves++;
    }

    // Puts another version of the text in the place of this one, as an edit that is undone alone. Only the lines from the first to the last different one are replaced,
    // and the cursors stay at their characters. false if the text is the same
    public bool TakeOver(Ink ink)
    {
        var lines = ink.After;
        var (head, tail) = LineDiff.CommonEnds(Lines, lines);
        if (head == Lines.Count && head == lines.Count)
            return false;
        List<int> moved = [];
        for (var i = 0; i < Selections.Count; i += 2)
        {
            var (line, col) = ink.Moved(Selections[i], Selections[i + 1]);
            moved.Add(line);
            moved.Add(col);
        }
        // No newline stands behind the last line of a doc, so what changes at the end goes with the newline in front of it
        var count = Lines.Count;
        var changed = lines.Skip(head).Take(lines.Count - tail - head);
        if (tail > 0)
            Replace(head + 1, 1, count - tail + 1, 1, changed.Select(line => $"{line}\n").Join(""));
        else if (head > 0)
            Replace(head, LineSize(head), count, LineSize(count), changed.Select(line => $"\n{line}").Join(""));
        else
            Replace(1, 1, count, LineSize(count), changed.Join("\n"));
        Selections = moved;
        MergeCursors();
        return true;
    }

    // Puts text in the place of what stands from (line1, col1) up to just before (line2, col2), as a step of its own for undo
    void Replace(int line1, int col1, int line2, int col2, string text)
    {
        lastStep++;
        step = lastStep;
        if (line1 != line2 || col1 != col2)
        {
            RawRemove(line1, col1, line2, col2, UndoStack, Sys.Seconds());
            Edited();
        }
        if (text != "")
        {
            RawInsert(line1, col1, text, UndoStack, Sys.Seconds());
            Edited();
        }
        step = 0;
    }

    // Takes what stands from col1 of the line up to just before col2, to write it anew with Rewrite until LetGo
    public void Take(int line, int col1, int col2)
    {
        LetGo();
        var text = GetText(line, col1, line, col2);
        var content = ContentAsIs();
        var at = col1 - 1;
        foreach (var row in content.SplitBy("\n").Take(line - 1))
            at += row.ByteCount() + 1;
        grip = new Grip { Line = line, Col = col1, Was = text, Now = text, Before = content.Slice(0, at), Behind = content.Slice(at + text.ByteCount()), Redo = RedoStack };
    }

    // Puts text in the place of what was taken. However often, it is one step for undo
    public void Rewrite(string text)
    {
        if (grip is not { } taken || text == taken.Now)
            return;
        PutBack();
        if (text != taken.Was)
            Replace(taken.Line, taken.Col, taken.Line, taken.Col + taken.Was.ByteCount(), text);
        taken.Now = text;
    }

    // Everything is as it was when the text was taken: also the selection, and what can be redone
    public void PutBack()
    {
        if (grip is not { } taken || taken.Now == taken.Was)
            return;
        Quiet = true;
        PopUndo(UndoStack, []);
        Quiet = false;
        RedoStack = taken.Redo;
        taken.Now = taken.Was;
    }

    // What was taken is not written any more
    public void LetGo()
    {
        if (grip is { } taken && taken.Now != taken.Was)
            pulls.Add(UndoStack[UndoStack.Count - 1].Step);
        grip = null;
    }

    // Whether the next undo takes back what Rewrite wrote, or the next redo writes it again
    public bool UndoesPull() => UndoStack.Count > 0 && pulls.Contains(UndoStack[UndoStack.Count - 1].Step);
    public bool RedoesPull() => RedoStack.Count > 0 && pulls.Contains(RedoStack[RedoStack.Count - 1].Step);

    // An edit, no undo or redo, made another text. What was undone can not be redone after it
    void Edited()
    {
        RedoStack = [];
        lastChangeId++;
        changeId = lastChangeId;
    }

    // Puts text in as an unsaved edit (undo returns to the current text). false if the text is the same or empty
    public bool Restore(string text)
    {
        if (text == "" || text == GetAllText())
            return false;
        Remove(1, 1, Lines.Count, Str.Huge);
        Insert(1, 1, text);
        return true;
    }

    public bool IsDirty()
    {
        if (NewFile)
        {
            if (Path != "")
                return true;
            return Lines.Count > 1 || Lines[0] != "";
        }
        return HasEdits();
    }

    // Whether the text is another one than that of the last Clean
    bool HasEdits() => cleanChangeId != changeId;

    public void Clean()
    {
        cleanChangeId = changeId;
    }

    // The number of the text as it is. Every edit makes a text with a new one, and undo and redo bring the old one back
    public int ChangeId() => changeId;

    // The values that are written in numbers in a line
    public LineValues ValuesOf(int line) => Highlighter.ValuesOf(Lines, line);

    // Byte count of a line (excluding the newline)
    public int LineLen(int line)
    {
        return Lines[line - 1].ByteCount();
    }

    // Lite XL's #doc.lines[line] (length including the newline)
    public int LineSize(int line)
    {
        return LineLen(line) + 1;
    }

    public int SelectionCount()
    {
        return Selections.Count / 4;
    }

    // Selection number idx (from 1). With sort, orders it front to back and returns in swap whether it was swapped
    public (int Line1, int Col1, int Line2, int Col2, bool Swap) GetSelectionIdx(int idx, bool sort)
    {
        var b = (idx - 1) * 4;
        var line1 = Selections[b];
        var col1 = Selections[b + 1];
        var line2 = Selections[b + 2];
        var col2 = Selections[b + 3];
        var swap = false;
        if (sort && (line1 > line2 || (line1 == line2 && col1 > col2)))
        {
            var l = line1;
            var c = col1;
            line1 = line2;
            col1 = col2;
            line2 = l;
            col2 = c;
            swap = true;
        }
        return (line1, col1, line2, col2, swap);
    }

    public bool HasSelectionIdx(int idx)
    {
        return idx >= 1 && idx <= SelectionCount();
    }

    // The last added selection (the first if none)
    public (int Line1, int Col1, int Line2, int Col2) GetSelection(bool sort)
    {
        var idx = HasSelectionIdx(LastSelection) ? LastSelection : 1;
        var (l1, c1, l2, c2, _) = GetSelectionIdx(idx, sort);
        return (l1, c1, l2, c2);
    }

    // The selection of the cursor that was set last
    public Selection Selected()
    {
        var (line1, col1, line2, col2) = GetSelection(false);
        return new Selection(line1, col1, line2, col2);
    }

    public void Select(Selection selection)
    {
        SetSelection(selection.Line1, selection.Col1, selection.Line2, selection.Col2);
    }

    public string SelectedText()
    {
        var (line1, col1, line2, col2) = GetSelection(false);
        return GetText(line1, col1, line2, col2);
    }

    public void SanitizeSelection()
    {
        for (var idx = 1; idx <= SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2, _) = GetSelectionIdx(idx, false);
            SetSelections(idx, l1, c1, l2, c2, false, 4);
        }
    }

    // Puts a selection at index idx (from 1). rm is 4 times the number to replace (0 to insert)
    public void SetSelections(int idx, int line1, int col1, int line2, int col2, bool swap = false, int rm = 4)
    {
        if (swap)
        {
            var l = line1;
            var c = col1;
            line1 = line2;
            col1 = col2;
            line2 = l;
            col2 = c;
        }
        var (sl1, sc1) = SanitizePosition(line1, col1);
        var (sl2, sc2) = SanitizePosition(line2, col2);
        Splice(Selections, (idx - 1) * 4, rm, sl1, sc1, sl2, sc2);
    }

    public void SetCursor(int idx, int line, int col)
    {
        SetSelections(idx, line, col, line, col);
    }

    static void Splice(List<int> t, int at, int remove, int a, int b, int c, int d)
    {
        for (var i = 0; i < remove && at < t.Count; i++)
            t.RemoveAt(at);
        while (at > t.Count)
            t.Add(0);
        t.Insert(at, d);
        t.Insert(at, c);
        t.Insert(at, b);
        t.Insert(at, a);
    }

    public void AddSelection(int line1, int col1, int line2, int col2, bool swap = false)
    {
        var (l1, c1, _, _) = SortPositions(line1, col1, line2, col2);
        var target = SelectionCount() + 1;
        for (var idx = 1; idx <= SelectionCount(); idx++)
        {
            var (tl1, tc1, _, _, _) = GetSelectionIdx(idx, true);
            if (l1 < tl1 || (l1 == tl1 && c1 < tc1))
            {
                target = idx;
                break;
            }
        }
        SetSelections(target, line1, col1, line2, col2, swap, 0);
        LastSelection = target;
    }

    public void RemoveSelection(int idx)
    {
        if (LastSelection >= idx)
            LastSelection--;
        var at = (idx - 1) * 4;
        for (var i = 0; i < 4; i++)
            Selections.RemoveAt(at);
    }

    public void SetSelection(int line1, int col1, int line2, int col2, bool swap = false)
    {
        Selections = [];
        SetSelections(1, line1, col1, line2, col2, swap);
        LastSelection = 1;
    }

    public void SetCaret(int line, int col)
    {
        SetSelection(line, col, line, col);
    }

    // Merges cursors at the same place into one (if idx is not 0, only those overlapping that selection)
    public void MergeCursors(int idx = 0)
    {
        var start = idx != 0 ? (idx - 1) * 4 + 1 : Selections.Count - 3;
        var stop = idx != 0 ? (idx - 1) * 4 + 1 : 5;
        for (var i = start; i >= stop; i -= 4)
        {
            for (var j = 1; j <= i - 4; j += 4)
            {
                if (i + 1 > Selections.Count)
                    break;
                if (Selections[i - 1] == Selections[j - 1] && Selections[i] == Selections[j])
                {
                    for (var k = 0; k < 4; k++)
                        Selections.RemoveAt(i - 1);
                    if (LastSelection >= (i + 3) / 4)
                        LastSelection--;
                    break;
                }
            }
        }
    }

    public static (int L1, int C1, int L2, int C2) SortPositions(int line1, int col1, int line2, int col2)
    {
        if (line1 > line2 || (line1 == line2 && col1 > col2))
        {
            return (line2, col2, line1, col1);
        }
        return (line1, col1, line2, col2);
    }

    public (int L, int C) SanitizePosition(int line, int col)
    {
        var n = Lines.Count;
        if (line > n)
        {
            return (n, LineSize(n));
        }
        if (line < 1)
        {
            return (1, 1);
        }
        // A column in the middle of a character counts as the character's first
        return (line, Str.CharStart(Lines[line - 1], Math.Clamp(col, 1, LineSize(line)) - 1) + 1);
    }

    // The position of the next character (a newline is one character). The end of the text if there is none
    public (int L, int C) NextPosition(int line, int col)
    {
        var (l, c) = SanitizePosition(line, col);
        if (c < LineSize(l))
            return (l, Lines[l - 1].NextAt(c - 1) + 1);
        return l < Lines.Count ? (l + 1, 1) : (l, c);
    }

    // The position of the previous character. The start of the text if there is none
    public (int L, int C) PreviousPosition(int line, int col)
    {
        var (l, c) = SanitizePosition(line, col);
        if (c > 1)
            return (l, Lines[l - 1].PreviousAt(c - 1) + 1);
        return l > 1 ? (l - 1, LineSize(l - 1)) : (l, c);
    }

    // The position offset bytes ahead of (line, col) (crosses lines; a newline is 1 byte)
    public (int L, int C) OffsetBytes(int line, int col, int offset)
    {
        var (sl, sc) = SanitizePosition(line, col);
        line = sl;
        col = sc + offset;
        while (line > 1 && col < 1)
        {
            line--;
            col += LineSize(line);
        }
        while (line < Lines.Count && col > LineSize(line))
        {
            col -= LineSize(line);
            line++;
        }
        var (rl, rc) = SanitizePosition(line, col);
        return (rl, rc);
    }

    // (line, col) moved by move
    public (int L, int C) Moved(Move move, DocView? dv, int line, int col) => Translate.Run(this, move, dv, line, col);

    public (int L, int C) OffsetLineCol(int line, int col, int lineOffset, int colOffset)
    {
        var (rl, rc) = SanitizePosition(line + lineOffset, col + colOffset);
        return (rl, rc);
    }

    // From (line1, col1) up to just before (line2, col2) (includes newlines when crossing lines)
    public string GetText(int line1, int col1, int line2, int col2)
    {
        var (a1, b1) = SanitizePosition(line1, col1);
        var (a2, b2) = SanitizePosition(line2, col2);
        var (l1, c1, l2, c2) = SortPositions(a1, b1, a2, b2);
        if (l1 == l2)
            return Str.Slice(Lines[l1 - 1], c1 - 1, c2 - c1);
        List<string> parts = [Str.From(Lines[l1 - 1], c1 - 1), .. Lines.Skip(l1).Take(l2 - l1 - 1), Str.Slice(Lines[l2 - 1], 0, c2 - 1)];
        return parts.Join("\n");
    }

    public string GetAllText()
    {
        return GetText(1, 1, Lines.Count, Str.Huge);
    }

    // The byte at (line, col) (10 for the newline at the end of a line)
    public int GetChar(int line, int col)
    {
        var (l, c) = SanitizePosition(line, col);
        var s = Lines[l - 1];
        return c > s.ByteCount() ? 10 : Str.Byte(s, c - 1);
    }

    void PushUndo(List<UndoEdit> stack, float time, int kind, int a, int b, int c, int d, string text, List<int>? selection)
    {
        var e = new UndoEdit { Kind = kind, Time = time, Step = step, Back = changeId, A = a, B = b, C = c, D = d, Text = text };
        if (selection is { } sel)
            e.Sel = [.. sel];
        stack.Add(e);
    }

    // Undoes the last edit on the stack, and also undoes the edits that follow and belong to it. Undone edits are pushed onto other
    void PopUndo(List<UndoEdit> stack, List<UndoEdit> other)
    {
        while (stack.Count > 0)
        {
            var cmd = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            step = cmd.Step;
            if (cmd.Kind == UndoInsert)
                RawInsert(cmd.A, cmd.B, cmd.Text, other, cmd.Time);
            else if (cmd.Kind == UndoRemove)
            {
                if (!pulls.Contains(cmd.Step))
                    NoteRemoved(cmd.A, cmd.B, cmd.C, cmd.D);
                RawRemove(cmd.A, cmd.B, cmd.C, cmd.D, other, cmd.Time);
            }
            else
            {
                Selections = [.. cmd.Sel];
                SanitizeSelection();
            }
            step = 0;
            changeId = cmd.Back;
            if (stack.Count == 0 || !Together(cmd, stack[stack.Count - 1]))
                return;
        }
    }

    // Whether undo takes back both of two edits that follow each other
    static bool Together(UndoEdit a, UndoEdit b) => a.Step == b.Step && (a.Step != 0 || Math.Abs(a.Time - b.Time) < UndoMergeSeconds);

    void RawInsert(int line, int col, string text, List<UndoEdit> undo, float time)
    {
        var lines = text.SplitBy("\n");
        var len = lines[lines.Count - 1].ByteCount();
        var cur = Lines[line - 1];
        var before = Str.Slice(cur, 0, col - 1);
        var after = Str.From(cur, col - 1);
        lines[0] = $"{before}{lines[0]}";
        lines[lines.Count - 1] = $"{lines[lines.Count - 1]}{after}";
        // Many lines go in at once: to move all that is behind for each of them would take far longer
        if (lines.Count == 1)
            Lines[line - 1] = lines[0];
        else
            Lines = [.. Lines.Take(line - 1), .. lines, .. Lines.Skip(line)];

        // Moves the cursor past the insertion
        for (var idx = SelectionCount(); idx >= 1; idx--)
        {
            var (cl1, cc1, cl2, cc2, _) = GetSelectionIdx(idx, true);
            if (cl1 < line)
                break;
            var lineAdd = (line < cl1 || col < cc1) ? lines.Count - 1 : 0;
            var colAdd = (line == cl1 && cc1 > col) ? len : 0;
            SetSelections(idx, cl1 + lineAdd, cc1 + colAdd, cl2 + lineAdd, cc2 + colAdd);
        }

        var (line2, col2) = OffsetBytes(line, col, text.ByteCount());
        PushUndo(undo, time, UndoSelection, 0, 0, 0, 0, "", Selections);
        PushUndo(undo, time, UndoRemove, line, col, line2, col2, "", null);
        Highlighter.InsertNotify(line, lines.Count - 1);
        SanitizeSelection();
    }

    void RawRemove(int line1, int col1, int line2, int col2, List<UndoEdit> undo, float time)
    {
        var text = GetText(line1, col1, line2, col2);
        PushUndo(undo, time, UndoSelection, 0, 0, 0, 0, "", Selections);
        PushUndo(undo, time, UndoInsert, line1, col1, 0, 0, text, null);

        var before = Str.Slice(Lines[line1 - 1], 0, col1 - 1);
        var after = Str.From(Lines[line2 - 1], col2 - 1);
        var lineRemoval = line2 - line1;
        var colRemoval = col2 - col1;
        if (lineRemoval > 0)
            Lines = [.. Lines.Take(line1), .. Lines.Skip(line2)];
        Lines[line1 - 1] = $"{before}{after}";

        var merge = false;
        for (var idx = SelectionCount(); idx >= 1; idx--)
        {
            var (cl1, cc1, cl2, cc2, _) = GetSelectionIdx(idx, true);
            if (cl2 < line1)
                break;
            var l1 = cl1;
            var c1 = cc1;
            var l2 = cl2;
            var c2 = cc2;
            if (cl1 > line1 || (cl1 == line1 && cc1 > col1))
            {
                if (cl1 > line2)
                    l1 -= lineRemoval;
                else
                {
                    l1 = line1;
                    c1 = (cl1 == line2 && cc1 > col2) ? c1 - colRemoval : col1;
                }
            }
            if (cl2 > line1 || (cl2 == line1 && cc2 > col1))
            {
                if (cl2 > line2)
                    l2 -= lineRemoval;
                else
                {
                    l2 = line1;
                    c2 = (cl2 == line2 && cc2 > col2) ? c2 - colRemoval : col1;
                }
            }
            if (l1 == line1 && c1 == col1)
                merge = true;
            SetSelections(idx, l1, c1, l2, c2);
        }
        if (merge)
            MergeCursors();
        Highlighter.RemoveNotify(line1, lineRemoval);
        SanitizeSelection();
    }

    void NoteRemoved(int line1, int col1, int line2, int col2)
    {
        if (Quiet || (line1 == line2 && col1 == col2))
            return;
        var (l1, c1, _, _) = SortPositions(line1, col1, line2, col2);
        Removed++;
        RemovedLine = l1;
        RemovedCol = c1;
        var line = Lines[l1 - 1];
        RemovedLetter = c1 <= line.ByteCount() ? line.Slice(c1 - 1, line.NextAt(c1 - 1) - c1 + 1) : "\n";
    }

    public void Insert(int line, int col, string text)
    {
        if (SingleLine)
            text = text.Replace("\n", "");
        var (l, c) = SanitizePosition(line, col);
        RawInsert(l, c, text, UndoStack, Sys.Seconds());
        Edited();
    }

    public void Remove(int line1, int col1, int line2, int col2)
    {
        var (a1, b1) = SanitizePosition(line1, col1);
        var (a2, b2) = SanitizePosition(line2, col2);
        var (l1, c1, l2, c2) = SortPositions(a1, b1, a2, b2);
        NoteRemoved(l1, c1, l2, c2);
        RawRemove(l1, c1, l2, c2, UndoStack, Sys.Seconds());
        Edited();
    }

    public void Undo()
    {
        PopUndo(UndoStack, RedoStack);
    }

    public void Redo()
    {
        PopUndo(RedoStack, UndoStack);
    }

    // Replaces the selection with text (all selections if idx is 0, from the back)
    public void TextInput(string text, int idx = 0)
    {
        var from = idx != 0 ? idx : SelectionCount();
        var to = idx != 0 ? idx : 1;
        for (var sidx = from; sidx >= to; sidx--)
        {
            if (!HasSelectionIdx(sidx))
                continue;
            var (l1, c1, l2, c2, _) = GetSelectionIdx(sidx, true);
            if (l1 != l2 || c1 != c2)
                DeleteToCursor(sidx, Move.None, null);
            Insert(l1, c1, text);
            MoveToCursorBytes(sidx, text.ByteCount());
        }
    }

    // Puts the composing text at the selection and selects it (the cursor at the front end)
    public void ImeTextEditing(string text)
    {
        for (var sidx = SelectionCount(); sidx >= 1; sidx--)
        {
            var (l1, c1, l2, c2, _) = GetSelectionIdx(sidx, true);
            if (l1 != l2 || c1 != c2)
                DeleteToCursor(sidx, Move.None, null);
            Insert(l1, c1, text);
            SetSelections(sidx, l1, c1 + text.ByteCount(), l1, c1);
        }
    }

    // Removes the selection. If nothing is selected, removes up to where move moves (all selections if idx is 0)
    public void DeleteToCursor(int idx, Move move, DocView? dv)
    {
        var from = idx != 0 ? idx : 1;
        var to = idx != 0 ? idx : SelectionCount();
        for (var sidx = from; sidx <= to && sidx <= SelectionCount(); sidx++)
        {
            var (l1, c1, l2, c2, _) = GetSelectionIdx(sidx, true);
            if (l1 != l2 || c1 != c2)
                Remove(l1, c1, l2, c2);
            else
            {
                var (tl, tc) = Moved(move, dv, l1, c1);
                Remove(l1, c1, tl, tc);
                var (sl, sc, _, _) = SortPositions(l1, c1, tl, tc);
                l1 = sl;
                c1 = sc;
            }
            SetCursor(sidx, l1, c1);
        }
        MergeCursors(idx);
    }

    // Removes the selection. If nothing is selected, removes up to the shifted (line, column)
    public void DeleteToCursorLineCol(int idx, int lineOffset, int colOffset)
    {
        var from = idx != 0 ? idx : 1;
        var to = idx != 0 ? idx : SelectionCount();
        for (var sidx = from; sidx <= to && sidx <= SelectionCount(); sidx++)
        {
            var (l1, c1, l2, c2, _) = GetSelectionIdx(sidx, true);
            if (l1 != l2 || c1 != c2)
                Remove(l1, c1, l2, c2);
            else
            {
                var (tl, tc) = OffsetLineCol(l1, c1, lineOffset, colOffset);
                Remove(l1, c1, tl, tc);
                var (sl, sc, _, _) = SortPositions(l1, c1, tl, tc);
                l1 = sl;
                c1 = sc;
            }
            SetCursor(sidx, l1, c1);
        }
        MergeCursors(idx);
    }

    public void MoveToCursor(int idx, Move move, DocView? dv)
    {
        var from = idx != 0 ? idx : 1;
        var to = idx != 0 ? idx : SelectionCount();
        for (var sidx = from; sidx <= to && sidx <= SelectionCount(); sidx++)
        {
            var (l, c, _, _, _) = GetSelectionIdx(sidx, false);
            var (tl, tc) = Moved(move, dv, l, c);
            SetCursor(sidx, tl, tc);
        }
        MergeCursors(idx);
    }

    public void MoveToCursorBytes(int idx, int offset)
    {
        var from = idx != 0 ? idx : 1;
        var to = idx != 0 ? idx : SelectionCount();
        for (var sidx = from; sidx <= to && sidx <= SelectionCount(); sidx++)
        {
            var (l, c, _, _, _) = GetSelectionIdx(sidx, false);
            var (tl, tc) = OffsetBytes(l, c, offset);
            SetCursor(sidx, tl, tc);
        }
        MergeCursors(idx);
    }

    public void SelectToCursor(int idx, Move move, DocView? dv)
    {
        var from = idx != 0 ? idx : 1;
        var to = idx != 0 ? idx : SelectionCount();
        for (var sidx = from; sidx <= to && sidx <= SelectionCount(); sidx++)
        {
            var (l, c, l2, c2, _) = GetSelectionIdx(sidx, false);
            var (tl, tc) = Moved(move, dv, l, c);
            SetSelections(sidx, tl, tc, l2, c2);
        }
        MergeCursors(idx);
    }

    // Indent (Lite XL's soft, 4 columns)
    public const string IndentText = Style.TabText;
    public const int IndentSize = Style.TabSize;

    // Byte count of the leading whitespace of a line (0 if none), and the indent rounded to the configured width
    public static (int LineIndent, string Indent) LineIndent(string line, bool roundUp)
    {
        var e = Str.IndentLength(line);
        var raw = line.Slice(0, e).Replace("\t", IndentText);
        var n = (raw.ByteCount() + (roundUp ? IndentSize - 1 : 0)) / IndentSize;
        return (e, Str.Slice(raw, 0, n * IndentSize));
    }

    // Adds indent (or removes it if unindent) and returns the new selection
    public (int R1, int Rc1, int R2, int Rc2) Indent(bool unindent, int line1, int col1, int line2, int col2)
    {
        var se = Str.IndentLength(Lines[line1 - 1]);
        var inBeginning = col1 == 1 || (se > 0 && col1 <= se + 1);
        var hasSelection = line1 != line2 || col1 != col2;
        if (unindent || hasSelection || inBeginning)
        {
            var l1d = LineSize(line1);
            var l2d = LineSize(line2);
            for (var line = line1; line <= line2; line++)
            {
                if (!hasSelection || LineSize(line) > 1)
                {
                    var (e, rnded) = LineIndent(Lines[line - 1], unindent);
                    Remove(line, 1, line, e + 1);
                    Insert(line, 1, unindent ? Str.Slice(rnded, 0, rnded.ByteCount() - IndentSize) : $"{rnded}{IndentText}");
                }
            }
            l1d = LineSize(line1) - l1d;
            l2d = LineSize(line2) - l2d;
            if ((unindent || inBeginning) && !hasSelection)
            {
                var start = (se > 0 ? se + 1 : 1) + l1d;
                return (line1, start, line2, start);
            }
            return (line1, col1 + l1d, line2, col2 + l2d);
        }
        Insert(line1, col1, IndentText);
        return (line1, col1 + IndentSize, line1, col1 + IndentSize);
    }

    // Searches within the text (the non-regex parts of Lite XL's core/doc/search.lua).
    // Searches for text from (line, col) and returns the found range. With wrap, wraps around from the end; with reverse, searches backward
    public (int L1, int C1, int L2, int C2)? Find(int line, int col, string text, bool noCase, bool wrap, bool reverse)
    {
        if (text == "")
            return null;
        var (from, at) = SanitizePosition(line, col);
        var sought = noCase ? text.ToLowerAscii() : text;
        var len = text.ByteCount();
        for (var l = from; l >= 1 && l <= Lines.Count; l += reverse ? -1 : 1)
        {
            var lineText = noCase ? Lines[l - 1].ToLowerAscii() : Lines[l - 1];
            // The first line is searched from (or up to) the position, the others whole
            var found = reverse ? LastBefore(lineText, sought, l == from ? at - 1 : lineText.ByteCount())
                : lineText.IndexOrNull(sought, l == from ? at - 1 : 0);
            if (found is { } s)
                return (l, s + 1, l, s + len + 1);
        }
        if (!wrap)
            return null;
        return reverse ? Find(Lines.Count, LineSize(Lines.Count), text, noCase, false, true) : Find(1, 1, text, noCase, false, false);
    }

    // The last place of part in text that ends at byte end or before
    static int? LastBefore(string text, string part, int end)
    {
        int? last = null;
        for (var at = text.IndexOrNull(part); at is { } s && s + part.ByteCount() <= end; at = text.IndexOrNull(part, text.NextAt(s)))
            last = s;
        return last;
    }
}
