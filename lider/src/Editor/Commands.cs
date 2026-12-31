// The commands of the editor that work on what has the keys now (the parts lider uses of Lite XL's core/commands). What they do to a text is in Edits.
// Each checks whether it applies, and tells whether it did.
namespace LiderEditor;

static class Commands
{
    // Runs the command. false if it does not apply to what has the keys now (the key table then tries the next command of the key)
    public static bool Run(Editor editor, EditCommand command) => command switch
    {
        EditorCommand c => RunEditor(editor, c),
        MoveCommand m => RunMove(editor, m),
    };

    static bool RunMove(Editor editor, MoveCommand command)
    {
        if (editor.Typed() is not { } view)
            return false;
        switch (command.Action)
        {
            case MoveAction.MoveCursor:
                if (command.Move == Move.PreviousChar)
                    Edits.MoveToPreviousChar(view);
                else if (command.Move == Move.NextChar)
                    Edits.MoveToNextChar(view);
                else
                    view.Doc.MoveToCursor(0, command.Move, view);
                break;
            case MoveAction.Select:
                view.Doc.SelectToCursor(0, command.Move, view);
                break;
            case MoveAction.Delete:
                view.Doc.DeleteToCursor(0, command.Move, view);
                editor.Erased(view);
                break;
        }
        return true;
    }

    static bool RunEditor(Editor editor, EditorCommand command)
    {
        switch (command)
        {
            case EditorCommand.NewDoc:
                editor.Opened.Add("");
                return true;
            case EditorCommand.ListNames:
                return editor.ListNames();
            case EditorCommand.CompleteName or EditorCommand.CompleteRest:
                return editor.CompleteName(command == EditorCommand.CompleteRest);
            case EditorCommand.CloseNames:
                return editor.CloseNames();
            case EditorCommand.PreviousName or EditorCommand.NextName:
                return editor.Names() is { } choosing && choosing.Choose(command == EditorCommand.NextName ? 1 : -1);
            case EditorCommand.SubmitPrompt or EditorCommand.CompletePrompt or EditorCommand.ClosePrompt or EditorCommand.PreviousSuggestion or EditorCommand.NextSuggestion:
                return editor.Prompt is { } prompt && RunInPrompt(prompt, command);
            case EditorCommand.PreviousAnswer or EditorCommand.NextAnswer or EditorCommand.AnswerYes or EditorCommand.AnswerNo or EditorCommand.Answer:
                return editor.Confirmation is { } question && RunInConfirmation(question, command);
            case EditorCommand.FindFile or EditorCommand.OpenFile or EditorCommand.Find or EditorCommand.Replace or EditorCommand.GoToLine or EditorCommand.Save or EditorCommand.SaveAs:
                return !editor.Asks() && editor.Window is { } window && RunInWindow(editor, window, command);
            case EditorCommand.RepeatFind or EditorCommand.PreviousFind:
                {
                    if (Target(editor) is not { } target)
                        return false;
                    editor.Finding.Repeat(target, command == EditorCommand.PreviousFind);
                    return true;
                }
            case EditorCommand.ToggleCase:
                {
                    if (editor.Prompt is not { } asking)
                        return false;
                    editor.Finding.ToggleCase();
                    asking.Preview();
                    return true;
                }
            case EditorCommand.SelectNextMatch or EditorCommand.SelectPreviousMatch or EditorCommand.AddNextMatch or EditorCommand.AddAllMatches:
                {
                    if (Target(editor) is not { } target || !Edits.HasUniqueSelection(target.Doc))
                        return false;
                    if (command == EditorCommand.SelectNextMatch || command == EditorCommand.SelectPreviousMatch)
                        Edits.SelectNext(target.Doc, command == EditorCommand.SelectPreviousMatch);
                    else
                        Edits.SelectAddNext(target, command == EditorCommand.AddAllMatches);
                    return true;
                }
            default:
                return editor.Typed() is { } view && RunInText(editor, view, command);
        }
    }

