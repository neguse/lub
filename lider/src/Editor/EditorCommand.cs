// The commands of the editor, as data, and their names (those of Lite XL). Commands runs them.
using LiderCore;

namespace LiderEditor;

enum EditorCommand
{
    FindFile, OpenFile, NewDoc,
    // In the list of names
    ListNames, CompleteName, CompleteRest, CloseNames, PreviousName, NextName,
    // In a prompt
    SubmitPrompt, CompletePrompt, ClosePrompt, PreviousSuggestion, NextSuggestion,
    // In a question
    PreviousAnswer, NextAnswer, AnswerYes, AnswerNo, Answer,
    Find, Replace, RepeatFind, PreviousFind, ToggleCase, SelectNextMatch, SelectPreviousMatch, AddNextMatch, AddAllMatches,
    SelectNone, Cut, Copy, Paste, Undo, Redo, Newline, NewlineBelow, NewlineAbove, Delete, Backspace,
    SelectAll, SelectLines, SelectWord, JoinLines, Indent, Unindent, DuplicateLines, DeleteLines, MoveLinesUp, MoveLinesDown,
    ToggleLineComments, ToggleBlockComments, GoToLine, Save, SaveAs,
    // At the place that was pressed
    SetCursor, SetCursorWord, SetCursorLine, SplitCursor, SelectToCursor,
    AddCursorAbove, AddCursorBelow,
}

enum MoveAction { MoveCursor, Select, Delete }

// Moves the cursor, the end of the selection, or deletes, up to where move goes
record struct MoveCommand(MoveAction Action, Move Move);

union EditCommand(EditorCommand, MoveCommand);

static class EditorCommands
{
    public static string NameOf(EditCommand command) => command switch
    {
        EditorCommand c => NameOfEditor(c),
        MoveCommand m => $"{Prefix(m.Action)}{Translate.NameOf(m.Move)}",
    };

    // The command with this name (null if the editor has none)
    public static EditCommand? Find(string name)
    {
        foreach (var command in Enum.GetValues<EditorCommand>())
            if (NameOfEditor(command) == name)
                return command;
        foreach (var action in Enum.GetValues<MoveAction>())
            if (name.StartsWith(Prefix(action)))
            {
                var move = Translate.Parse(name.Slice(Prefix(action).ByteCount()));
                return move == Move.None ? null : new MoveCommand(action, move);
            }
        return null;
    }

    static string Prefix(MoveAction action) => action switch
    {
        MoveAction.MoveCursor => "doc:move-to-",
        MoveAction.Select => "doc:select-to-",
        MoveAction.Delete => "doc:delete-to-",
    };

    static string NameOfEditor(EditorCommand command) => command switch
    {
        EditorCommand.FindFile => "core:find-file",
        EditorCommand.OpenFile => "core:open-file",
        EditorCommand.NewDoc => "core:new-doc",
        EditorCommand.ListNames => "autocomplete:open",
        EditorCommand.CompleteName => "autocomplete:complete",
        EditorCommand.CompleteRest => "autocomplete:complete-rest",
        EditorCommand.CloseNames => "autocomplete:cancel",
        EditorCommand.PreviousName => "autocomplete:previous",
        EditorCommand.NextName => "autocomplete:next",
        EditorCommand.SubmitPrompt => "command:submit",
        EditorCommand.CompletePrompt => "command:complete",
        EditorCommand.ClosePrompt => "command:escape",
        EditorCommand.PreviousSuggestion => "command:select-previous",
        EditorCommand.NextSuggestion => "command:select-next",
        EditorCommand.PreviousAnswer => "dialog:previous-entry",
        EditorCommand.NextAnswer => "dialog:next-entry",
        EditorCommand.AnswerYes => "dialog:select-yes",
        EditorCommand.AnswerNo => "dialog:select-no",
        EditorCommand.Answer => "dialog:select",
        EditorCommand.Find => "find-replace:find",
        EditorCommand.Replace => "find-replace:replace",
        EditorCommand.RepeatFind => "find-replace:repeat-find",
        EditorCommand.PreviousFind => "find-replace:previous-find",
        EditorCommand.ToggleCase => "find-replace:toggle-sensitivity",
        EditorCommand.SelectNextMatch => "find-replace:select-next",
        EditorCommand.SelectPreviousMatch => "find-replace:select-previous",
        EditorCommand.AddNextMatch => "find-replace:select-add-next",
        EditorCommand.AddAllMatches => "find-replace:select-add-all",
        EditorCommand.SelectNone => "doc:select-none",
        EditorCommand.Cut => "doc:cut",
        EditorCommand.Copy => "doc:copy",
        EditorCommand.Paste => "doc:paste",
        EditorCommand.Undo => "doc:undo",
        EditorCommand.Redo => "doc:redo",
        EditorCommand.Newline => "doc:newline",
        EditorCommand.NewlineBelow => "doc:newline-below",
        EditorCommand.NewlineAbove => "doc:newline-above",
        EditorCommand.Delete => "doc:delete",
        EditorCommand.Backspace => "doc:backspace",
        EditorCommand.SelectAll => "doc:select-all",
        EditorCommand.SelectLines => "doc:select-lines",
        EditorCommand.SelectWord => "doc:select-word",
        EditorCommand.JoinLines => "doc:join-lines",
        EditorCommand.Indent => "doc:indent",
        EditorCommand.Unindent => "doc:unindent",
        EditorCommand.DuplicateLines => "doc:duplicate-lines",
        EditorCommand.DeleteLines => "doc:delete-lines",
        EditorCommand.MoveLinesUp => "doc:move-lines-up",
        EditorCommand.MoveLinesDown => "doc:move-lines-down",
        EditorCommand.ToggleLineComments => "doc:toggle-line-comments",
        EditorCommand.ToggleBlockComments => "doc:toggle-block-comments",
        EditorCommand.GoToLine => "doc:go-to-line",
        EditorCommand.Save => "doc:save",
        EditorCommand.SaveAs => "doc:save-as",
        EditorCommand.SetCursor => "doc:set-cursor",
        EditorCommand.SetCursorWord => "doc:set-cursor-word",
        EditorCommand.SetCursorLine => "doc:set-cursor-line",
        EditorCommand.SplitCursor => "doc:split-cursor",
        EditorCommand.SelectToCursor => "doc:select-to-cursor",
        EditorCommand.AddCursorAbove => "doc:create-cursor-previous-line",
        EditorCommand.AddCursorBelow => "doc:create-cursor-next-line",
    };
}
