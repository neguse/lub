// The lider entry point.
// lub edit runs it (lub edit Game.csproj); it opens and runs the game (Options.Game) in a separate VM (GameApp). It shows the game image on screen and draws the code space on top of it.
// Arrangements (which windows go on which screen, by which rule) can be recorded and restored by name (Arrangement).
// Two are built in: the game image on the left with the code panels on the right, and the code panels overlaid on the game image; at startup the side-by-side one is used. Alt+L switches to the next arrangement.
// The keyboard goes to the focused window, and the mouse goes to the window it points at.
// F1 moves focus between the game image and Code (while focus is on the game, the panels stay in place, faded). Focus also moves to a window you press.
// At startup only the game image is shown and focus is on the game (the command screen:hide switches to the game image only and back).
// Operations are named commands; key bindings live in Keymap, and commands can also be called by name from the Ctrl+P search.
// Key bindings can be changed with the command keys:set (pick a command, then the next key pressed is bound to it). Changes are written to a per-user file. The command keys:reset restores the defaults.
// Left click on a panel places the cursor. While the game is paused, left click on empty space opens the code that drew the game object, and middle click points at the game object even if code is in front of it.
// Panels are laid out in one horizontal row. In non-XR, right-drag on a panel reorders it (the wheel while dragging resizes it), and right-drag outside the panels moves the row.
// While Alt is held, screen outlines and name tags are shown. A movable screen is moved along its surface by right-dragging its tag, and nearer or farther with the wheel while dragging (the command screen:anchor switches between fixing it to the view and placing it in the world).
// Alt + arrow moves to the adjacent window, Alt + Shift + arrow reorders, and Alt + number moves to the panel with that number. In non-XR the view slides until the focused panel is visible.
// lider reads its font in data/ of its project, and the rest through its mounts: work/ (the game's directory, or the directory lider was started in),
// liderdata/ the user's data directory of lider (key bindings, kana-kanji learning data), and dict/ the kana-kanji dictionary (lub edit, src/vm_player.c).
// What it is told at start (the game, the file to open, ...) are its arguments (Options).
// Time: F5 pauses / resumes the game; while paused, F6 steps back 1 frame and F7 steps forward 1 frame. Shift+F5 recreates the game from the start.
// Ctrl+E jumps through the compile error lines in order.
// Alt+D shows the saved version and the draft version (compiled from the unsaved text) of the game side by side. Alt+D again goes back.
// While they are side by side, input goes to both games, and the command game:copy-to-draft copies the current state of the saved version into the draft version (DraftGame).
using Lub;
using Lubx;
using LiderCore;
using LiderEditor;

class Lider : IGame
{
    public static Workspace? Work = null;
    // Number of times OnReload was called (a sign that a reload chunk was applied)
    public static int Reloads = 0;
    static MonoText? text = null;
    // Glyphs for the panel body text (density → glyphs). Same column width and line height as text
    Dictionary<int, MonoText> panelTexts = [];
    XrAnchor anchor = new XrAnchor { };
    List<float> eyeVp = Lists.Repeat(0.0f, 16);
    // Horizontal position of the non-XR view (x on the plane). The target, and the focused panel at the time the target was set
    static readonly Spring viewX = new Spring { Value = 0 };
    static float viewTarget = 0;
    static Window? followed = null;
    // In non-XR, the screen area where the inspector and the focused panel are placed (px, top left is 0,0; Options --area).
    // If AreaW is 0, no area is set (panels have the default size and the view follows the focused panel)
    public static float AreaX = 0;
    public static float AreaY = 0;
    public static float AreaW = 0;
    public static float AreaH = 0;
    // Fraction of the area width used for the inspector
    const float AreaBoard = 0.34f;
    // When an area is set, the height aligned with the middle of the area. The middle of the height including the panel title
    static float AreaCenterY() => AreaW > 0 ? PanelView.TitleH * Space.FlatScale * 0.5f : 0;
    float followedAngle = 0;
    float followedScale = 0;
    float followedBoard = 0;
    float followedOld = 0;
    // Vertical field of view (degrees) outside VR.
    // Narrowing it with the wheel zooms in for reading
    static float fov = Space.FlatFov;
    static Mat4 lastVp = new Mat4(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    // Whether lastVp has been set (whether lider's elements have been drawn at least once)
    bool cameraSet = false;
    static int viewportW = 1;
    static int viewportH = 1;
    static readonly Dictionary<string, PanelView> panels = [];
    // Head direction in VR, and the left eye passed to Gfx.Pick
    static Ray gaze = new Ray(new Vec3(0, 0, 0), new Vec3(0, 0, 1));
    static XrView? lastEye = null;
    // Controllers: point with the right hand's aim, click with trigger, grab with grip (spread with both hands), scroll with the right stick, and step frames with the left stick while paused
    static readonly Grab grab = new Grab { };
    // Per hand (left 0, right 1): whether the trigger is pulled, the surface it points at, and the position on that surface
    List<bool> triggerDown = Lists.Repeat(false, 2);
    List<Screen?> aimScreen = [null, null];
    List<Vec2> aimAt = [new Vec2(0, 0), new Vec2(0, 0)];
    // The hand that is pressing (-1 if none). Only one hand can press at a time
    int activeHand = -1;
    // Panel where the left button or trigger was pressed (until release, selects up to the pointed position)
    static Window? pressed = null;
    bool rightGrip = false;
    bool leftGrip = false;
    float stepWait = 0;
    CylinderPoint? pointer = null;
    // Interaction feedback: panel visual motion, particles, and the light that flows when focus moves
    static readonly Dictionary<Window, WindowMotion> motions = [];
    static readonly Particles particles = new Particles { };
    static readonly List<Ring> rings = [];
    // Strength of sound and effects (command juice:cycle: 2 everything, 1 no sound, 0 also tones down effects)
    public static int Juice = 2;
    // Full-screen flash (decreases from 1 to 0; dark first, then bright)
    public static float Flash = 0;
    public static float LastLandAt = -100;
    static int seenFixed = 0;
    static int seenJumps = 0;
    // Seconds during which effects are shortened while saving repeatedly
    const float RepeatSeconds = 2;
    static Window? shownFocus = null;
    static float cometFrom = 0;
    static float cometTo = 0;
    static float cometY = 0;
    static float comet = 1;
    // Panel whose order or size was changed with Alt, and seconds to keep it lifted
    static Window? keyMoved = null;
    static float keyLift = 0;
    // Coldness of the space while paused (0 to 1), and the position of the dot on the bar of recorded frames
    public static float Cold = 0;
    Spring timeline = Stiff();
    static bool timelineShown = false;
    // Motion of typed characters settling into the surface
    public static readonly List<Landing> Landings = [];
    public static int ParticleCount() => particles.Live.Count;
    // While pointing at a game object and waiting for the Gfx.Pick result
    static bool pickPending = false;
    static float pickX = 0;
    static float pickY = 0;
    // Whether the inspected object is only pointed at rather than clicked
    static bool hoverPick = false;
    float hoverX = 0;
    float hoverY = 0;
    float hoverStill = 0;
    // Code that drew the pointed game object (innermost first)
    public static List<string> What = [];
    // Number of MainTex pixels per 1 unit of screen coordinates (CSS px on web)
    public static float PixelRatio = 1;
    // Inspector (Alt+I shows it and moves focus to it, or hides it if it has focus; the left hand's X also toggles it). Its content is the Inspector window, placed on the same screen as the code panels.
    // In the overlay arrangement it goes at the far left of the code screen; in the side-by-side arrangement, at the end of the backdrop screen
    public static readonly InspectView Inspector = new InspectView { };
    public static Window InspectWindow = new Window { Content = new Inspector { View = Inspector } };
    static bool TreeVisible() => Inspector.Shown && !ZenShown() && InspectWindow.Position != null;
    // Widens panels to the screen width, hides the left board, and dims the game. Not applied while focus is on the game (so the game can be played)
    public static bool Zen = false;
    static bool ZenShown() => Zen && Work is { } work && !work.OnGame();
    // Screens placed in space (the game image at the back, and the cylinder of code panels).
    // Flat screens fixed to the view are drawn first by ScreenView, and the code panels and boards are drawn in front of them by DrawScene
    public static readonly List<Screen> Screens = [];
    // On-screen keyboard (toggled with the command keyboard:toggle and the left hand's Y). Its content is the Osk window, first shown on the screen low in front (desk)
    // TODO(tcs): a field cannot start with a call: set it in Init(), or let Osk be made with new
    public static readonly Osk Keyboard = Osk.Make();
    OskView oskView = new OskView { };
    public static Window KeyboardWindow = new Window { Content = Keyboard };
    Screen desk = new Screen { Name = "desk" };
    // Scale of the on-screen keyboard (1 means the same pixel size as panel body text)
    const float OskScale = 0.75f;
    bool oskButton = false;
    // Backmost screen: exactly covers the field of view and shows the game image
    static Screen backdrop = new Screen { Name = "backdrop" };
    // Window showing the saved version of the game
    static Window gameWindow = new Window { Content = new GameView { } };
    // Window showing the draft version of the game (only while side by side)
    static Window? draftWindow = null;
    const float BackdropDistance = 10;
    // Opacity of what lider draws (moves toward GameOpacity while focus is on the game)
    public static float Opacity = 1;
    const float GameOpacity = 0.35f;
    bool inspectButton = false;
    // Radius of the boards shown in front (the running-version board, the band when an area is set)
    const float InspectR = Space.R - 0.12f;
    // Non-XR opens panels large, so the inspector text is made about the same size
    static float InspectScale() => Space.Flat ? 1.4f : 1;
    // Hints for the operations that currently apply to the pointed-at thing
    HintCard hintCard = new HintCard { };
    // Hint window and the screen it goes on (a flat screen fixed to the view; stacked in the bottom right corner)
    // TODO(tcs): HintWindow starts from other state: set it in Init()
    public Window HintWindow = new Window { Content = new Hints { Card = hintCard } };
    Screen hud = new Screen { Name = "hud" };
    // Search for files and declarations (Ctrl+P). Angle on the cylinder where the board goes, and the height of its top edge
    public static readonly Search Search = new Search { };
    SearchView searchView = new SearchView { };
    public static readonly AssetView AssetBoard = new AssetView { };
    // Current values shown on field declaration lines
    public static readonly FieldValues Fields = new FieldValues { };
    // Per-line load (shown in the panel's line column or tag, and in the load list on the inspector board)
    public static readonly LoadProfile Costs = new LoadProfile { };

    int fieldFrames = 0;
    // Interval for reloading declarations
    const int ScanFrames = 15;
    // Search and asset windows and the screen they go on (a flat screen fixed to the view; stacked downward from the middle of the top edge)
    public static Window SearchWindow = new Window { Content = Search };
    static Window assetWindow = new Window { Content = new Asset { View = AssetBoard } };
    Screen palette = new Screen { Name = "palette" };

    public void Init()
    {
        if (Options.Error != "")
        {
            Console.WriteLine($"lider: {Options.Error} (lider's arguments are at the top of lider/src/Core/Options.cs)");
            App.Quit(1);
            return;
        }
        if (Options.Width > 0)
            App.Config(new ConfigOptions { Width = Options.Width, Height = Options.Height });
        PixelRatio = Options.PixelRatio;
        Costs.Enabled = Options.Profile;
        GameApp.Open(Options.Game != "" ? Paths.Normalize(Options.Game) : "");
        backdrop = new Screen { Name = "backdrop", Position = new Vec3(0, 0, BackdropDistance) };
        draftWindow = null;
        DraftGame.Close();
        gameWindow = new Window { Content = new GameView { } };
        backdrop.Windows.Add(gameWindow);
        Screens.Clear();
        Screens.Add(backdrop);
        InspectWindow = new Window { Content = new Inspector { View = Inspector } };
        if (Options.AreaSet)
            SetArea(Options.AreaX, Options.AreaY, Options.AreaW, Options.AreaH);
        // Show the difference between the text and the running version inside the panel (inline) from the start (can be switched with the command code:diff-side)
        if (Options.InlineDiff)
            PanelView.SideBySide = false;
        // Record from startup, even when lider is not shown, so it can go back to frames before pausing.
        // While recording, the whole game state (statics and the objects reachable from them) is copied before each game step, so every frame is heavier by that much.
        // --rewind 0 disables recording
        Record(Options.Rewind);
        var work = Workspace.Make(Options.Root != "" ? Paths.Normalize(Options.Root) : GameDir());
        Work = work;
        // The editor's project is the code lider shows: lider does not see the working directory
        Paths.SetProjectDir(work.Root);
        Screens.Add(work.CodeScreen);
        palette = new Screen
        {
            Name = "palette",
            Position = new Vec3(0, 0, Space.R),
            Layout = new Stack { AlignX = 0, FromTop = true },
        };
        SearchWindow = new Window { Content = Search };
        assetWindow = new Window { Content = new Asset { View = AssetBoard } };
        Search.Window = SearchWindow;
        Screens.Add(palette);
        hud = new Screen { Name = "hud", Position = new Vec3(0, 0, Space.R), Layout = new Stack { } };
        HintWindow = new Window { Content = new Hints { Card = hintCard } };
        hud.Windows.Add(HintWindow);
        Screens.Add(hud);
        // Surface low in front where the on-screen keyboard goes (placed in the world)
        desk = new Screen
        {
            Name = "desk",
            Anchor = ScreenAnchor.World,
            Position = new Vec3(0, -0.3f, 1.1f),
            Size = new Vec2(1.4f, 0.42f),
            Layout = new Stack { AlignX = 0 },
        };
        KeyboardWindow = new Window { Content = Keyboard };
        Keyboard.Shown = false;
        Keyboard.Mods = 0;
        Screens.Add(desk);
        // Keep only one list of screens
        work.Screens = Screens;
        backdrop.Layout = new Even { };
        // At startup show only the game and put focus on the game (with --active, show everything from the start and put focus on Code)
        gameHeld = false;
        cameraSet = false;
        SetHidden(true);
        if (Options.Active)
            FocusCode();
        RegisterCommands();
        BuiltinArrangements(work);
        // At startup use the side-by-side arrangement
        _ = Arrange(SideBySide);
        if (work.Drafts is { } drafts) drafts.Restore(work);
        // If lider's VM was recreated (a change to lider's own static initializers), restore the panels from before the recreation
        if (Session.Restore(work, Sys.Seconds()))
            return;
        if (Options.Open != "")
            work.FocusOn(Options.Open);
    }

    // Called by lub before it recreates the VM and before it exits
    // TODO(tcs): this runs in the last frame now, before anything is drawn
    public void OnQuit()
    {
        if (Work is { } work)
            Session.Save(work, Sys.Seconds());
    }

    // Directory of the game (work if there is no game)
    static string GameDir()
    {
        var module = GameApp.Project;
        for (var i = module.ByteCount() - 1; i > 0; i--)
            if (module.ByteAt(i) == '/')
                return module.Slice(0, i);
        return module != "" ? "." : "work";
    }

    // The saved version got into the game (a reload was applied, or the game was recreated)
    public static void GameReloaded()
    {
        Reloads++;
        if (Work is { } work) work.Reloaded();
    }

    // The applied diff had changes that do not reach the running objects (called after GameReloaded)
    public static void GameReloadNotes(string notes)
    {
        if (Work is { } work) work.ReloadNotes(notes);
    }

    // Notices about changed initial values of fields declared in the panel's file that did not reach the running instances.
    // Fields whose declaration is not found go to the focused panel
    public static List<string> InitNotices(Workspace w, Window window)
    {
        List<string> notices = [];
        foreach (var name in w.InitChanged)
        {
            var itemOrNull = Search.Find(name);
            if (itemOrNull is { } item ? item.Path != window.Code().Doc().Path : window != w.FocusWindow)
                continue;
            notices.Add($"{(itemOrNull is { } itemNow ? $"{itemNow.Line + 1}: " : "")}{name} の初期値は動いている物に入りません (Shift+F5 で作り直すと入る)");
        }
        if (DraftGame.Notice != "" && window == w.FocusWindow)
            notices.Add(DraftGame.Notice);
        if (StateNotice != "" && window == w.FocusWindow)
            notices.Add(StateNotice);
        return notices;
    }

    // The saved version has a compile error and did not get into the game
    public static void GameBuildFailed(string errors)
    {
        if (Work is { } work) work.BuildFailed(errors);
    }

    // Sets the number of frames to record (--rewind; 0 disables recording)
    public static void Record(int frames)
    {
        GameApp.Keep(frames);
    }

    // Moves focus to the game image window (the keyboard reaches the game)
    public static void FocusGame()
    {
        if (Work is not { } work)
            return;
        work.FocusTo(gameWindow);
        if (Search.Shown)
            Search.Cancel(work);
    }

    // Moves focus to the Code window (hidden screens are shown)
    public static void FocusCode()
    {
        if (Work is not { } work)
            return;
        SetHidden(false);
        work.FocusCode();
    }

    // Whether only the game image is shown
    public static bool Hidden() => Work != null && hidden;
    static bool hidden = false;

    // Shows only the game image / restores. When switching to the game image only, moves focus to the game
    public static void SetHidden(bool hidden)
    {
        if (Work == null)
            return;
        Lider.hidden = hidden;
        PutAway();
        if (hidden)
            FocusGame();
    }

    // While hidden, show only the game image: screens without the game image are not shown, and on screens with the game image, other windows are put away.
    // Decided again every frame so it also applies to windows added while hidden
    static void PutAway()
    {
        foreach (var screen in Screens)
        {
            var game = HasGame(screen);
            screen.Shown = !hidden || game;
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            foreach (var window in screen.Windows)
                window.Away = hidden && game && !(window.Content is GameView);
        }
    }

    static bool HasGame(Screen screen)
    {
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        foreach (var window in screen.Windows)
            if (window.Content is GameView)
                return true;
        return false;
    }

    // Whether lider's drawing (windows other than the game image, search, hints) is shown
    static bool LiderShown(Workspace w)
    {
        return !hidden;
    }

    // Whether a mouse button was pressed on the game image and not released yet (until release, mouse input goes to the game)
    static bool gameHeld = false;

    // Whether mouse input at screen (x, y) belongs to the game.
    // While the game runs, it goes to the game unless it points at a lider element. While paused, lider takes it over the game image too (to inspect the code that drew it)
    static bool MouseForGame(Workspace w, float x, float y)
    {
        if (!LiderShown(w))
            return true;
        if (lastEye != null)
            return w.OnGame();
        if (gameHeld)
            return true;
        if (Paused() || pressed != null || sizing != null || grab.Holding() || HeldScreen != null)
            return false;
        return !OverLider(w, PointerRay(x, y));
    }

    // Whether the ray points at a lider element (a window, its title and edges, the search board)
    static bool OverLider(Workspace w, Ray ray)
    {
        return Search.Shown || OskUv(w, ray) != null || TagAt(w, ray) != null || OnSpaceTag(ray) || InspectAt(ray) != null || TitleAt(w, ray) != null || WindowAt(w, ray) != null
            || (!Zen && EdgeWindow(w, ray) != null);
    }

    // TODO(tcs): take the event apart with a switch over its kinds
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    public void OnEvent(InputEvent e)
    {
        if (Work is not { } w)
            return;
        // TODO(tcs): Kind of InputEvent is gone
        // TODO(tcs): Mods of InputEvent is gone
        if (e.Kind == EventKind.KeyDown || e.Kind == EventKind.KeyUp)
            w.SetMods(e.Mods);
        // TODO(tcs): Kind of InputEvent is gone
        // TODO(tcs): Key of InputEvent is gone
        var repeated = (e.Kind == EventKind.KeyDown || e.Kind == EventKind.KeyUp)
            && w.Repeated(e.Key, e.Kind == EventKind.KeyDown);
        // TODO(tcs): Kind of InputEvent is gone
        var key = e.Kind == EventKind.KeyDown || e.Kind == EventKind.KeyUp;
        // TODO(tcs): Kind of InputEvent is gone
        var mouse = e.Kind == EventKind.MouseButtonDown || e.Kind == EventKind.MouseButtonUp
            || e.Kind == EventKind.MouseMotion || e.Kind == EventKind.MouseWheel;
        // The keyboard goes to the focused window, the mouse to the pointed window, and everything else (gamepad etc.) to the game
        if (!key && !mouse)
        {
            SendGame(e);
            return;
        }
        if (key && w.OnGame())
        {
            // While focus is on the game, the only key lider takes is the one that brings focus back
            // TODO(tcs): Key of InputEvent is gone
            // TODO(tcs): Plain of InputEvent is gone
            var nameOrNull = Document.Booted ? EditorHost.NameOf(e.Key, e.Plain) : null;
            if (nameOrNull is { } name && Keymap.Binds(name, "focus:game"))
            {
                // TODO(tcs): Kind of InputEvent is gone
                if (e.Kind == EventKind.KeyDown && !repeated)
                    _ = CommandTable.Run("focus:game");
                return;
            }
            // Before the editor is started, the table cannot be looked up, so F1 brings focus back
            // TODO(tcs): Key of InputEvent is gone
            if (!Document.Booted && e.Key == Keys.F1)
            {
                // TODO(tcs): Kind of InputEvent is gone
                if (e.Kind == EventKind.KeyDown && !repeated)
                    FocusCode();
                return;
            }
            SendGame(e);
            return;
        }
        if (mouse)
        {
            // TODO(tcs): X of InputEvent is gone
            var x = e.X;
            // TODO(tcs): Y of InputEvent is gone
            var y = e.Y;
            // TODO(tcs): Kind of InputEvent is gone
            if (e.Kind == EventKind.MouseWheel)
                {
                    var mouse2 = Input.MousePos();
                    x = mouse2.X;
                    y = mouse2.Y;
                }
            // Where a press goes is decided by what it points at when it starts
            // TODO(tcs): Kind of InputEvent is gone
            if (e.Kind == EventKind.MouseButtonDown)
                gameHeld = false;
            var forGame = MouseForGame(w, x, y);
            // TODO(tcs): Kind of InputEvent is gone
            if (e.Kind == EventKind.MouseButtonDown)
                gameHeld = forGame;
            // TODO(tcs): Kind of InputEvent is gone
            if (e.Kind == EventKind.MouseButtonUp)
                gameHeld = false;
            if (forGame)
            {
                // Pressing the game image also moves focus to the game
                // TODO(tcs): Kind of InputEvent is gone
                if (e.Kind == EventKind.MouseButtonDown)
                {
                    // Move focus to the pressed image window (the version lider looks at also becomes that version)
                    PointGames(x, y);
                    if (gamePointed is { } gp && w.Focused() != gp)
                        w.FocusTo(gp);
                    else if (!w.OnGame())
                        FocusGame();
                }
                SendGame(e);
                return;
            }
        }
        if (Search.Shown && SearchEvent(w, e))
            return;
        // Keys become commands through the table (Keymap). Keys that do not become commands go into the focused Code
        // TODO(tcs): Kind of InputEvent is gone
        // TODO(tcs): Button of InputEvent is gone
        // TODO(tcs): X of InputEvent is gone
        // TODO(tcs): Y of InputEvent is gone
        // TODO(tcs): Dy of InputEvent is gone
        if (key)
        {
            CommandTable.Repeated = repeated;
            // TODO(tcs): Key of InputEvent is gone
            // TODO(tcs): Kind of InputEvent is gone
            // TODO(tcs): Typed of InputEvent is gone
            // TODO(tcs): Plain of InputEvent is gone
            w.Input(e.Key, e.Kind == EventKind.KeyDown, e.Typed, e.Plain);
            CommandTable.Repeated = false;
        }
        else if (e.Kind == EventKind.MouseButtonDown && e.Button == 1)
            ClickAt(e.X, e.Y);
        else if (e.Kind == EventKind.MouseButtonDown && e.Button == 3 && lastEye == null)
        {
            // On a screen's name tag, grab the screen. Otherwise, grab the window pointed at
            // TODO(tcs): X of InputEvent is gone
            // TODO(tcs): Y of InputEvent is gone
            if (!GrabScreenAt(w, e.X, e.Y))
                GrabAt(w, e.X, e.Y);
        }
        else if (e.Kind == EventKind.MouseMotion && HeldScreen != null)
            DragScreen(PointerRay(e.X, e.Y));
        else if (e.Kind == EventKind.MouseButtonUp && e.Button == 3 && HeldScreen != null)
            HeldScreen = null;
        else if (e.Kind == EventKind.MouseWheel && HeldScreen is { } hs)
            hs.SetDepth(hs.Radius() / Math.Pow(1.1f, e.Dy));
        else if (e.Kind == EventKind.MouseMotion && grab.Holding() && lastEye == null)
        {
            // TODO(tcs): X of InputEvent is gone
            // TODO(tcs): Y of InputEvent is gone
            if (SurfacePoint(ScreenFor(w, grab.Window ?? throw new Exception("no window")), PointerRay(e.X, e.Y)) is { } at)
                grab.Move(at.X, at.Y);
        }
        else if (e.Kind == EventKind.MouseButtonUp && e.Button == 3 && lastEye == null)
            grab.Release();
        else if (e.Kind == EventKind.MouseMotion && sizing != null)
            DragEdge(w, PointerRay(e.X, e.Y));
        else if (e.Kind == EventKind.MouseButtonUp && e.Button == 1 && sizing != null)
            EndEdge();
        else if (e.Kind == EventKind.MouseMotion && pressed != null)
            DragTo(w, lastEye != null ? gaze : PointerRay(e.X, e.Y));
        else if (e.Kind == EventKind.MouseButtonUp && e.Button == 1)
            ReleasePress(w);
        else if (e.Kind == EventKind.MouseButtonDown && e.Button == 2)
            PickAt(e.X, e.Y);
        else if (e.Kind == EventKind.MouseWheel && grab.Holding() && lastEye == null)
            grab.Zoom(e.Dy);
        else if (e.Kind == EventKind.MouseWheel)
        {
            // On a panel, scroll; with Ctrl held, change the field of view to zoom in
            var mouse3 = Input.MousePos();
            var hitOrNull = w.Ctrl || lastEye != null ? null : WindowAt(w, PointerRay(mouse3.X, mouse3.Y));
            // TODO(tcs): Dy of InputEvent is gone
            if (!w.Ctrl && InspectAt(lastEye != null ? gaze : PointerRay(mouse3.X, mouse3.Y)) != null)
                Inspector.Scroll -= e.Dy * 3;
            else if (hitOrNull is { } hit)
                EditorHost.Scroll(hit.Window.Code().ViewId(), e.Dy);
            else
                fov = Math.Max(15, Math.Min(90, fov - e.Dy * 4));
        }
    }

    public static void SetJuice(int juice)
    {
        Juice = juice;
        Cues.Muted = juice < 2;
    }

    // Input while search is shown (modifier key presses and releases are also passed to Workspace). Returns true if handled
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    static bool SearchEvent(Workspace w, InputEvent e)
    {
        // TODO(tcs): Kind of InputEvent is gone
        if (e.Kind == EventKind.MouseButtonDown)
        {
            // Pressing on a board does not reach the panel below it
            // TODO(tcs): X of InputEvent is gone
            // TODO(tcs): Y of InputEvent is gone
            var onBoard = lastEye == null && SearchWindow.ViewportRect is { } viewportRect && viewportRect.Contains(e.X, e.Y);
            Search.Cancel(w);
            return onBoard;
        }
        // TODO(tcs): Kind of InputEvent is gone
        if (e.Kind != EventKind.KeyDown && e.Kind != EventKind.KeyUp)
            return false;
        // TODO(tcs): Key of InputEvent is gone
        if (e.Key == Keys.LeftShift || e.Key == Keys.RightShift || e.Key == Keys.LeftCtrl || e.Key == Keys.RightCtrl
            || e.Key == Keys.LeftAlt || e.Key == Keys.RightAlt)
            return false;
        // TODO(tcs): Kind of InputEvent is gone
        if (e.Kind == EventKind.KeyUp)
            return false;
        // While waiting for a key, bind the next pressed key to the selected command
        if (KeyFor != null)
        {
            TakeKey(w, e);
            return true;
        }
        // The key that moves focus to the game works even while search is shown (search is closed)
        // TODO(tcs): Key of InputEvent is gone
        // TODO(tcs): Plain of InputEvent is gone
        var nameOrNull = Document.Booted ? EditorHost.NameOf(e.Key, e.Plain) : null;
        if (nameOrNull is { } name && Keymap.Binds(name, "focus:game"))
            return false;
        // TODO(tcs): Key of InputEvent is gone
        // TODO(tcs): Typed of InputEvent is gone
        if (e.Key == Keys.Escape || (w.Ctrl && e.Key == Keys.P))
            Search.Cancel(w);
        else if (e.Key == Keys.Return)
            Search.Commit(w);
        else if (e.Key == Keys.Up)
            Search.Move(w, -1);
        else if (e.Key == Keys.Down)
            Search.Move(w, 1);
        else if (e.Key == Keys.Backspace)
            Search.Backspace(w);
        else if (!w.Ctrl && e.Typed != 0)
            Search.Type(w, Texts.CharOf(e.Typed));
        return true;
    }

    static float SearchScale() => Space.Flat ? Space.FlatScale * 0.8f : 1;

    // Put the search and asset windows on the screen only while shown, size them to the board, and place them by the rule (downward from the middle of the top edge)
    void PlacePalette(Workspace w)
    {
        Show(palette, SearchWindow, Search.Shown, 0);
        Show(palette, assetWindow, w.ShownAsset != "", palette.Windows.Count);
        SearchWindow.Size = new Vec2(SearchView.W * SearchScale() / ViewScale(palette), searchView.Height(SearchScale()) / ViewScale(palette));
        assetWindow.Size = new Vec2(AssetView.W * SearchScale() / ViewScale(palette), AssetView.H * SearchScale() / ViewScale(palette));
        palette.Arrange();
    }

    // Puts window in screen's list at index at, only while shown
    static void Show(Screen screen, Window window, bool shown, int at)
    {
        var on = screen.Windows.Contains(window);
        if (shown && !on)
            screen.Windows.Insert(Math.Min(at, screen.Windows.Count), window);
        else if (!shown && on)
        {
            screen.Windows.Remove(window);
            window.Position = null;
        }
    }

    // Height of the window's top edge (a board is drawn from the middle of its top edge)
    static float WindowTop(Workspace w, Window window)
    {
        return WindowY(w, window) + window.Size.Y * ViewScale(ScreenFor(w, window)) * 0.5f;
    }

    // Screen outlines and name tags: shown only while Alt is held and while a screen is grabbed.
    // A movable screen moves along its surface when its tag is grabbed with the right button, and nearer or farther with the wheel while held
    static readonly Dictionary<Screen, TitleView> screenTags = [];
    public static Screen? HeldScreen = null;
    // The grabbed point (coordinates on the screen surface). While moving, the screen is carried so the pointed point stays on it
    static Vec2 heldAt = new Vec2(0, 0);
    // Tag text size (1 = same as panel body text), outline line width, and margin outside the outline (meters at radius Space.R)
    const float TagScale = Space.FlatScale;
    const float OutlineW = 0.004f;
    const float OutlinePad = 0.02f;

    public static bool ScreensLit() => Work is { } work && (HeldScreen != null || (work.Alt && !work.OnGame() && LiderShown(work)));

    // Factor that turns a length on the surface into the same apparent length at radius Space.R
    static float Apparent(Screen screen)
    {
        return OnPlane(screen) ? ViewScale(screen) : 1;
    }

    // Outline of screen (a rectangle on the screen surface: center x and y, width, height).
    // A screen with a size uses that size; a screen sized by its contents uses the rectangle around its shown windows
    public static Vec4 OutlineOf(Screen screen)
    {
        if (OnPlane(screen))
            return new Vec4(0, 0, screen.Size.X, screen.Size.Y);
        var any = false;
        float x0 = 0;
        float y0 = 0;
        float x1 = 0;
        float y1 = 0;
        foreach (var window in screen.Windows)
        {
            if (window.Position is not { } at)
                continue;
            // A code panel has its title on top of the body text
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            var top = at.Y + window.Size.Y * 0.5f + ((window.Content is Code) ? PanelView.TitleH * window.Scale : 0);
            x0 = any ? Math.Min(x0, at.X - window.Size.X * 0.5f) : at.X - window.Size.X * 0.5f;
            x1 = any ? Math.Max(x1, at.X + window.Size.X * 0.5f) : at.X + window.Size.X * 0.5f;
            y0 = any ? Math.Min(y0, at.Y - window.Size.Y * 0.5f) : at.Y - window.Size.Y * 0.5f;
            y1 = any ? Math.Max(y1, top) : top;
            any = true;
        }
        if (!any)
            return new Vec4(0, 0, 0.6f, 0.3f);
        return new Vec4((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, x1 - x0 + 2 * OutlinePad, y1 - y0 + 2 * OutlinePad);
    }

    // Rectangle of screen's name tag (on the screen surface: center x and y, width, height). null if the tag is not shown.
    // Placed inside the top left of the outline. Screens with a size have overlapping outlines, so their tags are laid out horizontally in screen order.
    // Other screens put the tag at the top left of the visible part of the outline, so the tag can be grabbed even if the outline extends off screen
    public static Vec4? TagOf(Screen screen)
    {
        if (!ScreensLit() || !screen.Shown || screenTags.GetOrNull(screen) is not { } tag)
            return null;
        var k = Apparent(screen);
        var perPx = PanelView.BaseW / PanelView.BasePxW * TagScale / k;
        var w = tag.PxW * perPx;
        var h = PanelView.TitlePx * perPx;
        var box = OutlineOf(screen);
        var left = box.X - box.Z * 0.5f;
        var top = box.Y + box.W * 0.5f;
        var pad = OutlinePad / k;
        if (!OnPlane(screen))
        {
            var cornerOrNull = lastEye == null ? SurfacePoint(screen, PointerRay(0, 0)) : null;
            if (cornerOrNull is { } corner)
            {
                left = Math.Min(Math.Max(left, corner.X), box.X + box.Z * 0.5f - w - 2 * pad);
                // Leave the top row of the screen free, since the tags of screens with a size are lined up there
                top = Math.Max(Math.Min(top, corner.Y - h - pad), box.Y - box.W * 0.5f + h + 2 * pad);
            }
            return new Vec4(left + pad + w * 0.5f, top - pad - h * 0.5f, w, h);
        }
        foreach (var other in Screens)
        {
            if (other == screen)
                break;
            if (other.Shown && OnPlane(other) && screenTags.GetOrNull(other) is { } before)
                left += before.PxW * perPx + pad;
        }
        return new Vec4(left + pad + w * 0.5f, top - pad - h * 0.5f, w, h);
    }

    // Space tag: while the game is placed in Space, shown to the right of the row of screen name tags. Pressing it returns the game to the window on its original screen.
    // The tag is placed on the surface of the screen of the game image at the back (backdrop)
    // TODO(tcs): a field cannot start with a call: set it in Init(), or let TitleView be made with new
    static readonly TitleView spaceTag = TitleView.Make("lider_space_tag");

    // Rectangle of the Space tag (on the backdrop surface: center x and y, width, height). null if not shown
    public static Vec4? SpaceTagOf()
    {
        if (!ScreensLit() || Work is not { } work || work.InSpace == null || !OnPlane(backdrop))
            return null;
        var k = Apparent(backdrop);
        var perPx = PanelView.BaseW / PanelView.BasePxW * TagScale / k;
        var pad = OutlinePad / k;
        var left = -backdrop.Size.X * 0.5f;
        foreach (var screen in Screens)
            if (screen.Shown && OnPlane(screen) && screenTags.GetOrNull(screen) is { } tag)
                left += tag.PxW * perPx + pad;
        var w = spaceTag.PxW * perPx;
        var h = PanelView.TitlePx * perPx;
        return new Vec4(left + pad + w * 0.5f, backdrop.Size.Y * 0.5f - pad - h * 0.5f, w, h);
    }

    // Whether ray points at the Space tag
    static bool OnSpaceTag(Ray ray)
    {
        var tagOrNull = SpaceTagOf();
        var atOrNull = tagOrNull != null ? SurfacePoint(backdrop, ray) : null;
        return tagOrNull is { } tag && atOrNull is { } at && Math.Abs(at.X - tag.X) <= tag.Z * 0.5f && Math.Abs(at.Y - tag.Y) <= tag.W * 0.5f;
    }

    // Screen whose name tag the ray points at (nearer screens are checked first)
    static Screen? TagAt(Workspace w, Ray ray)
    {
        Screen? foundOrNull = null;
        foreach (var screen in Screens)
        {
            var tagOrNull = TagOf(screen);
            var atOrNull = tagOrNull != null ? SurfacePoint(screen, ray) : null;
            if (tagOrNull is not { } tag || atOrNull is not { } at)
                continue;
            if (Math.Abs(at.X - tag.X) <= tag.Z * 0.5f && Math.Abs(at.Y - tag.Y) <= tag.W * 0.5f
                && (foundOrNull is not { } found || screen.Distance() < found.Distance()))
                foundOrNull = screen;
        }
        return foundOrNull;
    }

    // If screen (x, y) is on the name tag of a movable screen, grab that screen
    static bool GrabScreenAt(Workspace w, float x, float y)
    {
        var ray = PointerRay(x, y);
        var screenOrNull = TagAt(w, ray);
        var atOrNull = screenOrNull is { } screen && screen.Movable ? SurfacePoint(screen, ray) : null;
        if (screenOrNull == null || atOrNull is not { } at)
            return false;
        HeldScreen = screenOrNull;
        heldAt = at;
        return true;
    }

    // Move the grabbed screen along its surface so the grabbed point comes to where the ray points
    static void DragScreen(Ray ray)
    {
        var atOrNull = HeldScreen is { } hs ? SurfacePoint(hs, ray) : null;
        if (HeldScreen is { } heldScreenNow && atOrNull is { } at)
            heldScreenNow.Shift(at.X - heldAt.X, at.Y - heldAt.Y);
    }

    // Draw the tag textures only while shown (call outside the pass to the screen)
    static void PrepareScreenTags(Workspace w, MonoText text)
    {
        if (!ScreensLit())
            return;
        foreach (var screen in Screens)
        {
            var tagOrNull = screenTags.GetOrNull(screen);
            if (tagOrNull == null)
            {
                var t = TitleView.Make($"lider_screen_tag_{screen.Name}");
                tagOrNull = t;
                screenTags[screen] = t;
            }
            var tag = tagOrNull ?? throw new Exception("no tag");
            tag.Label = screen.Name;
            // Tags of screens that cannot be moved are shown faded
            tag.Focused = screen.Movable;
            tag.PxW = (int)(text.CellW * (screen.Name.ByteCount() + 2)) + 8;
            if (screen.Shown)
                tag.Prepare(text);
        }
        if (w.InSpace is { } inSpace)
        {
            spaceTag.Label = $"space: {GameTitle(inSpace)} ↓";
            spaceTag.Focused = true;
            spaceTag.PxW = (int)(text.CellW * (Cells.Before(spaceTag.Label, spaceTag.Label.ByteCount()) + 2)) + 8;
            spaceTag.Prepare(text);
        }
    }

    // Screen px, in the last drawn frame, of (x, y) on screen's surface
    public static Vec2 SurfacePx(Screen screen, float x, float y)
    {
        var flat = Space.Flat;
        Space.Flat = flat || screen.Shape == ScreenShape.Plane;
        var k = Apparent(screen);
        var p = OnPlane(screen) ? Space.At((screen.Position.X + x) / screen.Position.Z, (screen.Position.Y + y) * k, Space.R) : Space.At(screen.AngleAt(x), y, Space.R);
        Space.Flat = flat;
        return ViewportOn(screen, p);
    }

    // Draw a rectangle on screen's surface (center x and y, width, height) with a color or a texture
    static void SurfaceQuad(Screen screen, Mat4 world, Vec4 rect, Color color, TextureRef? texOrNull)
    {
        var flat = Space.Flat;
        Space.Flat = flat || screen.Shape == ScreenShape.Plane;
        var k = Apparent(screen);
        var angle = OnPlane(screen) ? (screen.Position.X + rect.X) / screen.Position.Z : screen.AngleAt(rect.X);
        var y = OnPlane(screen) ? (screen.Position.Y + rect.Y) * k : rect.Y;
        if (texOrNull is { } tex)
            Quad3d.Curved(VpOf(screen, world), tex, color, angle, y, Space.R, rect.Z * k, rect.W * k, 0, 1);
        else
            Quad3d.CurvedSolid(VpOf(screen, world), color, angle, y, Space.R, rect.Z * k, rect.W * k);
        Space.Flat = flat;
    }

    static void DrawScreenTags(Workspace w, Mat4 world)
    {
        if (!ScreensLit())
            return;
        foreach (var screen in Screens)
        {
            if (TagOf(screen) is not { } tag)
                continue;
            var box = OutlineOf(screen);
            var line = OutlineW / Apparent(screen);
            var color = screen == HeldScreen ? new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.95f)
                : screen.Movable ? new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.55f)
                : new Color(Theme.Muted.R, Theme.Muted.G, Theme.Muted.B, 0.35f);
            // The outline is drawn inside the rectangle (visible even for a full-screen screen)
            SurfaceQuad(screen, world, new Vec4(box.X, box.Y + (box.W - line) * 0.5f, box.Z, line), color, null);
            SurfaceQuad(screen, world, new Vec4(box.X, box.Y - (box.W - line) * 0.5f, box.Z, line), color, null);
            SurfaceQuad(screen, world, new Vec4(box.X - (box.Z - line) * 0.5f, box.Y, line, box.W), color, null);
            SurfaceQuad(screen, world, new Vec4(box.X + (box.Z - line) * 0.5f, box.Y, line, box.W), color, null);
            SurfaceQuad(screen, world, tag, Theme.Surface, null);
            var texture = screenTags[screen].Texture;
            if (texture != null)
                SurfaceQuad(screen, world, tag, new Color(1, 1, 1, 1), texture);
        }
        if (SpaceTagOf() is { } space)
        {
            SurfaceQuad(backdrop, world, space, Theme.Surface, null);
            if (spaceTag.Texture != null)
                SurfaceQuad(backdrop, world, space, new Color(1, 1, 1, 1), spaceTag.Texture);
        }
    }

