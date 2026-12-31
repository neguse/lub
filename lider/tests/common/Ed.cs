// The editor core (src/Editor) as the tests see it: what they do with it and what they read of it goes through here.
// Keys come in the order in which lider's Workspace gives them: the modifier keys, the key with the character it types without Shift, the typed character when Ctrl is not down, and the release.
using Lub;
using LiderCore;
using LiderEditor;

static class Ed
{
    // The size of a character, and of the view that is drawn
    public const int CellW = 10;
    public const int LineH = 20;
    public const int ViewW = 640;
    public const int ViewH = 360;

    // The editor that is tested: one of its own, or that of lider (Use)
    static Editor editor = new Editor { Metrics = new Metrics { CellW = CellW, LineH = LineH } };
    // The commands of the last Draw
    static List<DrawCommand> drawn = [];

    public static void Use(Editor other)
    {
        editor = other;
    }

    // Opens path in a new view that takes the keys
    public static DocView Open(string path)
    {
        var view = editor.Open(path);
        Focus(view);
        Step();
        _ = Draw(view);
        return view;
    }

    // The files that are opened belong to the game of this .csproj
    public static void OpenGame(string project)
    {
        editor.Project = project;
    }

    // Opens path outside of a window of lider, drawn with the characters of text
    public static Document OpenFile(string path, MonoText text)
    {
        editor.Metrics = new Metrics { CellW = text.CellW, LineH = text.LineH };
        return Document.Make(editor.Open(path));
    }

    public static void Focus(DocView view) => editor.Focus(view);
    // No view has the keys
    public static void Blur() => editor.Blur();
    public static void Step() => editor.Step();
    // The number of draw commands
    public static int Draw(DocView view, float w = ViewW, float h = ViewH)
    {
        drawn = editor.Draw(view, w, h).Commands;
        return drawn.Count;
    }

    // Redraws panel if what it shows changed
    public static void Prepare(PanelView panel, MonoText text, TraceLog log)
    {
        _ = panel.Prepare(editor, text, log);
    }

    // The path that a command opened ("" for a new file without a name). lider shows it in a tab
    public static string TakeOpened()
    {
        Test.Check(editor.Opened.Count == 1, $"the command opened {editor.Opened.Count} files");
        var path = editor.Opened.FirstOrNull(opened => true) ?? "";
        editor.Opened.Clear();
        return path;
    }

    // ---- Files, next to the test

    public static string Write(string name, string text)
    {
        var error = Io.SaveText(name, text);
        Test.Check(error == null, $"cannot write {name}: {error ?? ""}");
        return name;
    }

    public static string Read(string path) => Io.LoadText(path).Text ?? "";
    public static void Save(DocView view) => editor.Save(view);
    public static void SaveAs(DocView view, string path) => editor.SaveAs(view, path);
    public static void SaveAsIs(DocView view) => editor.SaveAsIs(view);
    // What SaveAsIs would write
    public static string ContentAsIs(DocView view) => view.Doc.ContentAsIs();
    // Why the last file could not be written or deleted ("" if it could)
    public static string Notice() => editor.Notice;
    public static int DeletedCount() => editor.Deleted.Count;
    // One look at the file, as in every frame of lider
    public static void LookAtDisk(DocView view) => view.Doc.FollowDisk();
    // As many looks as it takes to take the file over
    public static void FollowDisk(DocView view)
    {
        LookAtDisk(view);
        LookAtDisk(view);
    }
    // Takes the text of the file draft as unsaved edits
    public static bool Restore(DocView view, string draft) => view.Doc.Restore(Read(draft));

    // ---- Keys

    public static void Mods(bool c, bool s)
    {
        editor.SetMods(new Mods(c, s, false));
    }

    public static void Press(Key key)
    {
        var typed = Test.CodeOf(key, editor.Mods.Shift);
        var used = Keymap.NameOf(key, Test.CodeOf(key)) is { } name && editor.Key(name, command => editor.Run(command));
        if (!used && !editor.Mods.Ctrl && typed != 0)
            Text(Texts.CharOf(typed));
    }

    public static void Ctrl(Key key)
    {
        Mods(true, false);
        Press(key);
        Mods(false, false);
    }

