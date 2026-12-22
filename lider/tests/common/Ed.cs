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

    static bool ctrl = false;
    static bool shift = false;

    public static void Boot()
    {
        var error = EditorHost.Init(CellW, LineH);
        Test.Check(error == "", $"Init failed: {error}");
    }

    // Opens path in a new view that takes the keys, and returns its id
    public static int Open(string path)
    {
        var id = OpenView(path);
        Test.Check(id > 0, $"cannot open {path}");
        Focus(id);
        Step();
        _ = Draw(id);
        return id;
    }

    // Opens path in a new view. The keys go on to the view that has them
    public static int OpenView(string path) => EditorHost.Open(path);
    // Opens path outside of a window of lider, drawn with the characters of text
    public static Document OpenFile(string path, MonoText text)
    {
        Document.Boot(text.CellW, text.LineH);
        return Document.Open(path) ?? throw new Exception($"cannot open {path}");
    }

    public static void Close(int id) => EditorHost.Close(id);
    public static void Focus(int id) => EditorHost.Focus(id);
    public static void Step() => EditorHost.Step();
    // The number of draw commands
    public static int Draw(int id, float w = ViewW, float h = ViewH) => EditorHost.Draw(id, w, h);
    // The view that a command opened (0 if none did)
    public static int TakeOpened() => EditorHost.TakeOpened();

    // ---- Files, next to the test

    public static string Write(string name, string text)
    {
        var error = Io.SaveText(name, text);
        Test.Check(error == null, $"cannot write {name}: {error ?? ""}");
        return name;
    }

    public static string Read(string path) => Io.LoadText(path).Text ?? "";
    public static void Save(int id) => EditorHost.Save(id);
    public static void FollowDisk(int id) => EditorHost.FollowDisk(id);
    // Takes the text of the file draft as unsaved edits
    public static bool Restore(int id, string draft) => EditorHost.Restore(id, draft);

    // ---- Keys

    public static void Mods(bool c, bool s)
    {
        if (c != ctrl)
            EditorHost.EditorKey(Key.LeftCtrl, c);
        if (s != shift)
            EditorHost.EditorKey(Key.LeftShift, s);
        ctrl = c;
        shift = s;
    }

    public static void Press(Key key)
    {
        var typed = Test.CodeOf(key, shift);
        var plain = Test.CodeOf(key);
        EditorHost.OnKey(key, true, plain, name => EditorHost.Run(name));
        if (!ctrl && typed != 0)
            Text(Texts.CharOf(typed));
        EditorHost.OnKey(key, false, plain, name => EditorHost.Run(name));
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

    // Types text by its keys
    public static void Type(string text)
    {
        foreach (var letter in text.Chars())
            Press(Test.KeyOf(letter));
    }

    // Types text as the keyboard of the system gives it
    public static void Text(string text) => EditorHost.Text(text);

    // The modifier key goes down or up and stays there for the following keys, without going through Mods
    public static void Hold(Key key, bool down) => EditorHost.EditorKey(key, down);

    // Replaces from by to in the first line of doc that has line in it, by the keys Delete and those of to
    public static void Retype(Document doc, string line, string from, string to)
    {
        var at = Test.LineWith(doc.Lines(), line);
        Test.Check(at >= 0, $"no line of {doc.Path} has '{line}'");
        Focus(doc.Id);
        doc.MoveTo(at, doc.Text(at).IndexOrNull(from) ?? 0);
        for (var i = 0; i < from.Chars().Count; i++)
            Press(Key.Delete);
        doc.Type(to);
    }

    // ---- Mouse. x and y are px in the view

    public static void Click(int id, float x, float y) => EditorHost.Click(id, x, y);
    public static void PressAt(int id, float x, float y) => EditorHost.Press(id, x, y, name => EditorHost.Run(name));
    public static void Drag(int id, float x, float y) => EditorHost.Drag(id, x, y);
    public static void Release(int id, float x, float y) => EditorHost.Release(id, x, y);
    public static void Scroll(int id, float notches) => EditorHost.Scroll(id, notches);
    public static void ScrollToLine(int id, int line) => EditorHost.ScrollToLine(id, line);

    // ---- The text and the cursor. Lines and columns count from 1

    public static string Path(int id) => EditorHost.Path(id);
    public static int LineCount(int id) => EditorHost.LineCount(id);
    public static string Line(int id, int line) => EditorHost.Line(id, line);
    public static string Selection(int id) => EditorHost.Selection(id);
    public static int CursorLine(int id) => EditorHost.CursorLine(id);
    public static int CursorCol(int id) => EditorHost.CursorCol(id);
    public static void SetCursor(int id, int line, int col) => EditorHost.SetCursor(id, line, col);
    public static void Insert(int id, string text) => EditorHost.Insert(id, text);
    public static bool Dirty(int id) => EditorHost.Dirty(id);
    public static int ChangeId(int id) => EditorHost.ChangeId(id);
    public static int SaveCount(int id) => EditorHost.SaveCount(id);
    // How often something was removed, and where the last time
    public static int RemovedCount(int id) => EditorHost.RemovedCount(id);
    public static float RemovedX(int id) => EditorHost.RemovedX(id);
    public static float RemovedY(int id) => EditorHost.RemovedY(id);

    public static void CheckCursor(int id, int line, int col) =>
        Test.Check(CursorLine(id) == line && CursorCol(id) == col, $"cursor at {CursorLine(id)}:{CursorCol(id)}, want {line}:{col}");

    // ---- What is drawn

    public static int FirstLine(int id) => EditorHost.FirstLine(id);
    public static float TextX(int id) => EditorHost.TextX(id);
    public static float LineY(int id, int line) => EditorHost.LineY(id, line);
    public static float LineHeight(int id) => EditorHost.LineHeight(id);
    public static float ScrollY(int id) => EditorHost.ScrollY(id);
    public static int CaretCount(int id) => EditorHost.CaretCount(id);
    public static float CaretX(int id, int i) => EditorHost.CaretX(id, i);
    public static float CaretY(int id, int i) => EditorHost.CaretY(id, i);
    public static float CaretWidth() => EditorHost.CaretWidth();

    // The commands of the last Draw
    public const int Rect = 1;
    public const int Glyphs = 2;
    public const int Clip = 3;

    public static int CmdKind(int i) => EditorHost.CmdKind(i);
    public static float CmdX(int i) => EditorHost.CmdX(i);
    public static float CmdY(int i) => EditorHost.CmdY(i);
    public static float CmdW(int i) => EditorHost.CmdW(i);
    public static float CmdH(int i) => EditorHost.CmdH(i);
    public static int CmdColor(int i) => EditorHost.CmdColor(i);
    public static string CmdText(int i) => EditorHost.CmdText(i);
    // The line of the text that the command draws (0 for none, -1 for the bars in front)
    public static int CmdLine(int i) => EditorHost.CmdLine(i);
    public static string CmdFont(int i) => EditorHost.FontName(EditorHost.CmdFont(i));

    // The command that draws the characters of text (-1 if none does). With a line, only among the commands of that line
    public static int Command(int id, string text, int line = 0, float w = ViewW, float h = ViewH)
    {
        var n = Draw(id, w, h);
        for (var i = 0; i < n; i++)
            if (CmdKind(i) == Glyphs && CmdText(i) == text && (line == 0 || CmdLine(i) == line))
                return i;
        return -1;
    }

    // ---- The bars and the kana-kanji conversion

    // Whether a bar or the conversion takes the keys
    public static bool Modal() => EditorHost.Modal();
    public static void Ask(int id, string title, string message, List<string> answers) => EditorHost.Ask(id, title, message, answers);
    public static string LastAnswer() => EditorHost.LastAnswer();
    public static string LastError() => EditorHost.LastError();
    public static void ImeDict(string path) => EditorHost.ImeDict(path);
    public static bool ImeEnabled() => EditorHost.ImeEnabled();
    public static bool ImeComposing() => EditorHost.ImeComposing();
    public static string ImeUserPath() => Ime.UserPath;
}
