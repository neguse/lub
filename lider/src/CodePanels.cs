// The code windows as they are seen: the panel (PanelView) of each open file, the board with the running version beside it, and the window in which the pointer selects text.
using Lub;
using LiderCore;

class CodePanels
{
    Dictionary<Document, PanelView> panels = [];
    // How the running version is shown while the text differs from it: on a board at the side (true), or inside the text
    public bool Beside = true;
    // Window in which the pointer was pressed. Until it is released, it selects up to where it points
    Window? pressed = null;

    // Radius of the board with the running version, in front of the panels
    const float OldR = Space.R - 0.12f;
    // Height of the floor on which the panels cast light, and distance from the axis of the cylinder (the origin is the midpoint of both eyes after Recenter; the floor height is provisional)
    const float FloorY = -1.1f;
    const float FloorR = Space.R * 0.8f;

    // The panel of the file that window shows
    public PanelView Of(Window window)
    {
        var doc = window.Code().Doc();
        var panel = panels.GetOrNull(doc) ?? PanelView.Make($"lider_panel_{panels.Count}", doc);
        panels[doc] = panel;
        return panel;
    }

    // ---- The board with the running version

    // The board of a code window (null while it shows none)
    public static Window? OldOf(Window window) => window.Children.FirstOrNull(child => child.Content is Diff);

    // Makes the board a child of the window while it is shown, in front of it and to its left. The order of the windows does not change
    static void PlaceOld(Window window, bool shown)
    {
        if (!shown)
        {
            if (OldOf(window) is { } old)
                window.Disown(old);
            return;
        }
        var board = OldOf(window) ?? new Window { Content = new Diff { Code = window.Code() } };
        if (board.Parent == null)
            window.Adopt(board);
        board.Size = new Vec2(PanelView.OldW * window.Scale, window.UnscaledSize().Y * window.Scale);
        board.Position = new Vec3(-(window.UnscaledSize().X * window.Scale * 0.5f + PanelView.OldGap + board.Size.X * 0.5f), 0, OldR - Space.R);
    }

    // Width that the board takes to the left of the focused window (meters; 0 if it is not shown)
    public float OldW(Stage stage)
    {
        if (stage.Work.FocusWindow is not { } window || !Of(window).OldShown)
            return 0;
        return PanelView.OldW * (stage.MotionOf(window) is { } m ? m.Scale.Value : window.Scale) + PanelView.OldGap;
    }

    // ---- The pointer

    static bool IsCovered(Workspace w, WindowHit hit) => w.Editor.IsCovered(hit.Window.Code().View(), hit.Px().X, hit.Px().Y);

    // The panel at whose text hit points (null if a list or a call is in front of it, and below the text, where errors and notices are told)
    PanelView? SeenAt(Workspace w, WindowHit hit) => IsCovered(w, hit) || hit.Px().Y >= hit.Window.Code().View().SizeY ? null : Of(hit.Window);

    // The mark of an instance, and the value after the text, at which hit points (null if there is none)
    public FieldMark? MarkAt(Workspace w, WindowHit hit) => SeenAt(w, hit) is { } panel ? panel.MarkAt(hit.Px().X, hit.Px().Y) : null;
    public FieldValue? ValueAt(Workspace w, WindowHit hit) => SeenAt(w, hit) is { } panel ? panel.ValueAt(hit.Px().X, hit.Px().Y) : null;

    // The number of the text or the square of a color at which hit points (null if there is none, or a question is in front of the text)
    public ValuePlace? PlaceAt(Workspace w, WindowHit hit) =>
        w.Editor.Asks() && w.Editor.Window == hit.Window.Code().View() ? null : SeenAt(w, hit) is { } panel ? panel.PlaceAt(hit.Px().X, hit.Px().Y) : null;

