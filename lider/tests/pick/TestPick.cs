// Checks that clicking a game object opens the code line that drew it beside the object.
// The game (game/Game.cs) draws one board in the center of the screen (Gfx.Draw on the DrawLine line).
// Clicks are fed to Lider.TakeEvent, the same as events that come from lub.
// Hide lider and click the center, and check that the click belongs to the game and lider opens nothing.
// Show lider, left-click the center, and wait until the enlarged file is at the DrawLine line of game/Game.cs.
// The board is drawn by a Quad instance (Game.Shown) in its own Draw, so opening it narrows the inspector to that instance.
// Next, place the opened board in front (where the board hides what is behind it), and check that a middle click can pick the object behind the board again (a left click would move the cursor on the board).
// The line number is a position in game/Game.cs, so if lines are added there, update DrawLine to match.
// Frames are counted from when the game starts running.
using Lub;
using LiderCore;

class TestPick : IGame
{
    LiderTest lider = new LiderTest { };
    const int DrawLine = 11;
    int frames = 0;
    float waited = 0;
    int phase = 0;

    public void Init()
    {
        lider.Init(640, 360);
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
        if (lider.GameFrames() == 0 || Test.Failed)
            return;
        frames++;
        var (w, h) = Gfx.Size();
        // Middle of the game view (depending on the arrangement, the view covers only part of the screen)
        var at = lider.Backdrop().Windows[0].ContentRect is { } picture ? new Vec2(picture.X + picture.W * 0.5f, picture.Y + picture.H * 0.5f) : new Vec2(w / 2, h / 2);
        if (frames == 3)
        {
            lider.FocusGame();
            lider.MouseDown(at.X, at.Y);
        }
        // Game objects can be pointed at and inspected only while paused
        if (frames == 13)
        {
            lider.FocusCode();
            lider.TogglePause();
        }
        if (frames < 23)
        {
            Test.Check(lider.Work().Focus() == null, $"a click on the running game opened {(lider.Work().Focus() is { } found ? found.Path() : "")}");
            return;
        }
        if (frames == 23)
            lider.MouseDown(at.X, at.Y);
        if (frames <= 23)
            return;
        waited += dt;
        if (lider.Work().Focus() is not { } focus || !focus.Path().EndsWith("Game.cs"))
        {
            Test.Check(waited < 30, "the drawing code was not opened in 30 seconds");
            return;
        }
        if (phase == 1 && focus.Line() == 0)
        {
            Test.Check(waited < 30, "the middle click did not pick through the panel in 30 seconds");
            return;
        }
        Test.Check(focus.Line() == DrawLine - 1, $"opened line {focus.Line() + 1}, want {DrawLine}");
        if (Test.Failed)
            return;
        if (phase == 0)
        {
            // While paused, the state is reloaded every frame, but instance ids do not change, so it can narrow to the pressed instance
            var shown = lider.Values(LiderTest.Game).FirstOrNull(node => node.Name == "Shown") is { } quad ? quad.Id : "";
            Test.Check(shown != "" && lider.Inspector().Tree.ScopeId == shown && lider.Inspector().Tree.ScopeClass == "Quad", $"opening did not scope to the drawing quad: {lider.Inspector().Tree.Crumbs().Join("|")}");
            phase = 1;
            waited = 0;
            focus.MoveTo(0, 0);
            lider.MouseDown(at.X, at.Y, MouseButton.Middle);
            return;
        }
        Test.Pass();
    }
}
