// State of the editor core (the parts lider uses of Lite XL's core/init.lua).
// Holds the DocView per window, which view receives input (active), CommandView and NagView, open docs, and the clipboard.
// The active view is held as a number: from 1 for window views, CommandId for CommandView, NagId for NagView, 0 for none.

namespace LiderEditor;

static class EditorCore
{
    public const int CommandId = -1;
    public const int NagId = -2;
    const int NoView = -1000;

    public static bool Booted = false;
    public static readonly Dictionary<int, DocView> Views = [];
    static int nextView = 0;
    public static readonly List<Doc> Docs = [];
    public static int Active = 0;
    public static int LastActive = 0;
    static int nextActive = NoView;
    // TODO(tcs): a field cannot start with a call: set it in Init(), or let CommandView be made with new
    public static CommandView Command = CommandView.Make();
    public static NagView Nag = new NagView { };
    // Views of docs opened by commands (Ctrl+N, Ctrl+O, Ctrl+P) that lider has not yet put into windows
    public static readonly List<int> Opened = [];
    // Views of files the user chose to delete
    public static readonly List<int> Deleted = [];
    // Whether something somewhere needs redrawing
    public static bool Redraw = false;
    public static string LastError = "";
    // Size of things newly opened by the command view and others (the last drawn size)
    public static float RootW = 800;
    public static float RootH = 600;
    // Modifier keys held down
    public static bool Ctrl = false;
    public static bool Shift = false;
    public static bool Alt = false;
    public static bool AltGr = false;
    // Whether the text contains composing text from the OS or jamo
    public static bool ImeEditing = false;
    // Whether the previous key became a command (the character typed by that key is discarded)
    public static bool DidKeymap = false;
    // Cut and paste (per selection, and the whole text)
    public static string Clipboard = "";
    public static List<string> CursorClipboard = [];
    public static List<bool> CursorClipboardWholeLine = [];
    public static string CursorClipboardFull = "";
    public static readonly List<string> PreviousFind = [];
    public static readonly List<string> PreviousReplace = [];
    public static readonly List<string> VisitedFiles = [];

    public static void Boot()
    {
        if (Booted)
            return;
        Booted = true;
        Paths.Init();
        Keymap.Init();
    }

    public static void Error(string message)
    {
        LastError = message;
    }

    public static bool IsActive(DocView v)
    {
        if (v.Bar)
            return Active == CommandId;
        return Active == v.Id && Active > 0;
    }

    // The DocView that receives input (including the CommandView input field)
    public static DocView? ActiveDocView()
    {
        if (Active == CommandId)
            return Command.View;
        if (Active > 0 && Views.GetOrNull(Active) is { } v)
            return v;
        return null;
    }

    // DocView of the window that receives input (not including CommandView)
    public static DocView? ActiveWindowView()
    {
        if (Active > 0 && Views.GetOrNull(Active) is { } v)
            return v;
        return null;
    }

    public static DocView? ViewOf(int id)
    {
        if (id > 0 && Views.GetOrNull(id) is { } v)
            return v;
        return null;
    }

    public static void SetActive(int view)
    {
        // Commits the composing text to the current view
        if (Ime.Composing)
            Ime.Commit();
        else if (ImeEditing)
            Ime.OnTextEditing("", 0, 0);
        if (view == Active)
            return;
        if (Active == NagId && Nag.ForceFocus)
        {
            nextActive = view;
            return;
        }
        nextActive = NoView;
        if (ViewOf(view) is { } v && v.Doc.Filename is { } filename)
            SetVisited(filename);
        LastActive = Active;
        Active = view;
    }

    // View to return to when NagView closes
    public static void RestoreActive()
    {
        SetActive(nextActive != NoView ? nextActive : LastActive);
    }

    static void SetVisited(string filename)
    {
        VisitedFiles.Remove(filename);
        VisitedFiles.Insert(0, filename);
    }

    // Doc of file, a full path (the open one if any, otherwise reads it; a new unnamed doc if the name is null)
    public static Doc OpenDoc(string? filenameOrNull)
    {
        var newFile = filenameOrNull is not { } f || !Paths.Exists(f);
        string? absOrNull = null;
        if (filenameOrNull is { } filename)
        {
            var abs = Paths.Normalize(filename);
            absOrNull = abs;
            filenameOrNull = Paths.ToProject(abs);
            foreach (var d in Docs)
                if (d.AbsFilename != null && d.AbsFilename == abs)
                    return d;
        }
        var doc = Doc.Open(filenameOrNull, absOrNull, newFile);
        Docs.Add(doc);
        return doc;
    }

    public static int AddView(Doc doc)
    {
        var view = new DocView { Doc = doc, Bar = false };
        view.SizeX = RootW;
        view.SizeY = RootH;
        nextView++;
        view.Id = nextView;
        Views[nextView] = view;
        return nextView;
    }

    // Turns docs opened by commands into window views and passes them to lider
    public static void OpenDocView(Doc doc)
    {
        var id = AddView(doc);
        Opened.Add(id);
        EditorHost.Focus(id);
    }

    public static void UpdateViews()
    {
        Command.Update();
        Nag.Update();
        foreach (var (key, value) in Views.Pairs())
            value.Update();
    }

    // A key was pressed. true if it became a command
    public static void KeyPressed(string key)
    {
        var res = false;
        // If there is composing text, the key is used for the composition
        if (!ImeEditing)
            res = Keymap.OnKeyPressed(key);
        else
            _ = Keymap.TrackModifier(key, true);
        DidKeymap = res;
        Redraw = true;
        UpdateViews();
    }

    public static void KeyReleased(string key)
    {
        Keymap.OnKeyReleased(key);
        DidKeymap = false;
        Redraw = true;
        UpdateViews();
    }

    public static void TextInput(string text)
    {
        if (DidKeymap)
        {
            DidKeymap = false;
            return;
        }
        InsertText(text);
    }

    // Inserts typed text into the active view (ignores the previous key)
    public static void InsertText(string text)
    {
        if (Active == NagId)
            Nag.OnTextInput(text);
        else
            if (ActiveDocView() is { } activeDocView) activeDocView.Doc.TextInput(text);
        DidKeymap = false;
        Redraw = true;
        UpdateViews();
    }

    public static void AddPreviousFind(List<string> list, string text)
    {
        list.Remove(text);
        list.Insert(0, text);
    }
}