    // Grab the window pointed at with the mouse (any window content, on any screen).
    // The game image is grabbed by its title band (the mouse over the image belongs to the game)
    static void GrabAt(Workspace w, float x, float y)
    {
        var ray = PointerRay(x, y);
        var windowOrNull = TitleAt(w, ray) is { } titleAt ? titleAt.Window : null;
        if (windowOrNull == null && InspectAt(ray) != null)
            windowOrNull = InspectWindow;
        if (windowOrNull == null) windowOrNull = WindowAt(w, ray) is { } windowAt ? windowAt.Window : null;
        if (windowOrNull is not { } window || window.Position == null)
            return;
        if (SurfacePoint(ScreenFor(w, window), ray) is not { } at)
            return;
        grab.Start(window, at.X, at.Y);
        // From the next layout on, the arrangement rule does not move this window
        ScreenFor(w, window).Held = window;
    }

    // Where ray hits screen's surface (coordinates on the screen surface; null if it does not hit)
    static Vec2? SurfacePoint(Screen screen, Ray ray)
    {
        var flat = Space.Flat;
        Space.Flat = flat || screen.Shape == ScreenShape.Plane;
        var atOrNull = Space.OnCylinderAt(RayOn(screen, ray), Space.R);
        Space.Flat = flat;
        if (atOrNull is not { } at)
            return null;
        // Flat screens fixed to the view are hit at radius Space.R with the same apparent size, so scale back to the screen's distance
        if (OnPlane(screen))
            return new Vec2(at.Angle * screen.Position.Z - screen.Position.X, at.Y / ViewScale(screen) - screen.Position.Y);
        return new Vec2(screen.XAt(at.Angle), at.Y);
    }

    // Closes a window (works for any window content). If it had focus, focus goes back to the Code window
    public static void Close(Workspace w, Window window)
    {
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (window.Content is Code)
            w.Close(window);
        else if (window == draftWindow)
            ToggleCompare();
        else if (window == SearchWindow)
            Search.Cancel(w);
        else if (window == assetWindow)
            w.ShownAsset = "";
        else if (window == InspectWindow)
        {
            Inspector.Shown = false;
            if (w.Focused() == window)
                w.FocusCode();
        }
    }

    // Closes the focused window (in Code, closes the current tab, and the whole window if it is the last tab)
    public static void CloseFocused(Workspace w)
    {
        if (w.Focused() is not { } window)
            return;
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (window.Content is Code)
            w.CloseFocusedTab();
        else
            Close(w, window);
    }

    // Narrows the inspector to a row. For an instance, also makes the editor's field values show that instance
    public static void EnterScope(InspectRow row)
    {
        Inspector.Tree.Enter(row);
        if (row.Id != "")
            Fields.Select(row.Key);
    }

    // Makes the narrowed instance follow where it was found by tracing from statics (FieldValues). Goes back to the class when it can no longer be found
    static void FollowScope()
    {
        var tree = Inspector.Tree;
        if (tree.ScopeId == "")
            return;
        var path = Fields.PathOf(tree.ScopeClass, tree.ScopeId);
        if (path == "")
            tree.ScopeTo(1);
        else
            tree.Rebase(path);
    }

    // Instance whose execution marks are drawn (the narrowing ScopeId; the marks are cleared when it changes)
    string tracedScope = "";