    public static void Shift(Key key)
    {
        Mods(false, true);
        Press(key);
        Mods(false, false);
    }

    // Types text by its keys. What no key types comes as from the keyboard of the system
    public static void Type(string text)
    {
        foreach (var letter in text.Chars())
            if (Test.KeyOrNull(letter, false) is { } key)
                Press(key);
            else if (Test.KeyOrNull(letter, true) is { } shifted)
                Shift(shifted);
            else
                Text(letter);
    }

    // Types text as the keyboard of the system gives it
    public static void Text(string text) => editor.Text(text);

    // Replaces from by to in the first line of doc that has line in it, by the keys Delete and those of to
    public static void Retype(Document doc, string line, string from, string to)
    {
        var at = Test.LineWith(doc.Lines(), line);
        Test.Check(at >= 0, $"no line of {doc.Path()} has '{line}'");
        Focus(doc.View);
        doc.MoveTo(at, doc.Text(at).IndexOrNull(from) ?? 0);
        for (var i = 0; i < from.Chars().Count; i++)
            Press(Key.Delete);
        Ed.Put(doc, to);
    }

    // ---- Mouse. x and y are px in the view

    public static void Click(DocView view, float x, float y)
    {
        PressAt(view, x, y);
        Release(view);
    }

    public static void PressAt(DocView view, float x, float y) => editor.Press(view, x, y, name => editor.Run(name));
    public static void Drag(DocView view, float x, float y) => view.Drag(x, y, editor.Mods.Ctrl);
    public static void Release(DocView view) => view.Release();
    public static void Scroll(DocView view, float notches) => view.Scroll(notches);
    // The wheel is turned at (x, y)
    public static void ScrollAt(DocView view, float x, float y, float notches) => editor.Scroll(view, x, y, notches);
    public static void ScrollToTop(DocView view, int line) => view.ScrollToTop(line);

    // ---- An open file of lider

    // Types text at the cursor
    public static void Put(Document doc, string text)
    {
        doc.View.Doc.TextInput(text);
        _ = doc.Sync();
    }

    public static void SaveFile(Document doc)
    {
        editor.Save(doc.View);
        _ = doc.Sync();
    }

    // Puts the cursor where text comes first (false if it is not there)
    public static bool GoTo(Document doc, string text)
    {
        for (var i = 0; i < doc.LineCount(); i++)
            if (doc.Text(i).IndexOrNull(text) is { } at)
            {
                doc.MoveTo(i, at);
                return true;
            }
        return false;
    }

    // ---- The text and the cursor. Lines and columns count from 1

    public static string Path(DocView view) => view.Doc.Path;
    public static int LineCount(DocView view) => view.Doc.Lines.Count;
    public static string Line(DocView view, int line) => line >= 1 && line <= view.Doc.Lines.Count ? view.Doc.Lines[line - 1] : "";
    // All of it, with a line break behind each line
    public static string AllText(DocView view) => view.Doc.Lines.Select(line => $"{line}\n").Join("");
    public static string Selection(DocView view) => view.Doc.SelectedText();
    public static int CursorLine(DocView view) => view.Doc.Selected().Line1;
    public static int CursorCol(DocView view) => view.Doc.Selected().Col1;
    public static void SetCursor(DocView view, int line, int col) => view.Doc.SetCaret(line, col);
    // Selects up to (line, col), where the cursor stands then
    public static void Select(DocView view, int line, int col, int line2, int col2) => view.Doc.SetSelection(line, col, line2, col2);
    public static void Insert(DocView view, string text) => view.Doc.TextInput(text);
    public static bool Dirty(DocView view) => view.Doc.IsDirty();
    // Writes what stands from (line, col1) up to just before col2 anew, as often as the mouse moves it
    public static void Take(DocView view, int line, int col1, int col2) => view.Doc.Take(line, col1, col2);
    public static void Rewrite(DocView view, string text) => view.Doc.Rewrite(text);
    public static void PutBack(DocView view) => view.Doc.PutBack();
    public static void LetGo(DocView view) => view.Doc.LetGo();
    public static bool UndoesPull(DocView view) => view.Doc.UndoesPull();
    public static bool RedoesPull(DocView view) => view.Doc.RedoesPull();
    public static int ChangeId(DocView view) => view.Doc.ChangeId();
    public static int SaveCount(DocView view) => view.Doc.Saves;
    // How often something was removed, and where the last time
    public static int RemovedCount(DocView view) => view.Doc.Removed;
    public static Vec2 RemovedAt(DocView view) => view.RemovedAt();

