// While the saved version and the draft run side by side (game:compare), a file whose unsaved text is gone is again to the draft what it is on the disk.
//   - After the text was saved under another name, outside the game, the draft runs the file of the game as it is
//   - After the file was deleted, the draft misses it as the saved version does
using Lub;
using LiderCore;
using LiderEditor;

class TestCompareFiles : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    int frames = 0;
    int last = 0;
    // What the draft added to Count in the last frame
    int speed = 0;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        // Wait for the game build
        if (Test.Failed || lider.GameFrames() == 0)
            return;
        frames++;
        Test.Check(frames < 600, $"stopped at stage {stage}: the draft adds {speed} in a frame, {(lider.DraftShown() ? lider.DraftStatus().BuildErrors.Count : 0)} errors");
        var count = LiderTest.NumberIn(lider.DraftValues(LiderTest.Game), "Count");
        speed = count - last;
        last = count;
        if (stage == 0)
        {
            lider.Run("game:compare");
            Next();
        }
        else if (stage == 1 && lider.DraftCopies() > 0)
            Edit();
        else if (stage == 2 && speed == 100)
        {
            Ed.SaveAs(lider.FocusFile().View, Options.TestFile.Replace("game/Target.cs", "Elsewhere.txt"));
            Next();
        }
        else if (stage == 3 && speed == 1)
            Edit();
        else if (stage == 4 && speed == 100)
        {
            lider.Run("file:delete");
            lider.PressInCode(Key.Enter);
            Test.Check(!Test.Exists(Options.TestFile), "the file is still there");
            Next();
        }
        else if (stage == 5 && lider.DraftStatus().BuildErrors.Count > 0)
            Test.Pass();
    }

    // Makes the draft add 100, without saving
    void Edit()
    {
        lider.Work().FocusOn(Options.TestFile);
        Ed.Retype(lider.FocusFile(), "return 1;", "1", "100");
        Next();
    }

    void Next()
    {
        stage++;
        frames = 0;
    }
}