    // Narrows to the instance with id (does nothing if it has not been found by tracing from statics)
    public static void ScopeToInstance(string id)
    {
        if (Fields.Find(id) is not { } found)
            return;
        Fields.Select(found.Path);
        Inspector.Tree.EnterInstance(found.Class, id, found.Path);
    }

    // Returns the inspector to the i-th level of the breadcrumbs. When leaving an instance, also clears the editor's instance selection
    public static void ScopeTo(int i)
    {
        var cls = Inspector.Tree.ScopeClass;
        var id = Inspector.Tree.ScopeId;
        Inspector.Tree.ScopeTo(i);
        if (id != "" && Inspector.Tree.ScopeId == "" && Fields.IsSelected(cls, id))
            Fields.Toggle(cls, id);
    }

    // The instance marker on a class line in the editor was pressed: select that instance and narrow the inspector to it too (if already selected, deselect it and go back to the class)
    public static void ToggleInstance(string cls, string id)
    {
        Fields.Toggle(cls, id);
        var path = Fields.PathOf(cls, id);
        if (Fields.IsSelected(cls, id) && path != "")
            Inspector.Tree.EnterInstance(cls, id, path);
        else if (Inspector.Tree.ScopeId == id)
            Inspector.Tree.ScopeTo(1);
    }

    // Shows the panel's i-th tab and moves focus to it (a tab in the title was pressed)
    public static void ShowTab(Window window, int i)
    {
        if (Work is not { } w || i < 0 || i >= window.Code().Tabs.Count)
            return;
        window.Code().Tab = i;
        w.FocusWindow = window;
    }

    // Width changed by Alt+Shift+PageUp / PageDown (px, about 8 columns)
    // Window size changed per key press (meters; apparent length at radius Space.R)
    static float SizeStep() => 64 * PanelView.BaseW / PanelView.BasePxW * (Space.Flat ? Space.FlatScale : 1);

    // Registers lider's operations in the table as named commands (key bindings are in Keymap; search calls them by the same names)
    static void RegisterCommands()
    {
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        CommandTable.Register("focus:game", "focus をゲームとコードの間で移す", () => With(w =>
        {
            if (w.OnGame())
                FocusCode();
            else
                FocusGame();
        })).OverModal = true;
        _ = CommandTable.Register("screen:hide", "ゲームの絵だけを出す・戻す", () => With(w => SetHidden(!Hidden())));
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("screen:anchor", "スクリーンを視点に固定する・ワールドに置く", () =>
        {
            var screenOrNull = Work is { } w && w.Focused() is { } focused ? w.ScreenOf(focused) : null;
            if (screenOrNull is not { } screen || !screen.Movable)
                return false;
            screen.Anchor = screen.Anchor == ScreenAnchor.View ? ScreenAnchor.World : ScreenAnchor.View;
            return true;
        });
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("keys:set", "命令に割り当てる key を変える", () => With(w => Search.Pick(w, "key を変える命令", name =>
        {
            KeyFor = name;
            // TODO(tcs): a lambda is one expression: a loop, or data that is given back
            Search.Ask(w, KeyPrompt(name), typed => { });
        })));
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("keys:reset", "key の割り当てを既定に戻す", () => With(w =>
        {
            Keymap.Reset();
            SaveKeys();
        }));
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        _ = CommandTable.Register("keyboard:toggle", "画面のキーボードを出す・しまう", () => With(w => Keyboard.Shown = !Keyboard.Shown));
        CommandTable.Register("game:pause", "ゲームを止める・続ける", () => With(w => TogglePause())).OverModal = true;
        CommandTable.Register("game:restart", "ゲームを最初から作り直す", () => With(w => GameApp.Restart())).OverModal = true;
        var back = CommandTable.Register("game:step-back", "1 frame 戻す", () => With(w => StepBack()));
        back.Repeats = true;
        back.OverModal = true;
        var forward = CommandTable.Register("game:step-forward", "1 frame 進める", () => With(w => StepForward()));
        forward.Repeats = true;
        forward.OverModal = true;
        _ = CommandTable.Register("game:compare", "編集中の版を並べる・やめる", () => With(w => ToggleCompare()));
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        _ = CommandTable.Register("game:copy-to-draft", "保存済みの版の状態を編集中の版に写す", () => With(w => DraftGame.CopyPending = true));
        _ = CommandTable.Register("search:open", "file と宣言と命令を探す", () => With(w => Search.Open(w)));
        _ = CommandTable.Register("code:go-to-definition", "定義へ飛ぶ", () => With(w => Search.Jump(w)));
        _ = CommandTable.Register("code:back", "飛ぶ前の場所へ戻る", () => With(w => w.Back()));
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("code:next-error", "次のエラーの行へ", () => With(w =>
        {
            var error = w.NextError();
            Search.GoToPlace(w, error.Path, error.Line);
        }));
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        _ = CommandTable.Register("code:diff-side", "動いている版との違いの出し方を替える", () => With(w => PanelView.SideBySide = !PanelView.SideBySide));
        _ = CommandTable.Register("file:delete", "file を消す", () => OnCode(w => w.AskDeleteFocus()));
        CommandTable.Register("window:close", "ウィンドウを閉じる (コードはタブを閉じる)", () => With(w => CloseFocused(w))).Repeats = true;
        CommandTable.Register("tab:next", "隣のタブへ", () => OnCode(w => w.NextTab(1))).Repeats = true;
        CommandTable.Register("tab:previous", "前のタブへ", () => OnCode(w => w.NextTab(-1))).Repeats = true;
        CommandTable.Register("tab:move-left", "タブを左のウィンドウへ移す", () => OnCode(w => w.MoveTab(-1))).Repeats = true;
        CommandTable.Register("tab:move-right", "タブを右のウィンドウへ移す", () => OnCode(w => w.MoveTab(1))).Repeats = true;
        CommandTable.Register("window:focus-left", "左のウィンドウへ", () => With(w => FocusToward(w, -1, 0))).Repeats = true;
        CommandTable.Register("window:focus-right", "右のウィンドウへ", () => With(w => FocusToward(w, 1, 0))).Repeats = true;
        CommandTable.Register("window:focus-up", "上のウィンドウへ", () => With(w => FocusToward(w, 0, 1))).Repeats = true;
        CommandTable.Register("window:focus-down", "下のウィンドウへ", () => With(w => FocusToward(w, 0, -1))).Repeats = true;
        for (var i = 1; i <= 9; i++)
        {
            var n = i - 1;
            // TODO(tcs): a lambda is one expression: a loop, or data that is given back
            _ = CommandTable.Register($"window:focus-{i}", $"{i} 番目のコードのウィンドウへ", () => With(w =>
            {
                w.FocusCode();
                w.FocusNth(n);
            }));
        }
        CommandTable.Register("window:move-back", "ウィンドウを並びの前へ動かす", () => Moved(w => w.MoveFocus(-1))).Repeats = true;
        CommandTable.Register("window:move-forward", "ウィンドウを並びの後ろへ動かす", () => Moved(w => w.MoveFocus(1))).Repeats = true;
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        CommandTable.Register("window:grow", "ウィンドウを大きくする", () => Moved(w => (w.FocusWindow).Scale = Math.Min(Grab.MaxScale, (w.FocusWindow).Scale * 1.1f))).Repeats = true;
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        CommandTable.Register("window:shrink", "ウィンドウを小さくする", () => Moved(w => (w.FocusWindow).Scale = Math.Max(Grab.MinScale, (w.FocusWindow).Scale / 1.1f))).Repeats = true;
        CommandTable.Register("window:widen", "ウィンドウの幅を広げる", () => With(w => GrowFocused(w, SizeStep(), 0))).Repeats = true;
        CommandTable.Register("window:narrow", "ウィンドウの幅を狭める", () => With(w => GrowFocused(w, -SizeStep(), 0))).Repeats = true;
        CommandTable.Register("window:heighten", "ウィンドウの高さを広げる", () => With(w => GrowFocused(w, 0, SizeStep()))).Repeats = true;
        CommandTable.Register("window:lower", "ウィンドウの高さを狭める", () => With(w => GrowFocused(w, 0, -SizeStep()))).Repeats = true;
        CommandTable.Register("layout:more-mains", "先頭に 1 枚ずつ並べるウィンドウを増やす", () => With(w => TellLayout(w, LayoutMessage.MoreMains))).Repeats = true;
        CommandTable.Register("layout:fewer-mains", "先頭に 1 枚ずつ並べるウィンドウを減らす", () => With(w => TellLayout(w, LayoutMessage.FewerMains))).Repeats = true;
        // TODO(tcs): an assignment gives no value: write it on a line of its own
        _ = CommandTable.Register("window:zen", "ウィンドウを画面いっぱいに広げる・戻す", () => With(w => Zen = !Zen));
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("window:move-to-next-screen", "ウィンドウを次のスクリーンへ移す", () => With(w =>
        {
            var focused = w.Focused();
            MoveToNextScreen(w, focused);
        }));
        _ = CommandTable.Register("arrange:next", "次の配置へ", () => With(w => NextArrangement()));
        _ = CommandTable.Register("arrange:save", "今の配置を、名前を付けて控える", () => With(w => Search.Ask(w, "配置の名前", SaveArrangement)));
        _ = CommandTable.Register("state:save", "今のゲームの状態を、名前を付けて控える", () => With(w => Search.Ask(w, "状態の名前", SaveState)));
        savedStates.Clear();
        StateNotice = "";
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("inspector:toggle", "インスペクタを開く・focus を移す・閉じる", () => With(w =>
        {
            // If not shown, show it and move focus; if focus is elsewhere, move focus; if it has focus, close it
            if (Inspector.Shown && w.Focused() == InspectWindow)
                Close(w, InspectWindow);
            else
            {
                Inspector.Shown = true;
                w.FocusTo(InspectWindow);
            }
        }));
        // TODO(tcs): a lambda is one expression: a loop, or data that is given back
        _ = CommandTable.Register("inspector:load", "インスペクタを値の木と負荷の一覧で切り替える", () => With(w =>
        {
            Inspector.Load = !Inspector.Shown || !Inspector.Load;
            Inspector.Shown = true;
        }));
        _ = CommandTable.Register("juice:cycle", "音と演出の強さを変える", () => With(w => SetJuice((Juice + 2) % 3)));
    }

    // Runs a command by name (from search and tests)
    public static bool Run(string name)
    {
        return CommandTable.Run(name);
    }

    // Commands that work with any focus
    static bool With(Action<Workspace> run)
    {
        if (Work is not { } work)
            return false;
        run(work);
        return true;
    }

    // Commands that work only when focus is on Code
    static bool OnCode(Action<Workspace> run)
    {
        if (Work is not { } w || w.FocusWindow == null || w.Focused() != w.FocusWindow)
            return false;
        run(w);
        return true;
    }

    // Commands that move the focused Code window. While moving, it is lifted the same as when grabbed (while the key repeat continues)
    static bool Moved(Action<Workspace> run)
    {
        if (!OnCode(run))
            return false;
        var work = Work ?? throw new Exception("no work");
        keyMoved = work.FocusWindow;
        keyLift = 0.3f;
        return true;
    }

    // Moves focus to the nearest window on the same screen in the (dx, dy) direction from the focused window (+X is right, +Y is up)
    static void FocusToward(Workspace w, int dx, int dy)
    {
        if (w.Focused() is not { } from || from.Position == null)
        {
            w.FocusBy(dx != 0 ? dx : -dy);
            return;
        }
        var here = Center(w, from);
        Window? bestOrNull = null;
        var bestCost = 0.0f;
        // Search within the same screen (whether a window on another, overlapping screen is adjacent cannot be decided)
        var on = ScreenFor(w, from);
        foreach (var screen in Screens)
        {
            if (screen != on)
                continue;
            foreach (var window in screen.Windows)
            {
                if (window == from || window.Position == null)
                    continue;
                var at = Center(w, window);
                var along = (at.X - here.X) * dx + (at.Y - here.Y) * dy;
                var across = Math.Abs((at.X - here.X) * dy) + Math.Abs((at.Y - here.Y) * dx);
                // Ones ahead in the direction, whose forward progress is larger than their sideways offset
                if (along <= 0.001f || across > along)
                    continue;
                var cost = along + across * 2;
                if (bestOrNull == null || cost < bestCost)
                {
                    bestOrNull = window;
                    bestCost = cost;
                }
            }
        }
        if (bestOrNull is { } best)
            w.FocusTo(best);
    }

    // Apparent position of the window center (meters at radius Space.R; straight ahead of the view is 0).
    // Compares windows on flat screens fixed to the view and on cylinder screens placed in the world with the same measure
    static Vec2 Center(Workspace w, Window window)
    {
        var screen = ScreenFor(w, window);
        var at = window.Position ?? throw new Exception("no position");
        if (OnPlane(screen))
            return new Vec2((screen.Position.X + at.X) * ViewScale(screen), (screen.Position.Y + at.Y) * ViewScale(screen));
        return new Vec2(WindowAngle(w, window) * Space.R - viewX.Value, at.Y);
    }

    static bool Composing()
    {
        return Document.Booted && EditorHost.ImeComposing();
    }

    // While stepping 1 frame from the newest frame, the number of frames left until pausing again
    static int stepping = 0;
    // Whether paused (stepping 1 frame also counts as paused)
    static bool Paused() => GameApp.Position() >= 0 || stepping > 0;

    // Pauses the game (if paused, resumes from the paused frame)
    public static void TogglePause()
    {
        if (GameApp.Position() < 0)
            GameApp.Pause(0);
        else
            GameApp.Resume();
        stepping = 0;
    }

    // While paused, 1 frame back
    public static void StepBack()
    {
        var at = GameApp.Position();
        if (at >= 0 && at + 1 < GameApp.Count())
            GameApp.Pause(at + 1);
    }

    // While paused, 1 frame forward.
    // At the newest frame, runs the game 1 frame, adds it to the record, and pauses there.
    // Resuming recreates the paused frame with the current input, so it runs 2 frames and pauses again on the next frame (pressing while stepping adds 1 frame)
    public static void StepForward()
    {
        var at = GameApp.Position();
        if (stepping > 0)
            stepping++;
        else if (at > 0)
            GameApp.Pause(at - 1);
        else if (at == 0)
        {
            GameApp.Resume();
            stepping = 2;
        }
    }

    // With --caret-log, writes the screen position (px, top left is 0,0) and height of the cursor in the focused panel to standard output when they change,
    // as "lider_caret x y h" (so editing of the recording can follow where typing happens)
    string loggedCaret = "";
    // Screen position (px) of the top edge of the cursor in the focused panel, and its height (Z). Unchanged in frames that are not drawn
    public static Vec3 CaretViewport = new Vec3(0, 0, 0);

    void LogCaret(Mat4 vp)
    {
        if (!PanelView.CaretDrawn)
            return;
        var top = ViewportOf(vp, PanelView.CaretTop);
        var bottom = ViewportOf(vp, PanelView.CaretBottom);
        CaretViewport = new Vec3(top.X, top.Y, bottom.Y - top.Y);
        var s = $"lider_caret {(int)top.X} {(int)top.Y} {(int)(bottom.Y - top.Y)}";
        if (!Options.CaretLog || s == loggedCaret)
            return;
        loggedCaret = s;
        Console.WriteLine(s);
    }

    // With --caret-log, writes the file that typed keys go into (the current tab of the focused panel; empty if lider is not taking input,
    // the file search is shown, or there is no panel) to standard output as "lider_focus PATH" when it changes
    // (so the recording tool can check the target file before typing into it)
    string? loggedFocus = null;

    void LogFocus(Workspace w)
    {
        var focus = !w.OnGame() && !Search.Shown && w.Focus() is { } f ? f.Path : "";
        if (!Options.CaretLog || focus == loggedFocus)
            return;
        loggedFocus = focus;
        Console.WriteLine($"lider_focus {focus}");
    }

    // Screen px of the inspector board in the last drawn frame (left, top, right, bottom)
    public static Vec4 BoardViewport()
    {
        var size = InspectSize();
        var a = ViewportPoint(Space.At(BoardAngle() - size.X * 0.5f / Space.R, InspectY() + size.Y * 0.5f, Space.R));
        var b = ViewportPoint(Space.At(BoardAngle() + size.X * 0.5f / Space.R, InspectY() - size.Y * 0.5f, Space.R));
        return new Vec4(a.X, a.Y, b.X, b.Y);
    }

    // Screen px of the recorded-frames bar (including the height of the paused-position mark) (left, top, right, bottom). All 0 if not shown
    public static Vec4 TimelineViewport()
    {
        return TimelineRect() is { } band ? new Vec4(band.X, band.Y, band.X + band.W, band.Y + band.H) : new Vec4(0, 0, 0, 0);
    }

    // Screen px (top left is 0,0), in the last drawn frame, of a position on the code screen (in reference layout coordinates)
    public static Vec2 ViewportPoint(Vec3 p)
    {
        return Work is { } work ? ViewportOn(work.CodeScreen, p) : ViewportOf(lastVp, p);
    }

    // Screen px, in the last drawn frame, of a position on screen (in reference layout coordinates)
    public static Vec2 ViewportOn(Screen screen, Vec3 p)
    {
        return ViewportOf(VpOf(screen, lastVp), p);
    }

    // Screen px of a position in space (top left is 0,0)
    static Vec2 ViewportOf(Mat4 vp, Vec3 p)
    {
        var c = vp * new Vec4(p.X, p.Y, p.Z, 1);
        return new Vec2((c.X / c.W * 0.5f + 0.5f) * viewportW, (0.5f - c.Y / c.W * 0.5f) * viewportH);
    }

    // Clicks at screen (x, y) (in VR, the head direction)
    public static void ClickAt(float x, float y)
    {
        if (Work is not { } w)
            return;
        // Pressing the Space tag returns the game placed in Space to the window on its original screen
        if (OnSpaceTag(lastEye != null ? gaze : PointerRay(x, y)))
        {
            w.TakeFromSpace();
            return;
        }
        pickX = x;
        pickY = y;
        Click(w, lastEye != null ? gaze : PointerRay(x, y), true);
    }

    // Finds the code that drew the game object behind, even if a code board is in front (middle button). Works only while the game is paused
    public static void PickAt(float x, float y)
    {
        var w = Work;
        if (w == null)
            return;
        if (!Paused())
            return;
        pickX = x;
        pickY = y;
        RequestPick(lastEye != null ? gaze : PointerRay(x, y));
    }

    // At the pointed place, does one of the following: a title mark runs its action (close, move to Space); a tab shows that tab; a title moves focus to that window; a panel moves focus to it and moves the cursor; otherwise finds the code that drew the game object (Gfx.Pick)
    public static void Click(Workspace w, Ray ray, bool pickGame)
    {
        if (PressOsk(w, ray))
            return;
        var uvOrNull = InspectAt(ray);
        // Focus moves to the pressed window (if a line that jumps to code is pressed, focus moves to the opened Code)
        if (uvOrNull != null)
            w.FocusTo(InspectWindow);
        if (uvOrNull is { } u && Inspector.Load)
        {
            var tab = Inspector.TabAt(u);
            if (tab >= 0)
                Costs.Metric = tab;
            if (Inspector.LoadAt(u) is { } load)
            {
                w.FocusCode();
                Search.GoToPlace(w, load.Path, load.Line - 1);
            }
            return;
        }
        if (uvOrNull is { } uv)
        {
            var crumb = Inspector.CrumbAt(uv);
            var rowOrNull = Inspector.RowAt(uv);
            if (crumb >= 0)
                ScopeTo(crumb);
            else if (rowOrNull is { } row && row.Target != "" && InspectView.OnJump(uv))
            {
                Fields.Select(row.Key);
                w.FocusCode();
                Search.GoTo(w, row.Target);
            }
            else if (rowOrNull is { } r && r.Scopable && InspectView.OnScope(uv))
                EnterScope(r);
            else if (rowOrNull is { } rowNow && rowNow.Openable && !rowNow.Cycle)
                Inspector.Tree.Toggle(rowNow.Key);
            else if (rowOrNull is { } r2 && Editable(r2))
                EditValue(w, r2.Key, r2.Text);
            return;
        }
        var edgedOrNull = !Zen && lastEye == null ? EdgeWindow(w, ray) : null;
        if (edgedOrNull is { } edged)
        {
            // A Code window with its own size also takes focus when dragged. Dragging a section border does not move focus
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            if (edged.Content is Code && ScreenFor(w, edged).Layout is Strip)
                w.FocusTo(edged);
            StartEdge(edged, foundEdge);
            return;
        }
        if (TitleAt(w, ray) is { } head)
        {
            var title = TitleOf(head.Window);
            var mark = title.MarkAt(head.Uv.X);
            if (mark == TitleView.Close)
                Close(w, head.Window);
            else if (mark == SpaceMark)
                w.PutInSpace(head.Window);
            else if (title.TabAt(head.Uv.X) >= 0)
                ShowTab(head.Window, title.TabAt(head.Uv.X));
            else
                w.FocusTo(head.Window);
            return;
        }
        if (WindowAt(w, ray) is { } hit && text != null)
        {
            w.FocusTo(hit.Window);
            if (Panel(hit.Window).MarkAt(hit.Uv.X * hit.Window.PxW, hit.Uv.Y * hit.Window.PxH) is { } mark)
            {
                if (mark.Id != "")
                    ToggleInstance(mark.Class, mark.Id);
                else
                    Fields.NextPage(mark.Class);
                return;
            }
            // While paused, pressing the value after a line rewrites that value
            var valueOrNull = Paused() ? Panel(hit.Window).ValueAt(hit.Window.Code().Doc(), hit.Uv.X * hit.Window.PxW, hit.Uv.Y * hit.Window.PxH) : null;
            if (valueOrNull is { } value)
            {
                EditValue(w, value.Path, value.Text);
                return;
            }
            pressed = hit.Window;
            EditorHost.Press(hit.Window.Code().ViewId(), hit.Uv.X * hit.Window.PxW, hit.Uv.Y * hit.Window.PxH);
            return;
        }
        if (pickGame && Paused())
            RequestPick(ray);
    }

    // Shows hints for operations on what the ray points at, in a fixed place at the bottom right (call outside the pass to the screen)
    // With --no-hints, operation hints are not shown
    static bool hintsOff() => !Options.Hints;