    public static void CheckCursor(DocView view, int line, int col) =>
        Test.Check(CursorLine(view) == line && CursorCol(view) == col, $"cursor at {CursorLine(view)}:{CursorCol(view)}, want {line}:{col}");

    public static void CheckSelection(DocView view, int line, int col, int line2, int col2)
    {
        var (l1, c1, l2, c2) = view.Doc.GetSelection(false);
        Test.Check(l1 == line && c1 == col && l2 == line2 && c2 == col2, $"selected {l1}:{c1} from {l2}:{c2}, want {line}:{col} from {line2}:{col2} in '{AllText(view)}'");
    }

    // ---- What is drawn

    public static int FirstLine(DocView view) => view.FirstVisibleLine();
    public static int LastLine(DocView view) => view.LastVisibleLine();
    public static float TextX(DocView view) => view.LineX();
    public static float LineY(DocView view, int line) => view.LineY(line);
    // Where the character at the column begins
    public static float ColX(DocView view, int line, int col) => view.ColX(line, col);
    public static float LineHeight(DocView view) => view.LineHeight();
    public static float ScrollY(DocView view) => view.ScrollY;
    // The top left of each cursor in the last Draw
    public static List<Vec2> Carets(DocView view) => view.Drawn.Carets;

    public static DrawKind CmdKind(int i) => drawn[i].Kind;
    public static float CmdX(int i) => drawn[i].X;
    public static float CmdY(int i) => drawn[i].Y;
    public static float CmdW(int i) => drawn[i].W;
    public static float CmdH(int i) => drawn[i].H;
    public static int CmdColor(int i) => drawn[i].Color;
    public static string CmdText(int i) => drawn[i].Text;
    // The line of the text that the command draws (0 for none, -1 for the bars in front)
    public static int CmdLine(int i) => drawn[i].Line;

    // The command that draws the characters of text (-1 if none does). With a line, only among the commands of that line
    public static int Command(DocView view, string text, int line = 0, float w = ViewW, float h = ViewH)
    {
        var n = Draw(view, w, h);
        for (var i = 0; i < n; i++)
            if (CmdKind(i) == DrawKind.Text && CmdText(i) == text && (line == 0 || CmdLine(i) == line))
                return i;
        return -1;
    }

    // ---- The list of the names that can stand where the user types

    // Its names, the first in front ("" while there is no list), and the one that Enter takes
    public static string Names() => ListOfNames().Select(row => row.Name.Name).Join(" ");
    public static string ChosenName() => editor.Names() is { } names && names.Chosen() is { } row ? row.Name.Name : "";
    static List<NameRow> ListOfNames() => editor.Names() is { } names && names.IsShown() ? names.Rows : [];

    // The call whose arguments the user types, as it is seen: F(int a, [int b]), with the one in [ ] that is typed now ("" while it is not seen)
    public static string Call()
    {
        if (editor.Call() is not { } open || !open.IsShown() || open.Call is not { } call)
            return "";
        List<string> parameters = [];
        for (var i = 0; i < call.Parameters.Count; i++)
            parameters.Add(i == call.At ? $"[{call.Parameters[i]}]" : call.Parameters[i]);
        return $"{call.Name}({parameters.Join(", ")})";
    }
    // How often tcs was asked for names
    public static int Asked() => editor.Asked;

    // ---- The bars and the kana-kanji conversion

    // Whether a bar or the conversion takes the keys
    public static bool Modal() => editor.Modal();
    // Asks whether to delete the file of view
    public static void AskDelete(DocView view) => editor.AskDelete(view.Doc.Path, view);
    public static bool ImeEnabled() => editor.Ime.Enabled;
    public static bool ImeComposing() => editor.Ime.Composing();
    public static string ImeUserPath() => Ime.UserPath;
}
