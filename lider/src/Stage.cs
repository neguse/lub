// The stage: the windows of the workspace, where each of them is seen, and who looks at them.
// The parts of lider (the titles, the edges, the tags, ...) are handed the stage. It knows none of them.
// Angles and heights are those on the cylinder of radius Space.R.
using Lub;
using LiderCore;

class Stage
{
    public Workspace Work = new Workspace { };
    public Eye Eye = new Eye { };
    // Backmost screen, with the picture of the game
    public Screen Backdrop = new Screen { Name = "backdrop", Position = new Vec3(0, 0, 10), Fills = true, Layout = new Even { } };
    // The window that is grabbed
    public Grab Grab = new Grab { };
    // How each code window looks on its way to its place. A closed window stays here until it has shrunk
    public Dictionary<Window, WindowMotion> Motions = [];
    // Window whose order or size was changed by a key, and seconds to keep it lifted
    Window? keyMoved = null;
    float keyLift = 0;
    // Whether only the game picture is shown, as at the start
    public bool Hidden = true;
    // Zen widens the focused window to the display, puts the inspector away, and dims the game. Not applied while focus is on the game, so that the game can be played
    public bool Zen = false;
    // Fraction of the display that a window in Zen takes
    const float ZenFill = 0.96f;

    // Opacity of what lider draws: while the focus is on the game, one sees the game through it
    public float Opacity = 1;
    const float GameOpacity = 0.35f;

    public bool ZenShown() => Zen && !Work.OnGame();

    // ---- What is shown

    // While only the game picture is shown: screens without it are not shown, and on those with it the other windows are put away.
    // Decided again every frame, so that it also applies to windows that were added meanwhile
    public void PutAway()
    {
        foreach (var screen in Work.Screens)
        {
            var game = screen.Windows.Any(window => window.Content is GameView);
            screen.Shown = !Hidden || game;
            foreach (var window in screen.Windows)
                window.Away = Hidden && game && window.Content is not GameView;
        }
    }

    // Whether the code windows are on the backdrop, beside the game. If not, they are on the code screen in front of it, over the picture of the game
    public bool Tiled() => Work.Home == Backdrop;

    // Whether window is the inspector and is to be seen
    public bool ShowsInspector(Window window) => window.Content is Inspector inspector && inspector.View.Shown && window.Position != null && !ZenShown();

    public void Fade(float dt)
    {
        Opacity = Ease.Toward(Opacity, Work.OnGame() ? GameOpacity : 1, dt, 0.25f);
    }

    // ---- Where a window is

    // Screen that window is placed on
    public Screen ScreenFor(Window window) => Work.ScreenOf(window) ?? Work.CodeScreen;

    // Lays the windows out. The arrangement rules do not move the grabbed one
    public void Arrange()
    {
        Work.Arrange(Grab.Window);
    }

    // Lays out the windows on flat screens, and decides which part of the display of w x h each of them takes.
    // Screens are placed with the default field of view, which does not follow the zoom
    public void Project(int w, int h)
    {
        foreach (var screen in Work.Screens)
        {
            if (screen.Fills)
                screen.Fill(Space.FlatFov, (float)w / h);
            if (!screen.OnPlane())
                continue;
            // The px where the middle of the screen appears, and the px that 1 meter on it covers.
            // XR has no display: the layout inside the windows is then the one seen with the default field of view
            var perM = h / (2 * screen.Position.Z * Math.Tan(Space.FlatFov * 0.5f * Math.PI / 180));
            var middle = new Vec2(w * 0.5f + screen.Position.X * perM, h * 0.5f - screen.Position.Y * perM);
            if (Eye.Unrolled())
            {
                middle = Eye.PxAt(screen, 0, 0);
                perM = Eye.PxAt(screen, 1, 0).X - middle.X;
            }
            // Titles look as high as those of the code windows. There are none while only the game is shown
            var bar = Math.Round(PanelView.TitleH * (Eye.Unrolled() ? Space.FlatScale : 1) / screen.ViewScale() * perM);
            foreach (var window in screen.Windows)
                if (window.Content is GameView or Inspector)
                    window.TitleBar = !Hidden ? bar : 0;
            screen.Project(middle, perM, Grab.Window);
        }
        // A game placed in Space fills the display (in XR it draws to the eyes itself)
        if (Work.InSpace is { } inSpace)
        {
            inSpace.TitleBar = 0;
            inSpace.ViewportRect = Eye.Unrolled() ? new PixelRect { X = 0, Y = 0, W = w, H = h } : null;
            inSpace.ContentRect = inSpace.ViewportRect;
        }
    }