    void ShowHints(Workspace w, Ray ray)
    {
        HoverMarks(w, ray);
        if (text is not { } textNow)
            return;
        if (hintsOff())
        {
            // Operation hints are not shown, but the load tag is
            HideHints();
            var detail = DetailHints(w, ray);
            if (detail.Count > 0)
            {
                hintCard.Prepare(detail, textNow);
                PlaceHints(w);
            }
            return;
        }
        var c = new HintContext
        {
            Vr = lastEye != null,
            InspectShown = Inspector.Shown,
            Zen = Zen,
            Differs = w.FocusWindow is { } focusWindow && focusWindow.Code().Doc().Differs(),
            SideBySide = PanelView.SideBySide,
            Paused = Paused(),
            Errors = w.NextError() != null,
            What = What,
            Juice = Juice,
        };
        var uvOrNull = InspectAt(ray);
        var closing = markHover is { } mh && TitleOf(mh).Marks[markHoverAt] == TitleView.Close;
        var edged = uvOrNull == null && lastEye == null && !Zen ? EdgeWindow(w, ray) : null;
        edgeHoverWindow = edged;
        edgeHover = foundEdge;
        if (edged != null)
            c.Target = HintTarget.Edge;
        else if (closing)
            c.Target = HintTarget.Close;
        else if (uvOrNull is { } uv)
        {
            c.Target = HintTarget.Inspect;
            var rowOrNull = Inspector.Load ? null : Inspector.RowAt(uv);
            c.Openable = rowOrNull is { } row && row.Openable && !row.Cycle;
            c.Editable = !Inspector.Load && rowOrNull is { } r && Editable(r);
            c.Open = rowOrNull is { } rowNow && rowNow.Open;
            c.Jump = Inspector.Load ? Inspector.LoadAt(uv) != null : rowOrNull is { } r2 && r2.Target != "" && InspectView.OnJump(uv);
            c.Scope = rowOrNull is { } r3 && r3.Scopable && InspectView.OnScope(uv);
            c.Crumb = !Inspector.Load && Inspector.CrumbAt(uv) >= 0;
        }
        else if (WindowAt(w, ray) is WindowHit over)
        {
            c.Target = HintTarget.Window;
            var markOrNull = Panel(over.Window).MarkAt(over.Uv.X * over.Window.PxW, over.Uv.Y * over.Window.PxH);
            c.InstanceMark = markOrNull is { } mark && mark.Id != "";
            c.Editable = Paused() && Panel(over.Window).ValueAt(over.Window.Code().Doc(), over.Uv.X * over.Window.PxW, over.Uv.Y * over.Window.PxH) != null;
            c.MoreMark = markOrNull is { } m && m.Id == "";
        }
        var hints = DetailHints(w, ray);
        foreach (var h in HintRules.For(c))
            hints.Add(h);
        hintCard.Prepare(hints, textNow);
        PlaceHints(w);
    }

    // Hints while the mouse belongs to the game: shows only operations that do not depend on what is pointed at
    void ShowGameHints(Workspace w)
    {
        if (text is not { } t || hintsOff())
            return;
        hintCard.Prepare(HintRules.For(new HintContext
        {
            InspectShown = Inspector.Shown,
            Zen = Zen,
            Paused = Paused(),
            Errors = w.NextError() != null,
        }), t);
        PlaceHints(w);
    }

    // Size the hint window to fit the tag text and place it by the screen rule (bottom right corner)
    // Put the on-screen keyboard window on a screen only while shown, and size it to the image. It is first put on desk, and afterwards stays where it was moved
    void PlaceOsk(Workspace w)
    {
        var onOrNull = w.ScreenOf(KeyboardWindow);
        if (onOrNull is { } onNow && !Keyboard.Shown)
        {
            onNow.Windows.Remove(KeyboardWindow);
            KeyboardWindow.Position = null;
            KeyboardWindow.ViewportRect = null;
            KeyboardWindow.ContentRect = null;
            Keyboard.Point(0, -1, -1);
            Keyboard.Point(1, -1, -1);
            return;
        }
        if (!Keyboard.Shown)
            return;
        if (onOrNull == null)
        {
            desk.Windows.Add(KeyboardWindow);
            onOrNull = desk;
        }
        var on = onOrNull ?? throw new Exception("no on");
        var perPx = PanelView.BaseW / PanelView.BasePxW * OskScale;
        KeyboardWindow.Size = new Vec2(OskView.PxW * perPx, OskView.PxH(Keyboard) * perPx);
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (on.Layout is Stack)
            on.Arrange();
    }

    // Where the ray points on the on-screen keyboard (0..1 in the image; null if not pointing at it)
    static Vec2? OskUv(Workspace w, Ray ray)
    {
        if (w.ScreenOf(KeyboardWindow) is not { } on || !on.Shown || KeyboardWindow.Position is not { } position || KeyboardWindow.Size.X <= 0)
            return null;
        if (SurfacePoint(on, ray) is not { } at)
            return null;
        var u = (at.X - position.X) / KeyboardWindow.Size.X + 0.5f;
        var v = 0.5f - (at.Y - position.Y) / KeyboardWindow.Size.Y;
        if (u < 0 || u >= 1 || v < 0 || v >= 1)
            return null;
        return new Vec2(u, v);
    }

    // Highlights the key that the ray of pointer (left hand 0, right hand or mouse 1) points at (no highlight if there is no ray)
    static void PointOsk(Workspace w, int pointer, Ray? rayOrNull)
    {
        var uvOrNull = rayOrNull is { } ray ? OskUv(w, ray) : null;
        Keyboard.Point(pointer, uvOrNull is { } uv ? uv.X : -1, uvOrNull is { } u ? u.Y : -1);
    }

    // If the ray points at a key of the on-screen keyboard, presses that key (sends the same event as a connected keyboard). Returns true if it points at the keyboard
    public static bool PressOsk(Workspace w, Ray ray, int pointer = 1)
    {
        if (OskUv(w, ray) is not { } uv)
            return false;
        Keyboard.Point(pointer, uv.X, uv.Y);
        if (Keyboard.Hovered(pointer) is { } key)
            foreach (var e in Keyboard.Press(key))
                OnEvent(e);
        return true;
    }

    void PlaceHints(Workspace w)
    {
        hintCard.Shown = true;
        HintWindow.Size = new Vec2(hintCard.UsedW() / ViewScale(hud), hintCard.Height() / ViewScale(hud));
        hud.Arrange();
        hintCard.Angle = WindowAngle(w, HintWindow);
        hintCard.Y = WindowY(w, HintWindow);
    }

    // If pointing at a row of the load list or at the load to the right of a panel line, shows that line's load as a text-only line (above the hint tag)
    static List<Hint> DetailHints(Workspace w, Ray ray)
    {
        List<Hint> hints = [];
        if (!Costs.Enabled)
            return hints;
        LineCost? costOrNull = null;
        var place = "";
        var passes = "";
        if (InspectAt(ray) is { } uv)
        {
            if (Inspector.LoadAt(uv) is { } load && load.Cost != null)
            {
                costOrNull = load.Cost;
                place = $"{load.Place}{(load.Sub != "" ? $" ← {load.Sub}" : "")}  {load.Where}";
                passes = load.Draws > 0 ? $"{load.Draws} draws" : "";
            }
        }
        else if (WindowAt(w, ray) is WindowHit over)
        {
            var doc = over.Window.Code().Doc();
            var line = Panel(over.Window).CostLineAt(over.Uv.X * over.Window.PxW, over.Uv.Y * over.Window.PxH);
            var live = line < 0 ? -1 : doc.LiveLine(line - 1);
            costOrNull = live < 0 ? null : Costs.At(doc.Path, live + 1);
            passes = live < 0 ? "" : Costs.PassesAt(doc.Path, live + 1);
            var method = Search.MethodAt(doc.Path, line);
            place = $"{(method != "" ? $"{method}  " : "")}{w.Relative(doc.Path)}:{line}";
        }
        if (costOrNull is { } cost)
            foreach (var s in LoadProfile.Detail(cost, place, passes))
                hints.Add(new Hint { Icon = HintIcon.None, Key = "", Label = s });
        return hints;
    }

    // While the mouse and controllers belong to the game, clears the hints and highlight for the pointed thing
    void HideHints()
    {
        hintCard.Shown = false;
        markHover = null;
        markHoverAt = -1;
        edgeHoverWindow = null;
        pointer = null;
        What = [];
    }

    List<int> NoGaps = Lists.Repeat(0, 0);

    // Width between the focused panel and the running-version board to its left (meters on the surface; 0 if not shown)
    static float OldBoardW()
    {
        var windowOrNull = Work is { } work ? work.FocusWindow : null;
        if (windowOrNull is not { } window || !Panel(window).OldShown)
            return 0;
        var mOrNull = MotionOf(window);
        return PanelView.OldW * (mOrNull is { } m ? m.Scale.Value : window.Scale) + PanelView.OldGap;
    }

    // Places the inspector window on a screen if shown, and removes it if hidden
    static void PlaceInspector(Workspace w)
    {
        // Put it on a screen only while shown. It is first put on the screen where the code panels go. Afterwards, it stays on the screen it was moved to
        var onOrNull = w.ScreenOf(InspectWindow);
        var home = w.Home ?? w.CodeScreen;
        if (onOrNull is { } onNow && !Inspector.Shown)
        {
            onNow.Windows.Remove(InspectWindow);
            InspectWindow.Position = null;
            InspectWindow.ViewportRect = null;
            onOrNull = null;
        }
        if (Inspector.Shown && onOrNull == null)
        {
            // Put it leftmost on the code screen (single row), and last on other screens
            if (home == w.CodeScreen)
                home.Windows.Insert(0, InspectWindow);
            else
                home.Windows.Add(InspectWindow);
            onOrNull = home;
        }
        // While an area is set, line it up right to the left of the focused panel (fit these 2 into the area)
        if (onOrNull == w.CodeScreen && AreaW > 0 && w.FocusWindow is { } focusWindow && w.ScreenOf(focusWindow) == onOrNull)
        {
            var onNow2 = onOrNull ?? throw new Exception("no on");
            onNow2.Windows.Remove(InspectWindow);
            onNow2.Windows.Insert(onNow2.Windows.IndexOrNull(item => item == focusWindow) ?? -1, InspectWindow);
        }
        // The first code panel goes in the middle of the code screen (the inspector is lined up to its left).
        // While fixed to the view, the view cannot be moved sideways, so the focused window is put in the middle
        w.CodeScreen.Origin = null;
        if (w.CodeScreen.Anchor == ScreenAnchor.View && w.Focused() is { } focused && w.CodeScreen.Windows.Contains(focused))
            w.CodeScreen.Origin = focused;
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        foreach (var window in w.CodeScreen.Windows)
            if (window.Content is Code && w.CodeScreen.Origin == null)
                w.CodeScreen.Origin = window;
        // In a single row, the inspector's pixel count and scale decide its size
        InspectWindow.PxW = InspectView.PxW;
        InspectWindow.PxH = InspectView.PxH;
        InspectWindow.Scale = InspectScale();
        // On flat screens, fit it into the rectangle decided by the arrangement rule
        if (onOrNull is { } on && OnPlane(on) && InspectWindow.Position != null)
            InspectView.SetSize(InspectWindow.Size.X * ViewScale(on) / InspectScale(), (InspectWindow.Size.Y * ViewScale(on) - InspectTitleH()) / InspectScale());
        // Do not put focus on a hidden window
        if (w.Focused() == InspectWindow && !TreeVisible())
            w.FocusCode();
    }

    // Inspector's center angle (used by tests that press on the inspector), height, and size (meters at radius Space.R)
    public static float BoardAngle() => Work is { } work ? WindowAngle(work, InspectWindow) : 0;

    static float InspectY()
    {
        return Work is { } work ? WindowY(work, InspectWindow) : 0;
    }

    static Vec2 InspectSize()
    {
        var screenOrNull = Work is { } work ? ScreenFor(work, InspectWindow) : null;
        // On flat screens, the title also fits in the window rectangle
        return screenOrNull is { } screen && OnPlane(screen)
            ? new Vec2(InspectWindow.Size.X * ViewScale(screen), InspectWindow.Size.Y * ViewScale(screen) - InspectTitleH())
            : InspectWindow.Size;
    }

    // Height of the inspector's title band, and the center height
    static float InspectTitleH()
    {
        var screenOrNull = Work is { } work ? ScreenFor(work, InspectWindow) : null;
        return screenOrNull is { } screen && OnPlane(screen) ? BarH(screen, InspectWindow) : PanelView.TitleH * InspectScale();
    }

    // On flat screens, height of the title band taken at the top edge of window's rectangle (meters at radius Space.R)
    static float BarH(Screen screen, Window window)
    {
        return window.ViewportRect is { } whole && whole.W > 0 ? window.TitleBar * window.Size.X / whole.W * ViewScale(screen) : 0;
    }

    static float InspectTitleY()
    {
        return InspectY() + (InspectSize().Y + InspectTitleH()) * 0.5f;
    }

    // If pointing at the inspector, the position within it
    static Vec2? InspectAt(Ray ray)
    {
        if (Work is not { } w || !TreeVisible())
            return null;
        var screen = ScreenFor(w, InspectWindow);
        // Images on flat screens are drawn before Code, so parts hidden behind Code cannot be pointed at
        if (OnPlane(screen) && WindowAt(w, ray) != null)
            return null;
        var size = InspectSize();
        return HitOn(screen, ray, BoardAngle(), InspectY(), size.X, size.Y);
    }

    // If pointing over the pressed panel, select from the pressed point to there
    static void DragTo(Workspace w, Ray ray)
    {
        if (pressed is not { } p || !w.Windows().Contains(p))
            return;
        if (HitWindow(w, p, ray) is { } uv)
            EditorHost.Drag(p.Code().ViewId(), uv.X * p.PxW, uv.Y * p.PxH);
    }

    static void ReleasePress(Workspace w)
    {
        if (pressed is not { } p)
            return;
        EditorHost.Release(p.Code().ViewId(), 0, 0);
        pressed = null;
    }

    static void RequestPick(Ray ray)
    {
        pickPending = true;
        hoverPick = false;
        // Inspect only when pointing at the game image of the version lider is looking at (in XR the game is not drawn in space, so it cannot be pointed at)
        if (lastEye != null)
            return;
        PointGames(pickX, pickY);
        if (gamePointed != null && gamePointed == GameWindow(Watched.Version))
            Watched.Pick(gameUv);
    }

    // Panel body text glyphs at the density that fits the current screen
    MonoText PanelText()
    {
        var density = 1;
        if (Space.Flat)
        {
            var sh = Gfx.Size().Height;
            // On web, Gfx.Size is in CSS px, so the page passes the pixel ratio
            density = PanelView.DensityFor((int)(sh * PixelRatio));
        }
        if (density == 1)
            return text ?? throw new Exception("no text");
        var tOrNull = panelTexts.GetOrNull(density);
        if (tOrNull == null)
        {
            var tNow = MonoText.Make($"lider_mono_{density}", Ttf(), 15, density);
            tOrNull = tNow;
            panelTexts[density] = tNow;
        }
        var t = tOrNull ?? throw new Exception("no t");
        return t;
    }

    static string Ttf()
    {
        return "data/UDEVGothic-Regular.ttf";
    }

    // Board for each panel view
    public static PanelView Panel(Window window)
    {
        var key = $"{window.Code().ViewId()}";
        var panelOrNull = panels.GetOrNull(key);
        if (panelOrNull == null)
        {
            var p = PanelView.Make($"lider_panel_{panels.Count}", window.Code().ViewId());
            panelOrNull = p;
            panels[key] = p;
        }
        var panel = panelOrNull ?? throw new Exception("no panel");
        return panel;
    }

    static Ray PointerRay(float x, float y)
    {
        return Camera3d.ViewportRay(lastVp, x, y, viewportW, viewportH);
    }

    // Screen that window is placed on
    static Screen ScreenFor(Workspace w, Window window)
    {
        return w.ScreenOf(window) ?? w.CodeScreen;
    }

    // Whether it is a flat screen (regardless of what it is fixed to).
    // Things on it are drawn and hit at radius Space.R so they have the same apparent size from straight in front of the viewer, then carried to the screen's distance by Pose
    static bool OnPlane(Screen screen)
    {
        return screen.Shape == ScreenShape.Plane;
    }

    // The view-projection in view coordinates (non-XR: the camera with the default field of view; XR: the eye being drawn), and the matrix from view coordinates to lider's space (identity in non-XR)
    static Mat4 viewVp = Mat4.Identity;
    static Mat4 flatViewVp = Mat4.Identity;
    static Mat4 headToWorld = Mat4.Identity;

    // Whether screen is drawn in viewer coordinates (rather than world coordinates).
    // Always for screens fixed to the view. Outside XR, flat screens too: sliding and zooming the view is for reading the row of panels on the cylinder screen, and does not move flat screens
    static bool ByViewer(Screen screen)
    {
        return screen.Anchor == ScreenAnchor.View || (lastEye == null && OnPlane(screen));
    }

    // Turns a ray in lider's space into the ray used to hit panels on screen (a ray in view coordinates for screens fixed to the view)
    static Ray RayOn(Screen screen, Ray ray)
    {
        if (ByViewer(screen))
        {
            if (lastEye != null)
            {
                var toHead = headToWorld.Inverse();
                ray = new Ray(toHead.MulPoint(ray.Origin), toHead.MulDir(ray.Dir));
            }
            else
            {
                // Ray in view coordinates through the same display pixel
                var px = ViewportOf(lastVp, ray.At(1));
                ray = Camera3d.ViewportRay(flatViewVp, px.X, px.Y, viewportW, viewportH);
            }
        }
        var back = Pose(screen).Inverse();
        return new Ray(back.MulPoint(ray.Origin), back.MulDir(ray.Dir));
    }

    // Matrix that carries screen from the reference layout (cylinder axis through the anchor's origin, height 0) to its current position.
    // Things on the screen are drawn and hit in reference layout coordinates, and carried by this matrix.
    // Flat screens put their position into the surface coordinates and are drawn at radius Space.R, so they are scaled from the origin by the distance ratio and carried to the screen's distance
    static Mat4 Pose(Screen screen)
    {
        if (OnPlane(screen))
        {
            var far = screen.Position.Z / Space.R;
            return Mat4.Scale(new Vec3(far, far, far));
        }
        var deeper = screen.Radius() - Space.R;
        // While the cylinder is unrolled flat, carry straight back
        if (!Xr.Active())
            return Mat4.Translate(new Vec3(0, screen.Position.Y, deeper));
        return Mat4.Translate(new Vec3(deeper * Math.Sin(screen.Angle()), screen.Position.Y, deeper * Math.Cos(screen.Angle())));
    }

    // View-projection for drawing things on screen (world is the view-projection in world coordinates)
    static Mat4 VpOf(Screen screen, Mat4 world)
    {
        return (ByViewer(screen) ? viewVp : world) * Pose(screen);
    }

    // Where ray points on the board of width w and height h centered at angle angle and height y on screen (0..1 within the board).
    // Flat screens are not curved, even in XR
    static Vec2? HitOn(Screen screen, Ray ray, float angle, float y, float w, float h)
    {
        var flat = Space.Flat;
        Space.Flat = flat || screen.Shape == ScreenShape.Plane;
        var uv = Space.HitCurved(RayOn(screen, ray), angle, y, Space.R, w, h);
        Space.Flat = flat;
        return uv;
    }

    // Factor that turns a length on a flat screen (distance Position.Z) into the same apparent length at radius Space.R
    static float ViewScale(Screen screen)
    {
        return Space.R / screen.Position.Z;
    }

    // Cylinder angle of a code panel (lays the panels out if not laid out yet)
    public static float WindowAngle(Workspace w, Window window)
    {
        if (window.Position == null)
            w.Arrange(grab.Window);
        if (window.Position is not { } position)
            return 0;
        var screen = ScreenFor(w, window);
        return OnPlane(screen) ? (screen.Position.X + position.X) / screen.Position.Z : screen.AngleAt(position.X);
    }

    // Child board of a code window that shows the running version side by side (null if there is none)
    public static Window? DiffOf(Window window)
    {
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        foreach (var child in window.Children)
            if (child.Content is Diff)
                return child;
        return null;
    }

    // Make the running-version board a child of the code window only while shown, and place it in front, to the left of the parent (the parent's order does not change)
    static void PlaceDiff(Window window, bool shown)
    {
        var boardOrNull = DiffOf(window);
        if (!shown)
        {
            if (boardOrNull is { } b)
                window.Disown(b);
            return;
        }
        if (boardOrNull == null)
        {
            var b = new Window { Content = new Diff { Code = window.Code() } };
            boardOrNull = b;
            window.Adopt(b);
        }
        var board = boardOrNull ?? throw new Exception("no board");
        board.Size = new Vec2(PanelView.OldW * window.Scale, window.UnscaledSize().Y * window.Scale);
        board.Position = new Vec3(-(window.UnscaledSize().X * window.Scale * 0.5f + PanelView.OldGap + board.Size.X * 0.5f), 0, InspectR - Space.R);
    }

    // Whether it is a window that, on flat screens, fits a title band drawn separately from the body at the top edge of the window rectangle
    static bool TitleInRect(Window window)
    {
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        return window.Content is Code || window.Content is Inspector;
    }

    // Height of the middle of a code panel's body (0 for panels in a single row; changes only while grabbed)
    public static float WindowY(Workspace w, Window window)
    {
        if (window.Position == null)
            w.Arrange(grab.Window);
        if (window.Position is not { } position)
            return 0;
        var screen = ScreenFor(w, window);
        // On flat screens the title also fits in the window rectangle, so the body moves down by the title height
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        return OnPlane(screen)
            ? (screen.Position.Y + position.Y) * ViewScale(screen) - (TitleInRect(window) ? ((window.Content is Inspector) ? BarH(screen, window) : PanelView.TitleH * window.Scale) * 0.5f : 0)
            : position.Y;
    }

    // Panel the ray hits (the focused panel is checked first)
    static WindowHit? WindowAt(Workspace w, Ray ray)
    {
        if (w.FocusWindow is { } focusWindow)
        {
            if (HitWindow(w, focusWindow, ray) is { } uv)
                return new WindowHit { Window = focusWindow, Uv = uv };
        }
        foreach (var window in w.Windows())
        {
            if (window == w.FocusWindow)
                continue;
            if (HitWindow(w, window, ray) is { } uv)
                return new WindowHit { Window = window, Uv = uv };
        }
        return null;
    }

    // Where ray hits window (0..1 within the panel)
    static Vec2? HitWindow(Workspace w, Window window, Ray ray)
    {
        // While moving, points at where it is visible
        var mOrNull = MotionOf(window);
        var scale = mOrNull is { } m ? m.Scale.Value : window.Scale;
        return HitOn(ScreenFor(w, window), ray, mOrNull is { } mNow ? mNow.Angle.Value : WindowAngle(w, window), mOrNull is { } mNow2 ? mNow2.Y.Value : WindowY(w, window), window.UnscaledSize().X * scale, window.UnscaledSize().Y * scale);
    }

    // Window title band. The same one is attached to windows of any content, and placement, hit testing, and drawing are handled in one path
    static readonly Dictionary<Window, TitleView> titles = [];
    static int titleCount = 0;
    // Title mark being pointed at (window and mark number)
    static Window? markHover = null;
    static int markHoverAt = -1;
    // Mark to move to Space
    public const string SpaceMark = "↑";