    // The view whose text is searched: also while a prompt is open, that of the window
    static DocView? Target(Editor editor) => editor.Confirmation != null ? null : editor.Prompt is { } prompt ? prompt.From : editor.Window;

    static bool RunInPrompt(Prompt prompt, EditorCommand command)
    {
        switch (command)
        {
            case EditorCommand.SubmitPrompt:
                prompt.Submit();
                break;
            case EditorCommand.CompletePrompt:
                prompt.Complete();
                break;
            case EditorCommand.ClosePrompt:
                prompt.Cancel();
                break;
            case EditorCommand.PreviousSuggestion:
                prompt.Choose(1);
                break;
            default:
                prompt.Choose(-1);
                break;
        }
        return true;
    }

    static bool RunInConfirmation(Confirmation question, EditorCommand command)
    {
        switch (command)
        {
            case EditorCommand.AnswerYes:
                question.Answer(true);
                break;
            case EditorCommand.AnswerNo:
                question.Answer(false);
                break;
            case EditorCommand.Answer:
                question.Confirm();
                break;
            default:
                question.Turn();
                break;
        }
        return true;
    }

    // Commands about the file of a window
    static bool RunInWindow(Editor editor, DocView window, EditorCommand command)
    {
        var path = window.Doc.Path;
        switch (command)
        {
            case EditorCommand.FindFile:
                if (Paths.ProjectFiles(editor.ProjectDir) == null)
                    AskFile(editor, window);
                else
                    editor.Ask(Prompt.Make(editor, window, PromptKind.FindFile, "Open File From Project"));
                break;
            case EditorCommand.OpenFile:
                AskFile(editor, window);
                break;
            case EditorCommand.Find:
                editor.Ask(Prompt.Make(editor, window, PromptKind.Find, "Find Text", window.Doc.SelectedText(), true));
                break;
            case EditorCommand.Replace:
                {
                    var selected = window.Doc.SelectedText();
                    editor.Ask(Prompt.Make(editor, window, PromptKind.ReplaceFind, "Find To Replace Text", selected.Contains("\n") ? "" : selected, true));
                    break;
                }
            case EditorCommand.GoToLine:
                editor.Ask(Prompt.Make(editor, window, PromptKind.GoToLine, "Go To Line"));
                break;
            default:
                if (command == EditorCommand.Save && path != "")
                    editor.Save(window);
                else
                    editor.Ask(Prompt.Make(editor, window, PromptKind.SaveAs, "Save As", path != "" ? Paths.ToProject(editor.ProjectDir, path) : LastDir(editor)));
                break;
        }
        return true;
    }

    static void AskFile(Editor editor, DocView window)
    {
        editor.Ask(Prompt.Make(editor, window, PromptKind.OpenFile, "Open File", DirOf(editor, window.Doc.Path)));
    }

    // The dir of a file, as it begins a path in the project dir ("" for the project dir itself)
    static string DirOf(Editor editor, string path) =>
        Paths.Dirname(path) is { } dir && dir != editor.ProjectDir ? $"{Paths.ToProject(editor.ProjectDir, dir)}/" : "";

    // The dir of the file that had the focus last. The project dir itself is its full path
    static string LastDir(Editor editor) =>
        editor.Recent.FirstOrNull(view => view.Doc.Path != "") is { } last && Paths.Dirname(last.Doc.Path) is { } dir ? $"{Paths.ToProject(editor.ProjectDir, dir)}/" : "";