    // Angle of the middle of window (lays the windows out if they are not yet)
    public float AngleOf(Window window)
    {
        if (window.Position == null)
            Arrange();
        return window.Position is { } at ? ScreenFor(window).AngleAt(at.X) : 0;
    }

    // Height of the middle of what window shows, without its title
    public float HeightOf(Window window)
    {
        if (window.Position == null)
            Arrange();
        if (window.Position is not { } at)
            return 0;
        var screen = ScreenFor(window);
        // On flat screens the title is inside the rectangle of the window, so the text and the values move down by half of its height
        return screen.HeightAt(at.Y) - (screen.OnPlane() && window.Content is Code or Inspector ? TitleH(window) * 0.5f : 0);
    }

    // Height of the top edge of a window without a title on a flat screen
    public float TopOf(Window window) => HeightOf(window) + window.Size.Y * ScreenFor(window).ViewScale() * 0.5f;

    // Height of the title of window.
    // On flat screens the titles of the game picture and of the inspector take whole pixels of the display from the top edge of the rectangle
    float TitleH(Window window)
    {
        var screen = ScreenFor(window);
        if (!screen.OnPlane() || window.Content is Code)
            return PanelView.TitleH * window.Scale;
        return window.ViewportRect is { } whole && whole.W > 0 ? window.TitleBar * window.Size.X / whole.W * screen.ViewScale() : 0;
    }

    // Where the text of a code window is seen, on its way or in its place
    public BoardPlace CodePlace(Window window)
    {
        var size = window.UnscaledSize();
        if (MotionOf(window) is { } m)
            return new BoardPlace(ScreenFor(window), m.Angle.Value, m.Y.Value, size.X * m.Scale.Value, size.Y * m.Scale.Value, Space.R + m.Z.Value);
        return new BoardPlace(ScreenFor(window), AngleOf(window), HeightOf(window), size.X * window.Scale, size.Y * window.Scale, Space.R);
    }

    // Where the values of the inspector are
    public BoardPlace InspectorPlace(Window window)
    {
        var screen = ScreenFor(window);
        var size = screen.OnPlane() ? new Vec2(window.Size.X * screen.ViewScale(), window.Size.Y * screen.ViewScale() - TitleH(window)) : window.Size;
        return new BoardPlace(screen, AngleOf(window), HeightOf(window), size.X, size.Y, Space.R);
    }

    // Where the title of window is: on top of what it shows, on flat screens in the top edge of its rectangle. null if the title is not shown
    public BoardPlace? TitlePlace(Window window)
    {
        var screen = ScreenFor(window);
        if (window.Content is Code)
        {
            if (window.Position == null && MotionOf(window) == null)
                return null;
            var scale = MotionOf(window) is { } m ? m.Scale.Value : window.Scale;
            var text = CodePlace(window);
            return text with { Y = text.Y + (window.UnscaledSize().Y + PanelView.TitleH) * 0.5f * scale, H = PanelView.TitleH * scale };
        }
        if (window.Content is Inspector)
        {
            if (!ShowsInspector(window))
                return null;
            var values = InspectorPlace(window);
            var h = TitleH(window);
            return values with { Y = values.Y + (values.H + h) * 0.5f, H = h };
        }
        if (window.Content is not GameView || window.Position is not { } at || window == Work.InSpace || !screen.Shown || Hidden)
            return null;
        if (!screen.OnPlane())
            return new BoardPlace(screen, AngleOf(window), HeightOf(window) + (window.Size.Y + TitleH(window)) * 0.5f, window.Size.X, TitleH(window), Space.R);
        if (window.ViewportRect is not { } whole || whole.W <= 0 || window.TitleBar <= 0)
            return null;
        // The height on the display as a length on the surface
        var bar = window.TitleBar * window.Size.X / whole.W;
        var k = screen.ViewScale();
        return new BoardPlace(screen, screen.AngleAt(at.X), screen.HeightAt(at.Y + (window.Size.Y - bar) * 0.5f), window.Size.X * k, bar * k, Space.R);
    }

