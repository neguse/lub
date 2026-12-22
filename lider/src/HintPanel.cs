// The panel at the bottom right of the view that says what can be done with what is pointed at. What it says is decided by HintRules.
using Lub;
using LiderCore;

class HintPanel
{
    HintCard card = new HintCard { };
    // Flat and fixed to the view
    public Screen Screen = new Screen { Name = "hud", Position = new Vec3(0, 0, Space.R), Fills = true, Layout = new Stack { } };
    Window window = new Window { Content = new GameView { } };

    public void Init()
    {
        window.Content = new Hints { Card = card };
        Screen.Windows.Add(window);
    }

    // Shows the hints (outside the pass to the display), in a window as large as they are
    public void Show(Stage stage, List<Hint> hints, MonoText text)
    {
        card.Prepare(hints, text);
        card.Shown = true;
        window.Size = new Vec2(card.UsedW() / Screen.ViewScale(), card.Height() / Screen.ViewScale());
        Screen.Arrange();
        card.Angle = stage.AngleOf(window);
        card.Y = stage.HeightOf(window);
    }

    public void Hide()
    {
        card.Shown = false;
    }

    public void Draw(Stage stage, Canvas world)
    {
        card.Draw(stage.Eye.CanvasOf(Screen, world));
    }
}
