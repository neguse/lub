// The outlines and name tags of the screens, shown only while Alt is held or a screen is grabbed.
// A movable screen moves along its surface when its tag is grabbed with the right button, and nearer or farther with the wheel meanwhile.
// While the game is placed in Space, one more tag stands for it: pressing that one returns the game to its screen.
using Lub;
using Lubx;
using LiderCore;
using LiderEditor;

class ScreenTags
{
    Dictionary<Screen, TitleView> tags = [];
    TitleView spaceTag = new TitleView { Key = "lider_space_tag", Batch = new SpriteBatch { Key = "lider_space_tag", LogicalW = 1, LogicalH = PanelView.TitlePx } };
    // The screen that is grabbed, and the point of its surface where it was. The screen is carried so that this point stays under the pointer
    public Screen? Held = null;
    Vec2 heldAt = new Vec2(0, 0);

    // Text size (1 = same as the code windows), width of the outline, and margin outside of it (meters at radius Space.R)
    const float TagScale = Space.FlatScale;
    const float OutlineW = 0.004f;
    const float OutlinePad = 0.02f;

    public bool Lit(Stage stage) => Held != null || (EditorCore.Mods.Alt && !stage.Work.OnGame() && !stage.Hidden);

    // ---- Where they are. A rectangle is given on the surface of the screen: center x and y, width, height