    // Tells the hints what can be done at hit
    public void Hint(HintContext c, Workspace w, OpenGame game, WindowHit hit)
    {
        c.Target = w.Editor.IsOnNames(hit.Window.Code().View(), hit.Px().X, hit.Px().Y) ? HintTarget.Names : HintTarget.Window;
        // The handles are pulled with a mouse
        if (!c.Vr && !Holding() && PlaceAt(w, hit) is { } place)
        {
            c.Color = place.IsColor;
            c.Number = !place.IsColor;
        }
        c.Editable = game.Paused() && ValueAt(w, hit) != null;
        if (MarkAt(w, hit) is not { } mark)
            return;
        c.InstanceMark = mark.Id != "";
        c.MoreMark = mark.Id == "";
    }

    // The load of the line at which hit points in words (nothing if there is no load there)
    public List<string> LoadAt(Workspace w, LoadProfile costs, Search search, WindowHit hit)
    {
        var doc = hit.Window.Code().Doc();
        var line = SeenAt(w, hit) is { } panel ? panel.CostLineAt(hit.Px().X, hit.Px().Y) : -1;
        var live = line < 0 ? -1 : doc.LiveLine(line - 1);
        if (live < 0 || costs.At(doc.Path(), live + 1) is not { } cost)
            return [];
        var method = search.MethodAt(doc.Path(), line);
        return LoadProfile.Detail(cost, $"{(method != "" ? $"{method}  " : "")}{w.Relative(doc.Path())}:{line}", costs.PassesAt(doc.Path(), live + 1));
    }

    // Puts the cursor where hit points. Moving the pointer selects from there. run runs the command of a name
    public void Press(Workspace w, WindowHit hit, Func<string, bool> run)
    {
        pressed = hit.Window;
        w.Editor.Press(hit.Window.Code().View(), hit.Px().X, hit.Px().Y, run);
    }

    public bool Holding() => pressed != null;

    // Selects up to where ray points, within the window in which it was pressed
    public void Drag(Stage stage, Ray ray)
    {
        if (pressed is { } window && stage.Work.Windows().Contains(window) && stage.HitCode(window, ray) is { } uv)
            window.Code().View().Drag(uv.X * window.PxW, uv.Y * window.PxH, stage.Work.Editor.Mods.Ctrl);
    }

    public void Release()
    {
        if (pressed is { } window)
            window.Code().View().Release();
        pressed = null;
    }

    // ---- Drawing

    // What the panel of window says below its text: what the last reload did to values that are declared in its file.
    // The focused window also says what no window shows the declaration of, and what others have to tell (more)
    public static List<string> NoticesOf(Workspace w, Search search, Window window, List<string> more)
    {
        List<string> notices = [];
        foreach (var name in w.InitChanged)
            if (Told(w, window, search.Find(name), $"{name} の初期値は動いている物に入りません (Shift+F5 で作り直すと入る)") is { } line)
                notices.Add(line);
        foreach (var note in w.ReloadNotes)
            if (Told(w, window, note.Declared == "" ? null : search.Find(note.Declared), note.Text) is { } line)
                notices.Add(line);
        if (window == w.FocusWindow)
            foreach (var line in more)
                notices.Add(line);
        return notices;
    }

    // text, which is about the declaration item, with its place, if window is the one to say it (null if not)
    static string? Told(Workspace w, Window window, SearchItem? item, string text)
    {
        if (item is not { } at)
            return window == w.FocusWindow ? text : null;
        if (at.Path == window.Code().Doc().Path())
            return $"{at.Line + 1}: {text}";
        if (window != w.FocusWindow || w.Windows().Any(other => other.Code().Doc().Path() == at.Path))
            return null;
        return $"{w.Relative(at.Path)}:{at.Line + 1}: {text}";
    }

