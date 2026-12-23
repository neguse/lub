// Records the game state under a name and restores it (state:save, state:load:<name>).
//   - It goes back to the recorded point and keeps running from there
//   - Even if a field is added to a class and saved after recording, it can go back to that record (the earlier fields get the recorded values, and the added field gets its initializer's value)
//   - Restoring while paused keeps running from the restored state
//   - A name whose state could not be recorded does not become a command
using Lub;
using LiderCore;

class TestState : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    int frames = 0;
    int savedCount = 0;
    int savedA = 0;

    public void Init()
    {
        lider.Init(640, 360);
        // The game does not run before the first frame
        lider.SaveState("early");
        Test.Check(lider.StateNotice() != "", "a state was recorded before the game ran");
        Test.Check(!lider.TryRun("state:load:early"), "there is a command for a state that could not be recorded");
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        if (Test.Failed || lider.GameFrames() < 20)
            return;
        frames++;
        Test.Check(frames < 3000, $"the test did not finish (stage {stage})");
        var w = lider.Work();
        if (stage == 0)
        {
            lider.SaveState("a");
            Test.Check(lider.StateNotice() == "", $"saving the state failed: {lider.StateNotice()}");
            savedCount = lider.NumberOf(LiderTest.Game, "Count");
            savedA = lider.NumberOf($"{LiderTest.Game}.T", "A");
            Test.Check(savedCount > 0 && savedA > 5, $"cannot read the game: Count {savedCount} A {savedA}");
            frames = 0;
            stage = 1;
        }
        else if (stage == 1 && frames == 20)
        {
            Test.Check(lider.NumberOf(LiderTest.Game, "Count") >= savedCount + 15, $"the game did not go on after saving: {lider.NumberOf(LiderTest.Game, "Count")}");
            lider.Run("state:load:a");
            Test.Check(lider.StateNotice() == "", $"loading the state failed: {lider.StateNotice()}");
            frames = 0;
            stage = 2;
        }
        else if (stage == 2 && frames == 3)
        {
            // It goes back to the recorded point and keeps running from there (about 3 frames after restoring)
            Back("after loading");
            // After recording, add a field to the class and save
            w.FocusOn(Options.TestFile);
            var doc = lider.FocusFile();
            Test.Check(Ed.GoTo(doc, "public int A = 5;"), "no field to edit");
            Ed.Put(doc, "public int B = 7;\n    ");
            Ed.SaveFile(doc);
            stage = 3;
        }
        else if (stage == 3 && lider.NumberOf($"{LiderTest.Game}.T", "B") == 7)
        {
            frames = 0;
            stage = 4;
        }
        else if (stage == 4 && frames == 20)
        {
            lider.Run("state:load:a");
            Test.Check(lider.StateNotice() == "", $"loading the state into the edited version failed: {lider.StateNotice()}");
            frames = 0;
            stage = 5;
        }
        else if (stage == 5 && frames == 3)
        {
            Back("after loading into the edited version");
            Test.Check(lider.NumberOf($"{LiderTest.Game}.T", "B") == 7, $"the added field is {lider.NumberOf($"{LiderTest.Game}.T", "B")}, want its initializer 7");
            // Restore while paused
            lider.Run("game:pause");
            frames = 0;
            stage = 6;
        }
        else if (stage == 6 && frames == 10)
        {
            Test.Check(lider.FramesBack() >= 0, "the game is not paused");
            lider.Run("state:load:a");
            frames = 0;
            stage = 7;
        }
        else if (stage == 7 && frames == 3)
        {
            Test.Check(lider.FramesBack() < 0, "the game is still paused after loading a state");
            Back("after loading while paused");
            Test.Pass();
        }
    }

    // Whether it is slightly after the recorded point (a few frames after restoring)
    void Back(string time)
    {
        var count = lider.NumberOf(LiderTest.Game, "Count");
        var a = lider.NumberOf($"{LiderTest.Game}.T", "A");
        Test.Check(count >= savedCount && count <= savedCount + 6, $"{time}: Count {count}, saved at {savedCount}");
        Test.Check(a >= savedA && a <= savedA + 6, $"{time}: A {a}, saved at {savedA}");
    }
}
