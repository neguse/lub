// lider state: the list of target files, open Documents, the windows arranged on the code screen and which one has focus, and whether it is taking input.
// Editing keys and characters go to the editor view of the focused window (the editor keymap does editing, selection, undo, and search).
using Lub;
using LiderEditor;

namespace LiderCore;

// The place before a jump
class Place
{
    public string Path = "";
    public required int Line;
    public required int Col;
}

class Workspace
{
    public string Root = ".";
    // .cs files under Root (in ordinal order of path)
    public List<string> Files = [];
    // List of image and sound files
    public List<string> AssetFiles = [];
    // Copies files changed outside into windows that are not being edited (the version formatted after saving on the web)
    public bool FollowDisk = false;
    // Drafts of unsaved text
    public Drafts? Drafts = null;
    // Image or sound file shown on the panel ("" to show none)
    public string ShownAsset = "";
    // Tick rescans every this many seconds to pick up added and deleted files
    public const float RescanSeconds = 2;
    float sinceScan = 0;
    // The open files, also those whose tab was closed: their unsaved text remains
    public List<Document> Docs = [];
    // What the keys and the mouse edit in the code windows
    public Editor Editor = new Editor { };
    // Screen that arranges the code windows: in a single horizontal row (Strip) on a cylinder of radius Space.R around the viewer. The center of the first window is at angle 0
    public Screen CodeScreen = new Screen
    {
        Name = "code",
        Shape = ScreenShape.Cylinder,
        Anchor = ScreenAnchor.World,
        Position = new Vec3(0, 0, Space.R),
        Layout = new Strip { },
        Movable = true,
    };
    // The screens placed in space, CodeScreen among them (Lider puts them in).
    // Flat screens fixed to the view are drawn first by ScreenView, and the code panels and boards are drawn in front of them by DrawScene
    public List<Screen> Screens = [];
    // Screen where newly opened code windows go (CodeScreen if null)
    public Screen? Home = null;
    // Newly opened code windows go before this window on Home (at the end if null or not on Home)
    public Window? HomeBefore = null;

    // Code windows (content is Code). A copy collected in Screens order, and in arrangement order within each screen.
    // To change the order, change Windows of the screen holding the window (ScreenOf)
    public List<Window> Windows()
    {
        List<Window> found = [];
        foreach (var screen in Screens)
            foreach (var window in CodeWindows(screen))
                found.Add(window);
        return found;
    }

    // Screen holding window (null if none)
    public Screen? ScreenOf(Window window) => Screens.FirstOrNull(screen => screen.Windows.Contains(window));

    // The GameView window placed in Space (not in any Screen's arrangement; null if none is placed).
    // A game placed in Space appears as a scene, not as a picture. Only one can be placed
    public Window? InSpace = null;
    // The Screen to return to from Space, and the position in its arrangement
    Screen? spaceFrom = null;
    int spaceAt = 0;

    // Removes the GameView window from its Screen's arrangement and places it in Space. Whatever was placed before goes back to its original Screen
    public void PutInSpace(Window window)
    {
        if (window == InSpace || window.Content is not GameView)
            return;
        TakeFromSpace();
        if (ScreenOf(window) is not { } screen)
            return;
        spaceFrom = screen;
        spaceAt = screen.Windows.IndexOrNull(item => item == window) ?? 0;
        screen.Windows.Remove(window);
        window.Position = null;
        window.ViewportRect = null;
        window.ContentRect = null;
        InSpace = window;
    }

    // Returns the window placed in Space to the arrangement of its original Screen (to the first Screen if that Screen no longer exists)
    public void TakeFromSpace()
    {
        if (InSpace is not { } window)
            return;
        InSpace = null;
        var screen = Screens.FirstOrNull(s => s == spaceFrom) ?? Screens.FirstOrNull(s => true);
        window.ViewportRect = null;
        window.ContentRect = null;
        if (screen is { } s)
            s.Windows.Insert(Math.Min(spaceAt, s.Windows.Count), window);
    }

