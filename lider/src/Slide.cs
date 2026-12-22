// How far the row of code windows is slid sideways. Outside XR the display shows only a part of the row: what it shows follows the focused window, and can be dragged.
// With an area set (--area), the inspector and the focused window fill that area instead.
using Lub;
using LiderCore;

class Slide
{
    // Part of the display that the inspector and the focused window are to fill (null if none is set)
    public PixelRect? Area = null;
    // The x on the code screen that is in the middle of the display, and where it goes
    Spring x = new Spring { Value = 0 };
    float target = 0;
    // What the target was set for last
    Followed? followed = null;

    // Fraction of the area width used for the inspector
    const float AreaBoard = 0.34f;
    // Width left outside the focused window when the view follows it (meters)
    const float Margin = 0.03f;

    // Back to the middle, as at the start
    public void Reset()
    {
        target = 0;
        x.Snap(0);
        followed = null;
    }

    // Moves the row by px of the display, as far as the pointer went
    public void Drag(Stage stage, float px)
    {
        target -= px * 2 * stage.Eye.HalfHeight(stage.Work.CodeScreen.Radius()) / stage.Eye.DisplayH;
        x.Snap(target);
    }

    // Moves the view on toward its target. oldW is the width of the board with the running version, to the left of the focused window (0 if not shown)
    public void Step(Stage stage, InspectorPanel inspector, float oldW, float dt)
    {
        var eye = stage.Eye;
        var screen = stage.Work.CodeScreen;
        var depth = screen.Radius();
        var halfH = eye.HalfHeight(depth);
        var pxPerM = eye.DisplayH / (2 * halfH);
        if (Area is { } area)
            Fit(stage, inspector, area, pxPerM);
        else
            Follow(stage, inspector, oldW, halfH * eye.DisplayW / eye.DisplayH);
        x.Step(target, dt);
        // The middle of the window with its title goes to the middle of the area: the title is above the text, so that is half of its height above the middle of the text
        eye.Slide(-x.Value / depth,
            Area is { } part ? ((eye.DisplayH * 0.5f - part.Y - part.H * 0.5f) / pxPerM - PanelView.TitleH * Space.FlatScale * 0.5f - screen.Position.Y) / depth : 0);
    }

    // Decides the size of the inspector and of the code windows, and the view, so that they fill the area. pxPerM is the px of 1 meter on the code screen
    void Fit(Stage stage, InspectorPanel inspector, PixelRect area, float pxPerM)
    {
        var w = stage.Work;
        var scale = InspectorPanel.Scale(stage);
        // The inspector goes at the left of the area, at the same height as the text
        inspector.Board.SetSize(area.W * AreaBoard / pxPerM / scale, (area.H / pxPerM - PanelView.TitleH * Space.FlatScale) / scale);
        var gap = Strip.Gap * pxPerM;
        foreach (var window in w.Windows())
        {
            var pxW = (int)((area.W * (1 - AreaBoard) - gap) / pxPerM / window.Scale / PanelView.BaseW * PanelView.BasePxW);
            var pxH = (int)((area.H / pxPerM / window.Scale - PanelView.TitleH) / PanelView.BaseW * PanelView.BasePxW);
            if (window.WidthPx != pxW || window.HeightPx != pxH)
                window.Resize(pxW, pxH);
        }
        if (w.FocusWindow is not { } focus)
        {
            // Without a code window, the left edge of the inspector goes to that of the area
            if (inspector.Seen(stage))
            {
                target = inspector.Left(stage) - (area.X - stage.Eye.DisplayW * 0.5f) / pxPerM;
                x.Snap(target);
            }
            return;
        }
        if (stage.Grab.Holding())
            return;
        // The right edge of the window goes to that of the area
        var right = stage.AngleOf(focus) * Space.R + focus.UnscaledSize().X * focus.Scale * 0.5f;
        target = right - (area.X + area.W - stage.Eye.DisplayW * 0.5f) / pxPerM;
    }

    // When the focus moves or its window does, moves the target until that window is visible (after the row was dragged, it stays there until the next such move).
    // half is half of the width that the display shows (meters)
    void Follow(Stage stage, InspectorPanel inspector, float oldW, float half)
    {
        var w = stage.Work;
        // Without a code window, the inspector goes to the left edge of the display
        if (w.FocusWindow == null && inspector.Seen(stage) && stage.ScreenFor(inspector.Window) == w.CodeScreen)
            target = inspector.Left(stage) - Margin + half;
        if (w.FocusWindow is not { } window || stage.Grab.Holding() || stage.ScreenFor(window) != w.CodeScreen)
            return;
        // An inspector right to the left of the focused window is to be visible too
        var row = w.CodeScreen.Windows;
        var beside = inspector.Seen(stage) && row.Contains(inspector.Window)
            && row.IndexOrNull(item => item == inspector.Window) == (row.IndexOrNull(item => item == window) ?? -1) - 1;
        var board = beside ? inspector.Left(stage) : 0;
        var now = new Followed(window, stage.AngleOf(window), window.Scale, board, oldW);
        if (followed is { } last && last == now)
            return;
        followed = now;
        var middle = now.Angle * Space.R;
        var halfW = window.UnscaledSize().X * window.Scale * 0.5f;
        var left = beside ? Math.Min(board, middle - halfW - oldW) : middle - halfW - oldW;
        // If the boards and the window do not all fit, shows the side of the boards (the right end of the window has less text)
        var right = Math.Min(middle + halfW, left + 2 * (half - Margin));
        target = Space.FollowX(target, (left + right) * 0.5f, (right - left) * 0.5f + Margin, half);
    }
}

// What the view was moved for: the focused window with its place, and the left edge of the inspector and the width of the old board beside it (0 if not there)
record struct Followed(Window Window, float Angle, float Scale, float Board, float OldW);
