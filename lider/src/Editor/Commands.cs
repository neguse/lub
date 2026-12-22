// Editing commands (the parts lider uses of Lite XL's core/commands/doc.lua, findreplace.lua, command.lua, dialog.lua, and core.lua).
// Each checks whether it applies to what receives input at that time, and tells whether it did.

namespace LiderEditor;

static class Commands
{
    // Search state (last_view, last_sel, last_text in findreplace.lua)
    static int lastFindView = 0;
    static List<int> lastSel = [];
    static string lastText = "";
    static bool hasLastFind = false;
    static bool foundExpression = false;
    static bool caseSensitive = false;

    // Runs the command. false if it does not apply to what receives input now (the key table then tries the next command of the key)
    public static bool Run(EditCommand command) => command switch
    {
        EditorCommand c => RunEditor(c),
        MoveCommand m => RunMove(m),
    };

    static bool RunMove(MoveCommand command)
    {
        if (EditorCore.ActiveDocView() is not { } view)
            return false;
        switch (command.Action)
        {
            case MoveAction.MoveCursor:
                if (command.Move == Move.PreviousChar)
                    MoveToPreviousChar(view);
                else if (command.Move == Move.NextChar)
                    MoveToNextChar(view);
                else
                    view.Doc.MoveToCursor(0, command.Move, view);
                break;
            case MoveAction.Select:
                view.Doc.SelectToCursor(0, command.Move, view);
                break;
            case MoveAction.Delete:
                view.Doc.DeleteToCursor(0, command.Move, view);
                break;
        }
        return true;
    }

    static bool RunEditor(EditorCommand command)
    {
        switch (command)
        {
            case EditorCommand.FindFile:
                FindFile();
                return true;
            case EditorCommand.OpenFile:
                OpenFile();
                return true;
            case EditorCommand.NewDoc:
                EditorCore.OpenDocView(EditorCore.OpenDoc(null));
                return true;
            case EditorCommand.SubmitField or EditorCommand.CompleteField or EditorCommand.CloseField or EditorCommand.PreviousSuggestion or EditorCommand.NextSuggestion:
                return RunInField(command);
            case EditorCommand.PreviousAnswer or EditorCommand.NextAnswer or EditorCommand.AnswerYes or EditorCommand.AnswerNo or EditorCommand.Answer:
                return RunInStrip(command);
            case EditorCommand.Find or EditorCommand.Replace or EditorCommand.GoToLine or EditorCommand.Save or EditorCommand.SaveAs:
                return RunInWindow(command);
            case EditorCommand.RepeatFind or EditorCommand.PreviousFind:
            {
                if (((InField() ? EditorCore.ViewOf(lastFindView) : null) ?? EditorCore.ActiveDocView()) is not { } target)
                    return false;
                RepeatFind(target, command == EditorCommand.PreviousFind);
                return true;
            }
            case EditorCommand.ToggleCase:
                if (!InField())
                    return false;
                caseSensitive = !caseSensitive;
                if (lastSel.Count == 4 && hasLastFind)
                    UpdatePreview(lastText);
                return true;
            case EditorCommand.SelectNextMatch or EditorCommand.SelectPreviousMatch or EditorCommand.AddNextMatch or EditorCommand.AddAllMatches:
            {
                if (FindTarget() is not { } target || !HasUniqueSelection(target.Doc))
                    return false;
                if (command == EditorCommand.SelectNextMatch || command == EditorCommand.SelectPreviousMatch)
                    SelectNext(target.Doc, command == EditorCommand.SelectPreviousMatch);
                else
                    SelectAddNext(target, command == EditorCommand.AddAllMatches);
                return true;
            }
            default:
                return EditorCore.ActiveDocView() is { } view && RunInDoc(command, view);
        }
    }

    static bool InField() => EditorCore.Active == EditorCore.CommandId;

    // Commands of the input field of CommandView
    static bool RunInField(EditorCommand command)
    {
        if (!InField())
            return false;
        switch (command)
        {
            case EditorCommand.SubmitField:
                EditorCore.Command.Submit();
                break;
            case EditorCommand.CompleteField:
                EditorCore.Command.Complete();
                break;
            case EditorCommand.CloseField:
                EditorCore.Command.Exit(false, false);
                break;
            case EditorCommand.PreviousSuggestion:
                EditorCore.Command.MoveSuggestionIdx(1);
                break;
            default:
                EditorCore.Command.MoveSuggestionIdx(-1);
                break;
        }
        return true;
    }