    // Middle of window as seen straight ahead of the view (meters at radius Space.R).
    // Windows on flat screens that are fixed to the view and on cylinder screens in the world are compared by it
    Vec2 CenterOf(Window window)
    {
        var screen = ScreenFor(window);
        var at = window.Position ?? throw new Exception("no position");
        if (screen.OnPlane())
            return new Vec2((screen.Position.X + at.X) * screen.ViewScale(), screen.HeightAt(at.Y));
        return new Vec2(AngleOf(window) * Space.R + Eye.SlidX * screen.Radius(), at.Y);
    }

    // ---- What a ray meets

    // Where ray hits the board (0..1 within it, null if it does not hit)
    public Vec2? Hit(BoardPlace board, Ray ray) => Eye.HitBoard(board.Screen, ray, board.Angle, board.Y, board.W, board.H);

    // Where ray hits the text of a code window (0..1 within it)
    public Vec2? HitCode(Window window, Ray ray) => Hit(CodePlace(window), ray);

    // Code window that ray hits (the focused window is in front)
    public WindowHit? CodeAt(Ray ray)
    {
        if (Work.FocusWindow is { } focus && HitCode(focus, ray) is { } first)
            return new WindowHit { Window = focus, Uv = first };
        foreach (var window in Work.Windows())
        {
            if (window != Work.FocusWindow && HitCode(window, ray) is { } uv)
                return new WindowHit { Window = window, Uv = uv };
        }
        return null;
    }

    // Windows that can have a title, those in front first: the pictures and the inspector on screens around the viewer, code (the focused one first), and those on flat screens
    public List<Window> Titled()
    {
        List<Window> around = [];
        List<Window> flat = [];
        foreach (var screen in Work.Screens)
            foreach (var window in screen.Windows)
                if (window.Content is GameView or Inspector)
                    (screen.OnPlane() ? flat : around).Add(window);
        if (Work.FocusWindow is { } focus)
            around.Add(focus);
        foreach (var window in Work.Windows())
            if (window != Work.FocusWindow)
                around.Add(window);
        foreach (var window in flat)
            around.Add(window);
        return around;
    }

    // Title that ray hits. Flat screens are behind the code: a title there does not count where text is in front of it
    public WindowHit? TitleAt(Ray ray)
    {
        foreach (var window in Titled())
        {
            if (TitlePlace(window) is not { } place || Hit(place, ray) is not { } uv)
                continue;
            if (window.Content is not Code && ScreenFor(window).OnPlane() && CodeAt(ray) != null)
                return null;
            return new WindowHit { Window = window, Uv = uv };
        }
        return null;
    }

    // ---- How the windows move

    public WindowMotion? MotionOf(Window window) => Motions.GetOrNull(window);

    // While a window is moved by keys, it is lifted the same as when grabbed (while the key repeat continues)
    public void LiftByKey(Window window)
    {
        keyMoved = window;
        keyLift = 0.3f;
    }

    // Moves the code windows on toward their places. An opened window grows in its place from a small size, a closed one shrinks before it disappears
    public void Step(float dt)
    {
        foreach (var window in Work.Windows())
        {
            var m = Motions.GetOrNull(window) ?? WindowMotion.Make(AngleOf(window), HeightOf(window), WindowMotion.SmallScale);
            Motions[window] = m;
            // Grabbed windows and windows moved by keys are brought forward
            window.SetZ(Grab.Window == window || (keyMoved == window && keyLift > 0) ? -Grab.LiftDistance : 0);
            m.Step(AngleOf(window), HeightOf(window), window.Z(), window.Scale, window == Work.FocusWindow, dt);
        }
        foreach (var (window, m) in Motions.Pairs())
        {
            if (Work.Windows().Contains(window))
                continue;
            m.Closing = true;
            m.Step(m.Angle.Value, m.Y.Value, 0, WindowMotion.SmallScale, false, dt);
            if (m.Gone())
                Motions.Remove(window);
        }
        keyLift -= dt;
    }

    // ---- What moves the focus or a window

