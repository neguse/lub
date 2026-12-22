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
    public static readonly Metrics Metrics = new Metrics { };
    public static CommandView Command = new CommandView { View = new DocView { Doc = new Doc { SingleLine = true }, Metrics = new Metrics { }, Bar = true, SizeY = 0 } };
    public static NagView Nag = new NagView { };
    // Views of docs opened by commands (Ctrl+N, Ctrl+O, Ctrl+P) that lider has not yet put into windows
    public static readonly List<int> Opened = [];
    // Views of files the user chose to delete
    public static readonly List<int> Deleted = [];
    public static string LastError = "";
    // Size of things newly opened by the command view and others (the last drawn size)
    public static float RootW = 800;
    public static float RootH = 600;
    public static readonly Keymap Keymap = new Keymap { };
    public static Mods Mods = new Mods(false, false, false);
    // Where the button was pressed last (px within the view), for the commands of the mouse
    public static float PressX = 0;
    public static float PressY = 0;
    public static readonly Ime Ime = new Ime { };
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
        Command.View.Metrics = Metrics;
        Paths.Init();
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
        Commit();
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

    // The composition ends, and its text stays in the view
    public static void Commit()
    {
        if (Ime.Composing())
            Composed(Ime.Commit());
    }

    // The conversion took a key or text, and committed this text with it ("" if none): puts it and what is being composed now into the view
    public static void Composed(string committed)
    {
        if (ActiveDocView() is not { } view)
            return;
        if (committed != "")
        {
            view.Compose(null);
            view.Doc.TextInput(committed);
        }
        view.Compose(Ime.Preedit());
        UpdateViews();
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
    public static Doc OpenDoc(string? filename)
    {
        string? path = filename is { } f ? Paths.Normalize(f) : null;
        if (path != null && Docs.FirstOrNull(doc => doc.AbsFilename == path) is { } open)
            return open;
        var opened = path is { } p ? Doc.Open(Paths.ToProject(p), p, !Paths.Exists(p)) : Doc.Open(null, null, true);
        Docs.Add(opened);
        return opened;
    }

    public static int AddView(Doc doc)
    {
        nextView++;
        Views[nextView] = new DocView { Id = nextView, Doc = doc, Metrics = Metrics, Bar = false, SizeX = RootW, SizeY = RootH };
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
        foreach (var (key, value) in Views.Pairs())
            value.Update(IsActive(value));
    }

    // A key was pressed. run runs the command of a name, and tells whether it applied
    public static void KeyPressed(string key, Func<string, bool> run)
    {
        // If there is composing text, the key is used for the composition
        DidKeymap = !Ime.Composing() && Keymap.Perform(Mods.Stroke(key), run);
        UpdateViews();
    }

    public static void KeyReleased()
    {
        DidKeymap = false;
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
        else if (ActiveDocView() is { } view)
            view.Doc.TextInput(text);
        DidKeymap = false;
        UpdateViews();
    }

    public static void AddPreviousFind(List<string> list, string text)
    {
        list.Remove(text);
        list.Insert(0, text);
    }
}