    // window's title band. Its contents (tabs, name, marks, width) are decided from the current state of the window
    public static TitleView TitleOf(Window window)
    {
        var titleOrNull = titles.GetOrNull(window);
        if (titleOrNull == null)
        {
            var t = TitleView.Make($"lider_title_{titleCount}");
            titleOrNull = t;
            titleCount++;
            titles[window] = t;
        }
        var title = titleOrNull ?? throw new Exception("no title");
        // A panel in its closing animation does not change its contents
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (Work is not { } w || (window.Content is Code && !w.Windows().Contains(window)))
            return title;
        title.Marks.Clear();
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (window.Content is Code)
        {
            var motionOrNull = MotionOf(window);
            title.Tabs = w.TabTitles(window);
            title.Tab = window.Code().Tab;
            // Show the seconds it took to apply the change after the tabs
            title.Label = motionOrNull is { } motion && motion.LandLabel > 0 ? $"{(int)(motion.LandSeconds * 100) / 100.0f}s" : "";
            title.PxW = Panel(window).PxW;
            title.Marks.Add(TitleView.Close);
        }
        else if (window == InspectWindow)
        {
            // While versions are side by side, also show the name of the version being viewed
            title.Label = $"{(Inspector.Load ? "Load" : "Inspector")}{(DraftGame.Shown() ? $": {(Watched.Version == GameVersion.Draft ? DraftGame.Label() : "保存済み")}" : "")}";
            title.PxW = BarPxW(window) ?? InspectView.PxW;
            title.Marks.Add(TitleView.Close);
        }
        else
        {
            title.Label = GameTitle(window);
            title.PxW = BarPxW(window) ?? Math.Max(1, (int)(window.Size.X * PanelView.BasePxW / PanelView.BaseW));
            if (Closable(window))
                title.Marks.Add(TitleView.Close);
            title.Marks.Add(SpaceMark);
        }
        title.Focused = window == w.Focused();
        title.Lit = window == markHover ? markHoverAt : -1;
        return title;
    }

    // For a window with a band height taken at the top edge of its rectangle, the width of the band image (px, at the scale where the band height is PanelView.TitlePx; null if none is taken)
    static int? BarPxW(Window window)
    {
        if (window.ViewportRect is not { } viewportRect || window.TitleBar <= 0)
            return null;
        return Math.Max(1, (int)(viewportRect.W * PanelView.TitlePx / window.TitleBar));
    }

    // Placement of window's title band (null if the band is not shown).
    // The band sits at the top edge of the body. On flat screens it fits in the top edge of the window rectangle
    static TitlePlace? TitlePlaceOf(Workspace w, Window window)
    {
        var screen = ScreenFor(w, window);
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (window.Content is Code)
        {
            // While moving, attach it where it is visible
            var mOrNull = MotionOf(window);
            if (mOrNull == null && window.Position == null)
                return null;
            var scale = mOrNull is { } m ? m.Scale.Value : window.Scale;
            return new TitlePlace
            {
                Screen = screen,
                Angle = mOrNull is { } mNow ? mNow.Angle.Value : WindowAngle(w, window),
                Y = Panel(window).TitleY(mOrNull is { } mNow2 ? mNow2.Y.Value : WindowY(w, window), scale),
                W = window.UnscaledSize().X * scale,
                H = PanelView.TitleH * scale,
                R = Space.R + (mOrNull is { } mNow3 ? mNow3.Z.Value : 0),
            };
        }
        if (window == InspectWindow)
            return TreeVisible() ? new TitlePlace
            {
                Screen = screen,
                Angle = BoardAngle(),
                Y = InspectTitleY(),
                W = InspectSize().X,
                H = InspectTitleH(),
                R = Space.R,
            } : null;
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (!(window.Content is GameView) || window.Position is not { } at || window == w.InSpace || !screen.Shown || !LiderShown(w))
            return null;
        if (!OnPlane(screen))
            return new TitlePlace
            {
                Screen = screen,
                Angle = WindowAngle(w, window),
                Y = WindowY(w, window) + (window.Size.Y + PanelView.TitleH * window.Scale) * 0.5f,
                W = window.Size.X,
                H = PanelView.TitleH * window.Scale,
                R = Space.R,
            };
        if (window.ViewportRect is not { } whole || whole.W <= 0 || window.TitleBar <= 0)
            return null;
        // Convert the band height on the display into a length on the screen surface
        var k = ViewScale(screen);
        var bar = window.TitleBar * window.Size.X / whole.W;
        return new TitlePlace
        {
            Screen = screen,
            Angle = (screen.Position.X + at.X) / screen.Position.Z,
            Y = (screen.Position.Y + at.Y + (window.Size.Y - bar) * 0.5f) * k,
            W = window.Size.X * k,
            H = bar * k,
            R = Space.R,
        };
    }

    // Windows with a title band. Order of drawing in front: images on non-flat screens (inspector, game image), Code (focused window first), images on flat screens
    static List<Window> Titled(Workspace w)
    {
        List<Window> all = [];
        List<bool> planes = [false, true];
        foreach (var plane in planes)
        {
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            foreach (var screen in Screens)
                foreach (var window in screen.Windows)
                    if ((window.Content is GameView || window.Content is Inspector) && OnPlane(screen) == plane)
                        all.Add(window);
            if (plane)
                break;
            if (w.FocusWindow is { } focusWindow)
                all.Add(focusWindow);
            foreach (var window in w.Windows())
                if (window != w.FocusWindow)
                    all.Add(window);
        }
        return all;
    }

    // Title band the ray hits (windows drawn in front are checked first).
    // Images on flat screens are drawn before Code, so bands hidden behind Code cannot be pointed at
    static WindowHit? TitleAt(Workspace w, Ray ray)
    {
        foreach (var window in Titled(w))
        {
            if (HitTitle(w, window, ray) is not { } uv)
                continue;
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            if (!(window.Content is Code) && OnPlane(ScreenFor(w, window)) && WindowAt(w, ray) != null)
                return null;
            return new WindowHit { Window = window, Uv = uv };
        }
        return null;
    }

    static Vec2? HitTitle(Workspace w, Window window, Ray ray)
    {
        return TitlePlaceOf(w, window) is { } place ? HitOn(place.Screen, ray, place.Angle, place.Y, place.W, place.H) : null;
    }

    // Remembers the title mark the ray points at (its background is highlighted)
    static void HoverMarks(Workspace w, Ray ray)
    {
        markHover = null;
        markHoverAt = -1;
        var headOrNull = TitleAt(w, ray);
        var at = headOrNull is { } h ? TitleOf(h.Window).MarkIndexAt(h.Uv.X) : -1;
        if (headOrNull is not { } head || at < 0)
            return;
        markHover = head.Window;
        markHoverAt = at;
    }

    // Redraws the title band textures (call outside the pass to the screen)
    static void PrepareTitles(Workspace w, MonoText text)
    {
        var live = Titled(w);
        // Panels in their closing animation keep being drawn too
        foreach (var (key, value) in motions.Pairs())
            if (!live.Contains(key))
                live.Add(key);
        List<Window> gone = [];
        foreach (var (key2, item) in titles.Pairs())
            if (!live.Contains(key2))
                gone.Add(key2);
        foreach (var window in gone)
            titles.Remove(window);
        foreach (var window in live)
            if (TitlePlaceOf(w, window) != null)
                TitleOf(window).Prepare(text);
    }

    // Draws window's title band (world is the view-projection in world coordinates)
    static void DrawTitle(Workspace w, Window window, Mat4 world)
    {
        if (TitlePlaceOf(w, window) is not { } place || titles.GetOrNull(window) is not { } title || title.Texture is not { } texture)
            return;
        var flat = Space.Flat;
        Space.Flat = flat || OnPlane(place.Screen);
        var on = VpOf(place.Screen, world);
        var k = place.R / Space.R;
        // For Code, the board (PanelView) also draws the title background
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        if (!(window.Content is Code))
            Theme.Plate(on, Theme.Surface, place.Angle, place.Y, Space.R, place.W, place.H);
        Quad3d.Curved(on, texture, new Color(1, 1, 1, 1), place.Angle, place.Y * k, place.R, place.W * k, place.H * k, 0, 1);
        Space.Flat = flat;
    }

    // When the Gfx.Pick result arrives: for a click, opens the first file in the caller chain that is in the list, at that line; when only pointing, puts it in What
    static void TakePick(Workspace w)
    {
        if (!pickPending)
            return;
        if (Watched.PickResult() is not { } hit)
            return;
        pickPending = false;
        if (hoverPick)
        {
            // TODO(tcs): Callers[i].Site
            What = hit.Draw < 0 ? [] : WhatOf(w, hit.Site);
            return;
        }
        if (hit.Draw < 0)
            return;
        // TODO(tcs): Callers[i].Site
        var sites = hit.Site.SplitBy("\n");
        // TODO(tcs): Callers[i].Self
        var selves = hit.Self.SplitBy("\n");
        for (var i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            var colon = TraceLog.LastColon(site);
            if (colon <= 0 || site.Slice(colon + 1).ToIntOrNull() is not { } line)
                continue;
            if (w.Resolve(site.Slice(0, colon)) is not { } path)
                continue;
            w.Remember(w.Here());
            w.FocusCode();
            w.FocusOn(path);
            if (w.Focus() is { } focus) focus.MoveTo(line - 1, 0);
            // Narrow to the instance that drew it (the this of the stack level of the opened line)
            if (i < selves.Count && selves[i] != "")
                ScopeToInstance(selves[i]);
            return;
        }
    }

    // Turns the callers that are in the list into "method (file:line)" lines (MaxWhat of them, innermost first)
    static List<string> WhatOf(Workspace w, string sites)
    {
        List<string> rows = [];
        foreach (var site in sites.SplitBy("\n"))
        {
            var colon = TraceLog.LastColon(site);
            if (colon <= 0 || site.Slice(colon + 1).ToIntOrNull() is not { } line)
                continue;
            if (w.Resolve(site.Slice(0, colon)) is not { } path)
                continue;
            var method = Search.MethodAt(path, line);
            var place = $"{w.Relative(path)}:{line}";
            rows.Add($"{(rows.Count > 0 ? "← " : "")}{(method != "" ? $"{method} ({place})" : place)}");
            if (rows.Count == MaxWhat)
                break;
        }
        return rows;
    }

    const int MaxWhat = 3;

    // Inspects what is drawn at screen (x, y) (when pointing without clicking)
    public static void HoverAt(float x, float y)
    {
        pickX = x;
        pickY = y;
        RequestPick(PointerRay(x, y));
        hoverPick = true;
    }

    // While the mouse rests pointing at a game object, inspects what is drawn every HoverSeconds. Cleared when pointing elsewhere or moving
    void Hover(Workspace w, Ray ray, float mx, float my, float dt)
    {
        var moved = mx != hoverX || my != hoverY;
        hoverX = mx;
        hoverY = my;
        var game = Paused() && InspectAt(ray) == null && TitleAt(w, ray) == null && WindowAt(w, ray) == null && !Search.Shown;
        if (moved || !game)
        {
            hoverStill = 0;
            What = [];
            return;
        }
        hoverStill += dt;
        if (hoverStill < HoverSeconds || pickPending)
            return;
        hoverStill = 0;
        HoverAt(mx, my);
    }

    const float HoverSeconds = 0.25f;