    // Commands of the confirmation strip
    static bool RunInStrip(EditorCommand command)
    {
        if (EditorCore.Active != EditorCore.NagId)
            return false;
        switch (command)
        {
            case EditorCommand.PreviousAnswer:
                EditorCore.Nag.PreviousEntry();
                break;
            case EditorCommand.NextAnswer:
                EditorCore.Nag.NextEntry();
                break;
            case EditorCommand.AnswerYes:
                EditorCore.Nag.SelectYes();
                break;
            case EditorCommand.AnswerNo:
                EditorCore.Nag.SelectNo();
                break;
            default:
                EditorCore.Nag.Select();
                break;
        }
        return true;
    }

    // Commands that ask for something about the doc of a window
    static bool RunInWindow(EditorCommand command)
    {
        if (EditorCore.ActiveWindowView() is not { } window)
            return false;
        switch (command)
        {
            case EditorCommand.Find:
                StartFind(window);
                break;
            case EditorCommand.Replace:
                StartReplace(window);
                break;
            case EditorCommand.GoToLine:
                EditorCore.Command.GoToView = window.Id;
                EditorCore.Command.Enter("Go To Line", FieldKind.GoToLine, null, false, true);
                break;
            case EditorCommand.Save:
                if (window.Doc.Filename != null)
                    SaveDoc(window.Doc, null);
                else
                    SaveAs(window);
                break;
            default:
                SaveAs(window);
                break;
        }
        return true;
    }

    // Commands on the text (also that of the input field of CommandView)
    static bool RunInDoc(EditorCommand command, DocView dv)
    {
        var doc = dv.Doc;
        switch (command)
        {
            case EditorCommand.SelectNone:
            {
                var idx = doc.HasSelectionIdx(doc.LastSelection) ? doc.LastSelection : 1;
                var (l1, c1, _, _, _) = doc.GetSelectionIdx(idx, false);
                doc.SetCaret(l1, c1);
                return true;
            }
            case EditorCommand.Cut:
                CutOrCopy(doc, true);
                return true;
            case EditorCommand.Copy:
                CutOrCopy(doc, false);
                return true;
            case EditorCommand.Paste:
                Paste(doc);
                return true;
            case EditorCommand.Undo:
                doc.Undo();
                return true;
            case EditorCommand.Redo:
                doc.Redo();
                return true;
            case EditorCommand.Newline:
                Newline(doc);
                return true;
            case EditorCommand.NewlineBelow:
                NewlineBelow(doc);
                return true;
            case EditorCommand.NewlineAbove:
                NewlineAbove(doc);
                return true;
            case EditorCommand.Delete:
                Delete(dv);
                return true;
            case EditorCommand.Backspace:
                Backspace(dv);
                return true;
            case EditorCommand.SelectAll:
                doc.SetSelection(1, 1, Str.Huge, Str.Huge);
                dv.ForgetSelection();
                return true;
            case EditorCommand.SelectLines:
                SelectLines(doc);
                return true;
            case EditorCommand.SelectWord:
                SelectWord(dv);
                return true;
            case EditorCommand.JoinLines:
                JoinLines(doc);
                return true;
            case EditorCommand.Indent:
                Indent(doc, false);
                return true;
            case EditorCommand.Unindent:
                Indent(doc, true);
                return true;
            case EditorCommand.DuplicateLines:
                DuplicateLines(doc);
                return true;
            case EditorCommand.DeleteLines:
                DeleteLines(doc);
                return true;
            case EditorCommand.MoveLinesUp:
                MoveLinesUp(doc);
                return true;
            case EditorCommand.MoveLinesDown:
                MoveLinesDown(doc);
                return true;
            case EditorCommand.ToggleLineComments:
                ToggleLineComments(doc);
                return true;
            case EditorCommand.ToggleBlockComments:
                ToggleBlockComments(doc);
                return true;
            case EditorCommand.SetCursor or EditorCommand.SetCursorWord or EditorCommand.SetCursorLine or EditorCommand.SplitCursor:
                return SetCursorAtPress(command, dv);
            case EditorCommand.SelectToCursor:
                SelectToPress(dv);
                return true;
            case EditorCommand.AddCursorAbove:
                AddCursors(dv, -1);
                return true;
            case EditorCommand.AddCursorBelow:
                AddCursors(dv, 1);
                return true;
            default:
                throw new Exception("this command does not work on a doc");
        }
    }

