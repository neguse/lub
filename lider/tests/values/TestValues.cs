// Rewrites game values while paused (Lider.SetValue, Lider.EditValue).
//   - A written value goes into the state before the paused frame is advanced, and that frame is recreated (values the frame does not change appear as they are, and values the frame changes appear advanced by 1 frame)
//   - A bool flips with just a press
//   - Text that cannot be read as a value cannot be written, the reason appears in a notice, and the value does not change
//   - Continuing runs on from the written value
//   - Values cannot be written while running
using Lub;
using LiderCore;

class TestValues : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    int frames = 0;
    int count = 0;

    public void Init()
    {
        lider.Init(640, 360);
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
            lider.SetValue($"{LiderTest.Game}.Score", "7");
            Test.Check(lider.StateNotice() != "" && lider.NumberOf(LiderTest.Game, "Score") == 0, $"a value was written while the game runs: {lider.NumberOf(LiderTest.Game, "Score")}");
            lider.Run("game:pause");
            frames = 0;
            stage = 1;
        }
        else if (stage == 1 && frames == 5)
        {
            Test.Check(lider.FramesBack() >= 0, "the game is not paused");
            count = lider.NumberOf(LiderTest.Game, "Count");
            lider.SetValue($"{LiderTest.Game}.Score", "42");
            Test.Check(lider.StateNotice() == "", $"writing Score failed: {lider.StateNotice()}");
            lider.SetValue($"{LiderTest.Game}.T.A", "100");
            Test.Check(lider.StateNotice() == "", $"writing T.A failed: {lider.StateNotice()}");
            lider.EditValue($"{LiderTest.Game}.Flag", "false");
            Test.Check(lider.StateNotice() == "", $"flipping Flag failed: {lider.StateNotice()}");
            frames = 0;
            stage = 2;
        }
        else if (stage == 2 && frames == 5)
        {
            Test.Check(lider.FramesBack() == 0, $"the game is not paused at the written frame: {lider.FramesBack()}");
            Test.Check(lider.NumberOf(LiderTest.Game, "Count") == count, $"writing a value moved the frame: Count {lider.NumberOf(LiderTest.Game, "Count")}, was {count}");
            Test.Check(lider.NumberOf(LiderTest.Game, "Score") == 42, $"Score is {lider.NumberOf(LiderTest.Game, "Score")}");
            // The frame increments T.A by 1, so the value advanced 1 frame from the written 100 is seen
            Test.Check(lider.NumberOf($"{LiderTest.Game}.T", "A") == 101, $"T.A is {lider.NumberOf($"{LiderTest.Game}.T", "A")}");
            Test.Check(LiderTest.TextIn(lider.Values(LiderTest.Game), "Flag") == "true", $"Flag is {LiderTest.TextIn(lider.Values(LiderTest.Game), "Flag")}");
            lider.SetValue($"{LiderTest.Game}.Score", "many");
            Test.Check(lider.StateNotice().Contains("cannot read"), $"a bad value was not refused: {lider.StateNotice()}");
            frames = 0;
            stage = 3;
        }
        else if (stage == 3 && frames == 3)
        {
            Test.Check(lider.NumberOf(LiderTest.Game, "Score") == 42, $"a refused write changed Score: {lider.NumberOf(LiderTest.Game, "Score")}");
            lider.Run("game:pause");
            frames = 0;
            stage = 4;
        }
        else if (stage == 4 && frames == 10)
        {
            Test.Check(lider.FramesBack() < 0, "the game did not resume");
            Test.Check(lider.NumberOf(LiderTest.Game, "Count") > count + 5, $"the game did not go on: Count {lider.NumberOf(LiderTest.Game, "Count")}");
            Test.Check(lider.NumberOf(LiderTest.Game, "Score") == 42 && lider.NumberOf($"{LiderTest.Game}.T", "A") > 105, $"the game did not go on from the written values: Score {lider.NumberOf(LiderTest.Game, "Score")} A {lider.NumberOf($"{LiderTest.Game}.T", "A")}");
            Test.Pass();
        }
    }
}
