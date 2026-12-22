// The titles of the windows: the band on top of each window, with its tabs or its name, and its marks. It is the same for every content.
// Where the titles are is known by Stage.
using Lub;
using LiderCore;

class Titles
{
    Dictionary<Window, TitleView> titles = [];
    // How many were made. Each one draws into a texture of its own, by this number
    int made = 0;
    // The window whose title the pointer is on at a mark, and which mark of it (-1 for none)
    Window? lit = null;
    int litMark = -1;

    // The title of window, as the window is now
    public TitleView Of(Stage stage, OpenGame game, Effects effects, Window window)
    {
        if (titles.GetOrNull(window) is not { } title)
        {
            title = TitleView.Make($"lider_title_{made}");
            titles[window] = title;
            made++;
        }
        var w = stage.Work;
        // While a code window closes, its title stays as it was
        if (window.Content is Code && !w.Windows().Contains(window))
            return title;
        title.Marks.Clear();
        switch (window.Content)
        {
            case Code code:
                title.Tabs = w.TabTitles(window);
                title.Tab = code.Tab;
                // The seconds that the last save took to reach the game come after the tabs
                title.Label = effects.LandSeconds(stage, window) is { } seconds ? $"{(int)(seconds * 100) / 100.0f}s" : "";
                title.PxW = window.PxW;
                title.Marks.Add(TitleView.Close);
                break;
            case Inspector inspector:
                // While there are two versions, the one that it looks into is named too
                title.Label = $"{(inspector.View.Load ? "Load" : "Inspector")}{(game.Draft != null ? $": {game.NameOf(game.Watched())}" : "")}";
                title.PxW = BarPxW(window) ?? inspector.View.PxW;
                title.Marks.Add(TitleView.Close);
                break;
            case GameView view:
                title.Label = view.Version is { } version ? game.NameOf(version) : "";
                title.PxW = BarPxW(window) ?? Math.Max(1, (int)(window.Size.X * PanelView.BasePxW / PanelView.BaseW));
                if (game.Draft is { } draft && view.Version == draft.Version)
                    title.Marks.Add(TitleView.Close);
                title.Marks.Add(TitleView.ToSpace);
                break;
            default:
                break;
        }
        title.Focused = window == w.Focused();
        title.Lit = window == lit ? litMark : -1;
        return title;
    }

    // Width of the texture (px, when it is PanelView.TitlePx high) of a title that takes the top edge of the rectangle of its window (null if it does not)
    static int? BarPxW(Window window)
    {
        if (window.ViewportRect is not { } whole || window.TitleBar <= 0)
            return null;
        return Math.Max(1, (int)(whole.W * PanelView.TitlePx / window.TitleBar));
    }

    // Finds the mark that ray points at, which is then lit
    public void Point(Stage stage, OpenGame game, Effects effects, Ray ray)
    {
        PointAway();
        if (stage.TitleAt(ray) is not { } hit)
            return;
        var mark = Of(stage, game, effects, hit.Window).MarkIndexAt(hit.Uv.X);
        if (mark < 0)
            return;
        lit = hit.Window;
        litMark = mark;
    }

    public void PointAway()
    {
        lit = null;
        litMark = -1;
    }

    // Whether the pointer is on the mark that closes a window
    public bool OnClose() => lit is { } window && titles.GetOrNull(window) is { } title && title.Marks[litMark] == TitleView.Close;

    // Draws the textures (outside the pass to the display), and drops the titles of windows that are gone
    public void Prepare(Stage stage, OpenGame game, Effects effects, MonoText text)
    {
        var live = stage.Titled();
        foreach (var (window, _) in stage.Motions.Pairs())
            if (!live.Contains(window))
                live.Add(window);
        foreach (var (window, _) in titles.Pairs())
            if (!live.Contains(window))
                titles.Remove(window);
        foreach (var window in live)
            if (stage.TitlePlace(window) != null)
                Of(stage, game, effects, window).Prepare(text);
    }

    public void Draw(Stage stage, Window window, Canvas world)
    {
        if (stage.TitlePlace(window) is not { } place || titles.GetOrNull(window) is not { } title || title.Texture is not { } texture)
            return;
        var on = stage.Eye.CanvasOf(place.Screen, world);
        var k = place.R / Space.R;
        // Behind the title of a code window is the board of its panel
        if (window.Content is not Code)
            Theme.Plate(on, Theme.Surface, place.Angle, place.Y, Space.R, place.W, place.H);
        Quad3d.Curved(on, texture, new Color(1, 1, 1, 1), place.Angle, place.Y * k, place.R, place.W * k, place.H * k, 0, 1);
    }
}