    static void NewlineBelow(Doc doc)
    {
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var line = doc.GetSelectionIdx(idx, false).Line1;
            var text = doc.Lines[line - 1];
            doc.Insert(line, Str.Huge, $"\n{text.Slice(0, Str.IndentLength(text))}");
            doc.SetCursor(idx, line + 1, Str.Huge);
        }
    }

    static void NewlineAbove(Doc doc)
    {
        for (var idx = doc.SelectionCount(); idx >= 1; idx--)
        {
            var line = doc.GetSelectionIdx(idx, false).Line1;
            var text = doc.Lines[line - 1];
            doc.Insert(line, 1, $"{text.Slice(0, Str.IndentLength(text))}\n");
            doc.SetCursor(idx, line, Str.Huge);
        }
    }

    static void Delete(DocView dv)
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

    static void Backspace(DocView dv)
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

    static void SelectLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, _, l2, _, _) = doc.GetSelectionIdx(idx, true);
            AppendLineIfLastLine(doc, l2);
            doc.SetSelections(idx, l1, 1, l2 + 1, 1);
        }
    }

    static void SelectWord(DocView dv)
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

    static void Indent(Doc doc, bool unindent)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, c2) = MultilineSelection(doc, idx);
            var (r1, rc1, r2, rc2) = doc.Indent(unindent, l1, c1, l2, c2);
            doc.SetSelections(idx, r1, rc1, r2, rc2);
        }
    }

    static void DuplicateLines(Doc doc)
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

    static void DeleteLines(Doc doc)
    {
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            var (l1, c1, l2, _) = MultilineSelection(doc, idx);
            AppendLineIfLastLine(doc, l2);
            doc.Remove(l1, 1, l2 + 1, 1);
            doc.SetCursor(idx, l1, c1);
        }
    }

    static void MoveLinesUp(Doc doc)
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

    static void MoveLinesDown(Doc doc)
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

    static void ToggleLineComments(Doc doc)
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

    static void ToggleBlockComments(Doc doc)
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

    // Puts the cursor where the button was pressed, and starts selecting from there. false if it was pressed outside the text
    static bool SetCursorAtPress(EditorCommand command, DocView dv)
    {
        if (!InView(dv, EditorCore.PressX, EditorCore.PressY))
            return false;
        var doc = dv.Doc;
        var (line, col) = dv.ResolvePixelPosition(EditorCore.PressX, EditorCore.PressY);
        var snap = command == EditorCommand.SetCursorWord ? 2 : command == EditorCommand.SetCursorLine ? 3 : 1;
        if (command == EditorCommand.SplitCursor)
            SplitCursor(doc, line, col);
        else
            doc.SetSelection(line, col, line, col);
        if (snap == 2)
            SelectWord(dv);
        else if (snap == 3)
            SelectLines(doc);
        dv.StartMouseSelection(line, col, snap);
        return true;
    }

    // Adds a cursor at the place, or takes it away if there is one
    static void SplitCursor(Doc doc, int line, int col)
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

    // Selects from the other end of the selection to where the button was pressed
    static void SelectToPress(DocView dv)
    {
        var (_, _, line1, col1) = dv.Doc.GetSelection(false);
        var (line2, col2) = dv.ResolvePixelPosition(EditorCore.PressX, EditorCore.PressY);
        dv.StartMouseSelection(line1, col1, 0);
        dv.Doc.SetSelection(line2, col2, line1, col1);
    }

    static bool InView(DocView dv, float x, float y)
    {
        return x >= dv.PosX + dv.GutterWidth() && x < dv.PosX + dv.SizeX && y >= dv.PosY && y < dv.PosY + dv.SizeY;
    }

    static void MoveToPreviousChar(DocView dv)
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

    static void MoveToNextChar(DocView dv)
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

    static void Newline(Doc doc)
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

    static void JoinLines(Doc doc)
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

    static void CutOrCopy(Doc doc, bool delete)
    {
        var full = "";
        var n = doc.SelectionCount();
        List<string> clips = [];
        List<bool> whole = [];
        for (var i = 0; i < n; i++)
        {
            clips.Add("");
            whole.Add(false);
        }
        for (var idx = n; idx >= 1; idx--)
        {
            if (!doc.HasSelectionIdx(idx))
                continue;
            var (l1, c1, l2, c2, _) = doc.GetSelectionIdx(idx, true);
            var text = "";
            if (l1 != l2 || c1 != c2)
            {
                text = doc.GetText(l1, c1, l2, c2);
                full = full == "" ? text : $"{text} {full}";
                whole[idx - 1] = false;
                if (delete)
                    doc.DeleteToCursorLineCol(idx, 0, 0);
            }
            else
            {
                // The whole line if nothing is selected
                text = doc.Lines[l1 - 1];
                full = full == "" ? $"{text}\n" : $"{text}\n{full}";
                whole[idx - 1] = true;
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
            clips[idx - 1] = text;
        }
        if (delete)
            doc.MergeCursors();
        EditorCore.CursorClipboard = clips;
        EditorCore.CursorClipboardWholeLine = whole;
        EditorCore.CursorClipboardFull = full;
        EditorCore.Clipboard = full;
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

    static void Paste(Doc doc)
    {
        var clipboard = EditorCore.Clipboard;
        if (EditorCore.CursorClipboardFull != clipboard || EditorCore.CursorClipboard.Count == 0)
        {
            EditorCore.CursorClipboard = [];
            EditorCore.CursorClipboardWholeLine = [];
            for (var idx = 1; idx <= doc.SelectionCount(); idx++)
                InsertPaste(doc, clipboard, false, idx);
            return;
        }
        var onlyWhole = true;
        foreach (var w in EditorCore.CursorClipboardWholeLine)
            if (!w)
                onlyWhole = false;
        if (EditorCore.CursorClipboardWholeLine.Count == doc.SelectionCount())
        {
            for (var idx = 1; idx <= doc.SelectionCount(); idx++)
                InsertPaste(doc, EditorCore.CursorClipboard[idx - 1], onlyWhole, idx);
            return;
        }
        List<int> selections = [];
        for (var idx = 1; idx <= doc.SelectionCount(); idx++)
        {
            for (var cb = 0; cb < EditorCore.CursorClipboard.Count; cb++)
            {
                InsertPaste(doc, EditorCore.CursorClipboard[cb], onlyWhole, idx);
                if (!onlyWhole)
                    AddSel(doc, idx, selections);
            }
            if (onlyWhole)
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
    static void AddCursors(DocView dv, int direction)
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

    // Save ------------------------------------------------------------------

    static void SaveDoc(Doc doc, string? typed)
    {
        string? filename = typed is { } t ? Paths.ToProject(t) : null;
        if (!doc.Save(filename, filename is { } name ? Paths.Absolute(name) : null))
            EditorCore.Error("no filename set to default to");
    }

    static void SaveAs(DocView dv)
    {
        string? text = null;
        var lastOrNull = EditorCore.ViewOf(EditorCore.LastActive);
        if (dv.Doc.Filename != null)
            text = dv.Doc.Filename;
        else if (lastOrNull is { } last && last.Doc.AbsFilename is { } absFilename)
        {
            if (Paths.Dirname(absFilename) is { } dir)
                text = $"{Paths.ToProject(dir)}/";
        }
        EditorCore.Command.Enter("Save As", FieldKind.SaveAs, text, false, true);
    }

    static void OpenFile()
    {
        string? text = null;
        if (EditorCore.ActiveWindowView() is { } dv && dv.Doc.AbsFilename is { } absFilename && Paths.Dirname(absFilename) is { } dir)
        {
            var place = Paths.ToProject(dir);
            text = place == Paths.ProjectDir ? "" : $"{place}/";
        }
        EditorCore.Command.Enter("Open File", FieldKind.OpenFile, text, false, true);
    }

    static void FindFile()
    {
        if (Paths.ProjectFiles() == null)
        {
            OpenFile();
            return;
        }
        EditorCore.Command.Enter("Open File From Project", FieldKind.FindFile, null, false, true);
    }

    // Return was pressed in CommandView
    public static void SubmitCommand(FieldKind kind, string text, Suggestion? item, string replaceOld, int goToView)
    {
        switch (kind)
        {
            case FieldKind.None:
                break;
            case FieldKind.Find:
                EditorCore.AddPreviousFind(EditorCore.PreviousFind, text);
                if (foundExpression)
                {
                    hasLastFind = true;
                    lastText = text;
                    break;
                }
                EditorCore.Error($"Couldn't find \"{text}\"");
                BackToFindStart();
                break;
            case FieldKind.ReplaceFind:
                EditorCore.AddPreviousFind(EditorCore.PreviousFind, text);
                EditorCore.Command.ReplaceOld = text;
                EditorCore.Command.Enter($"Replace Text \"{text}\" With", FieldKind.ReplaceWith, text, true, false);
                break;
            case FieldKind.ReplaceWith:
                EditorCore.AddPreviousFind(EditorCore.PreviousReplace, text);
                if (FindTarget() is { } target && replaceOld != "")
                    Replace(target.Doc, replaceOld, text);
                break;
            case FieldKind.GoToLine:
                GoToLine(goToView, item is { } i && i.Line > 0 ? i.Line : text.ToIntOrNull() ?? 0, item != null);
                break;
            case FieldKind.OpenFile:
                var full = Paths.Absolute(text);
                EditorCore.OpenDocView(EditorCore.OpenDoc(Paths.Exists(full) ? full : null));
                break;
            case FieldKind.FindFile:
                EditorCore.OpenDocView(EditorCore.OpenDoc(Paths.Absolute(item is { } chosen ? chosen.Text : text)));
                break;
            case FieldKind.SaveAs:
                if (EditorCore.ActiveWindowView() is { } window)
                    SaveDoc(window.Doc, text);
                break;
        }
    }

    // CommandView was closed (explicitly tells whether it was closed with Escape)
    public static void CancelCommand(FieldKind kind, bool explicitly)
    {
        if (kind == FieldKind.Find && explicitly)
            BackToFindStart();
    }

    static void GoToLine(int view, int line, bool suggested)
    {
        if (line <= 0 && !suggested)
        {
            EditorCore.Error("Invalid line number or unmatched string");
            return;
        }
        if (EditorCore.ViewOf(view) is not { } target)
            return;
        target.Doc.SetCaret(line, 1);
        target.ScrollToLine(line, true, false);
    }

    // Puts the selection back to where the search started
    static void BackToFindStart()
    {
        if (EditorCore.ViewOf(lastFindView) is not { } view || lastSel.Count != 4)
            return;
        view.Doc.SetSelection(lastSel[0], lastSel[1], lastSel[2], lastSel[3]);
        view.ScrollToMakeVisible(lastSel[0], lastSel[1]);
    }

    // Search ------------------------------------------------------------------

    // Search target (if called from CommandView, the view where the search started)
    static DocView? FindTarget()
    {
        var w = EditorCore.ActiveWindowView();
        if (w != null)
            return w;
        return EditorCore.ViewOf(lastFindView);
    }

    static void StartFind(DocView dv)
    {
        lastFindView = dv.Id;
        var (l1, c1, l2, c2) = dv.Doc.GetSelection(false);
        lastSel = [l1, c1, l2, c2];
        var text = dv.Doc.GetText(l1, c1, l2, c2);
        foundExpression = false;
        EditorCore.Command.Enter("Find Text", FieldKind.Find, text, true, false);
    }

    static void StartReplace(DocView dv)
    {
        lastFindView = dv.Id;
        var (l1, c1, l2, c2) = dv.Doc.GetSelection(false);
        var selected = dv.Doc.GetText(l1, c1, l2, c2);
        EditorCore.Command.Enter("Find To Replace Text", FieldKind.ReplaceFind, l1 == l2 ? selected : "", true, false);
    }

    // Searches for the typed text from where the search started and selects it
    public static void UpdatePreview(string text)
    {
        if (EditorCore.ViewOf(lastFindView) is not { } view || lastSel.Count != 4)
            return;
        if (text != "" && view.Doc.Find(lastSel[0], lastSel[1], text, !caseSensitive, true, false) is { } found)
        {
            view.Doc.SetSelection(found.L2, found.C2, found.L1, found.C1);
            view.ScrollToLine(found.L2, true, false);
            foundExpression = true;
        }
        else
        {
            view.Doc.SetSelection(lastSel[0], lastSel[1], lastSel[2], lastSel[3]);
            foundExpression = false;
        }
        hasLastFind = true;
        lastText = text;
    }

    static void RepeatFind(DocView dv, bool reverse)
    {
        if (!hasLastFind)
        {
            EditorCore.Error("No find to continue from");
            return;
        }
        var (sl1, sc1, sl2, sc2) = dv.Doc.GetSelection(true);
        var line = reverse ? sl1 : sl2;
        var col = reverse ? sc1 : sc2;
        if (dv.Doc.Find(line, col, lastText, !caseSensitive, true, reverse) is { } found)
        {
            dv.Doc.SetSelection(found.L2, found.C2, found.L1, found.C1);
            dv.ScrollToLine(found.L2, true, false);
        }
        else
            EditorCore.Error($"Couldn't find \"{lastText}\"");
    }

    static bool HasUniqueSelection(Doc doc)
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

    static void SelectNext(Doc doc, bool reverse)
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

    static void SelectAddNext(DocView dv, bool all)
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
    static void Replace(Doc doc, string old, string other)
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
