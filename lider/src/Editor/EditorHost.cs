// Editor core interface used by lider (same members and meanings as the former LiteXl.Host).
// Holds one DocView per window, referred to by id (from 1).
// Lines count from 1, and columns count from 1 by byte position.
// Keys and characters go into the focused view immediately through the keymap and commands.
// CommandView (find, go to line, open file) and NagView (confirmation) opened from that view are drawn together with the view (the bottom strip and the top strip).
// Docs opened by commands (Ctrl+N, Ctrl+O, Ctrl+P) are created as window views and passed to lider through TakeOpened.
using Lub;

namespace LiderEditor;

static class EditorHost
{
    // Fuzzy score when text does not contain query
    public const int NoMatch = Fuzzy.NoMatch;

    static int focused = 0;
    // The previous press position, used to count consecutive presses
    static int pressView = 0;
    static float pressX = 0;
    static float pressY = 0;
    static float pressAt = -1;
    static int pressClicks = 0;

    // Passes the column width and line height (px) and starts the editor the first time (from the second time on, only changes the dimensions). Returns the error message on failure ("" on success)
    public static string Init(float cellW, float lineH)
    {
        DrawList.CellW = cellW;
        DrawList.LineH = lineH;
        EditorCore.Boot();
        return "";
    }

    // id (from 1) of the view that opened file. 0 if it cannot be opened
    public static int Open(string path)
    {
        if (!EditorCore.Booted)
            return 0;
        return EditorCore.AddView(EditorCore.OpenDoc(path));
    }