    // Takes window out of the order of its screen
    public void TakeOut(Window window)
    {
        if (ScreenOf(window) is { } screen)
            screen.Windows.Remove(window);
    }

    // Moves window to the end of screen's arrangement (removing it from the previous screen). The layout rule of the destination decides its position again
    public void MoveTo(Window window, Screen screen)
    {
        TakeOut(window);
        window.Position = null;
        window.ViewportRect = null;
        window.ContentRect = null;
        screen.Windows.Add(window);
    }
    // The focused Code window (while focus is on a window with other content, the one that last had focus)
    public Window? FocusWindow = null;
    // The focused window whose content is not Code (null while focus is on Code)
    Window? other = null;
    // The window that receives keyboard input (null if no window does)
    public Window? Focused() => other ?? FocusWindow;
    // Whether focus is on the game picture window (the keyboard belongs to the game meanwhile)
    public bool OnGame() => other is { } window && window.Content is GameView;

    // Moves focus to window
    public void FocusTo(Window window)
    {
        if (window.Content is Code)
        {
            FocusWindow = window;
            other = null;
        }
        else
            other = window;
    }

    // Returns focus to the Code window (if there is no Code window, no window gets it)
    public void FocusCode()
    {
        other = null;
    }
    public Document? Focus() => FocusWindow is { } window ? window.Code().Doc() : null;
    // Focus moves to the window being looked at once it has been looked at for LookSeconds with no typing for QuietSeconds during that time
    // (glancing aside while typing does not move it)
    public const float LookSeconds = 0.35f;
    public const float QuietSeconds = 0.5f;
    Window? looked = null;
    float lookedFor = 0;
    float sinceKey = QuietSeconds;
    public TraceLog Trace = new TraceLog { };
    // Keys held down (lub's KeyDown also delivers auto-repeat while held, so this separates the initial press)
    Dictionary<Key, bool> held = [];

    // Works on the files below root
    public void OpenFolder(string root)
    {
        Root = root;
        // lider does not see the working directory, so what is typed of a path begins there
        Editor.ProjectDir = root;
        FollowDisk = Options.FollowDisk;
        Drafts = Options.Drafts != "" ? new Drafts { Dir = Options.Drafts } : null;
        Rescan();
    }

    public void Rescan()
    {
        List<string> files = [];
        AssetFiles = [];
        Walk(Root, files, 0);
        if (!AssetFiles.Contains(ShownAsset))
            ShownAsset = "";
        Files = files.OrderBy(path => path);
    }

    // Called every frame while lider is shown
    public void Tick(float dt)
    {
        TakeDeleted();
        if (FollowDisk)
            foreach (var doc in Docs)
                doc.View.Doc.FollowDisk();
        if (Drafts is { } drafts)
            drafts.Tick(this, dt);
        sinceKey += dt;
        sinceScan += dt;
        if (sinceScan < RescanSeconds)
            return;
        sinceScan = 0;
        Rescan();
    }

    // Like the dotnet default, does not descend into bin / obj or directories starting with '.'
    void Walk(string dir, List<string> files, int depth)
    {
        if (depth > 8)
            return;
        foreach (var e in Io.ListDirectory(dir) ?? [])
        {
            if (e.Name.StartsWith("."))
                continue;
            var path = dir == "." ? e.Name : $"{dir}/{e.Name}";
            if (e.Kind == IoKind.Directory)
            {
                if (e.Name != "bin" && e.Name != "obj")
                    Walk(path, files, depth + 1);
            }
            else if (e.Name.EndsWith(".cs"))
            {
                files.Add(path);
            }
            else if (AssetView.IsAsset(e.Name))
            {
                AssetFiles.Add(path);
            }
        }
    }

