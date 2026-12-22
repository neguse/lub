// The keyboard on the screen: a window with keys, to type with a hand or the mouse. A press on it gives the events of a real key.
using Lub;
using LiderCore;

class OnScreenKeyboard
{
    public Osk Keys = new Osk { };
    OskView view = new OskView { };
    public Window Window = new Window { Content = new GameView { } };
    // Where it appears first: in the world, low in front of the viewer. After that it stays where it was moved
    public Screen Desk = new Screen
    {
        Name = "desk",
        Anchor = ScreenAnchor.World,
        Position = new Vec3(0, -0.3f, 1.1f),
        Size = new Vec2(1.4f, 0.42f),
        Layout = new Stack { AlignX = 0 },
    };
    // Meters per px of its picture: 0.75 times that of the panels
    const float PerPx = PanelView.BaseW / PanelView.BasePxW * 0.75f;

    public void Init()
    {
        Window.Content = Keys;
    }

    // Puts the window on its screen while it is shown, and draws its picture (outside the pass to the display)
    public void Prepare(Workspace w, MonoText text)
    {
        if (!Keys.Shown)
        {
            if (w.ScreenOf(Window) == null)
                return;
            w.TakeOut(Window);
            Window.Position = null;
            Window.ViewportRect = null;
            Window.ContentRect = null;
            Keys.Point(0, -1, -1);
            Keys.Point(1, -1, -1);
            return;
        }
        var on = w.ScreenOf(Window) ?? Desk;
        if (!on.Windows.Contains(Window))
            on.Windows.Add(Window);
        Window.Size = new Vec2(OskView.PxW * PerPx, OskView.PxH(Keys) * PerPx);
        if (on.Layout is Stack)
            on.Arrange();
        view.Prepare(Keys, text);
    }

    // Where ray hits it (0..1 in its picture, null if it does not)
    public Vec2? UvAt(Stage stage, Ray ray)
    {
        if (stage.Work.ScreenOf(Window) is not { } on || !on.Shown || Window.Position is not { } position || Window.Size.X <= 0)
            return null;
        if (stage.Eye.Meet(on, ray) is not { } at)
            return null;
        var u = (at.X - position.X) / Window.Size.X + 0.5f;
        var v = 0.5f - (at.Y - position.Y) / Window.Size.Y;
        return u < 0 || u >= 1 || v < 0 || v >= 1 ? null : new Vec2(u, v);
    }

    // Lights the key at which a pointer points (0 is the left hand, 1 the right hand or the mouse). ray is null if it points nowhere
    public void Point(Stage stage, int pointer, Ray? ray)
    {
        var uv = ray is { } pointed && UvAt(stage, pointed) is { } at ? at : new Vec2(-1, -1);
        Keys.Point(pointer, uv.X, uv.Y);
    }

    // Presses the key at which a pointer points. Gives the events of the key (none for a modifier key, which waits for the next one), or null if ray does not hit the keyboard
    public List<InputEvent>? Press(Stage stage, int pointer, Ray ray)
    {
        if (UvAt(stage, ray) is not { } uv)
            return null;
        Keys.Point(pointer, uv.X, uv.Y);
        return Keys.Hovered(pointer) is { } key ? Keys.Press(key) : [];
    }

    // Drawn in front of the other windows
    public void Draw(Stage stage, Canvas world)
    {
        if (stage.Work.ScreenOf(Window) is not { } on || !on.Shown || Window.Position is not { } at || Keys.Picture is not { } picture)
            return;
        stage.Eye.DrawRect(on, world, new Vec4(at.X, at.Y, Window.Size.X, Window.Size.Y), new Color(1, 1, 1, 1), picture);
    }
}
