// lider as its tests see it. A test holds one and runs it from its own Init and Frame. What the tests do with lider and what they read of it goes through here, so a change of the classes of lider ends here.
// The editor core is in Ed.cs, and what a test says at its end in Test.cs.
using Lub;
using Lubx;
using LiderCore;
using LiderEditor;

class LiderTest
{
    Lider lider = new Lider { };

    // The object of the game of a test, whose class is Game, as Sys.Inspect names it
    public const string Game = "game(Game)";

    // Starts lider in a window of width and height. overlay: with the code windows side by side in the space instead of beside the game
    public void Init(int width, int height, bool overlay = false)
    {
        App.Config(new ConfigOptions { Width = width, Height = height });
        lider.Init();
        Ed.Use(Work().Editor);
        if (overlay)
            Arrange(Arrangements.Overlay);
    }

    public void Frame(float dt) => lider.Frame(dt);

    // Moves the windows on by 1/60 s without a frame
    public void Animate(int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            lider.Stage.Step(1.0f / 60);
            lider.Effects.Step(lider.Stage, lider.Panels, lider.Game.Paused(), 1.0f / 60);
        }
    }

    // The command of that name, as from the search or a key
    public void Run(string command) => Test.Check(TryRun(command), $"{command} did not run");
    public bool TryRun(string command) => lider.Run(command);

    // ---- Windows

    public Workspace Work() => lider.Stage.Work;
    // The code window with the focus, and its file
    public Window FocusWindow() => Work().FocusWindow ?? throw new Exception("no code window has the focus");
    public Document FocusFile() => Work().Focus() ?? throw new Exception("no code window has the focus");
    public void FocusGame() => lider.FocusGame();
    public void FocusCode() => lider.FocusCode();

    public Window InspectWindow() => lider.Inspector.Window;
    public Window SearchWindow() => lider.Palette.SearchWindow;
    public Window KeyboardWindow() => lider.Keyboard.Window;
    public PanelView Panel(Window window) => lider.Panels.Of(window);
    public TitleView TitleOf(Window window) => lider.Titles.Of(lider.Stage, lider.Game, lider.Effects, window);
    public WindowMotion? MotionOf(Window window) => lider.Stage.MotionOf(window);
    // What the effects show on it
    public Reaction ReactionOf(Window window) => lider.Effects.ReactionOf(lider.Stage, window) ?? throw new Exception("the window has no reaction");
    // Whether the running version is shown beside a changed file (else between its lines)
    public bool DiffBeside() => lider.Panels.Beside;
    public void ShowTab(Window window, int tab) => lider.ShowTab(window, tab);
    // Without lider's windows, only the game
    public bool Hidden() => lider.Stage.Hidden;
    public void SetHidden(bool hidden) => lider.SetHidden(hidden);
    public float Opacity() => lider.Stage.Opacity;

    // ---- Screens and arrangements

    // The screen that the game is on at first, behind the others
    public Screen Backdrop() => lider.Stage.Backdrop;
    public void Arrange(string name) => Test.Check(lider.Arrange(name), $"there is no arrangement {name}");
    public string ArrangementName() => lider.Arrangements.Current;
    public void SaveArrangement(string name) => lider.RecordArrangement(name);
    // Whether the code windows are on the backdrop, beside the game
    public bool Tiled() => lider.Stage.Tiled();
    public void MoveToNextScreen(Window window) => lider.Stage.MoveToNextScreen(window);
    // The name tags of the screens, which are out while Alt is down
    public bool ScreensLit() => lider.Tags.Lit(lider.Stage);
    public Vec4? TagOf(Screen screen) => lider.Tags.TagOf(lider.Stage, screen);
    public Vec4? SpaceTagOf() => lider.Tags.SpaceTagOf(lider.Stage);
    public Screen? HeldScreen() => lider.Tags.Held;

    // ---- Places. Angles and heights are those of the cylinder around the viewer, px those of the display

    // Where the whole window and its content are in the viewport (a window of a plane screen)
    public static PixelRect WholeOf(Window window) => window.ViewportRect ?? throw new Exception("the window is not in the viewport");
    public static PixelRect ContentOf(Window window) => window.ContentRect ?? throw new Exception("the window shows no content");
    // Where a window is on its screen, as it is now
    public static Vec3 PositionOf(Window window) => window.Position ?? throw new Exception("the window is not placed");
    public float WindowAngle(Window window) => lider.Stage.AngleOf(window);
    public float WindowY(Window window) => lider.Stage.HeightOf(window);
    public float BoardAngle() => lider.Stage.AngleOf(lider.Inspector.Window);
    // The point of the space at that angle and height of the cylinder around the viewer, which is unrolled outside XR
    public Vec3 PointAt(float angle, float y) => lider.Stage.Eye.Around().At(angle, y, Space.R);
    public bool Unrolled() => lider.Stage.Eye.Unrolled();
    // Px of a point of the space, and of a point of a screen
    public Vec2 ViewportPoint(Vec3 point) => lider.Stage.Eye.PxOn(lider.Stage.Work.CodeScreen, point);
    public Vec2 SurfacePx(Screen screen, float x, float y) => lider.Stage.Eye.PxAt(screen, x, y);
    // Px of the upper end of the caret (X, Y) and its height (Z)
    public Vec3 CaretViewport() => lider.Log.Caret;
    // Px of the left end (X, Y) and the right end (Z, W) of the recorded frames, all 0 when they are not shown
    public Vec4 TimelineViewport() => lider.TimelinePlace() is { } at ? new Vec4(at.X, at.Y, at.X + at.W, at.Y + at.H) : new Vec4(0, 0, 0, 0);
    // Px of the board of the inspector: left, top, right, bottom
    public Vec4 BoardViewport()
    {
        var at = lider.Inspector.Place(lider.Stage);
        var a = ViewportPoint(PointAt(at.Angle - at.W * 0.5f / Space.R, at.Y + at.H * 0.5f));
        var b = ViewportPoint(PointAt(at.Angle + at.W * 0.5f / Space.R, at.Y - at.H * 0.5f));
        return new Vec4(a.X, a.Y, b.X, b.Y);
    }
    // Shows everything in this part of the display only
    public void SetArea(float x, float y, float w, float h)
    {
        lider.Slide.Area = new PixelRect { X = x, Y = y, W = w, H = h };
    }

    // The space with the windows as it is on the display, in a picture that can be read
    public TextureRef Seen(string key)
    {
        var (width, height) = Gfx.Size();
        var target = Assets.RenderTarget(key, width, height, GfxPixelFormat.Rgba8);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0, 0) });
        lider.DrawScene(Work(), lider.Stage.Eye.World);
        Gfx.EndPass();
        return target;
    }

    // ---- Keys, the mouse and the window, as lub gives them

    public void KeyDown(Key key, long mods = 0)
    {
        var plain = Test.CodeOf(key);
        lider.TakeEvent(new KeyDownEvent(key, mods, (mods & (KeyMods.Ctrl | KeyMods.Alt)) == 0 ? Test.CodeOf(key, (mods & KeyMods.Shift) != 0) : 0, plain));
    }

    public void KeyUp(Key key, long mods = 0) => lider.TakeEvent(new KeyUpEvent(key, mods, Test.CodeOf(key), Test.CodeOf(key)));

    public void Press(Key key, long mods = 0)
    {
        KeyDown(key, mods);
        KeyUp(key);
    }

    // A key of another layout: it types typed, and plain without Shift
    public void PressAs(Key key, long mods, int typed, int plain)
    {
        lider.TakeEvent(new KeyDownEvent(key, mods, typed, plain));
        lider.TakeEvent(new KeyUpEvent(key, mods, typed, plain));
    }

    // Types text by its keys
    public void Type(string text)
    {
        foreach (var letter in text.Chars())
            if (Test.KeyOrNull(letter, false) == null && Test.KeyOrNull(letter, true) is { } shifted)
                Press(shifted, KeyMods.Shift);
            else
                Press(Test.KeyOf(letter));
    }

    // A key that goes past lider's own commands to the code window with the focus
    public void PressInCode(Key key, long mods = 0)
    {
        var w = Work();
        if (mods != 0)
            w.SetMods(mods);
        w.Type(key, Test.CodeOf(key, w.Editor.Mods.Shift), Test.CodeOf(key), name => w.Editor.Run(name));
        if (mods != 0)
            w.SetMods(0);
    }

    public void TypeInCode(string text)
    {
        foreach (var letter in text.Chars())
            PressInCode(Test.KeyOf(letter));
    }

    public void MouseDown(float x, float y, MouseButton button = MouseButton.Left) => lider.TakeEvent(new MouseDownEvent(button, new Vec2(x, y)));
    public void MouseMove(float x, float y) => lider.TakeEvent(new MouseMoveEvent(new Vec2(x, y), new Vec2(0, 0)));
    public void MouseUp(float x, float y, MouseButton button = MouseButton.Left) => lider.TakeEvent(new MouseUpEvent(button, new Vec2(x, y)));
    public void MouseWheel(float notches) => lider.TakeEvent(new MouseWheelEvent(new Vec2(0, notches)));
    // The window of lider takes another size, as far as lider is told
    public void ResizeWindow(int width, int height) => lider.TakeEvent(new WindowResizeEvent(width, height));

    public void Click(float x, float y, MouseButton button = MouseButton.Left)
    {
        MouseDown(x, y, button);
        MouseUp(x, y, button);
    }

    // A click along a ray from the viewer, as with a controller
    public void ClickAlong(Vec3 to)
    {
        _ = lider.Click(Work(), new Ray(new Vec3(0, 0, 0), to));
    }

    // The edges of a window that a ray to that point meets (1 right, 2 bottom)
    public int EdgeAt(Window window, Vec3 to) => Edges.Of(lider.Stage, window, new Ray(new Vec3(0, 0, 0), to));
    public void StartEdge(Window window, int edges) => lider.Edges.Grab(new EdgeHit(window, edges));
    public void DragEdge(Vec3 to) => lider.Edges.Drag(lider.Stage, new Ray(new Vec3(0, 0, 0), to));
    public void EndEdge() => lider.Edges.Release();

    // ---- The handles of the numbers in the code

    // What was pressed last (null if nothing is open), and whether it is pulled
    public OpenValue? Opened() => lider.Handles.Opened;
    public bool Pulling() => lider.Handles.Holding();
    // Whether the mouse is hidden for that
    public bool Hides() => lider.Handles.Hides;
    // What of it can be pressed
    public List<Spot> Spots() => lider.Handles.View.Spots;

    // Px of the middle of part, in the first line of the focused file that has line in it
    public Vec2 TextPx(string line, string part)
    {
        var view = FocusFile().View;
        var at = Test.LineWith(FocusFile().Lines(), line);
        Test.Check(at >= 0, $"no line has '{line}'");
        var col = FocusFile().Text(at).IndexOrNull(part) ?? throw new Exception($"no '{part}' in '{line}'");
        return WindowPx((view.ColX(at + 1, col + 1) + view.ColX(at + 1, col + part.ByteCount() + 1)) * 0.5f, view.LineY(at + 1) + view.LineHeight() * 0.5f);
    }

    // Px of a point of the focused code window, which is given in px of the window
    public Vec2 WindowPx(float x, float y) => HandleView.PxOf(lider.Stage, FocusWindow(), x, y);

    public void ClickText(string line, string part)
    {
        var at = TextPx(line, part);
        Click(at.X, at.Y);
    }

    // Px of the middle of the square of the nth color, in the first line of the focused file that has line in it
    public Vec2 SquarePx(string line, int nth = 0)
    {
        var view = FocusFile().View;
        var at = Test.LineWith(FocusFile().Lines(), line) + 1;
        Test.Check(at > 0, $"no line has '{line}'");
        var x = view.SquareX(at, view.Doc.ValuesOf(at).Colors[nth]) + view.Metrics.CellW;
        return WindowPx(x, view.LineY(at) + view.LineHeight() * 0.5f);
    }

    public void ClickSquare(string line, int nth = 0)
    {
        var at = SquarePx(line, nth);
        Click(at.X, at.Y);
    }

    // Px of a point of the nth thing of that kind, from 0 to 1 to the right and down
    public Vec2 SpotPx(SpotKind kind, int nth = 0, float right = 0.5f, float down = 0.5f)
    {
        var spot = Spots().FirstOrNull(spot => spot.Kind == kind && spot.Nth == nth) ?? throw new Exception($"there is no {kind} {nth}");
        return new Vec2(spot.At.X + spot.At.W * right, spot.At.Y + spot.At.H * down) * lider.Handles.View.Zoom;
    }

    // Px of a point of the nth arrow or ring, from 0 to 1 along it
    public Vec2 HandlePx(int nth, float along)
    {
        var line = lider.Handles.View.Picture.Handles[nth].Line;
        if (line.Count == 2)
            return line[0].Lerp(line[1], along) * lider.Handles.View.Zoom;
        return line[(int)(along * (line.Count - 1))] * lider.Handles.View.Zoom;
    }

    public void PressSpot(SpotKind kind, int nth = 0)
    {
        var at = SpotPx(kind, nth);
        MouseDown(at.X, at.Y);
    }

    // The mouse goes by so many px, but stays where it was, as when it is hidden
    public void Drag(float dx, float dy)
    {
        lider.TakeEvent(new MouseMoveEvent(new Vec2(1, 1), new Vec2(dx, dy)));
    }

    // Pulls a scale by so many steps
    public void DragSteps(float steps) => Drag(steps * lider.Handles.View.PxPerStep() * lider.Handles.View.Zoom, 0);

    // The button of the mouse goes up somewhere
    public void LetGo() => MouseUp(1, 1);
    // Another window of the system gets the focus
    public void LoseFocus() => lider.Handles.Step(Work(), false, false);

    // ---- The search, the on-screen keyboard, the keys

    public Search Search() => lider.Search;
    public AssetView AssetBoard() => lider.Palette.AssetBoard;
    public Osk Keyboard() => lider.Keyboard.Keys;
    // The command that waits for a new key
    public string? KeyFor() => lider.Search.KeyFor();
    public Mods HeldMods() => Work().Editor.Mods;
    public string StrokeOf(string command) => Work().Editor.Keymap.StrokeOf(command);
    public string ShownStrokeOf(string command) => Work().Editor.Keymap.ShownOf(command);
    public string CommandsOf(string stroke) => Work().Editor.Keymap.CommandsOf(stroke);
    // The lines of the key file
    public string KeyFile() => Work().Editor.Keymap.Lines().Select(line => $"{line}\n").Join("");
    public void LoadKeyFile(string text) => Work().Editor.Keymap.Load(text);
    public void ResetKeys() => Work().Editor.Keymap.Reset();

    // ---- The inspector and the marks of instances

    public InspectView Inspector() => lider.Inspector.Board;
    public FieldValues Fields() => lider.Fields;
    public void EnterScope(InspectRow row) => lider.Inspector.EnterScope(lider.Game, lider.Fields, row);
    public void ScopeToInstance(string id) => lider.Inspector.ScopeToInstance(lider.Game, lider.Fields, id);
    public void ToggleInstance(string cls, string id) => lider.Inspector.ToggleInstance(lider.Game, lider.Fields, cls, id);
    // Writes the value at a path of the paused game, as Enter in the search does and as a click on a value does
    public void SetValue(string path, string text) => lider.SetValue(path, text);
    public void EditValue(string path, string text) => lider.EditValue(Work(), path, text);

    // ---- The game

    // The frames that the saved version of the game ran, 0 until it has started
    public int GameFrames() => lider.Game.Frames;
    // How often a new version came in
    public int Reloads() => lider.Reloads;
    // How often the saved version started over
    public int Restarts() => lider.Game.Saved.Status().Restarts;
    // How far the paused game is behind its newest frame, -1 while it runs
    public int FramesBack() => lider.Game.Position();
    public int KeptFrames() => lider.Game.Kept();
    public void KeepFramesIn(int megabytes) => lider.Game.Keep(megabytes);
    public void TogglePause() => lider.Game.TogglePause();
    // How far the cool look of a paused game has come (0 to 1)
    public float Cold() => lider.Effects.Cold;
    // Where the game gets the pointer, and the px of its picture
    public InputMap GameInput() => lider.Game.Saved.Map;
    public LoadProfile Costs() => lider.Costs;

    // The game as lider holds it, for what a test hands it to itself (InspectTree, FieldValues, TraceLog)
    public OpenGame OpenedGame() => lider.Game;
    // The values below path in the saved version, in the draft, and in the one that lider watches
    public List<InspectNode> Values(string path) => lider.Game.Saved.Inspect(path, 0, 100);
    public List<InspectNode> DraftValues(string path) => lider.Game.Draft is { } draft ? draft.Version.Inspect(path, 0, 100) : [];
    public List<InspectNode> WatchedValues(string path) => lider.Game.Watched().Inspect(path, 0, 100);

    // The value name among values: its text ("" if there is none), and its number (-1 if there is none)
    public static string TextIn(List<InspectNode> values, string name) => values.FirstOrNull(node => node.Name == name) is { } value ? value.Text : "";
    public static int NumberIn(List<InspectNode> values, string name) => TextIn(values, name).ToIntOrNull() ?? -1;
    public int NumberOf(string path, string name) => NumberIn(Values(path), name);

    // The version with the unsaved text, beside the saved one
    public bool DraftShown() => lider.Game.Draft != null;
    public string DraftLabel() => lider.Game.Draft is { } draft ? draft.Label() : "";
    // How often the draft took over the state of the saved version
    public int DraftCopies() => lider.Game.Draft is { } draft ? draft.Copies : 0;
    public AppStatus DraftStatus() => (lider.Game.Draft ?? throw new Exception("there is no draft")).Version.Status();
    public int DraftPictureW() => lider.Game.Draft is { } draft ? draft.Version.Map.W : 0;
    public bool WatchesDraft() => lider.Game.Draft is { } draft && lider.Game.Watched() == draft.Version;

    public void SaveState(string name) => lider.SaveState(name);
    // What went wrong with a state or a value, "" if nothing did
    public string StateNotice() => lider.StateNotice;
    // What window says about changed initial values that the running objects do not take
    public List<string> NoticesOf(Window window) => CodePanels.NoticesOf(Work(), lider.Search, window, lider.Notices());
    // The code that drew what is under the pointer, the nearest first
    public List<string> What() => lider.Picks.What;
    public void HoverAt(float x, float y) => lider.Picks.Ask(lider.Stage, lider.Game, lider.Pictures, x, y, true);

    // ---- Effects and sounds

    // 2 for all of them, 1 without sound, 0 for calmer effects too
    public void SetJuice(int juice)
    {
        lider.Effects.Juice = juice;
    }

    public float Flash() => lider.Effects.Flash;
    public void EndFlash()
    {
        lider.Effects.Flash = 0;
    }
    // As if nothing had landed for a long time: the next landing is not a repeated one
    public void ForgetLanding()
    {
        lider.Effects.LastLandAt = -100;
    }
    public List<Landing> Landings() => lider.Effects.Landings;
    public int ParticleCount() => lider.Effects.ParticleCount();
    public string LastCue() => lider.Effects.Cues.Last;
    public void ForgetCue()
    {
        lider.Effects.Cues.Last = "";
    }
    public Dictionary<string, float> CuePeaks() => lider.Effects.Cues.Peaks;
}