    // Moves focus to the nearest window on the same screen in the (dx, dy) direction from the focused window (+X is right, +Y is up)
    public void FocusToward(int dx, int dy)
    {
        if (Work.Focused() is not { } from || from.Position == null)
        {
            Work.FocusBy(dx != 0 ? dx : -dy);
            return;
        }
        var here = CenterOf(from);
        Window? best = null;
        var bestCost = 0.0f;
        // Search within the same screen (whether a window on another, overlapping screen is adjacent cannot be decided)
        foreach (var window in ScreenFor(from).Windows)
        {
            if (window == from || window.Position == null)
                continue;
            var at = CenterOf(window);
            var along = (at.X - here.X) * dx + (at.Y - here.Y) * dy;
            var across = Math.Abs((at.X - here.X) * dy) + Math.Abs((at.Y - here.Y) * dx);
            // Ones ahead in the direction, whose forward progress is larger than their sideways offset
            if (along <= 0.001f || across > along)
                continue;
            var cost = along + across * 2;
            if (best == null || cost < bestCost)
            {
                best = window;
                bestCost = cost;
            }
        }
        if (best is { } nearest)
            Work.FocusTo(nearest);
    }

    // Makes the focused window wider by dx and higher by dy steps of a key press (about 8 columns; apparent length at radius Space.R)
    public void Grow(int dx, int dy)
    {
        if (Work.Focused() is not { } window || window.Position == null)
            return;
        var step = 64 * PanelView.BaseW / PanelView.BasePxW * (Eye.Unrolled() ? Space.FlatScale : 1);
        var screen = ScreenFor(window);
        screen.Layout.Grow(screen, window, dx * step / screen.Apparent(), dy * step / screen.Apparent());
        if (window == Work.FocusWindow)
            LiftByKey(window);
    }

    // Tells message to the arrangement rule of the screen with the focused window
    public void TellLayout(string message)
    {
        if ((Work.Focused() ?? Work.FocusWindow) is { } window)
            _ = ScreenFor(window).Layout.Tell(message);
    }

    // Moves window to the next screen (cycles through the screens that lay out windows).
    // Screens whose rule stacks from an edge (hints, search) are for showing fixed things, so they are not move targets
    public void MoveToNextScreen(Window window)
    {
        if (Work.ScreenOf(window) is not { } on)
            return;
        var at = Work.Screens.IndexOrNull(item => item == on) ?? -1;
        for (var i = 1; i < Work.Screens.Count; i++)
        {
            var next = Work.Screens[(at + i) % Work.Screens.Count];
            if (next.Layout is Stack)
                continue;
            Work.MoveTo(window, next);
            // At the new place, it grows from a small size, the same as when opened
            Motions.Remove(window);
            if (window.Content is Code)
                Work.Home = next == Work.CodeScreen ? null : next;
            return;
        }
    }

    // Decides the px of the code windows: those that the user set, those that fill the display in Zen, or those that fit the rectangle that a flat screen gives them
    public void FitCode()
    {
        foreach (var window in Work.Windows())
        {
            window.PxW = window.WidthPx;
            window.PxH = window.HeightPx;
            if (ZenShown() && window == Work.FocusWindow)
            {
                if (Eye.InXr)
                    window.PxW = PanelView.BasePxW * 3 / 2;
                else
                {
                    var (sw, sh) = Gfx.Size();
                    var half = Eye.HalfHeight(Work.CodeScreen.Radius());
                    var perPx = PanelView.BaseW / PanelView.BasePxW * window.Scale;
                    window.PxW = Math.Max(window.PxW, (int)(2 * half * sw / sh * ZenFill / perPx));
                    window.PxH = Math.Max(window.PxH, (int)(2 * half * ZenFill / perPx) - PanelView.TitlePx);
                }
            }
            var screen = ScreenFor(window);
            if (screen.OnPlane() && window.Position != null)
            {
                var perPx = PanelView.BaseW / PanelView.BasePxW * window.Scale / screen.ViewScale();
                // To avoid overflowing the rectangle, the minimum size for users (Window.MinPxW) is not applied
                window.PxW = Math.Max(1, (int)(window.Size.X / perPx));
                window.PxH = Math.Max(1, (int)(window.Size.Y / perPx) - PanelView.TitlePx);
            }
        }
    }
}

// Where a board is: the angle and height of its middle on screen, its width and height (meters at radius Space.R), and the radius it is drawn at
record struct BoardPlace(Screen Screen, float Angle, float Y, float W, float H, float R);

// Window hit by a ray, and the position within it (top left 0,0, bottom right 1,1)
class WindowHit
{
    public required Window Window;
    public required Vec2 Uv;

    // The position in px of the window
    public Vec2 Px() => new Vec2(Uv.X * Window.PxW, Uv.Y * Window.PxH);
}