    public static void Close(int id)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        if (id == focused)
            Ime.Commit();
        EditorCore.Views.Remove(id);
        if (EditorCore.Active == id)
            EditorCore.SetActive(0);
        if (id == focused)
            focused = 0;
        foreach (var (key, value) in EditorCore.Views.Pairs())
            if (value.Doc == view.Doc)
                return;
        EditorCore.Docs.Remove(view.Doc);
    }

    // ids of the views of docs opened by commands (Ctrl+N, Ctrl+O, Ctrl+P), one at a time in the order opened (0 if none)
    public static int TakeOpened()
    {
        while (EditorCore.Opened.Count > 0)
        {
            var id = EditorCore.Opened[0];
            EditorCore.Opened.RemoveAt(0);
            if (EditorCore.ViewOf(id) != null)
                return id;
        }
        return 0;
    }

    // Full path of the file of the view's doc ("" for an unnamed doc)
    public static string Path(int id)
    {
        return (EditorCore.ViewOf(id) is { } viewOf ? viewOf.Doc.AbsFilename : null) ?? "";
    }

    // Whether CommandView or NagView was opened from this view
    static bool OwnedOverlay(DocView view)
    {
        return EditorCore.LastActive == view.Id && AskShown();
    }

    // Sends key and character input to this view.
    // Commits the composing text to the previous view and closes the previous view's CommandView
    public static void Focus(int id)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        if (id != focused)
            Ime.Commit();
        focused = id;
        if (EditorCore.Active != id && !OwnedOverlay(view))
            EditorCore.SetActive(id);
    }

    // Sends keys and characters to no view (while focus is on a window that is not Code). Commits the composing text to the previous view
    public static void Blur()
    {
        if (!EditorCore.Booted || focused == 0)
            return;
        Ime.Commit();
        focused = 0;
        if (EditorCore.ViewOf(EditorCore.Active) is { } active && !OwnedOverlay(active))
            EditorCore.SetActive(0);
    }

    // Name of the key (the name the keymap looks up; null if none).
    // plain is the character the key types without modifiers. Symbol positions differ by layout, so the keymap looks up by this character.
    // It is used only when it is ASCII, so that Ctrl+S and the like work even on non-ASCII layouts
    public static string? NameOf(Key key, int plain) => plain > 32 && plain < 127 ? Texts.CharOf(plain).ToLowerAscii() : KeyName(key);

    static string? KeyName(Key key) => key switch
    {
        Key.A => "a",
        Key.B => "b",
        Key.C => "c",
        Key.D => "d",
        Key.E => "e",
        Key.F => "f",
        Key.G => "g",
        Key.H => "h",
        Key.I => "i",
        Key.J => "j",
        Key.K => "k",
        Key.L => "l",
        Key.M => "m",
        Key.N => "n",
        Key.O => "o",
        Key.P => "p",
        Key.Q => "q",
        Key.R => "r",
        Key.S => "s",
        Key.T => "t",
        Key.U => "u",
        Key.V => "v",
        Key.W => "w",
        Key.X => "x",
        Key.Y => "y",
        Key.Z => "z",
        Key.Digit1 => "1",
        Key.Digit2 => "2",
        Key.Digit3 => "3",
        Key.Digit4 => "4",
        Key.Digit5 => "5",
        Key.Digit6 => "6",
        Key.Digit7 => "7",
        Key.Digit8 => "8",
        Key.Digit9 => "9",
        Key.Digit0 => "0",
        Key.F1 => "f1",
        Key.F2 => "f2",
        Key.F3 => "f3",
        Key.F4 => "f4",
        Key.F5 => "f5",
        Key.F6 => "f6",
        Key.F7 => "f7",
        Key.F8 => "f8",
        Key.F9 => "f9",
        Key.F10 => "f10",
        Key.F11 => "f11",
        Key.F12 => "f12",
        Key.Enter => "return",
        Key.Escape => "escape",
        Key.Backspace => "backspace",
        Key.Tab => "tab",
        Key.Space => "space",
        Key.Minus => "-",
        Key.Equals => "=",
        Key.LeftBracket => "[",
        Key.RightBracket => "]",
        Key.Backslash => "\\",
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.Grave => "`",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Slash => "/",
        Key.CapsLock => "capslock",
        Key.Insert => "insert",
        Key.Home => "home",
        Key.PageUp => "pageup",
        Key.Delete => "delete",
        Key.End => "end",
        Key.PageDown => "pagedown",
        Key.Right => "right",
        Key.Left => "left",
        Key.Down => "down",
        Key.Up => "up",
        Key.KeypadEnter => "keypad enter",
        Key.LeftCtrl => "left ctrl",
        Key.LeftShift => "left shift",
        Key.LeftAlt => "left alt",
        Key.LeftSuper => "left gui",
        Key.RightCtrl => "right ctrl",
        Key.RightShift => "right shift",
        Key.RightAlt => "right alt",
        Key.RightSuper => "right gui",
        _ => null,
    };

    // Runs a command of the editor by name (false if the editor has none of this name, or it does not apply)
    public static bool Run(string name) => EditorCommands.Find(name) is { } command && Commands.Run(command);

    // A key was pressed or released, with only the commands of the editor
    public static void EditorKey(Key key, bool down)
    {
        OnKey(key, down, 0, name => Run(name));
    }

    // A key was pressed or released. Goes through the keymap immediately: run runs the command of a name (Run for those of the editor), and tells whether it applied
    public static void OnKey(Key key, bool down, int plain, Func<string, bool> run)
    {
        if (NameOf(key, plain) is not { } name || !EditorCore.Booted)
            return;
        if (!down)
        {
            Ime.Release(name);
            EditorCore.KeyReleased(name);
        }
        else if (Ime.Key(name))
        {
            EditorCore.DidKeymap = true;
            EditorCore.Redraw = true;
        }
        else
            EditorCore.KeyPressed(name, run);
    }

    // Typed text (UTF-8). Discarded if the immediately preceding key became a command (the text typed by that key). In kana mode, the IME receives it
    public static void Text(string text)
    {
        if (!EditorCore.Booted)
            return;
        if (EditorCore.DidKeymap)
        {
            EditorCore.DidKeymap = false;
            return;
        }
        var view = EditorCore.ActiveWindowView();
        if (Ime.Text(text, view != null))
        {
            EditorCore.Redraw = true;
            return;
        }
        EditorCore.TextInput(text);
    }

    // Composing text of the OS IME. start and length are in characters
    public static void Editing(string text, int start, int length)
    {
        if (!EditorCore.Booted)
            return;
        Ime.OnTextEditing(text, start, length);
        EditorCore.DidKeymap = false;
        EditorCore.UpdateViews();
    }

    // One frame: updates the view (scrolls to the cursor)
    public static void Step()
    {
        if (EditorCore.Booted)
            EditorCore.UpdateViews();
    }

    // Number of commands that drew the view at w x h px. Commands are read with Cmd* (i from 0).
    // Also draws the CommandView (bottom strip), NagView (top strip), and IME candidates opened from this view (all with line number -1)
    public static int Draw(int id, float w, float h)
    {
        DrawList.Clear(w, h);
        if (EditorCore.ViewOf(id) is not { } view)
            return 0;
        view.PosX = 0;
        view.PosY = 0;
        view.SizeX = w;
        view.SizeY = h;
        EditorCore.RootW = w;
        EditorCore.RootH = h;
        DrawList.SetClip(0, 0, w, h);
        view.Carets.Clear();
        view.Draw();
        DrawList.Overlay = true;
        var command = OwnedOverlay(view) && EditorCore.Active == EditorCore.CommandId;
        if (command)
            EditorCore.Command.Draw(w, h);
        if (OwnedOverlay(view) && EditorCore.Active == EditorCore.NagId)
            EditorCore.Nag.Draw(w);
        if (EditorCore.Active == id)
            Ime.DrawCandidates(w, h);
        if (command)
            EditorCore.Command.DrawSuggestions();
        DrawList.Overlay = false;
        return DrawList.Count;
    }

    // 1 = rect, 2 = text, 3 = clip (the area that clips the following rects and texts)
    public static int CmdKind(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Kind[i] : 0;
    }

    public static float CmdX(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.X[i] : 0;
    }

    public static float CmdY(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Y[i] : 0;
    }

    public static float CmdW(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.W[i] : 0;
    }

    public static float CmdH(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.H[i] : 0;
    }

    // Color with RGBA packed into 32 bits (R in the top 8 bits)
    public static int CmdColor(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Color[i] : 0;
    }

    public static string CmdText(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Text[i] : "";
    }

    public static int CmdFont(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Font[i] : 0;
    }

    // Text line drawn by the command. 0 for things not attached to a line such as the gutter, -1 for the strips and IME candidates
    public static int CmdLine(int i)
    {
        return i >= 0 && i < DrawList.Count ? DrawList.Line[i] : 0;
    }

    // From the font id, the name of the file the original Lite XL loaded ("JetBrainsMono-Regular.ttf", "icons.ttf" for icons)
    public static string FontName(int id)
    {
        return Style.FontName(id);
    }

    // Number of cursors drawn by the last Draw, and the top-left of the i-th (from 0) (px within the view). Cursors are not turned into commands
    public static int CaretCount(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.Carets.Count / 2 : 0;
    }

    public static float CaretX(int id, int i)
    {
        return EditorCore.ViewOf(id) is { } view && i * 2 < view.Carets.Count ? view.Carets[i * 2] : 0;
    }

    public static float CaretY(int id, int i)
    {
        return EditorCore.ViewOf(id) is { } view && i * 2 + 1 < view.Carets.Count ? view.Carets[i * 2 + 1] : 0;
    }

    // Cursor width (px) and color (packed the same way as CmdColor)
    public static float CaretWidth()
    {
        return Style.CaretWidth;
    }

    public static int CaretColor()
    {
        return Style.Caret;
    }

    // Whether something somewhere needs redrawing since the previous call
    public static bool TakeRedraw()
    {
        if (!EditorCore.Redraw)
            return false;
        EditorCore.Redraw = false;
        return true;
    }

    // A number that goes up every time the view's appearance (text, selection, scroll, focus, strips, IME) changes
    public static int Version(int id)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return 0;
        var doc = view.Doc;
        var sig = $"{doc.ChangeId()};{doc.Selections.Select(item => $"{item}").Join(",")};{(int)Math.Floor(view.ScrollX)};{(int)Math.Floor(view.ScrollY)};{(EditorCore.Active == id ? "a" : "")};{view.GapsVersion};{DocView.LineNumbers}{DocView.MinNumberWidth}";
        if (OwnedOverlay(view))
        {
            if (EditorCore.Active == EditorCore.CommandId)
            {
                var c = EditorCore.Command;
                sig = $"{sig};{c.Label}{c.GetText()}|{c.View.Doc.Selections.Select(item => $"{item}").Join(",")}|{c.SuggestionIdx}|{c.Suggestions.Count}";
            }
            else
                sig = $"{sig};{EditorCore.Nag.Signature()}";
        }
        if (id == focused)
            sig = $"{sig};{Ime.Signature()}";
        if (sig != view.Signature)
        {
            view.Signature = sig;
            view.Version++;
        }
        return view.Version;
    }

    // First and last visible lines (with the size of the last Draw and the current scroll)
    public static int FirstLine(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.FirstVisibleLine() : 1;
    }

    public static int LastLine(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.LastVisibleLine() : 0;
    }

    // y of the top edge of line line, and x of the left edge of the text (px within the view)
    public static float LineY(int id, int line)
    {
        return EditorCore.ViewOf(id) is { } view ? view.LineY(line) : 0;
    }

    // Leaves gaps[line] non-text lines empty above line line (from 1; line count + 1 is below the last line) (lider draws there)
    public static void SetGaps(int id, List<int> gaps)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        var before = view.GapsVersion;
        view.SetGaps(gaps);
        if (view.GapsVersion != before)
            EditorCore.Redraw = true;
    }

    // A number that goes up every time the empty lines change
    public static int GapsVersion(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.GapsVersion : 0;
    }

    public static float TextX(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.LineX() : 0;
    }

    public static float LineHeight(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.LineHeight() : 0;
    }

    // Presses the left button at (x, y) px in the view. run runs the command of a name, and tells whether it applied.
    // Pressing again near the same spot in the same view within 0.4 seconds selects a word on the second press and a line on the third
    public static void Press(int id, float x, float y, Func<string, bool> run)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        Focus(id);
        Ime.Commit();
        var now = Sys.Seconds();
        if (pressView == id && now - pressAt < 0.4f && Math.Abs(x - pressX) < 6 && Math.Abs(y - pressY) < 6)
            pressClicks++;
        else
            pressClicks = 1;
        pressView = id;
        pressX = x;
        pressY = y;
        pressAt = now;
        view.OnMouseMoved(x, y);
        EditorCore.PressX = x;
        EditorCore.PressY = y;
        if (!view.OnMousePressed(x, y, pressClicks))
            _ = Keymap.OnMousePressed(pressClicks, run);
        EditorCore.Redraw = true;
    }

    // Moves to (x, y) px while held (selects from the pressed position to there)
    public static void Drag(int id, float x, float y)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        view.OnMouseMoved(x, y);
        EditorCore.Redraw = true;
    }

    public static void Release(int id, float x, float y)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        view.OnMouseReleased();
        EditorCore.Redraw = true;
    }

    // Left-clicks at (x, y) px in the view (moves the cursor)
    public static void Click(int id, float x, float y)
    {
        Press(id, x, y, name => Run(name));
        Release(id, x, y);
    }

    // Scrolls so line line (from 1) is at the top of the view
    public static void ScrollToLine(int id, int line)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        var y = view.Row(line) * view.LineHeight();
        view.ToY = y;
        view.ScrollY = y;
        EditorCore.Redraw = true;
    }

    // Scrolls the view by wheel notches (positive is up; fractions are allowed).
    // The destination is a whole px and the fraction carries over to the next call (lider shifts the panel texture by the scrolled amount, so fractional px would blur the text)
    public static void Scroll(int id, float notches)
    {
        if (EditorCore.ViewOf(id) is not { } view)
            return;
        var px = view.ScrollRest + notches * -Style.WheelScroll;
        var whole = px >= 0 ? Math.Floor(px) : -Math.Floor(-px);
        view.ScrollRest = px - whole;
        view.ToY += whole;
        EditorCore.Redraw = true;
    }

    // Current vertical scroll (px)
    public static float ScrollY(int id)
    {
        return EditorCore.ViewOf(id) is { } view ? view.ScrollY : 0;
    }

    static Doc? DocOf(int id)
    {
        return EditorCore.ViewOf(id) is { } viewOf ? viewOf.Doc : null;
    }

    public static int LineCount(int id)
    {
        return DocOf(id) is { } doc ? doc.Lines.Count : 0;
    }

    // Line n (excluding the newline)
    public static string Line(int id, int n)
    {
        if (DocOf(id) is not { } doc || n < 1 || n > doc.Lines.Count)
            return "";
        return doc.Lines[n - 1];
    }

    public static int CursorLine(int id)
    {
        if (DocOf(id) is not { } doc)
            return 0;
        return doc.GetSelection(false).Line1;
    }

    public static int CursorCol(int id)
    {
        if (DocOf(id) is not { } doc)
            return 0;
        return doc.GetSelection(false).Col1;
    }

    public static string Selection(int id)
    {
        if (DocOf(id) is not { } doc)
            return "";
        var (l1, c1, l2, c2) = doc.GetSelection(false);
        return doc.GetText(l1, c1, l2, c2);
    }

    public static bool Dirty(int id)
    {
        return DocOf(id) is { } doc && doc.IsDirty();
    }

    // A number that changes every time the text changes (undo returns it to the earlier number)
    public static int ChangeId(int id)
    {
        return DocOf(id) is { } doc ? doc.ChangeId() : 0;
    }

    // Number of saves (counts Ctrl+S and also copying in external changes)
    public static int SaveCount(int id)
    {
        return DocOf(id) is { } doc ? doc.Saves : 0;
    }

    // Number of times something was removed from the text (also counts undone insertions; does not count replacing the composing text), and the top-left of the last removed place (px within the view)
    public static int RemovedCount(int id)
    {
        return DocOf(id) is { } doc ? doc.Removed : 0;
    }

    public static float RemovedX(int id)
    {
        if (EditorCore.ViewOf(id) is not { } view || view.Doc.Removed == 0)
            return 0;
        return view.ColX(view.Doc.RemovedLine, view.Doc.RemovedCol);
    }

    public static float RemovedY(int id)
    {
        if (EditorCore.ViewOf(id) is not { } view || view.Doc.Removed == 0)
            return 0;
        return view.LineY(view.Doc.RemovedLine);
    }

    public static void SetCursor(int id, int line, int col)
    {
        if (DocOf(id) is { } doc)
            doc.SetCaret(line, col);
    }

    // Types at the cursor (without going through the keymap)
    public static void Insert(int id, string text)
    {
        if (DocOf(id) is { } doc)
            doc.TextInput(text);
    }

    public static void Save(int id)
    {
        if (DocOf(id) is { } doc && !doc.Save(null, null))
            EditorCore.Error("no filename set to default to");
    }

    // Whether the editor takes the current key (composing, CommandView, NagView)
    public static bool Modal() => EditorCore.Booted && (Ime.Composing || AskShown());

    // Whether CommandView or NagView asks for something
    public static bool AskShown() => EditorCore.Active == EditorCore.CommandId || EditorCore.Active == EditorCore.NagId;

    // Starts loading the kana-kanji conversion dictionary in the background. false if there is no jamo
    public static bool ImeDict(string path)
    {
        return Ime.SetDict(path);
    }

    // Toggles kana mode (same as Ctrl+Space)
    public static void ImeToggle()
    {
        Ime.Toggle();
    }

    public static bool ImeEnabled()
    {
        return Ime.Enabled;
    }

    public static bool ImeComposing()
    {
        return Ime.Composing;
    }

    // Score of whether text contains the characters of query in order (higher is better; NoMatch if it does not contain them). Whitespace is ignored
    public static int FuzzyMatch(string text, string query)
    {
        return Fuzzy.Match(text, query, false);
    }

    // The last error (an error that happened inside the editor)
    public static string LastError()
    {
        return EditorCore.LastError;
    }

    // Shows the confirmation strip (the answer is in LastAnswer). The first of answers is "yes", the last is "no"
    public static void Ask(int id, string title, string message, List<string> answers)
    {
        Focus(id);
        EditorCore.Nag.Show(new NagRequest { Title = title, Message = message, Options = answers, Yes = 1, No = answers.Count });
    }

    // The answer last chosen in the confirmation strip
    public static string LastAnswer()
    {
        return EditorCore.Nag.LastAnswer;
    }

    static void AskDeletePath(string path, int action, int view)
    {
        EditorCore.Nag.Show(new NagRequest
        {
            Title = "file を消す",
            Message = $"{path} を消しますか",
            Options = ["消す", "消さない"],
            Yes = 1,
            No = 2,
            Action = action,
            View = view,
            Path = path,
        });
    }

    // Asks whether to delete the view's file; if the answer is yes, deletes the file and remembers the id (does not ask for an unnamed doc)
    public static void AskDelete(int id)
    {
        var pathOrNull = DocOf(id) is { } docOf ? docOf.AbsFilename : null;
        if (pathOrNull is { } path)
            AskDeletePath(path, NagView.ActionDeleteView, id);
    }

    // Asks whether to delete a file that has no window
    public static void AskDeleteFile(string path)
    {
        AskDeletePath(path, NagView.ActionDeleteFile, 0);
    }

    public static void RemoveFile(string path)
    {
        _ = Paths.Remove(path);
    }

    // ids of the views of deleted files, one at a time (0 if none)
    public static int TakeDeleted()
    {
        if (EditorCore.Deleted.Count == 0)
            return 0;
        var id = EditorCore.Deleted[0];
        EditorCore.Deleted.RemoveAt(0);
        return id;
    }

    // If the file of an unedited doc changed on disk, copies in only the changed lines.
    // Keeps it in undo and keeps the cursor on the same character. Treated the same as a save
    public static void FollowDisk(int id)
    {
        var docOrNull = DocOf(id);
        var pathOrNull = docOrNull is { } d ? d.AbsFilename : null;
        if (docOrNull is not { } doc || pathOrNull is not { } path || doc.IsDirty())
            return;
        var info = Io.Stat(path);
        if (info.Kind == IoKind.Missing)
            return;
        var stamp = $"{info.Version}:{info.Size}";
        if (stamp == doc.DiskStamp)
            return;
        doc.DiskStamp = stamp;
        if (Io.LoadText(path).Text is not { } text)
            return;
        var lines = Doc.SplitFile(text).Lines;
        var old = doc.Lines;
        var first = 1;
        while (first <= old.Count && first <= lines.Count && old[first - 1] == lines[first - 1])
            first++;
        if (first > old.Count && first > lines.Count)
            return;
        var tail = 0;
        while (tail < old.Count - first + 1 && tail < lines.Count - first + 1 && old[old.Count - 1 - tail] == lines[lines.Count - 1 - tail])
            tail++;
        var (cl, cc, _, _) = doc.GetSelection(false);
        var ink = InkBefore(doc, cl, cc);
        var middle = "";
        for (var i = first; i <= lines.Count - tail; i++)
            middle = $"{middle}{lines[i - 1]}\n";
        // The doc keeps the newline of the last line, so if no lines remain, replaces up to just before the newline
        var oldCount = old.Count;
        if (tail > 0)
        {
            if (oldCount - tail >= first)
                doc.Remove(first, 1, oldCount - tail + 1, 1);
            if (middle != "")
                doc.Insert(first, 1, middle);
        }
        else
        {
            doc.Remove(first, 1, oldCount, doc.LineSize(oldCount));
            doc.Insert(first, 1, middle.Slice(0, middle.ByteCount() - 1));
        }
        doc.Clean();
        doc.Saves++;
        var (nl, nc) = InkPosition(doc, ink);
        doc.SetCaret(nl, nc);
        EditorCore.Redraw = true;
    }

    // Number of non-whitespace bytes before line, col
    static int InkBefore(Doc doc, int line, int col)
    {
        var n = 0;
        for (var i = 1; i <= line && i <= doc.Lines.Count; i++)
        {
            var text = doc.Lines[i - 1];
            for (var at = 0; at < text.ByteCount() && (i < line || at < col - 1); at++)
                if (!Str.IsSpace(text.ByteAt(at)))
                    n++;
        }
        return n;
    }

    // The position where the number of non-whitespace bytes reaches n
    static (int Line, int Col) InkPosition(Doc doc, int n)
    {
        for (var line = 1; line <= doc.Lines.Count; line++)
        {
            var text = doc.Lines[line - 1];
            for (var at = 0; at < text.ByteCount(); at++)
            {
                if (Str.IsSpace(text.ByteAt(at)))
                    continue;
                if (n <= 0)
                    return (line, at + 1);
                n--;
            }
        }
        return (doc.Lines.Count, doc.LineSize(doc.Lines.Count));
    }

    // Puts the text of path into doc as an unsaved edit (undo returns to the current text). false if the text is the same or empty
    public static bool Restore(int id, string path)
    {
        if (DocOf(id) is not { } doc)
            return false;
        if (Io.LoadText(path).Text is not { } text || text == "" || text == doc.GetAllText())
            return false;
        doc.Remove(1, 1, doc.Lines.Count, Str.Huge);
        doc.Insert(1, 1, text);
        EditorCore.Redraw = true;
        return true;
    }
}
