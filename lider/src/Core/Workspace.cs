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
    public required string Root;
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
    public Dictionary<string, Document> Docs = [];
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
    // Screens that can hold code windows (only CodeScreen at first; Lider adds the other screens)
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
    public bool Shift = false;
    public bool Ctrl = false;
    public bool Alt = false;
    // Keys held down (lub's KeyDown also delivers auto-repeat while held, so this separates the initial press)
    Dictionary<Key, bool> held = [];

    public static Workspace Make(string root)
    {
        var workspace = new Workspace
        {
            Root = root,
            FollowDisk = Options.FollowDisk,
            Drafts = Options.Drafts != "" ? new Drafts { Dir = Options.Drafts } : null,
        };
        workspace.Screens.Add(workspace.CodeScreen);
        workspace.Rescan();
        return workspace;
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
            foreach (var (_, doc) in Docs.Pairs())
                EditorHost.FollowDisk(doc.Id);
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

    public Document? Open(string path)
    {
        if (Docs.GetOrNull(path) is { } open)
            return open;
        if (Document.Open(path) is not { } doc)
            return null;
        Docs[path] = doc;
        return doc;
    }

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

    // Asks whether to delete the file shown on the panel or the file of the focused window
    public void AskDeleteFocus()
    {
        if (ShownAsset != "")
            EditorHost.AskDeleteFile(ShownAsset);
        else if (FocusWindow is { } focusWindow)
            EditorHost.AskDelete(focusWindow.Code().ViewId());
    }

    // Cleans up the windows and Documents of files the user chose to delete
    void TakeDeleted()
    {
        for (var id = EditorHost.TakeDeleted(); id != 0; id = EditorHost.TakeDeleted())
        {
            Rescan();
            foreach (var (path, doc) in Docs.Pairs())
            {
                if (doc.Id != id)
                    continue;
                CloseTabOf(doc);
                Docs.Remove(path);
                EditorHost.Close(id);
                if (Drafts is { } drafts)
                    drafts.Forget(this, path);
                Rescan();
            }
        }
    }

    // Makes open Documents pick up text changes and saves from the editor.
    // When an unnamed doc is saved with a name, uses that file's path
    public void Sync()
    {
        List<string> named = [];
        foreach (var (key, doc) in Docs.Pairs())
        {
            doc.Sync();
            if (doc.Path == "" && EditorHost.Path(doc.Id) != "")
                named.Add(key);
        }
        // The new file is not in the list yet, so rescans before using the path from the list
        if (named.Count > 0)
            Rescan();
        foreach (var key in named)
        {
            var doc = Docs[key];
            var full = EditorHost.Path(doc.Id);
            doc.Path = Resolve(full) ?? full;
            Docs.Remove(key);
            Docs[doc.Path] = doc;
        }
    }

    // The game took in saved source. started tells whether it started over with it
    public void Reloaded(bool started)
    {
        InitChanged = [];
        foreach (var (_, doc) in Docs.Pairs())
            foreach (var name in doc.Reloaded())
                if (!started)
                    InitChanged.Add(name);
        ErrorsVersion++;
        TakeErrors([]);
    }

    // Fields whose initial value changed with the last reload ("Type.Field"): the running objects keep the value they had
    public List<string> InitChanged = [];

    // Errors of the build of the last saved version. The paths are those of the list.
    // ErrorsVersion goes up every time Errors or InitChanged changes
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
        if (Open(path) is { } doc)
            Show(doc);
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
        EditorHost.ScrollToLine(focus.Id, Math.Max(1, place.Line + 1 - ContextLines));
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
        return EditorHost.Dirty(doc.Id) ? $"{path} *" : path;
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

    // Receives the pressed modifier keys (KeyDownEvent.Mods) and passes the changes to the editor.
    // Passes them even while not taking input (hiding while a key is held and then releasing it would leave it held)
    public void SetMods(long mods)
    {
        Shift = SetMod(Shift, (mods & KeyMods.Shift) != 0, Key.LeftShift);
        Ctrl = SetMod(Ctrl, (mods & KeyMods.Ctrl) != 0, Key.LeftCtrl);
        Alt = SetMod(Alt, (mods & KeyMods.Alt) != 0, Key.LeftAlt);
    }

    static bool SetMod(bool was, bool now, Key key)
    {
        if (was != now && Document.Booted)
            EditorHost.EditorKey(key, now);
        return now;
    }

    // Types as a key in the US layout, with only the commands of the editor
    public bool UsKey(Key key, bool down) => Type(key, down, UsLayout.Code(key, Shift), UsLayout.Code(key, false), name => EditorHost.Run(name));

    // Passes key to the editor view of the focused window, and also passes the character for printable keys (not while Ctrl is held).
    // typed and plain are the parts of the same names of KeyDownEvent.
    // Keys become commands through the table (Keymap), which run runs by name (false if the command does not apply), and characters that did not become commands go into the focused Code.
    // true if the key was handled
    public bool Type(Key key, bool down, int typed, int plain, Func<string, bool> run)
    {
        // Modifier key state comes through SetMods (lub knows which physical keys are modifier keys)
        if (key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt)
            return true;
        if (down && key == Key.Escape && ShownAsset != "" && !EditorHost.Modal())
        {
            ShownAsset = "";
            return true;
        }
        if (!Document.Booted)
            return false;
        if (down)
            sinceKey = 0;
        // While focus is not on Code, removes the editor's focus so the commands inside the editor do not take effect
        var doc = other == null ? Focus() : null;
        if (doc is { } focused)
            EditorHost.Focus(focused.Id);
        else
            EditorHost.Blur();
        EditorHost.OnKey(key, down, plain, run);
        if (doc != null && down && !Ctrl && typed != 0)
            EditorHost.Text(Texts.CharOf(typed));
        if (doc is { } typedInto)
            typedInto.Sync();
        TakeOpened();
        return true;
    }

    // Turns docs opened by editor commands into tabs and moves focus to them.
    // For a file that already has a tab, closes the opened view and shows that tab
    void TakeOpened()
    {
        for (var id = EditorHost.TakeOpened(); id != 0; id = EditorHost.TakeOpened())
        {
            var full = EditorHost.Path(id);
            var path = full == "" ? "" : (Resolve(full) ?? full);
            if (path != "" && Docs.ContainsKey(path))
            {
                EditorHost.Close(id);
                FocusOn(path);
                continue;
            }
            var doc = Document.Adopt(path, id);
            Docs[path != "" ? path : $"untitled:{id}"] = doc;
            Show(doc);
        }
    }
}
