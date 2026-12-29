// The picture of the game takes another size when the windows of lider change, not when the window of lider does. The game (game/Game.cs) is told of the size of its picture, and remembers it.
// Checks that it never has a wrong one:
//   - when lider's windows go away, so that the picture fills the display
//   - when lider's own window takes another size, which is not that of the picture
//   - when they come back while the game is paused: the paused frame is made again from its state, which knows the size from before
//   - when it goes on from there
//   - when the draft is shown, and its picture goes to another screen, where it has another size than that of the saved version
using Lub;
using LiderCore;

class TestResize : IGame
{
    LiderTest lider = new LiderTest { };
    // Enough for the windows to arrive
    const int Settled = 60;
    int stage = 0;
    int frames = 0;
    // The width of the picture beside the windows, and how often the game was told of a size
    int besideW = 0;
    int events = 0;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        // Wait for the game build
        if (lider.GameFrames() == 0 || Test.Failed)
            return;
        frames++;
        Test.Check(frames < 1200, $"stopped at stage {stage}");
        if (stage == 0 && frames == Settled)
        {
            besideW = lider.GameInput().W;
            CheckSize("beside the windows");
            lider.SetHidden(true);
            Next();
        }
        else if (stage == 1 && frames == Settled)
        {
            Test.Check(lider.GameInput().W > besideW, $"without the windows the picture is still {lider.GameInput().W} px wide");
            CheckSize("without the windows");
            events = Number("Events");
            lider.ResizeWindow(900, 600);
            Next();
        }
        else if (stage == 2 && frames == 2)
        {
            Test.Check(Number("Events") == events, "the game was told of the size of the window of lider");
            CheckSize("after the window of lider changed");
            lider.FocusCode();
            lider.TogglePause();
            Next();
        }
        else if (stage == 3 && frames == Settled)
        {
            Test.Check(lider.FramesBack() == 0, "the game is not paused");
            Test.Check(lider.GameInput().W == besideW, $"beside the windows the picture is {lider.GameInput().W} px wide, want {besideW}");
            CheckSize("in the paused frame");
            lider.TogglePause();
            Next();
        }
        else if (stage == 4 && frames == Settled)
        {
            Test.Check(lider.FramesBack() == -1, "the game is still paused");
            CheckSize("after the pause");
            lider.Run("game:compare");
            Next();
        }
        else if (stage == 5 && lider.DraftCopies() > 0)
        {
            lider.MoveToNextScreen(lider.Backdrop().Windows[1]);
            Next();
        }
        else if (stage == 6 && frames == Settled)
        {
            CheckSize("beside the draft");
            var draft = lider.DraftValues(LiderTest.Game);
            Test.Check(lider.DraftPictureW() != lider.GameInput().W, $"the pictures of both versions are {lider.DraftPictureW()} px wide");
            Test.Check(LiderTest.NumberIn(draft, "Width") == lider.DraftPictureW() && LiderTest.NumberIn(draft, "Wrong") == 0,
                $"the draft knows a picture {LiderTest.TextIn(draft, "Width")} px wide, which is {lider.DraftPictureW()} px, and was wrong in {LiderTest.TextIn(draft, "Wrong")} frames");
            Test.Pass();
        }
    }

    void Next()
    {
        stage++;
        frames = 0;
    }

    int Number(string name) => lider.NumberOf(LiderTest.Game, name);

    void CheckSize(string moment)
    {
        var picture = lider.GameInput();
        Test.Check(Number("Width") == picture.W && Number("Height") == picture.H, $"{moment} the game knows {Number("Width")} x {Number("Height")}, and its picture is {picture.W} x {picture.H}");
        Test.Check(Number("Wrong") == 0, $"{moment} the game had the wrong size in {Number("Wrong")} frames");
    }
}