    // The file at path, which is read if it is not open yet ("" for a new file without a name)
    public Document Open(string path)
    {
        if (DocAt(path) is { } open)
            return open;
        var doc = Document.Make(path, Editor.Open(path));
        Docs.Add(doc);
        return doc;
    }

    // The open file with this path (null if it is not open)
    public Document? DocAt(string path) => path == "" ? null : Docs.FirstOrNull(doc => doc.Path == path);

    // Path of a file directly under Root (written the same way as Walk)
    public string PathOf(string name)
    {
        return Root == "." ? name : $"{Root}/{name}";
    }

    // Creates a file with only a type declaration and opens it in a window
    public void Create(string path, string typeName)
    {
        _ = Io.SaveText(path, $"class {typeName}\n{{\n}}\n");
        Rescan();
        FocusOn(path);
    }

    // Asks whether to delete the file shown on the panel or the file of the focused window. Without a code window there is nothing to ask in
    public void AskDeleteFocus()
    {
        if (FocusWindow is not { } window)
            return;
        var view = window.Code().View();
        var path = ShownAsset != "" ? ShownAsset : view.Doc.Path;
        if (path != "")
            Editor.AskDelete(path, view);
    }

    // Cleans up the windows and Documents of files the user chose to delete
    void TakeDeleted()
    {
        if (Editor.Deleted.Count == 0)
            return;
        foreach (var path in Editor.Deleted)
        {
            if (Docs.FirstOrNull(doc => doc.View.Doc.Path == path) is not { } doc)
                continue;
            CloseTabOf(doc);
            Docs.Remove(doc);
            Editor.Close(doc.View);
            if (Drafts is { } drafts)
                drafts.Forget(this, doc.Path);
        }
        Editor.Deleted.Clear();
        Rescan();
    }

    // Lets the editor follow the focus, and the open files their text and their saves.
    // When an unnamed file was saved with a name, uses that file's path
    public void Sync()
    {
        TakeOpened();
        if (FocusWindow is { } window)
        {
            var view = window.Code().View();
            view.SizeX = window.PxW;
            view.SizeY = window.PxH;
            Editor.Focus(view);
        }
        Editor.Step();
        foreach (var doc in Docs)
        {
            if (doc.View != Editor.Window)
                doc.View.Step(false);
            doc.Sync();
        }
        var named = Docs.Where(doc => doc.Path == "" && doc.View.Doc.Path != "");
        // The new file is not in the list yet, so rescans before using the path from the list
        if (named.Count > 0)
            Rescan();
        foreach (var doc in named)
            doc.Path = Resolve(doc.View.Doc.Path) ?? doc.View.Doc.Path;
    }

    // The game took in saved source. started tells whether it started over with it, notes what it could not keep
    public void Reloaded(bool started, List<string> notes)
    {
        ReloadNotes = notes;
        InitChanged = [];
        foreach (var doc in Docs)
            foreach (var name in doc.Reloaded())
                if (!started)
                    InitChanged.Add(name);
        ErrorsVersion++;
        TakeErrors([]);
    }

    // Fields whose initial value changed with the last reload ("Type.Field"): the running objects keep the value they had
    public List<string> InitChanged = [];
    // Values that did not go through the last reload, in the words of lub: "WHERE: WHY, so it has its initial value again"
    public List<string> ReloadNotes = [];

    // Errors of the build of the last saved version. The paths are those of the list.
    // ErrorsVersion goes up every time Errors, InitChanged or ReloadNotes changes
    public List<BuildError> Errors = [];
    public int ErrorsVersion = 0;
    // Number of builds that failed, and number of times the errors were gone after that
    public int Failures = 0;
    public int Fixed = 0;
    // Number of jumps to another place by search or history
    public int Jumps = 0;

    // The build of the saved version gave these errors (none if it passed)
    public void TakeErrors(List<BuildError> errors)
    {
        if (errors.Count == 0 && Errors.Count == 0)
            return;
        if (errors.Count == 0)
            Fixed++;
        else
            Failures++;
        Errors = errors.Select(error => error with { Path = Resolve(error.Path) ?? error.Path });
        ErrorsVersion++;
    }

