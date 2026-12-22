// The windows with the pictures of the game: that of the saved version, which is always there, and beside it, while the two are compared, that of the draft.
// They tell the game which size its picture has, and where in it the mouse is.
using Lub;
using LiderCore;

class GameWindows
{
    public Window Saved = new Window { Content = new GameView { } };
    // null while the versions are not compared
    Window? draft = null;
    // The window whose picture the mouse is on (null if it is on none), and where in the picture (top left is 0,0, bottom right is 1,1)
    public Window? Pointed = null;
    public Vec2 Uv = new Vec2(0.5f, 0.5f);
    // Width of that picture on the display (px)
    float shownW = 1;
    // Whether a mouse button was pressed on a picture and not released yet. Until then the mouse stays with the game
    public bool Held = false;

    public void Init(Stage stage, OpenGame game)
    {
        Saved.Content = new GameView { Version = game.Saved };
        stage.Backdrop.Windows.Add(Saved);
    }

    // The window in which the picture of version is seen (null if there is none)
    public static Window? Of(Stage stage, GameVersion version)
    {
        if (stage.Work.InSpace is { } inSpace && inSpace.Content is GameView spaced && spaced.Version == version)
            return inSpace;
        foreach (var screen in stage.Work.Screens)
            foreach (var window in screen.Windows)
                if (window.Content is GameView view && view.Version == version && window.Position != null)
                    return window;
        return null;
    }

    public bool IsDraft(Window window) => window == draft;

    // Shows the draft beside the saved version, or no longer
    public void ToggleCompare(Stage stage, OpenGame game)
    {
        if (draft is not { } shown)
        {
            var window = new Window { Content = new GameView { Version = game.Compare() } };
            draft = window;
            // Next to the picture of the saved version, before the code windows
            stage.Backdrop.Windows.Insert(1, window);
            return;
        }
        var w = stage.Work;
        game.StopComparing();
        if (w.Focused() == shown)
            w.FocusTo(Saved);
        if (w.InSpace == shown)
            w.TakeFromSpace();
        w.TakeOut(shown);
        draft = null;
    }

    // lider looks into the version whose window had the focus last
    public static void Watch(Workspace w, OpenGame game)
    {
        if (w.Focused() is { } focused && focused.Content is GameView view && view.Version is { } version)
            game.Watch(version);
    }

    // ---- The mouse

    // Tells both versions where in their pictures the display point (x, y) is.
    // Beside the pictures, it is the place relative to that of the saved version. If that one is in space, it stays where it was
    public void Point(Stage stage, OpenGame game, float x, float y)
    {
        Pointed = null;
        foreach (var version in game.Versions())
        {
            if (Of(stage, version) is not { } window || UvIn(stage, window, x, y) is not { } uv)
                continue;
            Pointed = window;
            Uv = uv;
            break;
        }
        if (Pointed == null && Of(stage, game.Saved) is { } saved && saved.ContentRect is { } at)
        {
            Uv = new Vec2((x - at.X) / at.W, (y - at.Y) / at.H);
            shownW = at.W;
        }
        game.Point(Uv, shownW);
    }

    // Where in the picture of window the display point (x, y) is (null if it is not on it). Takes the width of that picture
    Vec2? UvIn(Stage stage, Window window, float x, float y)
    {
        if (window.ContentRect is { } at)
        {
            if (!at.Contains(x, y))
                return null;
            shownW = at.W;
            return new Vec2((x - at.X) / at.W, (y - at.Y) / at.H);
        }
        var screen = stage.ScreenFor(window);
        if (stage.Eye.InXr || !screen.Shown)
            return null;
        var angle = stage.AngleOf(window);
        var middle = stage.HeightOf(window);
        var uv = stage.Eye.HitBoard(screen, stage.Eye.RayAt(x, y), angle, middle, window.Size.X, window.Size.Y);
        if (uv == null)
            return null;
        var half = window.Size.X * 0.5f / Space.R;
        shownW = Math.Max(1, Math.Abs(PxAt(stage, angle + half, middle).X - PxAt(stage, angle - half, middle).X));
        return uv;
    }

    static Vec2 PxAt(Stage stage, float angle, float y) => stage.Eye.PxOn(stage.Work.CodeScreen, stage.Eye.Around().At(angle, y, Space.R));

    // ---- The frame

    // Size of the picture in px: those that it takes on a flat screen of the display, on other screens those that the text of a panel of that size has
    static int PxW(Window window, float pixelRatio) => (int)((window.ContentRect is { } at ? at.W : window.Size.X * PanelView.BasePxW / PanelView.BaseW) * pixelRatio);
    static int PxH(Window window, float pixelRatio) => (int)((window.ContentRect is { } at ? at.H : window.Size.Y * PanelView.BasePxW / PanelView.BaseW) * pixelRatio);

    // Runs the versions by one frame. keyboard and mouse tell whether these are with the game
    public void Step(Stage stage, OpenGame game, float pixelRatio, bool keyboard, bool mouse, float dt)
    {
        var w = stage.Work;
        // A game that is placed in Space gets the camera with which one looks into it, in the form of Xr.View (forward is -Z). It is that of the last frame
        var camera = stage.Eye.World * Mat4.Scale(new Vec3(1, 1, -1));
        if (Of(stage, game.Saved) is { } saved)
            game.Step(dt, PxW(saved, pixelRatio), PxH(saved, pixelRatio), new GameInput(keyboard, mouse, saved == w.InSpace ? camera : null));
        if (game.Draft is { } beside && Of(stage, beside.Version) is { } window)
            game.StepDraft(dt, PxW(window, pixelRatio), PxH(window, pixelRatio), new GameInput(keyboard, mouse, window == w.InSpace ? camera : null), w.Docs);
    }
}
