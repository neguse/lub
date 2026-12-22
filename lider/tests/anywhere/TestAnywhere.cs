// Windows of any content can be placed on any screen.
//   - Even when the game image window is moved to the cylinder screen in space, the game advances and the image is drawn with pixels matching the window size
//   - Pointing at a game image placed in space passes the position within that image to the game
//   - When the inspector is moved to another screen, it stays there
using Lub;
using LiderCore;

class TestAnywhere : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    int framesBefore = 0;
    Window? game = null;

    public void Init()
    {
        lider.Init(1280, 720, overlay: true);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame();
        lider.Frame(dt);
    }

    void TestFrame()
    {
        // Wait for the game build
        if (Test.Failed || lider.GameFrames() == 0)
            return;
        frames++;
        if (frames % 10 != 0)
            return;
        var w = lider.Work();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                var g = lider.Backdrop().Windows[0];
                game = g;
                Test.Check(g.Content is GameView && g.ContentRect != null, "the game is not on the backdrop at first");
                lider.MoveToNextScreen(g);
                Test.Check(w.ScreenOf(g) == w.CodeScreen, "the game did not move to the code screen");
                framesBefore = lider.GameFrames();
                break;
            case 1:
                var gameNow = game ?? throw new Exception("no game");
                Test.Check(gameNow.Position != null && gameNow.ContentRect == null, "the game is not placed on the code screen");
                Test.Check(lider.GameFrames() > framesBefore, "the game stopped after it moved");
                var px = (int)(gameNow.Size.X * PanelView.BasePxW / PanelView.BaseW * lider.PixelRatio());
                Test.Check(gameNow.Size.X > 0 && lider.GameInput().W == px, $"the picture is {lider.GameInput().W} px wide, want {px}");
                // Point slightly to the bottom right of the image's middle
                var at = lider.ViewportPoint(Space.At(lider.WindowAngle(gameNow) + gameNow.Size.X * 0.25f / Space.R, lider.WindowY(gameNow) - gameNow.Size.Y * 0.25f, Space.R));
                lider.MouseMove(at.X, at.Y);
                Test.Near(lider.GameInput().At().X, lider.GameInput().W * 0.75f, "the pointed x in the picture", lider.GameInput().W * 0.02f);
                Test.Near(lider.GameInput().At().Y, lider.GameInput().H * 0.75f, "the pointed y in the picture", lider.GameInput().H * 0.02f);
                // Move the inspector to the next screen
                w.FocusTo(lider.InspectWindow());
                lider.Run("window:move-to-next-screen");
                Test.Check(w.ScreenOf(lider.InspectWindow()) == lider.Backdrop(), "the inspector did not move to the backdrop");
                break;
            case 2:
                Test.Check(w.ScreenOf(lider.InspectWindow()) == lider.Backdrop(), "the inspector did not stay on the backdrop");
                Test.Pass();
                break;
            default:
                break;
        }
    }
}
