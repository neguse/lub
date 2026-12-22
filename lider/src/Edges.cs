// The edges of the windows that are dragged to resize them: a band just outside the right and the bottom edge.
// The arrangement rule of the screen (Layout) decides which of them can be dragged and which borders move with them. In Zen and in XR there are none.
using Lub;
using LiderCore;

class Edges
{
    // The edge that is dragged, and the one at which the pointer is
    EdgeHit? held = null;
    EdgeHit? pointed = null;

    // Width of the band (meters; apparent length at radius Space.R)
    const float Band = 0.018f;

    // The edges of window that ray meets: the sum of 1 for the right and 2 for the bottom one (0 for none)
    public static int Of(Stage stage, Window window, Ray ray)
    {
        var screen = stage.ScreenFor(window);
        if (stage.Grab.Holding() || window.Position is not { } position || !screen.Shown)
            return 0;
        var can = screen.Layout.Edges(screen, window);
        if (can == 0 || stage.Eye.Meet(screen, ray) is not { } p)
            return 0;
        var band = Band / screen.Apparent();
        var x = p.X - (position.X + window.Size.X * 0.5f);
        var y = position.Y - window.Size.Y * 0.5f - p.Y;
        // Outside the right edge and outside the bottom edge (both at the corner)
        if (x < -window.Size.X || x >= band || y < -window.Size.Y || y >= band)
            return 0;
        return ((can & 1) != 0 && x >= 0 ? 1 : 0) + ((can & 2) != 0 && y >= 0 ? 2 : 0);
    }

    // The edge that ray meets (that of the focused window first)
    public static EdgeHit? At(Stage stage, Ray ray)
    {
        if (stage.Zen || stage.Eye.InXr)
            return null;
        if (stage.Work.Focused() is { } focused)
        {
            var edges = Of(stage, focused, ray);
            if (edges != 0)
                return new EdgeHit(focused, edges);
        }
        foreach (var screen in stage.Work.Screens)
            foreach (var window in screen.Windows)
            {
                var edges = Of(stage, window, ray);
                if (edges != 0)
                    return new EdgeHit(window, edges);
            }
        return null;
    }

    public void Point(EdgeHit? at)
    {
        pointed = at;
    }

    public bool Holding() => held != null;

    public void Grab(EdgeHit edge)
    {
        held = edge;
    }

    public void Release()
    {
        held = null;
    }

    // Moves the dragged edge to where ray points
    public void Drag(Stage stage, Ray ray)
    {
        if (held is not { } edge || stage.Zen || edge.Window.Position == null)
            return;
        var window = edge.Window;
        var screen = stage.ScreenFor(window);
        if (stage.Eye.Meet(screen, ray) is not { } p)
            return;
        // The edge does not necessarily move by as much as the size grew (a window that stays in the middle grows to both sides), so this repeats until the edge is close to p
        for (var i = 0; i < 4 && BottomRight(window) is { } corner; i++)
        {
            screen.Layout.Grow(screen, window, (edge.Edges & 1) != 0 ? p.X - corner.X : 0, (edge.Edges & 2) != 0 ? corner.Y - p.Y : 0);
            screen.Arrange();
            // Where the rule decides the size only in the next frame, the edge has not moved. The next drag brings it closer
            if (BottomRight(window) is { } moved && moved == corner)
                break;
        }
    }

    // The corner of a window on its screen (null while it has no place there)
    static Vec2? BottomRight(Window window) =>
        window.Position is { } center ? new Vec2(center.X + window.Size.X * 0.5f, center.Y - window.Size.Y * 0.5f) : null;

    // Lights the edge that is dragged, or else the one at which the pointer is
    public void Draw(Stage stage, Canvas world)
    {
        if ((held ?? pointed) is not { } edge || edge.Window.Position is not { } at)
            return;
        var size = edge.Window.Size;
        var screen = stage.ScreenFor(edge.Window);
        var color = new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.9f);
        var line = 0.005f / screen.Apparent();
        if ((edge.Edges & 1) != 0)
            stage.Eye.DrawRect(screen, world, new Vec4(at.X + size.X * 0.5f + line, at.Y, line, size.Y), color);
        if ((edge.Edges & 2) != 0)
            stage.Eye.DrawRect(screen, world, new Vec4(at.X, at.Y - size.Y * 0.5f - line, size.X, line), color);
    }
}

// Edges of a window: the sum of 1 for the right and 2 for the bottom one
record struct EdgeHit(Window Window, int Edges);