    // The error after the one on the cursor line in the list (the first after the last; the first if none is on the cursor line). Errors in files not in the list are skipped
    public BuildError? NextError()
    {
        var places = Errors.Where(error => error.Line > 0 && Files.Contains(error.Path));
        if (places.Count == 0)
            return null;
        if (Here() is { } here && places.IndexOrNull(error => error.Path == here.Path && error.Line == here.Line + 1) is { } at)
            return places[(at + 1) % places.Count];
        return places[0];
    }

    // Errors of the file at path
    public List<BuildError> ErrorsIn(string path) => Errors.Where(error => error.Path == path);

    // Shows the tab of path and moves focus to it (if there is no tab, opens it and adds it to the tabs of the focused window)
    public void FocusOn(string path)
    {
        Show(Open(path));
    }

    // Shows the tab of doc and moves focus to it (if there is no tab, adds it to the right of the current tab of the focused window; creates a window if there is none)
    public void Show(Document doc)
    {
        if (WindowOf(doc) is { } window)
        {
            window.Code().Tab = window.Code().Tabs.IndexOrNull(tab => tab == doc) ?? 0;
            FocusWindow = window;
            return;
        }
        if (FocusWindow is not { } focusWindow)
        {
            var home = Home ?? CodeScreen;
            AddWindow(new Window { Content = Code.Make(doc) }, home, home.Windows.IndexOrNull(window => window == HomeBefore) ?? home.Windows.Count);
            return;
        }
        focusWindow.Code().Tabs.Insert(focusWindow.Code().Tab + 1, doc);
        focusWindow.Code().Tab++;
    }

    // Adds the window at position at in screen's arrangement and moves focus to it
    void AddWindow(Window window, Screen screen, int at)
    {
        screen.Windows.Insert(at, window);
        FocusWindow = window;
    }

    // In the focused window, shows the tab by steps away (wrapping from one end to the other)
    public void NextTab(int by)
    {
        if (FocusWindow is { } window)
            window.Code().Tab = (window.Code().Tab + by + window.Code().Tabs.Count) % window.Code().Tabs.Count;
    }

    // Moves the current tab of the focused window to the neighboring window on the by side (1 or -1) (creates a new window at the end).
    // Closes a window that becomes empty
    public void MoveTab(int by)
    {
        if (FocusWindow is not { } from || ScreenOf(from) is not { } screen)
            return;
        // Arrangement of the code windows within the same screen
        var row = CodeWindows(screen);
        var at = (row.IndexOrNull(window => window == from) ?? 0) + by;
        var outside = at < 0 || at >= row.Count;
        if (from.Code().Tabs.Count == 1 && outside)
            return;
        var doc = from.Code().Doc();
        RemoveTab(from, from.Code().Tab);
        if (outside)
        {
            var end = screen.Windows.IndexOrNull(window => window == row[at < 0 ? 0 : row.Count - 1]) ?? 0;
            AddWindow(new Window { Content = Code.Make(doc) }, screen, at < 0 ? end : end + 1);
            return;
        }
        var to = row[at];
        if (from.Code().Tabs.Count == 0)
            screen.Windows.Remove(from);
        to.Code().Tabs.Insert(to.Code().Tab + 1, doc);
        to.Code().Tab++;
        FocusWindow = to;
    }

    // Closes the current tab of the focused window
    public void CloseFocusedTab()
    {
        if (FocusWindow is { } focusWindow)
            CloseTab(focusWindow, focusWindow.Code().Tab);
    }

    // Closes the tab of doc (does nothing if it has none)
    public void CloseTabOf(Document doc)
    {
        if (WindowOf(doc) is { } window && window.Code().Tabs.IndexOrNull(tab => tab == doc) is { } at)
            CloseTab(window, at);
    }