    // Commands on a text (also that of a prompt)
    static bool RunInText(Editor editor, DocView dv, EditorCommand command)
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
                editor.Clips = Edits.CutOrCopy(doc, true);
                return true;
            case EditorCommand.Copy:
                editor.Clips = Edits.CutOrCopy(doc, false);
                return true;
            case EditorCommand.Paste:
                Edits.Paste(doc, editor.Clips);
                return true;
            case EditorCommand.Undo:
                doc.Undo();
                return true;
            case EditorCommand.Redo:
                doc.Redo();
                return true;
            case EditorCommand.Newline:
                Edits.Newline(doc);
                editor.BrokeLine(dv);
                return true;
            case EditorCommand.NewlineBelow:
                Edits.NewlineBelow(doc);
                return true;
            case EditorCommand.NewlineAbove:
                Edits.NewlineAbove(doc);
                return true;
            case EditorCommand.Delete:
                Edits.Delete(dv);
                editor.Erased(dv);
                return true;
            case EditorCommand.Backspace:
                Edits.Backspace(dv);
                editor.Erased(dv);
                return true;
            case EditorCommand.SelectAll:
                dv.SelectAll();
                return true;
            case EditorCommand.SelectLines:
                Edits.SelectLines(doc);
                return true;
            case EditorCommand.SelectWord:
                Edits.SelectWord(dv);
                return true;
            case EditorCommand.JoinLines:
                Edits.JoinLines(doc);
                return true;
            case EditorCommand.Indent:
                Edits.Indent(doc, false);
                return true;
            case EditorCommand.Unindent:
                Edits.Indent(doc, true);
                return true;
            case EditorCommand.DuplicateLines:
                Edits.DuplicateLines(doc);
                return true;
            case EditorCommand.DeleteLines:
                Edits.DeleteLines(doc);
                return true;
            case EditorCommand.MoveLinesUp:
                Edits.MoveLinesUp(doc);
                return true;
            case EditorCommand.MoveLinesDown:
                Edits.MoveLinesDown(doc);
                return true;
            case EditorCommand.ToggleLineComments:
                Edits.ToggleLineComments(doc);
                return true;
            case EditorCommand.ToggleBlockComments:
                Edits.ToggleBlockComments(doc);
                return true;
            case EditorCommand.SetCursor or EditorCommand.SetCursorWord or EditorCommand.SetCursorLine or EditorCommand.SplitCursor:
                return editor.Pressed is { } at && SetCursorAt(at, dv, command);
            case EditorCommand.SelectToCursor:
                return editor.Pressed is { } to && SelectTo(to, dv);
            case EditorCommand.AddCursorAbove:
                Edits.AddCursors(dv, -1);
                return true;
            case EditorCommand.AddCursorBelow:
                Edits.AddCursors(dv, 1);
                return true;
            default:
                throw new Exception("this command does not work on a doc");
        }
    }

    // Puts the cursor where the button was pressed, and starts selecting from there. false if it was pressed outside the text
    static bool SetCursorAt(Press at, DocView dv, EditorCommand command)
    {
        if (at.X < dv.GutterWidth() || at.X >= dv.SizeX || at.Y < dv.PosY || at.Y >= dv.PosY + dv.SizeY)
            return false;
        var doc = dv.Doc;
        var (line, col) = dv.ResolvePixelPosition(at.X, at.Y);
        if (command == EditorCommand.SplitCursor)
            Edits.SplitCursor(doc, line, col);
        else
            doc.SetSelection(line, col, line, col);
        if (command == EditorCommand.SetCursorWord)
            Edits.SelectWord(dv);
        else if (command == EditorCommand.SetCursorLine)
            Edits.SelectLines(doc);
        dv.StartSelecting(line, col, command == EditorCommand.SetCursorWord ? SelectBy.Word : command == EditorCommand.SetCursorLine ? SelectBy.Line : SelectBy.Character);
        return true;
    }

    // Selects from the other end of the selection to where the button was pressed
    static bool SelectTo(Press at, DocView dv)
    {
        var from = dv.Doc.Selected();
        var (line, col) = dv.ResolvePixelPosition(at.X, at.Y);
        dv.StartSelecting(from.Line2, from.Col2, SelectBy.Character);
        dv.Doc.SetSelection(line, col, from.Line2, from.Col2);
        return true;
    }
}