    // Outside XR, sets the screen size and the camera that draws things fixed to the view.
    // If lider's elements have not been drawn yet (while only the game image is shown since startup), the camera that views the world is the default one, with the view not slid
    void SetCameras(int sw, int sh)
    {
        viewportW = sw;
        viewportH = sh;
        flatViewVp = Camera3d.Vp(new Camera3dOptions {
            Eye = new Vec3(0, 0, 0),
            Target = new Vec3(0, 0, 1),
            Fov = Space.FlatFov,
            Near = 0.05f,
            Far = 100,
            Aspect = (float)sw / sh,
        });
        viewVp = flatViewVp;
        headToWorld = Mat4.Identity;
        if (!cameraSet)
            lastVp = Camera3d.Vp(new Camera3dOptions {
                Eye = new Vec3(0, 0, 0),
                Target = new Vec3(0, 0, 1),
                Fov = fov,
                Near = 0.05f,
                Far = 100,
                Aspect = (float)sw / sh,
            });
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) OnQuit();
        foreach (var e in Input.Events()) OnEvent(e);
        var (sw, sh) = Gfx.Size();
        var xr = Xr.Active();
        if (!xr)
            SetCameras(sw, sh);
        // Screens are placed with the default field of view, which does not follow the zoom (fov)
        PutAway();
        // The game lider looks at is the version of the game image window that last had focus (the saved version once the draft version is closed)
        if (Work is { } work && work.Focused() is { } focused && focused.Content is GameView seen)
            Watched.Watch(seen.Version);
        if (!DraftGame.Shown())
            Watched.Watch(GameVersion.Saved);
        backdrop.Fill(Space.FlatFov, (float)sw / sh);
        hud.Fill(Space.FlatFov, (float)sw / sh);
        palette.Fill(Space.FlatFov, (float)sw / sh);
        foreach (var screen in Screens)
            if (OnPlane(screen))
            {
                // The display position where the middle of the screen surface appears, and the length that 1 meter on the surface covers on the display.
                // XR has no display, so use the values seen with the default field of view (used for layout inside windows)
                var perM = sh / (2 * screen.Position.Z * Math.Tan(Space.FlatFov * 0.5f * Math.PI / 180));
                var origin = new Vec2(sw * 0.5f + screen.Position.X * perM, sh * 0.5f - screen.Position.Y * perM);
                if (!xr)
                {
                    origin = SurfacePx(screen, 0, 0);
                    perM = SurfacePx(screen, 1, 0).X - origin.X;
                }
                SetTitleBars(screen, perM);
                screen.Project(origin, perM);
            }
        // Outside XR, a game placed in Space is drawn as a full-screen image (in XR, the game draws directly to the eyes)
        var spacedOrNull = Work is { } w ? w.InSpace : null;
        if (spacedOrNull is { } spaced)
        {
            spaced.TitleBar = 0;
            spaced.ViewportRect = Xr.Active() ? null : new PixelRect { X = 0, Y = 0, W = sw, H = sh };
            spaced.ContentRect = spaced.ViewportRect;
        }
        // Pass the camera looking at Space (from the previous frame) in the same form as Xr.View (forward is -Z)
        var eye = lastVp * Mat4.Scale(new Vec3(1, 1, -1));
        GameApp.SpaceVp = [
            eye.M00, eye.M01, eye.M02, eye.M03, eye.M10, eye.M11, eye.M12, eye.M13,
            eye.M20, eye.M21, eye.M22, eye.M23, eye.M30, eye.M31, eye.M32, eye.M33,
        ];
        GameApp.InSpace = spacedOrNull is { } s && s.Content is GameView inSpace && inSpace.Version == GameVersion.Saved;
        DraftGame.InSpace = spacedOrNull != null && !GameApp.InSpace;
        var savedOrNull = GameWindow(GameVersion.Saved);
        var draftOrNull = GameWindow(GameVersion.Draft);
        // Input goes to both games, as the position within the image of the game window the mouse is over
        var mouse2 = Input.MousePos();
        PointGames(mouse2.X, mouse2.Y);
        // The keyboard is shown to the game only when focus is on the game, and the mouse only while it points at the game
        var keyboard = Work is not { } workNow || workNow.OnGame();
        var mouse = Work is not { } w2 || MouseForGame(w2, mouse2.X, mouse2.Y);
        if (savedOrNull is { } saved)
            GameApp.Step(dt, keyboard, mouse, GamePxW(saved), GamePxH(saved));
        if (draftOrNull is { } draft && Work is { } w3)
            DraftGame.Step(dt, keyboard, mouse, GameApp.Position() >= 0, GamePxW(draft), GamePxH(draft), w3.Docs);
        // XR has no display (it can only draw to the left and right eyes), so images pasted on the display are drawn as surfaces in space inside the pass to the eyes (DrawScene)
        var flat = !xr;
        if (flat)
            ScreenView.Draw(Screens, sw, sh, spacedOrNull is { } spacedNow ? spacedNow.Content.Texture() : null);
        StepTimeline(dt);
        if (flat)
            DrawTimelineBar(sw, sh);
        var change = GameApp.Changed();
        if (change.Reloaded)
            GameReloaded();
        if (change.Notes != "")
            GameReloadNotes(change.Notes);
        if (change.BuildError != "")
            GameBuildFailed(change.BuildError);
        // TODO(tcs): x++ on a line of its own
        if (stepping > 0 && --stepping == 0)
            GameApp.Pause(0);
        DeclareFrame(dt);
    }

    // Window showing (on the display) the game image of version
    static Window? GameWindow(GameVersion version)
    {
        if (Work is { } work && work.InSpace is { } inSpace && inSpace.Content is GameView spaced && spaced.Version == version)
            return inSpace;
        foreach (var screen in Screens)
            foreach (var window in screen.Windows)
                if (window.Content is GameView view && view.Version == version && window.Position != null)
                    return window;
        return null;
    }

    // Pixel count for drawing the game image. On a flat screen pasted on the display, the pixels of the rectangle on the display; on other screens, pixels that fit the window size
    static int GamePxW(Window window)
    {
        return (int)((window.ContentRect is { } contentRect ? contentRect.W : window.Size.X * PanelView.BasePxW / PanelView.BaseW) * PixelRatio);
    }

    static int GamePxH(Window window)
    {
        return (int)((window.ContentRect is { } contentRect ? contentRect.H : window.Size.Y * PanelView.BasePxW / PanelView.BaseW) * PixelRatio);
    }

    // The game image window the mouse last pointed at (null if none), the position within the image, and the width of the image on the display
    static Window? gamePointed = null;
    static Vec2 gameUv = new Vec2(0.5f, 0.5f);
    static float gameScreenW = 1;

    // Passes the position within the game image that display (x, y) points at to both games.
    // If no image is pointed at, uses a position outside the image of the saved version pasted on the display (for an image placed in space, keeps the last pointed position)
    static void PointGames(float x, float y)
    {
        gamePointed = null;
        List<GameVersion> versions = [GameVersion.Draft, GameVersion.Saved];
        foreach (var version in versions)
        {
            var windowOrNull = GameWindow(version);
            var uvOrNull = windowOrNull is { } window ? GameUv(window, x, y) : null;
            if (windowOrNull == null || uvOrNull is not { } uv)
                continue;
            gamePointed = windowOrNull;
            gameUv = uv;
            break;
        }
        var savedOrNull = GameWindow(GameVersion.Saved);
        if (gamePointed == null && savedOrNull is { } saved && saved.ContentRect is { } at)
        {
            gameUv = new Vec2((x - at.X) / at.W, (y - at.Y) / at.H);
            gameScreenW = at.W;
        }
        GameApp.Map.Point(gameUv, gameScreenW);
        DraftGame.Map.Point(gameUv, gameScreenW);
    }

    // If display (x, y) points at window's game image, the position within the image (top left is 0,0). Puts the on-display width of the pointed image in gameScreenW
    static Vec2? GameUv(Window window, float x, float y)
    {
        if (window.ContentRect is { } at)
        {
            if (!at.Contains(x, y))
                return null;
            gameScreenW = at.W;
            return new Vec2((x - at.X) / at.W, (y - at.Y) / at.H);
        }
        if (Work is not { } w || lastEye != null || !ScreenFor(w, window).Shown)
            return null;
        var angle = WindowAngle(w, window);
        var cy = WindowY(w, window);
        var uv = HitOn(ScreenFor(w, window), PointerRay(x, y), angle, cy, window.Size.X, window.Size.Y);
        if (uv == null)
            return null;
        var half = window.Size.X * 0.5f / Space.R;
        gameScreenW = Math.Max(1, Math.Abs(ViewportPoint(Space.At(angle + half, cy, Space.R)).X - ViewportPoint(Space.At(angle - half, cy, Space.R)).X));
        return uv;
    }

    // Text drawn over the images pasted on the display (the recorded-frames bar)
    MonoText? labelText = null;
    SpriteBatch? labelBatch = null;

    // Windows on flat screens that show an image (game image, inspector) get a title band height.
    // The height has the same apparent size as the Code title band (perM is the length that 1 meter on the surface covers on the display).
    // While lider's elements are hidden (only the game is shown), the band is not shown
    static void SetTitleBars(Screen screen, float perM)
    {
        var bar = Math.Round(PanelView.TitleH * (Space.Flat ? Space.FlatScale : 1) / ViewScale(screen) * perM);
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        foreach (var window in screen.Windows)
            if (window.Content is GameView || window.Content is Inspector)
                window.TitleBar = Work is { } work && LiderShown(work) ? bar : 0;
    }

    // Whether it is a game image window that can be closed (the saved version cannot be closed)
    static bool Closable(Window window)
    {
        return window.Content is GameView view && view.Version == GameVersion.Draft;
    }

    static string GameTitle(Window window)
    {
        if (Closable(window))
            return DraftGame.Label();
        return DraftGame.Shown() ? "保存済み" : "Game";
    }

    void DrawTimelineBar(int sw, int sh)
    {
        if (TimelineRect() == null)
            return;
        var density = Math.Max(1, (int)Math.Round(PixelRatio));
        if (labelText is not { } lt || lt.Density != density)
            labelText = MonoText.Make($"lider_label_{density}", Ttf(), 15, density);
        if (labelBatch is not { } labelBatchNow || labelBatchNow.LogicalW != sw || labelBatchNow.LogicalH != sh)
            labelBatch = new SpriteBatch { Key = "lider_label", LogicalW = sw, LogicalH = sh };
        var lb = labelBatch ?? throw new Exception("no label batch");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        lb.Begin();
        DrawTimeline();
        lb.Flush();
        Gfx.EndPass();
    }

    // Passes event to the game's OnEvent (while side by side, to the draft version too)
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    static void SendGame(InputEvent e)
    {
        // TODO(tcs): Kind of InputEvent is gone
        // TODO(tcs): X of InputEvent is gone
        // TODO(tcs): Y of InputEvent is gone
        if (e.Kind == EventKind.MouseButtonDown || e.Kind == EventKind.MouseButtonUp || e.Kind == EventKind.MouseMotion)
            PointGames(e.X, e.Y);
        GameApp.Send(e);
        DraftGame.Send(e);
    }

    // Shows / stops showing the saved version and the draft version side by side (splits the backdrop screen evenly into left and right)
    public static void ToggleCompare()
    {
        if (DraftGame.Shown())
        {
            DraftGame.Close();
            // If the window being closed has focus, move it to the saved version's window
            if (Work is { } work && draftWindow != null && work.Focused() == draftWindow)
                work.FocusTo(gameWindow);
            if (Work is { } w && draftWindow != null && w.InSpace == draftWindow)
                w.TakeFromSpace();
            if (draftWindow is { } dw)
                foreach (var screen in Screens)
                    screen.Windows.Remove(dw);
            draftWindow = null;
            return;
        }
        DraftGame.Open(GameApp.Project);
        var draftWindowNow = new Window { Content = new GameView { Version = GameVersion.Draft } };
        draftWindow = draftWindowNow;
        // The game image is placed before the code panels
        backdrop.Windows.Insert(1, draftWindowNow);
    }

    // Whether the code panels are on the same screen as the game image (backdrop).
    // If false, the code panels are on the code screen in front, overlaid translucently on the game image
    public static bool Tiled() => Work is { } work && work.Home == backdrop;

    // Arrangements: the 2 built-in ones (overlay, side by side) and the ones users recorded. Looked up by name
    public static readonly List<Arrangement> Arrangements = [];
    // Arrangements recorded by users (written to a file)
    static readonly List<Arrangement> savedArrangements = [];
    // Name of the arrangement restored last
    public static string ArrangementName = "";
    // Whether the file of recorded arrangements has been read
    bool arrangementsLoaded = false;
    public const string Overlay = "overlay";
    public const string SideBySide = "side-by-side";

    static string ArrangementsPath(Workspace w)
    {
        return $"{w.Root}/.lider/arrangements.txt";
    }

    // Creates the built-in arrangements (from the screen shapes and positions at startup)
    void BuiltinArrangements(Workspace w)
    {
        Arrangements.Clear();
        savedArrangements.Clear();
        arrangementsLoaded = false;
        // Overlay: the game image fills the display, and the inspector and code panels are overlaid translucently on the code screen in front
        var overlay = Arrangement.Capture(Overlay, w);
        // Side by side: the game image on the left, the code panels and inspector stacked on the right
        var side = Arrangement.Capture(SideBySide, w);
        List<Arrangement> as1 = [overlay, side];
        foreach (var a in as1)
            foreach (var spec in a.Screens)
            {
                spec.Windows.Clear();
                var tiled = a == side;
                if (spec.Name == backdrop.Name)
                {
                    // The side-by-side arrangement is placed in the world (in XR it does not follow the head, and you can turn your head to see to the edges)
                    if (tiled)
                        spec.Anchor = ScreenAnchor.World;
                    spec.Layout = tiled ? "MainStack mains=1" : "Even";
                    spec.Windows.Add("game:saved");
                    spec.Windows.Add("game:draft");
                    if (tiled)
                    {
                        spec.Windows.Add(Arrangement.AllCode);
                        spec.Windows.Add("inspector");
                    }
                }
                else if (spec.Name == w.CodeScreen.Name && !tiled)
                {
                    spec.Windows.Add("inspector");
                    spec.Windows.Add(Arrangement.AllCode);
                }
            }
        Arrangements.Add(side);
        Arrangements.Add(overlay);
        ArrangementName = Overlay;
        RegisterArrangements();
    }

    // Registers, for each arrangement, a command that restores it
    static void RegisterArrangements()
    {
        foreach (var a in Arrangements)
        {
            var name = a.Name;
            _ = CommandTable.Register($"arrange:{name}", $"配置「{name}」に戻す", () => With(w => Arrange(name)));
        }
    }

    // Reads the file of recorded arrangements once, when it becomes readable. Arrangements with the same name are replaced by the recorded ones
    // Key bindings: users' changes are written to a per-user file (independent of the project), keys.txt in lider's data directory
    const string KeysPath = "liderdata/keys.txt";
    bool keysLoaded = false;
    // Command that the next pressed key is bound to (null if not waiting)
    public static string? KeyFor = null;

    void LoadKeys()
    {
        if (keysLoaded)
            return;
        var file = Io.LoadText(KeysPath);
        if (file.Status == IoStatus.Pending)
            return;
        keysLoaded = true;
        if (file.Text is not { } text)
            return;
        Keymap.Load(text);
        // At least one key that brings focus back from the game is always needed
        if (Keymap.StrokeOf("focus:game") == "")
            Keymap.Bind("f1", "focus:game");
    }

    static void SaveKeys()
    {
        _ = Io.SaveText(KeysPath, $"{Keymap.Lines().Join("\n")}\n");
    }

    static string KeyPrompt(string name)
    {
        var now = Keymap.ShownOf(name);
        return $"{name} の key を押す (今は {(now != "" ? now : "無し")}。Esc でやめる)";
    }

    // Binds the key pressed while waiting to the command keyFor. Esc cancels. For keys that cannot be bound, shows the reason and keeps waiting
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    static void TakeKey(Workspace w, InputEvent e)
    {
        var name = KeyFor ?? throw new Exception("no key for");
        // TODO(tcs): Key of InputEvent is gone
        // TODO(tcs): Plain of InputEvent is gone
        var keyOrNull = EditorHost.NameOf(e.Key, e.Plain);
        // TODO(tcs): Key of InputEvent is gone
        if (e.Key == Keys.Escape || keyOrNull is not { } key)
        {
            KeyFor = null;
            Search.Cancel(w);
            return;
        }
        var stroke = Keymap.Stroke(key);
        if (!Keymap.Assignable(stroke))
        {
            Search.Prompt = $"{Keymap.Shown(stroke)} は割り当てられない (Ctrl か Alt を付けた key か、F key)";
            return;
        }
        // Do not let other commands take the key that brings focus back from the game
        if (name != "focus:game" && Keymap.Binds(key, "focus:game"))
        {
            Search.Prompt = $"{Keymap.Shown(stroke)} は focus:game の key なので割り当てられない";
            return;
        }
        Keymap.Bind(stroke, name);
        SaveKeys();
        KeyFor = null;
        Search.Cancel(w);
    }

    void LoadArrangements(Workspace w)
    {
        if (arrangementsLoaded)
            return;
        var file = Io.LoadText(ArrangementsPath(w));
        if (file.Status == IoStatus.Pending)
            return;
        arrangementsLoaded = true;
        if (file.Text is not { } text)
            return;
        foreach (var a in Arrangement.Read(text))
            Keep(a);
        RegisterArrangements();
    }

    // Adds recorded arrangements to the list (ones with the same name are replaced)
    static void Keep(Arrangement a)
    {
        Replace(savedArrangements, a);
        Replace(Arrangements, a);
    }

    static void Replace(List<Arrangement> list, Arrangement a)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i].Name == a.Name)
            {
                list[i] = a;
                return;
            }
        list.Add(a);
    }

    // Restores the named arrangement (false if missing)
    public static bool Arrange(string name)
    {
        if (Work is not { } w)
            return false;
        foreach (var a in Arrangements)
        {
            if (a.Name != name)
                continue;
            // The shown inspector is also placed where the arrangement decides
            PlaceInspector(w);
            a.Apply(w);
            ArrangementName = name;
            // Reset the sideways view slide when the arrangement changes
            viewTarget = 0;
            viewX.Snap(0);
            followed = null;
            // At the new place, it grows from a small size, the same as when opened
            motions.Clear();
            PlaceInspector(w);
            return true;
        }
        return false;
    }

    // Restores the arrangement after the current one in the list
    public static void NextArrangement()
    {
        var at = 0;
        for (var i = 0; i < Arrangements.Count; i++)
            if (Arrangements[i].Name == ArrangementName)
                at = i;
        if (Arrangements.Count > 0)
            _ = Arrange(Arrangements[(at + 1) % Arrangements.Count].Name);
    }

    // Records the current arrangement as name and writes it to the file (overwrites an arrangement with the same name)
    public static void SaveArrangement(string name)
    {
        if (Work is not { } w)
            return;
        Keep(Arrangement.Capture(name, w));
        ArrangementName = name;
        List<string> lines = [];
        foreach (var a in savedArrangements)
            foreach (var line in a.Lines())
                lines.Add(line);
        _ = Io.SaveText(ArrangementsPath(w), $"{lines.Join("\n")}\n");
        RegisterArrangements();
    }

    // Game states recorded with names (the list index is the record number). Records last until lider is closed
    static readonly List<string> savedStates = [];
    // Start of the record numbers (a range that does not overlap the recorded frames or the record numbers copied to the draft version)
    const int StateSlots = 2000000;
    // Reason a state could not be recorded or restored, or a value could not be written (shown in the focused window; cleared the next time it succeeds)
    public static string StateNotice = "";

    // Records the game state of the version lider is looking at as name (overwrites if the name exists). Each time, registers the command state:load:<name> that restores it
    public static void SaveState(string name)
    {
        if (name == "")
            return;
        var at = savedStates.IndexOrNull(item => item == name) ?? -1;
        if (at < 0)
        {
            at = savedStates.Count;
            savedStates.Add(name);
            _ = CommandTable.Register($"state:load:{name}", $"状態「{name}」に戻す", () => With(w => LoadState(name)));
        }
        StateNotice = Watched.Save(StateSlots + at) is not { } error ? "" : $"状態「{name}」を控えられません: {error}";
    }

    // Whether it is an inspector value row that can be rewritten while paused (expand/collapse rows, method rows, and separator rows cannot be written)
    static bool Editable(InspectRow row)
    {
        return Paused() && !row.Openable && row.Text != "";
    }

    // A value was pressed while paused: a bool is toggled; for anything else, the user types a new value in the search field
    public static void EditValue(Workspace w, string path, string text)
    {
        if (!Paused())
            return;
        if (text == "true" || text == "false")
            SetValue(path, text == "true" ? "false" : "true");
        else
            Search.Ask(w, $"{path} (今 {text}) =", typed => SetValue(path, typed));
    }

    // Rewrites the value at path in the game of the version lider is looking at to the value of text (only while paused). If it cannot be written, reports the reason
    public static void SetValue(string path, string text)
    {
        StateNotice = Watched.Set(path, text) is not { } error ? "" : $"{path} に書けません: {error}";
    }

    // Loads the state recorded as name into the game of the version lider is looking at. If it cannot be loaded, the game keeps running as is and the reason is reported
    public static void LoadState(string name)
    {
        if (savedStates.IndexOrNull(item => item == name) is not { } at)
            return;
        StateNotice = Watched.Load(StateSlots + at) is not { } error ? "" : $"状態「{name}」に戻せません: {error}";
    }

    // Moves window to the next screen (cycles through the screens that lay out windows).
    // Screens whose rule stacks from an edge (hints, search) are for showing fixed things, so they are not move targets
    public static void MoveToNextScreen(Workspace w, Window window)
    {
        if (w.ScreenOf(window) is not { } on)
            return;
        var at = Screens.IndexOrNull(item => item == on) ?? -1;
        for (var i = 1; i < Screens.Count; i++)
        {
            var next = Screens[(at + i) % Screens.Count];
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            if (next.Layout is Stack)
                continue;
            w.MoveTo(window, next);
            // At the new place, it grows from a small size, the same as when opened
            motions.Remove(window);
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            if (window.Content is Code)
                w.Home = next == w.CodeScreen ? null : next;
            return;
        }
    }

    // Fits the panel size to Zen. The px for one panel to fit on the display is decided by the panel's px size (scale) and the field of view
    static void FitWindows()
    {
        if (Work is not { } w)
            return;
        foreach (var window in w.Windows())
        {
            window.PxW = window.WidthPx;
            window.PxH = window.HeightPx;
            if (ZenShown() && window == w.FocusWindow)
            {
                if (lastEye != null)
                    window.PxW = PanelView.BasePxW * 3 / 2;
                else
                {
                    var (sw, sh) = Gfx.Size();
                    var half = w.CodeScreen.Radius() * Math.Tan(fov * 0.5f * Math.PI / 180);
                    var perPx = PanelView.BaseW / PanelView.BasePxW * window.Scale;
                    window.PxW = Math.Max(window.PxW, (int)(2 * half * sw / sh * ZenFill / perPx));
                    window.PxH = Math.Max(window.PxH, (int)(2 * half * ZenFill / perPx) - PanelView.TitlePx);
                }
            }
            // On flat screens, fit the title and body exactly into the rectangle decided by the arrangement rule
            var screen = ScreenFor(w, window);
            if (OnPlane(screen) && window.Position != null)
            {
                var perPx = PanelView.BaseW / PanelView.BasePxW * window.Scale / ViewScale(screen);
                // To avoid overflowing the rectangle, the user-set minimum size (Window.MinPxW) is not applied
                window.PxW = Math.Max(1, (int)(window.Size.X / perPx));
                window.PxH = Math.Max(1, (int)(window.Size.Y / perPx) - PanelView.TitlePx);
            }
            var panel = Panel(window);
            panel.PxW = window.PxW;
            panel.PxH = window.PxH;
        }
    }

    // Highlights the edge being pointed at or dragged (world is the view-projection in world coordinates)
    void DrawEdge(Workspace w, Mat4 world)
    {
        var windowOrNull = sizing ?? edgeHoverWindow;
        var edge = sizing != null ? sizingEdge : edgeHover;
        if (windowOrNull is not { } window || window.Position is not { } at)
            return;
        var screen = ScreenFor(w, window);
        var color = new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.9f);
        var line = 0.005f / Apparent(screen);
        if ((edge & 1) != 0)
            SurfaceQuad(screen, world, new Vec4(at.X + window.Size.X * 0.5f + line, at.Y, line, window.Size.Y), color, null);
        if ((edge & 2) != 0)
            SurfaceQuad(screen, world, new Vec4(at.X, at.Y - window.Size.Y * 0.5f - line, window.Size.X, line), color, null);
    }

    // Width of the part of a window edge that is dragged to resize (meters; apparent length at radius Space.R; outside the window)
    const float EdgeW = 0.018f;

    // Edge of the pointed window. Sum of 1 for right and 2 for bottom (0 if none is hit).
    // Only edges that the rule of the window's screen allows can be dragged
    public static int EdgeAt(Workspace w, Window window, Ray ray)
    {
        var screen = ScreenFor(w, window);
        if (grab.Holding() || window.Position is not { } position || !screen.Shown)
            return 0;
        var can = screen.Layout.Edges(screen, window);
        var pOrNull = can != 0 ? SurfacePoint(screen, ray) : null;
        if (pOrNull is not { } p)
            return 0;
        var band = EdgeW / Apparent(screen);
        var x = p.X - (position.X + window.Size.X * 0.5f);
        var y = position.Y - window.Size.Y * 0.5f - p.Y;
        // Outside the right edge and outside the bottom edge (both at the corner)
        if (x < -window.Size.X || x >= band || y < -window.Size.Y || y >= band)
            return 0;
        return ((can & 1) != 0 && x >= 0 ? 1 : 0) + ((can & 2) != 0 && y >= 0 ? 2 : 0);
    }

    // Finds an outer right or bottom edge of a window (the focused window is checked first). Puts the edge direction in foundEdge
    static Window? EdgeWindow(Workspace w, Ray ray)
    {
        foundEdge = 0;
        if (w.Focused() is { } focused)
        {
            foundEdge = EdgeAt(w, focused, ray);
            if (foundEdge != 0)
                return focused;
        }
        foreach (var screen in Screens)
            foreach (var window in screen.Windows)
            {
                foundEdge = EdgeAt(w, window, ray);
                if (foundEdge != 0)
                    return window;
            }
        return null;
    }

    // Moves the dragged edge to where the ray points (the screen rule decides which borders move and how)
    public static void DragEdge(Workspace w, Ray ray)
    {
        if (sizing is not { } window || Zen || window.Position is not { } position)
            return;
        var screen = ScreenFor(w, window);
        if (SurfacePoint(screen, ray) is not { } p)
            return;
        // The edge does not necessarily move by as much as the size grew (a non-moving window in the middle expands to both sides), so repeat until the edge comes close to the pointed place
        for (var i = 0; i < 4 && window.Position != null; i++)
        {
            var right = position.X + window.Size.X * 0.5f;
            var bottom = position.Y - window.Size.Y * 0.5f;
            screen.Layout.Grow(screen, window, (sizingEdge & 1) != 0 ? p.X - right : 0, (sizingEdge & 2) != 0 ? bottom - p.Y : 0);
            screen.Arrange();
            // For rules where the edge does not move even after relayout (the size is decided on the next frame), the next drag continues bringing it closer
            if (window.Position == null || (position.X + window.Size.X * 0.5f == right && position.Y - window.Size.Y * 0.5f == bottom))
                break;
        }
    }

    // Grows the focused window's width by dx and its height by dy meters (apparent length at radius Space.R)
    static void GrowFocused(Workspace w, float dx, float dy)
    {
        if (w.Focused() is not { } window || window.Position == null)
            return;
        var screen = ScreenFor(w, window);
        screen.Layout.Grow(screen, window, dx / Apparent(screen), dy / Apparent(screen));
        // A Code window is lifted slightly while it is moved by keys
        if (window == w.FocusWindow)
        {
            keyMoved = window;
            keyLift = 0.3f;
        }
    }

    // Notifies the rule of the screen that holds the focused window
    static void TellLayout(Workspace w, string message)
    {
        if ((w.Focused() ?? w.FocusWindow) is { } window)
            _ = ScreenFor(w, window).Layout.Tell(message);
    }

    public static void StartEdge(Window window, int edge)
    {
        sizing = window;
        sizingEdge = edge;
    }

    public static void EndEdge()
    {
        sizing = null;
    }

    static Window? sizing = null;
    static int sizingEdge = 0;
    int edgeHover = 0;
    static int foundEdge = 0;
    Window? edgeHoverWindow = null;

    // Fraction of the display taken by a Zen panel
    const float ZenFill = 0.96f;

    void DeclareFrame(float dt)
    {
        FitWindows();
        DeclareGap.Frame++;
        if (Work is not { } w)
            return;
        Space.Flat = !Xr.Active();
        LoadArrangements(w);
        LoadKeys();
        // When the search field is closed, also stop waiting for a key
        if (!Search.Shown)
            KeyFor = null;
        PlaceInspector(w);
        // Records are received and discarded even while lider is not shown (not accumulated)
        if (Inspector.Tree.ScopeId != tracedScope)
        {
            tracedScope = Inspector.Tree.ScopeId;
            w.Trace.ForgetLines();
        }
        w.Trace.Take(tracedScope != "" ? InspectTree.ScopePin : "");
        Costs.Refresh();
        Costs.Viewing = Inspector.Shown && Inspector.Load;
        // While viewing the profile, show load numbers in place of line numbers (line numbers are not drawn, and the column is wide enough for 4 digits)
        var numbersOff = Costs.Enabled && Costs.Viewing;
        DocView.LineNumbers = !numbersOff;
        DocView.MinNumberWidth = numbersOff && text != null ? PanelView.NumberCells * PanelText().CellW : 0;
        LogFocus(w);
        if (!LiderShown(w) || !Quad3d.Ensure())
            return;
        PanelView.DeclareShaders();
        Opacity = Ease.Toward(Opacity, w.OnGame() ? GameOpacity : 1, dt, 0.25f);
        if (text == null)
        {
            var t = MonoText.Make("lider_mono", Ttf(), 15);
            text = t;
            // Match the editor width and line height to lider's columns
            Document.Boot(t.CellW, t.LineH);
            Session.ScrollTops();
        }
        var textNow = text ?? throw new Exception("no text");
        var panelText = PanelText();
        w.Tick(dt);
        if (w.FocusWindow is { } focusWindow)
            EditorHost.Focus(focusWindow.Code().ViewId());
        EditorHost.Step();
        w.Sync();
        TakePick(w);

        Cues.Declare();
        Fields.Refresh();
        FollowScope();
        // Collect the field declarations of the panels and the method declarations of the inspector
        var now = fieldFrames;
        fieldFrames++;
        if (now % ScanFrames == 0)
            Search.Refresh(w);
        // Texture redraws are done outside the pass to the display
        foreach (var window in w.Windows())
        {
            if (Space.Flat && !window.Sized)
            {
                window.Sized = true;
                window.Scale = Space.FlatScale;
            }
            var panel = Panel(window);
            panel.Errors = w.ErrorsIn(window.Code().Doc().Path);
            panel.Notices = InitNotices(w, window);
            panel.ErrorsVersion = w.ErrorsVersion;
            panel.Costs = Costs;
            panel.Fields = Fields.For(Search.DeclarationsIn(window.Code().Doc().Path), EditorHost.FirstLine(window.Code().ViewId()), EditorHost.LastLine(window.Code().ViewId()));
            var differs = window == w.FocusWindow && window.Code().Doc().Differs();
            panel.OldShown = differs && PanelView.SideBySide && !ZenShown();
            PlaceDiff(window, panel.OldShown);
            panel.Inline = differs && !PanelView.SideBySide;
            EditorHost.SetGaps(window.Code().ViewId(), panel.Inline ? window.Code().Doc().InlineGaps() : NoGaps);
            _ = panel.Prepare(window.Code().Doc(), panelText, w.Trace);
        }
        w.Arrange(grab.Window);
        // Panels in their closing animation are not redrawn, but they are drawn, so keep declaring the texture
        foreach (var (key, value) in motions.Pairs())
            if (!w.Windows().Contains(key))
                Panel(key).Declare(panelText);
        // Keep the atlas even for text other than the panel body text, since hints and inspect use it
        textNow.Glyphs.Ensure();
        if (Search.Shown || Inspector.Shown)
            Search.Refresh(w);
        Inspector.Prepare(panelText, w, Search, Fields, Costs);
        PrepareTitles(w, panelText);
        if (Search.Shown)
            searchView.Prepare(Search, panelText);
        PrepareScreenTags(w, panelText);
        PlaceOsk(w);
        if (Keyboard.Shown)
            oskView.Prepare(Keyboard, panelText);
        AssetBoard.Prepare(w.ShownAsset, w.ShownAsset == "" ? "" : w.Relative(w.ShownAsset), panelText);
        PlacePalette(w);
        Animate(w, dt);

        if (Xr.Active())
        {
            var leftOrNull = Xr.View(XrEye.Left, 0.05f, 100);
            var rightOrNull = Xr.View(XrEye.Right, 0.05f, 100);
            if (leftOrNull is not { } left || rightOrNull is not { } right)
                return;
            if (!anchor.IsSet())
                anchor.Recenter(left, right);
            lastEye = left;
            gaze = Gaze(left, right);
            headToWorld = HeadToWorld(left, right);
            // The pointing ray is the first available of: the pressing hand, the right hand, the left hand
            var aim = (activeHand >= 0 ? HandRay(activeHand) : null) ?? HandRay(1) ?? HandRay(0) ?? gaze;
            for (var h = 0; h < 2; h++)
                AimAt(h, HandRay(h));
            // The left hand's Y toggles the on-screen keyboard
            var y = Xr.Input(XrHand.Left) is { } leftHand && leftHand.Secondary;
            if (y && !oskButton)
                Keyboard.Shown = !Keyboard.Shown;
            oskButton = y;
            // On the on-screen keyboard, the key each hand points at lights up
            for (var h = 0; h < 2; h++)
                PointOsk(w, h, HandRay(h));
            Triggers(w, w.OnGame());
            if (!w.OnGame())
            {
                if (!Search.Shown)
                    w.Look(WindowAt(w, gaze) is { } windowAt ? windowAt.Window : null, dt);
                Controllers(w, aim, dt);
                ShowHints(w, aim);
            }
            else
                HideHints();
            DrawEye(w, left);
            DrawEye(w, right);
            return;
        }
        lastEye = null;

        _ = Gfx.Size();
        // The sideways view slide and the width that fits on the display are counted in meters on the code screen surface
        var depth = w.CodeScreen.Radius();
        var halfViewportH = depth * Math.Tan(fov * 0.5f * Math.PI / 180);
        var mouse = Input.MousePos();
        var forGame = MouseForGame(w, mouse.X, mouse.Y);
        if (!forGame && Input.MouseDown(MouseButton.Right) && !grab.Holding() && HeldScreen == null)
        {
            var dx = Input.MouseDelta().X;
            viewTarget -= dx * 2 * halfViewportH / viewportH;
            viewX.Snap(viewTarget);
        }
        var pxPerM = viewportH / (2 * halfViewportH);
        if (AreaW > 0)
            FitArea(w, pxPerM);
        else
            FollowFocus(w, halfViewportH * viewportW / viewportH);
        viewX.Step(viewTarget, dt);
        // Moving the view causes parallax between layers, so the view stays at the origin and things are shifted sideways in proportion to depth (every layer shifts by the same angle).
        // If an area is set, align vertically with the middle of the area too
        var slide = Mat4.Identity;
        slide = slide with { M02 = -viewX.Value / depth };
        if (AreaW > 0)
        {
            // The panel title sits above the body, so align the middle of the height including the title (height TitleH / 2 on the surface) with the middle of the area
            slide = slide with { M12 = ((viewportH * 0.5f - AreaY - AreaH * 0.5f) / pxPerM - AreaCenterY() - w.CodeScreen.Position.Y) / depth };
        }
        lastVp = Camera3d.Vp(new Camera3dOptions {
            Eye = new Vec3(0, 0, 0),
            Target = new Vec3(0, 0, 1),
            Fov = fov,
            Near = 0.05f,
            Far = 100,
            Aspect = (float)viewportW / viewportH,
        }) * slide;
        cameraSet = true;
        PointOsk(w, 0, null);
        PointOsk(w, 1, PointerRay(mouse.X, mouse.Y));
        if (!forGame)
        {
            Hover(w, PointerRay(mouse.X, mouse.Y), mouse.X, mouse.Y, dt);
            ShowHints(w, PointerRay(mouse.X, mouse.Y));
        }
        else
        {
            HideHints();
            ShowGameHints(w);
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        DrawScene(w, lastVp);
        Gfx.EndPass();
    }

    // Sets the display area where the inspector and the focused panel are placed (if w is 0, no area is set)
    public static void SetArea(float x, float y, float w, float h)
    {
        AreaX = x;
        AreaY = y;
        AreaW = w;
        AreaH = h;
    }

    // Decides the inspector and panel sizes and the view so they fit in the area.
    // pxPerM is the pixels per 1 meter on the surface (radius R). The inspector is in front (InspectR), so it looks R / InspectR times larger
    static void FitArea(Workspace w, float pxPerM)
    {
        // The inspector goes at the left of the area, at the same height as the panel body
        InspectView.SetSize(AreaW * AreaBoard / pxPerM / InspectScale(), (AreaH / pxPerM - PanelView.TitleH * Space.FlatScale) / InspectScale());
        var gap = Strip.Gap * pxPerM;
        foreach (var window in w.Windows())
        {
            var pxW = (int)((AreaW * (1 - AreaBoard) - gap) / pxPerM / window.Scale / PanelView.BaseW * PanelView.BasePxW);
            var pxH = (int)((AreaH / pxPerM / window.Scale - PanelView.TitleH) / PanelView.BaseW * PanelView.BasePxW);
            if (window.WidthPx != pxW || window.HeightPx != pxH)
                window.Resize(pxW, pxH);
        }
        if (w.FocusWindow is not { } focus)
        {
            // If there is no panel, align the inspector's left edge with the area's left edge
            if (TreeVisible())
            {
                viewTarget = BoardAngle() * Space.R - InspectSize().X * 0.5f - (AreaX - viewportW * 0.5f) / pxPerM;
                viewX.Snap(viewTarget);
            }
            return;
        }
        if (grab.Holding())
            return;
        // Align the panel's right edge with the area's right edge
        var right = WindowAngle(w, focus) * Space.R + focus.UnscaledSize().X * focus.Scale * 0.5f;
        viewTarget = right - (AreaX + AreaW - viewportW * 0.5f) / pxPerM;
    }

    // When focus moves or a panel moves, move the view target until the focused panel is visible (after the row is moved, it does not follow until the next move)
    void FollowFocus(Workspace w, float halfViewport)
    {
        var windowOrNull = w.FocusWindow;
        // If there are no code panels, move the inspector to the left edge of the display
        if (windowOrNull == null && TreeVisible() && ScreenFor(w, InspectWindow) == w.CodeScreen)
            viewTarget = BoardAngle() * Space.R - InspectSize().X * 0.5f - FollowMargin + halfViewport;
        if (windowOrNull is not { } window || grab.Holding() || ScreenFor(w, window) != w.CodeScreen)
            return;
        var angle = WindowAngle(w, window);
        // If the inspector is lined up right to the left of the focused panel, move the view so the inspector is visible too (its left edge; 0 if not lined up)
        var row = w.CodeScreen.Windows;
        var beside = TreeVisible() && row.Contains(InspectWindow) && (row.IndexOrNull(item => item == InspectWindow) ?? -1) == (row.IndexOrNull(item => item == window) ?? -1) - 1;
        var board = beside ? BoardAngle() * Space.R - InspectSize().X * 0.5f : 0;
        if (window == followed && angle == followedAngle && window.Scale == followedScale && board == followedBoard && OldBoardW() == followedOld)
            return;
        followed = window;
        followedAngle = angle;
        followedScale = window.Scale;
        followedBoard = board;
        followedOld = OldBoardW();
        var half = window.UnscaledSize().X * window.Scale * 0.5f;
        // Include the running-version board to the left of the panel
        var left = beside ? Math.Min(board, angle * Space.R - half - OldBoardW()) : angle * Space.R - half - OldBoardW();
        // If the board and the panel do not both fit, show the board side (the right end of the panel has less text)
        var right = Math.Min(angle * Space.R + half, left + 2 * (halfViewport - FollowMargin));
        viewTarget = Space.FollowX(viewTarget, (left + right) * 0.5f, (right - left) * 0.5f + FollowMargin, halfViewport);
    }

    // Width left outside the panel when the view follows it (meters)
    const float FollowMargin = 0.03f;

    // Height of the floor where panels cast light, and distance from the cylinder axis (the origin is the midpoint of both eyes after Recenter; the floor height is provisional)
    const float FloorY = -1.1f;
    const float FloorR = Space.R * 0.8f;

    // Recorded-frames bar: part of the game image window, shown over the bottom edge of the image only while paused (the image is not shrunk).
    // Bar height, width and height of the paused-position mark, and gap from the image edge (screen coordinates)
    const float TimelineH = 4;
    const float TimelineMarkW = 3;
    const float TimelineMarkH = 14;
    const float TimelineMargin = 12;

    // Position on the bar of the at-th recorded frame (0 is the latest) (the bar width is 1; the middle is 0, the right end is the latest)
    static float TimelineX(int at, int count)
    {
        return 0.5f - (at + 0.5f) / count;
    }

    // Rectangle where the bar is shown (including the mark height; null if not shown).
    // Placed at the bottom edge of the saved version's game image. If an area (--area) is set, at the bottom edge of the part of the image inside the area
    static PixelRect? TimelineRect()
    {
        if (!timelineShown || gameWindow.ContentRect is not { } at || GameApp.Count() == 0)
            return null;
        var x0 = at.X;
        var x1 = at.X + at.W;
        var y1 = at.Y + at.H;
        if (AreaW > 0)
        {
            x0 = Math.Max(x0, AreaX);
            x1 = Math.Min(x1, AreaX + AreaW);
            y1 = Math.Min(y1, AreaY + AreaH);
        }
        return new PixelRect
        {
            X = x0 + TimelineMargin,
            Y = y1 - TimelineMargin - TimelineMarkH,
            W = x1 - x0 - 2 * TimelineMargin,
            H = TimelineMarkH,
        };
    }

    static Spring Stiff()
    {
        var s = new Spring { Value = 0 };
        s.Stiffness = 900;
        s.Damping = 60;
        return s;
    }

    // While paused, show the bar and slide the paused-position mark to the current frame (even while lider is hidden)
    void StepTimeline(float dt)
    {
        if (GameApp.Position() >= 0 && GameApp.Count() > 0)
        {
            var x = TimelineX(GameApp.Position(), GameApp.Count());
            if (!timelineShown)
                timeline.Snap(x);
            timeline.Step(x, dt);
            timelineShown = true;
        }
        else if (stepping == 0)
        {
            timelineShown = false;
        }
    }

    // Draws the bar and the paused-position mark over the game image window (call inside the labelBatch pass)
    void DrawTimeline()
    {
        if (TimelineRect() is not { } band || band.W <= 0)
            return;
        var y = band.Y + band.H * 0.5f;
        var lb = labelBatch ?? throw new Exception("no label batch");
        lb.Rect(band.X, y - TimelineH * 0.5f, band.W, TimelineH, new Color(0.3f, 0.35f, 0.45f, 0.6f));
        // The light dot slides to the next frame each time a frame is stepped
        lb.Rect(band.X + (0.5f + timeline.Value) * band.W - TimelineMarkW * 0.5f, band.Y, TimelineMarkW, TimelineMarkH, new Color(1.0f, 0.6f, 0.15f, 1));
    }

    // Matrix from head coordinates (origin at the midpoint of both eyes, +Z forward) to lider's space
    Mat4 HeadToWorld(XrView left, XrView right)
    {
        var o = left.Orientation;
        var pos = new Vec3((left.Position.X + right.Position.X) * 0.5f, (left.Position.Y + right.Position.Y) * 0.5f,
            (left.Position.Z + right.Position.Z) * 0.5f);
        // TODO(tcs): ToLocal gives a Mat4: M03, M13 and M23 are the place
        var m = anchor.ToLocal();
        List<float> values = [];
        for (var i = 0; i < 16; i++)
            values.Add(m[i]);
        var flip = Mat4.Scale(new Vec3(1, 1, -1));
        return flip * Mat4.FromList(values, 0).Inverse() * Mat4.Translate(pos) * new Quat(o.X, o.Y, o.Z, o.W).ToMat4() * flip;
    }

    // Turns the head direction (from the midpoint of both eyes, forward along the left eye's direction) into a ray in lider's space
    Ray Gaze(XrView left, XrView right)
    {
        var o = left.Orientation;
        var dir = new Quat(o.X, o.Y, o.Z, o.W) * new Vec3(0, 0, -1);
        var pos = new Vec3((left.Position.X + right.Position.X) * 0.5f, (left.Position.Y + right.Position.Y) * 0.5f,
            (left.Position.Z + right.Position.Z) * 0.5f);
        return FromLocal(pos, dir);
    }

    // Turns a hand's (0 left, 1 right) aim into a ray in lider's space (null if the pose is not available)
    Ray? HandRay(int hand)
    {
        // TODO(tcs): the hand is an XrHand
        // TODO(tcs): AimPose and GripPose are null when they are not valid
        if (Xr.Input(hand) is not { } h || !h.PoseValid)
            return null;
        // TODO(tcs): AimPose
        var o = h.AimOrientation;
        var dir = new Quat(o[0], o[1], o[2], o[3]) * new Vec3(0, 0, -1);
        // TODO(tcs): AimPose
        return FromLocal(new Vec3(h.AimPosition[0], h.AimPosition[1], h.AimPosition[2]), dir);
    }

    // Converts the hand's grip position into lider's space (null if the pose is not available)
    Vec3? GripPoint(int hand)
    {
        // TODO(tcs): the hand is an XrHand
        // TODO(tcs): AimPose and GripPose are null when they are not valid
        if (Xr.Input(hand) is not { } h || !h.PoseValid)
            return null;
        // TODO(tcs): GripPose
        return FromLocal(new Vec3(h.GripPosition[0], h.GripPosition[1], h.GripPosition[2]), new Vec3(0, 0, -1)).Origin;
    }

    // Triggers of both hands: press where pointing, and drag by moving while pulled. Only one hand at a time can press and drag; it continues until the hand that pulled first releases.
    // With oskOnly (while focus is on the game), only the on-screen keyboard is pressed (so the key that brings focus back can be typed)
    void Triggers(Workspace w, bool oskOnly)
    {
        for (var h = 1; h >= 0; h--)
        {
            // TODO(tcs): the hand is an XrHand
            var inputOrNull = Xr.Input(h);
            var ray = HandRay(h);
            // Press and release use separate thresholds so jitter does not repeat them
            var down = inputOrNull is { } input && ray != null && (triggerDown[h] ? input.Trigger > 0.3f : input.Trigger > 0.7f);
            if (down && !triggerDown[h] && oskOnly)
                _ = PressOsk(w, ray ?? throw new Exception("no ray"), h);
            else if (down && !triggerDown[h] && activeHand < 0)
            {
                activeHand = h;
                // On the on-screen keyboard, press the key the pressing hand points at
                var r = ray ?? throw new Exception("no ray");
                if (!PressOsk(w, r, h))
                    Click(w, r, true);
            }
            else if (down && activeHand == h && !oskOnly)
                DragTo(w, ray ?? throw new Exception("no ray"));
            else if (!down && activeHand == h)
            {
                ReleasePress(w);
                activeHand = -1;
            }
            triggerDown[h] = down;
        }
    }

    // Decides the surface and position that the ray of hand hand points at.
    // Checking from the nearest screen: if it hits a window, that point; if it hits no window, the farthest surface hit
    void AimAt(int hand, Ray? rayOrNull)
    {
        aimScreen[hand] = null;
        if (rayOrNull is not { } ray)
            return;
        var onWindow = false;
        foreach (var screen in Screens)
        {
            if (!screen.Shown)
                continue;
            if (SurfacePoint(screen, ray) is not { } at)
                continue;
            var hit = false;
            foreach (var window in screen.Windows)
                if (window.Position is { } position && Math.Abs(at.X - position.X) <= window.Size.X * 0.5f
                    && Math.Abs(at.Y - position.Y) <= window.Size.Y * 0.5f)
                    hit = true;
            var better = aimScreen[hand] is not { } best || (hit && !onWindow)
                || (hit == onWindow && (hit ? screen.Distance() < best.Distance() : screen.Distance() > best.Distance()));
            if (!better)
                continue;
            aimScreen[hand] = screen;
            aimAt[hand] = at;
            onWindow = hit;
        }
    }

    void Controllers(Workspace w, Ray aim, float dt)
    {
        var rightOrNull = Xr.Input(XrHand.Right);
        var leftOrNull = Xr.Input(XrHand.Left);
        pointer = Space.OnCylinderAt(RayOn(w.CodeScreen, aim), Space.R);

        var rGrip = rightOrNull is { } r && (rightGrip ? r.Grip > 0.3f : r.Grip > 0.7f);
        var lGrip = leftOrNull is { } leftNow && (leftGrip ? leftNow.Grip > 0.3f : leftNow.Grip > 0.7f);
        if (rGrip && !rightGrip && pointer is { } p)
        {
            var hitOrNull = WindowAt(w, aim);
            if (hitOrNull is { } h)
                w.FocusWindow = h.Window;
            if (hitOrNull is { } hit && ScreenFor(w, hit.Window) == w.CodeScreen)
                grab.Start(hit.Window, w.CodeScreen.XAt(p.Angle), p.Y);
        }
        if (!rGrip && rightGrip)
            grab.Release();
        if (grab.Holding())
        {
            var aOrNull = GripPoint(0);
            var bOrNull = GripPoint(1);
            if (lGrip && !leftGrip && aOrNull is { } a && bOrNull is { } b)
                grab.StartTwo(a, b);
            else if (!lGrip && leftGrip && pointer is { } pointerNow)
                grab.ReleaseTwo(w.CodeScreen.XAt(pointerNow.Angle), pointerNow.Y);
            if (lGrip && aOrNull is { } aNow && bOrNull is { } bNow)
                grab.MoveTwo(aNow, bNow);
            else if (pointer is { } p2)
                grab.Move(w.CodeScreen.XAt(p2.Angle), p2.Y);
        }
        rightGrip = rGrip;
        leftGrip = lGrip;

        // The left hand's X toggles the inspector
        var x = leftOrNull is { } leftNow2 && leftNow2.Primary;
        if (x && !inspectButton)
            Inspector.Shown = !Inspector.Shown;
        inspectButton = x;
        // The right stick scrolls the inspector if it is pointed at, otherwise the focused panel, at up to 6 notches per second
        if (rightOrNull is { } rightNow && Math.Abs(rightNow.Stick.Y) > 0.2f && InspectAt(aim) != null)
            Inspector.Scroll -= rightNow.Stick.Y * dt * 18;
        else if (rightOrNull is { } right && w.FocusWindow is { } focusWindow && Math.Abs(right.Stick.Y) > 0.2f)
            EditorHost.Scroll(focusWindow.Code().ViewId(), right.Stick.Y * dt * 6);
        // While paused, tilting the left stick steps frames (every 0.12 seconds while held)
        stepWait -= dt;
        if (leftOrNull is { } left && GameApp.Position() >= 0 && Math.Abs(left.Stick.X) > 0.6f && stepWait <= 0)
        {
            if (left.Stick.X < 0)
                StepBack();
            else
                StepForward();
            stepWait = 0.12f;
        }
        if (leftOrNull is not { } leftNow3 || Math.Abs(leftNow3.Stick.X) <= 0.6f)
            stepWait = 0;
    }

    // Panel visuals (null if not drawn yet)
    public static WindowMotion? MotionOf(Window window)
    {
        return motions.GetOrNull(window);
    }

    // Moves the panel visuals toward their targets and gives feedback for save, reload, typing, and focus moves
    public static void Animate(Workspace w, float dt)
    {
        var celebrate = w.Fixed != seenFixed;
        seenFixed = w.Fixed;
        var now = Sys.Seconds();
        var repeat = now - LastLandAt < RepeatSeconds;
        if (w.Jumps != seenJumps)
        {
            seenJumps = w.Jumps;
            if (w.FocusWindow is { } focusWindow && motions.GetOrNull(focusWindow) is { } arrived)
                arrived.Arrive = Juice > 0 ? 1 : 0;
            Cues.Play(Cues.Move, 0.25f);
        }
        foreach (var window in w.Windows())
        {
            var mOrNull = motions.GetOrNull(window);
            if (mOrNull == null)
            {
                // An opened panel grows in place from a small size
                var mNow = WindowMotion.Make(WindowAngle(w, window), WindowY(w, window), WindowMotion.SmallScale);
                mOrNull = mNow;
                mNow.SeenSaved = window.Code().Doc().Saved;
                mNow.SeenLanded = window.Code().Doc().Landed;
                mNow.SeenRevision = window.Code().Doc().Revision;
                mNow.SeenFailures = w.Failures;
                mNow.SeenRemoved = EditorHost.RemovedCount(window.Code().ViewId());
                motions[window] = mNow;
            }
            var m = mOrNull ?? throw new Exception("no m");
            if (m.SeenDoc != window.Code().Doc())
            {
                // When the tab changes, track from the current state of that file (so the switch is not mistaken for a save or an apply)
                m.SeenDoc = window.Code().Doc();
                m.SeenSaved = window.Code().Doc().Saved;
                m.SeenLanded = window.Code().Doc().Landed;
                m.SeenRevision = window.Code().Doc().Revision;
                m.SeenRemoved = EditorHost.RemovedCount(window.Code().ViewId());
            }
            // Grabbed panels and panels moved with Alt are brought forward
            window.SetZ(grab.Window == window || (keyMoved == window && keyLift > 0) ? -Grab.LiftDistance : 0);
            m.Step(WindowAngle(w, window), WindowY(w, window), window.Z(), window.Scale, window == w.FocusWindow, dt);
            if (window == w.FocusWindow)
                FollowCaret(window, m, dt);
            else
                m.CaretShown = false;
            if (window.Code().Doc().Saved != m.SeenSaved)
            {
                m.SeenSaved = window.Code().Doc().Saved;
                m.Wave = 1;
                m.SavedAt = now;
                Cues.Play(Cues.Save, 0.35f);
            }
            if (window.Code().Doc().Landed != m.SeenLanded)
            {
                // When saved content gets into the game, light flies from the panel into the game space
                m.SeenLanded = window.Code().Doc().Landed;
                m.LandSeconds = now - m.SavedAt;
                m.LandLabel = 2.5f;
                Land(m, repeat, celebrate);
                celebrate = false;
                LastLandAt = now;
            }
            // When a line finishes sinking into the surface, a wave spreads from there
            var panel = Panel(window);
            if (panel.Step(dt) > 0)
            {
                m.Ripple = 1;
                m.RippleAt = panel.SankAt;
            }
            // When characters disappear from the text, particles scatter from where they were
            var removed = EditorHost.RemovedCount(window.Code().ViewId());
            if (removed != m.SeenRemoved)
            {
                m.SeenRemoved = removed;
                Cues.Play(Cues.Key, 0.1f, 0.68f + Cues.Random() * 0.1f);
                BurstAt(window, m, EditorHost.RemovedX(window.Code().ViewId()), EditorHost.RemovedY(window.Code().ViewId()),
                    new Color(0.95f, 0.75f, 0.35f, 1), 8, 0.35f);
            }
            if (window.Code().Doc().Revision != m.SeenRevision)
            {
                m.SeenRevision = window.Code().Doc().Revision;
                m.Pulse = 1;
            }
            if (w.Failures != m.SeenFailures)
            {
                // If the saved version has a compile error, the panel of the file with the error glows red and red particles spill
                m.SeenFailures = w.Failures;
                if (w.ErrorsIn(window.Code().Doc().Path).Count > 0)
                {
                    m.Alarm = 1;
                    m.Shake = Juice > 0 ? 1 : 0;
                    Cues.Play(Cues.Error, 0.7f);
                    particles.Burst(m.Angle.Value, m.Y.Value, Space.R - PanelView.FrontGap, 16, 0.35f, 0.5f,
                        new Color(1.0f, 0.3f, 0.25f, 1), 0.6f);
                }
            }
        }
        // When the error in a file without a panel is fixed, celebrate in the focused panel
        if (celebrate && w.FocusWindow is { } fw && motions.GetOrNull(fw) is { } here)
            Land(here, false, true);
        // A closed panel shrinks in place before disappearing
        List<Window> gone = [];
        foreach (var (key, value) in motions.Pairs())
        {
            if (w.Windows().Contains(key))
                continue;
            var m = value;
            m.Closing = true;
            m.CaretShown = false;
            m.Step(m.Angle.Value, m.Y.Value, 0, WindowMotion.SmallScale, false, dt);
            if (m.Gone())
                gone.Add(key);
        }
        foreach (var g in gone)
            motions.Remove(g);
        if (w.FocusWindow != shownFocus)
        {
            if (shownFocus is { } sf && w.FocusWindow is { } focusWindow && motions.GetOrNull(sf) is { } from
                && motions.GetOrNull(focusWindow) is { } to)
            {
                cometFrom = from.Angle.Value;
                cometTo = to.Angle.Value;
                cometY = to.Y.Value + PanelView.BaseH * to.Scale.Value * 0.5f;
                comet = 0;
            }
            shownFocus = w.FocusWindow;
            Cues.Play(Cues.Move, 0.15f, 1.3f);
        }
        comet = Math.Min(1, comet + dt / 0.3f);
        keyLift -= dt;
        Cold = Ease.Toward(Cold, Paused() ? 1 : 0, dt, 0.4f);
        particles.Step(dt);
        Flash = Math.Max(0, Flash - dt / 0.22f);
        for (var i = rings.Count - 1; i >= 0; i--)
        {
            rings[i].Age += dt;
            if (rings[i].Age >= Ring.Seconds)
                rings.RemoveAt(i);
        }
        for (var i = Landings.Count - 1; i >= 0; i--)
        {
            Landings[i].Age += dt;
            if (Landings[i].Age >= Landing.Seconds)
                Landings.RemoveAt(i);
        }
    }

    // Saved content reached the game: the panel frame shakes, the whole screen flashes, and rings and fragments fly.
    // Shortened while saving repeatedly. When an error is fixed, celebrate bigger than that
    static void Land(WindowMotion m, bool repeat, bool celebrate)
    {
        Cues.Play(celebrate ? Cues.Fixed : Cues.Land, celebrate ? 1 : repeat ? 0.45f : 0.8f);
        if (Juice == 0)
        {
            particles.Burst(m.Angle.Value, m.Y.Value, Space.R - PanelView.FrontGap, 8, 0.6f, -1.2f, new Color(0.4f, 0.95f, 1.0f, 1), 0.4f);
            return;
        }
        m.Shake = repeat && !celebrate ? 0.35f : 1;
        var r = Space.R - PanelView.FrontGap;
        particles.Burst(m.Angle.Value, m.Y.Value, r, repeat ? 10 : 28, 1.1f, -1.2f, new Color(0.4f, 0.95f, 1.0f, 1), 0.45f, 2.2f);
        if (!repeat || celebrate)
        {
            Flash = 1;
            rings.Add(new Ring { Angle = m.Angle.Value, Y = m.Y.Value, Size = PanelView.BaseH * m.Scale.Value });
        }
        if (!celebrate)
            return;
        // Confetti: the top reward, when what was shaking red passes
        List<Color> colors = [new Color(1, 0.82f, 0.2f), new Color(0.4f, 1, 0.55f), new Color(0.45f, 0.8f, 1), new Color(1, 0.45f, 0.7f), new Color(1, 1, 1)];
        foreach (var c in colors)
            particles.Burst(m.Angle.Value, m.Y.Value + PanelView.BaseH * m.Scale.Value * 0.3f, r, 16, 2.4f, -0.8f, c, 1.1f, 3);
        rings.Add(new Ring { Angle = m.Angle.Value, Y = m.Y.Value, Size = PanelView.BaseH * m.Scale.Value * 0.5f, Color = new Color(1, 0.82f, 0.2f) });
    }

    // Slides the cursor visual of the focused panel to where the editor last drew it (when focus arrives, shows it in place).
    // If the cursor advances on the same line and the line got longer by that much, the advanced part becomes a Landing as typed characters
    static void FollowCaret(Window window, WindowMotion m, float dt)
    {
        var id = window.Code().ViewId();
        if (EditorHost.CaretCount(id) == 0)
        {
            m.CaretShown = false;
            return;
        }
        var x = EditorHost.CaretX(id, 0);
        var y = EditorHost.CaretY(id, 0) + EditorHost.ScrollY(id);
        var line = EditorHost.CursorLine(id);
        var col = EditorHost.CursorCol(id);
        var length = EditorHost.Line(id, line).ByteCount();
        if (!m.CaretShown)
        {
            m.CaretX.Snap(x);
            m.CaretY.Snap(y);
            m.CaretShown = true;
        }
        else if (line == m.TypedLine && col > m.TypedCol && length - m.TypedLength == col - m.TypedCol && x > m.TypedX)
        {
            Landings.Add(new Landing { Window = window, Line = line, X0 = m.TypedX, X1 = x });
            Cues.Play(Cues.Key, 0.12f, 0.92f + Cues.Random() * 0.16f);
        }
        m.CaretX.Step(x, dt);
        m.CaretY.Step(y, dt);
        m.TypedLine = line;
        m.TypedCol = col;
        m.TypedLength = length;
        m.TypedX = x;
    }

    // Height on the cylinder of the line with the cursor
    static float CursorY(Window window, WindowMotion m)
    {
        var id = window.Code().ViewId();
        var panel = Panel(window);
        var v = (EditorHost.LineY(id, EditorHost.CursorLine(id)) + (text is { } t ? t.LineH * 0.5f : 0)) / window.PxH;
        return m.Y.Value + (0.5f - v) * window.UnscaledSize().Y * m.Scale.Value;
    }

    // Scatters particles from (x, y) px in the panel's view (top left of the line) (not if outside the panel)
    static void BurstAt(Window window, WindowMotion m, float x, float y, Color color, int n, float life)
    {
        var panel = Panel(window);
        var lh = EditorHost.LineHeight(window.Code().ViewId());
        if (y < 0 || y + lh > window.PxH || x < 0 || x > window.PxW)
            return;
        particles.Burst(panel.AngleAt(m.Angle.Value, m.Scale.Value, x), panel.YAt(m.Y.Value, m.Scale.Value, y + lh * 0.5f),
            Space.R - PanelView.FrontGap - 0.01f, n, 0.25f, -0.3f, color, life);
    }

    // Turns a point and direction in the XR LOCAL space into a ray in lider's space
    Ray FromLocal(Vec3 pos, Vec3 dir)
    {
        // TODO(tcs): ToLocal gives a Mat4: M03, M13 and M23 are the place
        var m = anchor.ToLocal();
        List<float> values = [];
        for (var i = 0; i < 16; i++)
            values.Add(m[i]);
        var toLocal = Mat4.FromList(values, 0);
        var toAnchor = toLocal.Inverse();
        var p = toAnchor.MulPoint(pos);
        var d = toAnchor.MulDir(dir);
        return new Ray(new Vec3(p.X, p.Y, -p.Z), new Vec3(d.X, d.Y, -d.Z));
    }

    void DrawEye(Workspace w, XrView view)
    {
        // TODO(tcs): var eyeVp = anchor.ViewProjection(view); gives a Mat4
        anchor.ViewProjection(view, eyeVp);
        // Screens fixed to the view are drawn in head coordinates
        viewVp = Space.FromXr(eyeVp) * headToWorld;
        // If a game placed in Space draws to the eyes, draw on top of it. If no game is placed there, clear the eyes first, then draw
        Gfx.BeginPass(new PassOptions { Target = view.Target, Load = w.InSpace != null ? GfxLoadAction.Load : GfxLoadAction.Clear, ClearColor = new Color(0, 0, 0) });
        DrawScene(w, Space.FromXr(eyeVp));
        Gfx.EndPass();
    }

    // A ring is 4 bars that get thinner as they spread
    static void DrawRing(Mat4 vp, Ring ring)
    {
        var t = ring.Age / Ring.Seconds;
        var size = ring.Size * (1 + 0.9f * t);
        var bar = 0.035f * (1 - t) * (1 - t) + 0.002f;
        var r = Space.R - PanelView.FrontGap - 0.03f;
        var da = size * 0.5f / r;
        Quad3d.CurvedSolid(vp, ring.Color, ring.Angle, ring.Y + size * 0.5f, r, size, bar);
        Quad3d.CurvedSolid(vp, ring.Color, ring.Angle, ring.Y - size * 0.5f, r, size, bar);
        Quad3d.CurvedSolid(vp, ring.Color, ring.Angle - da, ring.Y, r, bar, size);
        Quad3d.CurvedSolid(vp, ring.Color, ring.Angle + da, ring.Y, r, bar, size);
    }

    // Full-screen flash: mix in a dark color for an instant, then brighten, so it is visible on any background
    static void DrawFlash(Mat4 vp)
    {
        if (Flash <= 0)
            return;
        var atOrNull = Space.OnCylinderAt(lastEye != null ? gaze : PointerRay(viewportW * 0.5f, viewportH * 0.5f), Space.R);
        if (atOrNull is not { } at)
            return;
        var color = Flash > 0.8f ? new Color(0, 0, 0, 0.35f) : new Color(1, 1, 1, 0.24f * Flash);
        Quad3d.CurvedSolid(vp, color, at.Angle, 0, Space.R - 0.35f, 12, 8);
    }

    // In XR, if the focused panel is outside the view, show a row of dots shrinking toward it beside where you are looking
    static void DrawFocusCue(Workspace w, Mat4 vp)
    {
        var windowOrNull = w.FocusWindow;
        var atOrNull = Space.OnCylinderAt(gaze, Space.R);
        if (lastEye == null || windowOrNull is not { } window || atOrNull is not { } at)
            return;
        var side = Space.OffView(at.Angle, WindowAngle(w, window), window.UnscaledSize().X * window.Scale * 0.5f / Space.R, CueFov);
        for (var i = 0; side != 0 && i < 3; i++)
        {
            var size = 0.05f - i * 0.015f;
            Quad3d.Solid(vp * Space.OnCylinder(at.Angle + side * (CueOffset + i * 0.05f), at.Y, Space.R - PanelView.FrontGap - 0.02f, size, size),
                new Color(0.5f, 0.9f, 1.0f, 0.9f));
        }
    }

    // Half-angle of the view outside which the focused panel counts as off view, and the angle from the look direction where the row of dots goes
    const float CueFov = 0.5f;
    const float CueOffset = 0.35f;

    void DrawScene(Workspace w, Mat4 vp)
    {
        Quad3d.Opacity = Opacity;
        // While paused, wrap the space in a cold color
        if (Cold > 0.001f)
            Quad3d.CurvedSolid(vp, new Color(0.25f, 0.45f, 1.0f, 0.07f * Cold), 0, 0, Space.R + 2, 2 * Math.PI * (Space.R + 2), 6);
        if (ZenShown())
            Quad3d.CurvedSolid(vp, new Color(0, 0, 0, 0.55f), 0, 0, Space.R + 2, 2 * Math.PI * (Space.R + 2), 40);
        // Light that panels cast at their feet (the focused panel is a little brighter)
        foreach (var (key, value) in motions.Pairs())
        {
            // Only panels placed in the world cast light on the floor
            if (OnPlane(ScreenFor(w, key)))
                continue;
            var m = value;
            var a = m.Angle.Value;
            var at = Space.At(a, FloorY, FloorR);
            var size = key.UnscaledSize().X * m.Scale.Value * 1.4f;
            Quad3d.Soft(vp * Mat4.Translate(at) * Mat4.RotateY(Space.Facing(a)) * Mat4.RotateX(-Math.PI / 2) * Mat4.Scale(new Vec3(size, size * 0.7f, 1)),
                new Color(0.35f, 0.75f, 1.0f, 0.06f + 0.06f * Math.Max(0, Math.Min(1, m.Glow.Value))));
        }
        var worldVp = vp;
        var worldFlat = Space.Flat;
        // In XR, images on flat screens (game image, inspector) are drawn as screen surfaces before everything else (outside XR, ScreenView puts them on the display)
        if (lastEye != null)
            foreach (var screen in Screens)
            {
                if (!screen.Shown || !OnPlane(screen))
                    continue;
                foreach (var window in screen.Windows)
                {
                    var wholeOrNull = window.ViewportRect;
                    var partOrNull = window.ContentRect;
                    var picture = window.Content.Texture();
                    if (wholeOrNull is not { } whole || partOrNull is not { } part || picture == null || window.Position is not { } at || whole.W <= 0)
                        continue;
                    // Convert the part of the rectangle on the display that shows the content into a rectangle on the screen surface
                    var perM = whole.W / window.Size.X;
                    var rect = new Vec4(at.X + (part.X + part.W * 0.5f - whole.X - whole.W * 0.5f) / perM,
                        at.Y - (part.Y + part.H * 0.5f - whole.Y - whole.H * 0.5f) / perM, part.W / perM, part.H / perM);
                    SurfaceQuad(screen, worldVp, rect, new Color(1, 1, 1, screen.Opacity), picture);
                }
            }
        // Titles of images on flat screens (game image, inspector) are drawn before everything else, like the images
        // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
        foreach (var screen in Screens)
            if (screen.Shown && OnPlane(screen))
                foreach (var window in screen.Windows)
                    if (!(window.Content is Code))
                        DrawTitle(w, window, worldVp);
        foreach (var (key2, item) in motions.Pairs())
        {
            var window = key2;
            var m = item;
            var angle = m.Angle.Value;
            var y = m.Y.Value;
            var scale = m.Scale.Value;
            var panel = Panel(window);
            // Panels on flat screens fixed to the view are drawn in view coordinates, without curving
            var onView = OnPlane(ScreenFor(w, window));
            vp = VpOf(ScreenFor(w, window), worldVp);
            Space.Flat = worldFlat || onView;
            panel.Flat = lastEye == null;
            panel.FrameAngle = (particles.Next() - 0.5f) * 0.03f * m.Shake * m.Shake;
            panel.FrameY = (particles.Next() - 0.5f) * 0.05f * m.Shake * m.Shake;
            panel.Draw(window.Code().Doc(), angle, y, scale, vp, m.Z.Value, m.Glow.Value, m.Alarm);
            DrawTitle(w, window, worldVp);
            // The running-version board is a child of the code window: placed in the parent's coordinates and drawn in front of the parent
            if (DiffOf(window) is { } board && board.Position is { } position)
                panel.DrawOld(vp, angle + position.X * scale / window.Scale / Space.R, y + position.Y, board.Size.X * scale / window.Scale,
                    board.Size.Y * scale / window.Scale, Space.R + position.Z);
            foreach (var l in Landings)
                if (l.Window == window)
                    panel.DrawLanding(vp, window.Code().Doc(), angle, y, scale, m.Z.Value, l);
            if (m.CaretShown)
            {
                var id = window.Code().ViewId();
                var scroll = EditorHost.ScrollY(id);
                PanelView.CaretDrawn = false;
                panel.DrawCaret(vp, window.Code().Doc(), angle, y, scale, m.Z.Value, m.CaretX.Value, m.CaretY.Value - scroll);
                if (window == w.FocusWindow)
                    LogCaret(vp);
                // Cursors from the second one on (multiple selections) do not slide
                for (var i = 1; i < EditorHost.CaretCount(id); i++)
                    panel.DrawCaret(vp, window.Code().Doc(), angle, y, scale, m.Z.Value, EditorHost.CaretX(id, i), EditorHost.CaretY(id, i));
            }
            var r = Space.R + m.Z.Value - PanelView.FrontGap - 0.005f;
            var width = window.UnscaledSize().X * scale * r / Space.R;
            // Save wave: a bright band flows from top to bottom
            if (m.Wave > 0)
                Quad3d.CurvedSolid(vp, new Color(0.6f, 0.95f, 1.0f, 0.45f * m.Wave), angle,
                    y + window.UnscaledSize().Y * scale * (m.Wave - 0.5f), r, width, 0.025f * scale);
            // Wave spreading up and down from the line that finished sinking
            if (m.Ripple > 0)
            {
                var spread = (1 - m.Ripple) * window.PxH * 0.6f;
                var face = Space.R + m.Z.Value - 0.003f;
                var band = 0.012f * scale;
                List<float> pys = [m.RippleAt - spread, m.RippleAt + spread];
                foreach (var py in pys)
                    if (py >= 0 && py <= window.PxH)
                        Quad3d.CurvedSolid(vp, new Color(0.6f, 0.95f, 1.0f, 0.5f * m.Ripple), angle,
                            panel.YAt(y, scale, py) * face / Space.R, face, window.UnscaledSize().X * scale * face / Space.R, band);
            }
            // Red glow for compile errors
            if (m.Alarm > 0)
                Quad3d.CurvedSolid(vp, new Color(1.0f, 0.2f, 0.15f, 0.25f * m.Alarm), angle, y, r, width,
                    window.UnscaledSize().Y * scale);
            // Mark on the jumped-to line: a bright band between dark lines (visible on any background)
            if (m.Arrive > 0 && text is { } t && window == w.FocusWindow)
            {
                var cy = CursorY(window, m);
                var bandH = t.LineH / window.PxH * window.UnscaledSize().Y * scale;
                Quad3d.CurvedSolid(vp, new Color(0.5f, 0.9f, 1.0f, 0.5f * m.Arrive), angle, cy, r, width, bandH);
                Quad3d.CurvedSolid(vp, new Color(0, 0, 0, 0.7f * m.Arrive), angle, cy + bandH * 0.55f, r, width, bandH * 0.1f);
                Quad3d.CurvedSolid(vp, new Color(0, 0, 0, 0.7f * m.Arrive), angle, cy - bandH * 0.55f, r, width, bandH * 0.1f);
            }
            // The typed line flashes briefly
            if (m.Pulse > 0 && text is { } textNow && window == w.FocusWindow)
                Quad3d.CurvedSolid(vp, new Color(1.0f, 0.85f, 0.4f, 0.18f * m.Pulse), angle,
                    CursorY(window, m), r, width, textNow.LineH / window.PxH * window.UnscaledSize().Y * scale);
        }
        Space.Flat = worldFlat;
        // Game images on screens pasted on the display that are not flat are drawn on surfaces in space (images on flat screens pasted on the display are drawn by ScreenView)
        foreach (var screen in Screens)
        {
            if (!screen.Shown || OnPlane(screen))
                continue;
            foreach (var window in screen.Windows)
            {
                // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
                var pictureOrNull = (window.Content is GameView) ? window.Content.Texture() : null;
                if (pictureOrNull is not { } picture || window.Position == null)
                    continue;
                var a = WindowAngle(w, window);
                var y = WindowY(w, window);
                var on = VpOf(screen, worldVp);
                Theme.Plate(on, Theme.Surface, a, y, Space.R, window.Size.X, window.Size.Y);
                Quad3d.Curved(on, picture, new Color(1, 1, 1, 1), a, y, Space.R, window.Size.X, window.Size.Y, 0, 1);
                DrawTitle(w, window, worldVp);
            }
        }
        // Lights and marks attached to panels move together with the code screen
        vp = VpOf(w.CodeScreen, worldVp);
        // When focus moves, light flows from the previous panel to the next
        if (comet < 1)
        {
            var t = comet * comet * (3 - 2 * comet);
            var a = cometFrom + (cometTo - cometFrom) * t;
            Quad3d.Solid(vp * Space.OnCylinder(a, cometY, Space.R - PanelView.FrontGap - 0.02f, 0.04f, 0.04f),
                new Color(0.5f, 0.9f, 1.0f, 0.9f * (1 - comet * 0.5f)));
        }
        foreach (var p in particles.Live)
        {
            var size = (0.01f + 0.01f * p.Life / p.MaxLife) * p.Size;
            Quad3d.Solid(vp * Space.OnCylinder(p.Angle, p.Y, p.Radius, size, size),
                new Color(p.Color.R, p.Color.G, p.Color.B, p.Life / p.MaxLife));
        }
        // The inspector on a non-flat screen is drawn on a surface in space (images on flat screens are shown through the same path as the game image)
        if (TreeVisible() && Inspector.Texture is { } texture && !OnPlane(ScreenFor(w, InspectWindow)))
        {
            var size = InspectSize();
            var on = VpOf(ScreenFor(w, InspectWindow), worldVp);
            Theme.Plate(on, Theme.Surface, BoardAngle(), InspectY(), Space.R, size.X, size.Y);
            Quad3d.Curved(on, texture, new Color(1, 1, 1, 1), BoardAngle(), InspectY(), Space.R, size.X, size.Y, 0, 1);
            DrawTitle(w, InspectWindow, worldVp);
        }
        foreach (var ring in rings)
            DrawRing(vp, ring);
        DrawFlash(vp);
        DrawFocusCue(w, vp);
        DrawEdge(w, worldVp);
        // The on-screen keyboard is drawn in front of other windows
        if (w.ScreenOf(KeyboardWindow) is { } keys && keys.Shown && KeyboardWindow.Position is { } positionNow && Keyboard.Picture != null)
            SurfaceQuad(keys, worldVp, new Vec4(positionNow.X, positionNow.Y, KeyboardWindow.Size.X, KeyboardWindow.Size.Y), new Color(1, 1, 1, 1), Keyboard.Picture);
        DrawScreenTags(w, worldVp);
        // Points the controllers point at (both hands; shown on the pointed surface with the same apparent size). Drawn after the keyboard so they are visible over the on-screen keyboard too
        for (var h = 0; lastEye != null && h < 2; h++)
        {
            if (aimScreen[h] is not { } on)
                continue;
            var dot = 0.014f / Apparent(on);
            SurfaceQuad(on, worldVp, new Vec4(aimAt[h].X, aimAt[h].Y, dot, dot), new Color(0.4f, 0.9f, 1.0f, 0.95f), null);
        }
        // Hints are drawn on a flat screen, without curving
        Space.Flat = true;
        hintCard.Draw(VpOf(hud, worldVp));
        Space.Flat = worldFlat;
        // Search and assets are also drawn on a flat screen, without curving
        Space.Flat = true;
        if (assetWindow.Position != null)
            AssetBoard.Draw(VpOf(palette, worldVp), WindowAngle(w, assetWindow), WindowTop(w, assetWindow), SearchScale());
        if (SearchWindow.Position != null)
            searchView.Draw(VpOf(palette, worldVp), WindowAngle(w, SearchWindow), WindowTop(w, SearchWindow), SearchScale());
        Space.Flat = worldFlat;
        Quad3d.Opacity = 1;
    }
}

// Title band placement: center angle and height, width, height on the screen (meters at radius Space.R), and the radius to draw at
class TitlePlace
{
    public required Screen Screen;
    public required float Angle;
    public required float Y;
    public required float W;
    public required float H;
    public required float R;
}