    // Closes tab i of the window (Doc keeps the view, so unsaved text remains). Also closes the window if it is the last tab
    public void CloseTab(Window window, int i)
    {
        if (i < 0 || i >= window.Code().Tabs.Count)
            return;
        if (window.Code().Tabs.Count == 1)
        {
            Close(window);
            return;
        }
        RemoveTab(window, i);
    }

    // Removes the tab (if it is the current tab, shows the one to its right, or to its left if there is none)
    static void RemoveTab(Window window, int i)
    {
        window.Code().Tabs.RemoveAt(i);
        if (window.Code().Tab > i || window.Code().Tab == window.Code().Tabs.Count)
            window.Code().Tab = Math.Max(0, window.Code().Tab - 1);
    }

    // Places before jumps (newest last)
    public List<Place> History = [];
    const int MaxHistory = 100;

    // Cursor position of the focused window
    public Place? Here() => Focus() is { } doc && doc.Path != "" ? new Place { Path = doc.Path, Line = doc.Line(), Col = doc.Col() } : null;

    // Remembers the place before a jump
    public void Remember(Place? from)
    {
        if (from is not { } place)
            return;
        if (History.Count == MaxHistory)
            History.RemoveAt(0);
        History.Add(place);
    }

    // Goes back to a remembered place (reopens the window if it was closed)
    public void Back()
    {
        if (History.Count == 0)
            return;
        var place = History[History.Count - 1];
        History.RemoveAt(History.Count - 1);
        FocusOn(place.Path);
        if (Focus() is not { } focus)
            return;
        focus.MoveTo(place.Line, place.Col);
        Jumps++;
        focus.View.ScrollToTop(Math.Max(1, place.Line + 1 - ContextLines));
    }

    // Number of lines shown above the destination line of a jump
    public const int ContextLines = 5;

    // Arranges the windows (by the layout rule of the code screen).
    // The grabbed window (held) keeps following the pointed position, and the order swaps when it passes the center of a neighboring window
    public void Arrange(Window? held)
    {
        foreach (var screen in Screens)
        {
            screen.Held = screen.Windows.FirstOrNull(window => window == held);
            screen.Arrange();
        }
    }

    // Code windows on screen (in arrangement order)
    static List<Window> CodeWindows(Screen screen) => screen.Windows.Where(window => window.Content is Code);

    // Moves focus to the window by steps away (stops at the ends)
    public void FocusBy(int by)
    {
        var windows = Windows();
        if (windows.IndexOrNull(window => window == FocusWindow) is { } at && at + by >= 0 && at + by < windows.Count)
            FocusWindow = windows[at + by];
    }

    // Moves the focused window by steps within the arrangement (stops at the ends)
    public void MoveFocus(int by)
    {
        if (FocusWindow is not { } from || ScreenOf(from) is not { } screen)
            return;
        // Swaps with the neighboring code window within the same screen
        var row = CodeWindows(screen);
        var at = row.IndexOrNull(window => window == from) ?? 0;
        if (at + by < 0 || at + by >= row.Count)
            return;
        var to = row[at + by];
        var a = screen.Windows.IndexOrNull(window => window == from) ?? 0;
        var b = screen.Windows.IndexOrNull(window => window == to) ?? 0;
        screen.Windows[a] = to;
        screen.Windows[b] = from;
    }

    // Moves focus to the n-th window from the left (from 0)
    public void FocusNth(int n)
    {
        if (n >= 0 && n < Windows().Count)
            FocusWindow = Windows()[n];
    }

    // Closes the window with all its tabs (Doc keeps the view, so unsaved text remains).
    // If the window had focus, moves focus to the one to its right (or to its left if there is none)
    public void Close(Window window)
    {
        if (Windows().IndexOrNull(item => item == window) is not { } at)
            return;
        TakeOut(window);
        var rest = Windows();
        if (window == FocusWindow)
            FocusWindow = rest.Count > 0 ? rest[Math.Min(at, rest.Count - 1)] : null;
    }

