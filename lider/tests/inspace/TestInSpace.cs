// Takes the GameView window out of the Screen's order and places it in Space.
//   - While Alt is held, the title bar appears even with only one game view, and pressing the marker on the bar moves it out to Space
//   - A game placed in Space is in no Screen's order, but it keeps running and is drawn filling the screen
//   - Pressing the Space tag that appears while Alt is held puts it back at the same position in the order of the original Screen
//   - Recording the arrangement also writes the things placed in Space to the file, and restoring that arrangement places them in Space
using Lub;
using LiderCore;

class TestInSpace : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    int framesBefore = 0;

    public void Init()
    {
        lider.Init(1280, 720);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        // Wait for the game build
        if (Test.Failed || lider.GameFrames() == 0)
            return;
        frames++;
        var w = lider.Work();
        var backdrop = lider.Backdrop();
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(backdrop.Windows[0].Content is GameView && w.InSpace == null, "the game is not on the backdrop at first");
                break;
            case 1:
                var game = backdrop.Windows[0];
                var bar = game.ViewportRect;
                Test.Check(bar != null && game.TitleBar > 0, "the game window has no title bar");
                if (Test.Failed)
                    return;
                // The marker at the right end of the bar (the saved version has no close marker, so the right end is the marker that moves it out to Space)
                var b = bar ?? throw new Exception("no bar");
                lider.Click(b.X + b.W - game.TitleBar * 0.5f, b.Y + game.TitleBar * 0.5f);
                Test.Check(w.InSpace == game && w.ScreenOf(game) == null, "pressing the mark did not put the game in the space");
                framesBefore = lider.GameFrames();
                break;
            case 2:
                var spaced = w.InSpace ?? throw new Exception("no in space");
                Test.Check(lider.GameFrames() > framesBefore, "the game stopped in the space");
                Test.Check(spaced.ContentRect is { } contentRect && contentRect.X == 0 && Math.Abs(contentRect.W - 1280) <= 1 && Math.Abs(contentRect.H - 720) <= 1, "the game in the space does not fill the viewport");
                Test.Check(lider.GameInput().W == (int)(1280 * lider.PixelRatio()), $"the picture is {lider.GameInput().W} px wide");
                Test.Check(lider.SpaceTagOf() == null, "the space tag is out without Alt");
                // Recording the arrangement also writes the things placed in Space
                lider.SaveArrangement("spaced");
                var textOrNull = Io.LoadText($"{w.Root}/.lider/arrangements.txt").Text;
                Test.Check(textOrNull is { } text && text.Contains("arrangement spaced\nspace game:saved\n") && text.Contains("window game:saved\n"), $"the file: {textOrNull ?? ""}");
                List<Arrangement> read = textOrNull is { } t ? Arrangement.Read(t) : [];
                Test.Check(read.Count == 1 && read[0].Space == "game:saved" && $"{read[0].Lines().Join("\n")}\n" == textOrNull, "reading the file back gave different lines");
                w.SetMods(KeyMods.Alt);
                break;
            case 3:
                if (lider.SpaceTagOf() is not { } tag)
                {
                    Test.Check(false, "the space tag is not out while Alt is down");
                    return;
                }
                var at = lider.SurfacePx(backdrop, tag.X, tag.Y);
                var was = w.InSpace ?? throw new Exception("no in space");
                lider.Click(at.X, at.Y);
                Test.Check(w.InSpace == null && backdrop.Windows[0] == was, "pressing the space tag did not put the game back first on the backdrop");
                w.SetMods(0);
                break;
            case 4:
                var back = backdrop.Windows[0];
                Test.Check(back.ContentRect is { } cr && Math.Abs(cr.W - 640) <= 1, "the game is not the left half again");
                // Restoring the recorded arrangement places it in Space
                lider.Arrange("spaced");
                Test.Check(w.InSpace == back && w.ScreenOf(back) == null, "the arrangement did not put the game in the space");
                lider.Arrange(Lider.SideBySide);
                Test.Check(w.InSpace == null && backdrop.Windows[0] == back, "side-by-side did not take the game out of the space");
                Test.Pass();
                break;
            default:
                break;
        }
    }
}