    // Outline of screen: its size, or for a screen that is as large as its contents, the rectangle around the windows that are shown
    static Vec4 OutlineOf(Screen screen)
    {
        if (screen.OnPlane())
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
            // A code window has its title on top of the text
            var top = at.Y + window.Size.Y * 0.5f + (window.Content is Code ? PanelView.TitleH * window.Scale : 0);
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

    // Tag of screen (null if it is not shown): inside the top left of the outline. Screens with a size have overlapping outlines, so their tags stand in a row in the order of the screens.
    // On other screens it is at the top left of the visible part of the outline, so that it can be grabbed even if the outline goes beyond the display
    public Vec4? TagOf(Stage stage, Screen screen)
    {
        if (!Lit(stage) || !screen.Shown || tags.GetOrNull(screen) is not { } tag)
            return null;
        var perPx = PerPx(screen);
        var w = tag.PxW * perPx;
        var h = PanelView.TitlePx * perPx;
        var pad = OutlinePad / screen.Apparent();
        var box = OutlineOf(screen);
        var left = box.X - box.Z * 0.5f;
        var top = box.Y + box.W * 0.5f;
        if (screen.OnPlane())
            left = RowEnd(stage, screen, left, perPx, pad);
        else if (!stage.Eye.InXr && stage.Eye.Meet(screen, stage.Eye.RayAt(0, 0)) is { } corner)
        {
            left = Math.Min(Math.Max(left, corner.X), box.X + box.Z * 0.5f - w - 2 * pad);
            // The top row of the display stays free for the tags of the screens with a size
            top = Math.Max(Math.Min(top, corner.Y - h - pad), box.Y - box.W * 0.5f + h + 2 * pad);
        }
        return new Vec4(left + pad + w * 0.5f, top - pad - h * 0.5f, w, h);
    }

    // Tag of the game that is placed in Space, on the backdrop: to the right of the row of tags (null if not shown)
    public Vec4? SpaceTagOf(Stage stage)
    {
        var screen = stage.Backdrop;
        if (!Lit(stage) || stage.Work.InSpace == null || !screen.OnPlane())
            return null;
        var perPx = PerPx(screen);
        var pad = OutlinePad / screen.Apparent();
        var left = RowEnd(stage, null, -screen.Size.X * 0.5f, perPx, pad);
        var w = spaceTag.PxW * perPx;
        var h = PanelView.TitlePx * perPx;
        return new Vec4(left + pad + w * 0.5f, screen.Size.Y * 0.5f - pad - h * 0.5f, w, h);
    }

    // Width that a px of a tag takes on the surface of screen
    static float PerPx(Screen screen) => PanelView.BaseW / PanelView.BasePxW * TagScale / screen.Apparent();

    // Where the row of the tags of the screens with a size, which starts at left, comes to the one of screen (null for the end of the row)
    float RowEnd(Stage stage, Screen? screen, float left, float perPx, float pad)
    {
        foreach (var other in stage.Work.Screens)
        {
            if (other == screen)
                break;
            if (other.Shown && other.OnPlane() && tags.GetOrNull(other) is { } tag)
                left += tag.PxW * perPx + pad;
        }
        return left;
    }

    // ---- The pointer

    public bool OnSpaceTag(Stage stage, Ray ray) => SpaceTagOf(stage) is { } tag && stage.Eye.Meet(stage.Backdrop, ray) is { } at && Within(tag, at);

    static bool Within(Vec4 rect, Vec2 point) => Math.Abs(point.X - rect.X) <= rect.Z * 0.5f && Math.Abs(point.Y - rect.Y) <= rect.W * 0.5f;

    // Screen at whose tag ray points (the nearest one)
    public Screen? At(Stage stage, Ray ray) =>
        stage.Work.Screens.OrderBy(screen => screen.Distance()).FirstOrNull(screen => TagOf(stage, screen) is { } tag && stage.Eye.Meet(screen, ray) is { } at && Within(tag, at));

    // Grabs the screen at whose tag ray points. false if there is none that can be moved
    public bool Grab(Stage stage, Ray ray)
    {
        if (At(stage, ray) is not { } screen || !screen.Movable || stage.Eye.Meet(screen, ray) is not { } at)
            return false;
        Held = screen;
        heldAt = at;
        return true;
    }

    public void Drag(Stage stage, Ray ray)
    {
        if (Held is { } screen && stage.Eye.Meet(screen, ray) is { } at)
            screen.Shift(at.X - heldAt.X, at.Y - heldAt.Y);
    }

    // ---- Drawing

    // Draws the texts of the tags (outside the pass to the display)
    public void Prepare(Stage stage, OpenGame game, MonoText text)
    {
        if (!Lit(stage))
            return;
        foreach (var screen in stage.Work.Screens)
        {
            var tag = tags.GetOrNull(screen) ?? TitleView.Make($"lider_screen_tag_{screen.Name}");
            tags[screen] = tag;
            tag.Label = screen.Name;
            // Those of screens that cannot be moved are faded
            tag.Focused = screen.Movable;
            tag.PxW = (int)(text.CellW * (screen.Name.ByteCount() + 2)) + 8;
            if (screen.Shown)
                tag.Prepare(text);
        }
        if (stage.Work.InSpace is { } window && window.Content is GameView view && view.Version is { } version)
        {
            spaceTag.Label = $"space: {game.NameOf(version)} ↓";
            spaceTag.Focused = true;
            spaceTag.PxW = (int)(text.CellW * (Cells.Before(spaceTag.Label, spaceTag.Label.ByteCount()) + 2)) + 8;
            spaceTag.Prepare(text);
        }
    }

    public void Draw(Stage stage, Canvas world)
    {
        if (!Lit(stage))
            return;
        foreach (var screen in stage.Work.Screens)
        {
            if (TagOf(stage, screen) is not { } tag)
                continue;
            var box = OutlineOf(screen);
            var line = OutlineW / screen.Apparent();
            var color = screen == Held ? new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.95f)
                : screen.Movable ? new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.55f)
                : new Color(Theme.Muted.R, Theme.Muted.G, Theme.Muted.B, 0.35f);
            // The outline is drawn inside the rectangle, so that it is visible for a screen that fills the display
            stage.Eye.DrawRect(screen, world, new Vec4(box.X, box.Y + (box.W - line) * 0.5f, box.Z, line), color);
            stage.Eye.DrawRect(screen, world, new Vec4(box.X, box.Y - (box.W - line) * 0.5f, box.Z, line), color);
            stage.Eye.DrawRect(screen, world, new Vec4(box.X - (box.Z - line) * 0.5f, box.Y, line, box.W), color);
            stage.Eye.DrawRect(screen, world, new Vec4(box.X + (box.Z - line) * 0.5f, box.Y, line, box.W), color);
            DrawTag(stage, screen, tags[screen], tag, world);
        }
        if (SpaceTagOf(stage) is { } space)
            DrawTag(stage, stage.Backdrop, spaceTag, space, world);
    }

    static void DrawTag(Stage stage, Screen screen, TitleView tag, Vec4 place, Canvas world)
    {
        stage.Eye.DrawRect(screen, world, place, Theme.Surface);
        if (tag.Texture is { } texture)
            stage.Eye.DrawRect(screen, world, place, new Color(1, 1, 1, 1), texture);
    }
}