    // Name of the current tab shown in the window title (path from Root and the unsaved mark)
    public string Title(Window window) => TabTitle(window.Code().Doc());

    // Names of the tabs listed in the window title
    public List<string> TabTitles(Window window) => window.Code().Tabs.Select(doc => TabTitle(doc));

    string TabTitle(Document doc)
    {
        var path = doc.Path == "" ? "untitled" : Relative(doc.Path);
        return doc.Dirty() ? $"{path} *" : path;
    }

    // Path from Root
    public string Relative(string path)
    {
        return path.StartsWith($"{Root}/") ? path.Slice(Root.ByteCount() + 1) : path;
    }

    // Window holding the tab of doc
    public Window? WindowOf(Document doc) => Windows().FirstOrNull(window => window.Code().Tabs.Contains(doc));

    // Passes the window currently being looked at (gaze or pointed position; null if none) every frame
    public void Look(Window? window, float dt)
    {
        if (window != looked)
        {
            looked = window;
            lookedFor = 0;
            return;
        }
        lookedFor += dt;
        if (window != null && window != FocusWindow && lookedFor >= LookSeconds && sinceKey >= QuietSeconds)
            FocusWindow = window;
    }

    // The file in the list that is the same as path (chosen by TraceLog.Match)
    public string? Resolve(string path)
    {
        return TraceLog.Match(path, Files);
    }

    // Remembers key presses and releases; true for a KeyDown (repeat) that arrived while the key was held
    public bool Repeated(Key key, bool down)
    {
        var was = held.GetOrNull(key) ?? false;
        held[key] = down;
        return down && was;
    }

    // Tells the editor which modifier keys are held (KeyDownEvent.Mods), also while lider does not take the keys: one that is released then would stay held
    public void SetMods(long mods)
    {
        Editor.SetMods(new Mods((mods & KeyMods.Ctrl) != 0, (mods & KeyMods.Shift) != 0, (mods & KeyMods.Alt) != 0));
    }

    // Types as a key in the US layout, with only the commands of the editor
    public bool UsKey(Key key, bool down) => Type(key, down, UsLayout.Code(key, Editor.Mods.Shift), UsLayout.Code(key, false), name => Editor.Run(name));

    // Passes key to the editor view of the focused window, and also passes the character for printable keys (not while Ctrl is held).
    // typed and plain are the parts of the same names of KeyDownEvent.
    // Keys become commands through the table (Keymap), which run runs by name (false if the command does not apply), and characters that did not become commands go into the focused Code.
    // true if the key was handled
    public bool Type(Key key, bool down, int typed, int plain, Func<string, bool> run)
    {
        // Modifier key state comes through SetMods (lub knows which physical keys are modifier keys)
        if (key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt)
            return true;
        if (down && key == Key.Escape && ShownAsset != "" && !Editor.Modal())
        {
            ShownAsset = "";
            return true;
        }
        if (!down)
            return true;
        sinceKey = 0;
        // While focus is not on Code, removes the editor's focus so the commands inside the editor do not take effect
        var doc = other == null ? Focus() : null;
        if (doc is { } focused)
            Editor.Focus(focused.View);
        else
            Editor.Blur();
        var used = Keymap.NameOf(key, plain) is { } name && Editor.Key(name, run);
        if (!used && doc != null && !Editor.Mods.Ctrl && typed != 0)
            Editor.Text(Texts.CharOf(typed));
        if (doc is { } typedInto)
            typedInto.Sync();
        TakeOpened();
        return true;
    }

    // Shows the files that were opened by editor commands in tabs and moves focus to them
    void TakeOpened()
    {
        foreach (var path in Editor.Opened)
            FocusOn(path == "" ? "" : Resolve(path) ?? path);
        Editor.Opened.Clear();
    }
}