    // Draws the textures of the panels (outside the pass to the display)
    public void Prepare(Stage stage, MonoText text, Search search, FieldValues fields, LoadProfile costs, List<string> notices)
    {
        var w = stage.Work;
        // While the load is looked at, its numbers take the place of the line numbers (the column is then wide enough for 4 digits)
        var loadShown = costs.Enabled && costs.Viewing;
        w.Editor.Metrics.LineNumbers = !loadShown;
        w.Editor.Metrics.MinNumberWidth = loadShown ? PanelView.NumberCells * text.CellW : 0;
        foreach (var window in w.Windows())
        {
            // A new window is made large enough to be read outside XR
            if (stage.Eye.Unrolled() && !window.Sized)
            {
                window.Sized = true;
                window.Scale = Space.FlatScale;
            }
            var doc = window.Code().Doc();
            var view = window.Code().View();
            var panel = Of(window);
            panel.PxW = window.PxW;
            panel.PxH = window.PxH;
            panel.Errors = w.ErrorsIn(doc.Path());
            panel.Notices = NoticesOf(w, search, window, notices);
            panel.ErrorsVersion = w.ErrorsVersion;
            panel.Costs = costs;
            panel.Fields = fields.For(search.DeclarationsIn(doc.Path()), view.FirstVisibleLine(), view.LastVisibleLine());
            var differs = window == w.FocusWindow && doc.Differs();
            panel.OldShown = differs && Beside && !stage.ZenShown();
            PlaceOld(window, panel.OldShown);
            panel.Inline = differs && !Beside;
            view.SetGaps(panel.Inline ? doc.InlineGaps() : []);
            _ = panel.Prepare(w.Editor, text, w.Trace);
        }
        // A window that is closing is drawn as it was last. Its textures have to be declared for that
        foreach (var (window, _) in stage.Motions.Pairs())
            if (!w.Windows().Contains(window))
                Of(window).Declare(text);
    }

    // The light that the panels cast on the floor (that of the focused one is a little brighter). Those on flat screens cast none
    public void DrawLight(Stage stage, Canvas world)
    {
        foreach (var (window, m) in stage.Motions.Pairs())
        {
            if (stage.ScreenFor(window).OnPlane())
                continue;
            var angle = m.Angle.Value;
            var size = window.UnscaledSize().X * m.Scale.Value * 1.4f;
            Quad3d.Soft(world, Mat4.Translate(world.Shape.At(angle, FloorY, FloorR)) * Mat4.RotateY(world.Shape.Facing(angle)) * Mat4.RotateX(-Math.PI / 2) * Mat4.Scale(new Vec3(size, size * 0.7f, 1)),
                new Color(0.35f, 0.75f, 1.0f, 0.06f + 0.06f * Math.Max(0, Math.Min(1, m.Glow.Value))));
        }
    }

    // Draws the panel of window. shake moves its frame (angle and height), and alarm, 1 to 0, sways its lines with errors
    public void Draw(Stage stage, Window window, WindowMotion m, Vec2 shake, float alarm, Canvas world)
    {
        var panel = Of(window);
        panel.Flat = !stage.Eye.InXr;
        panel.FrameAngle = shake.X;
        panel.FrameY = shake.Y;
        panel.Draw(m.Angle.Value, m.Y.Value, m.Scale.Value, stage.Eye.CanvasOf(stage.ScreenFor(window), world), m.Z.Value, m.Glow.Value, alarm);
    }

    // Draws what is in front of the text of window, and what is told below it
    public void DrawCover(Stage stage, Window window, WindowMotion m, Canvas world) =>
        Of(window).DrawCover(m.Angle.Value, m.Y.Value, m.Scale.Value, stage.Eye.CanvasOf(stage.ScreenFor(window), world), m.Z.Value);

    // Draws the board with the running version, which moves with its window
    public void DrawOld(Stage stage, Window window, WindowMotion m, Canvas world)
    {
        if (OldOf(window) is not { } board || board.Position is not { } position)
            return;
        var scale = m.Scale.Value;
        Of(window).DrawOld(stage.Eye.CanvasOf(stage.ScreenFor(window), world), m.Angle.Value + position.X * scale / window.Scale / Space.R, m.Y.Value + position.Y,
            board.Size.X * scale / window.Scale, board.Size.Y * scale / window.Scale, Space.R + position.Z);
    }
}
