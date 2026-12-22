// When an inspector value does not fit in the board width. The value is Stage.ClearTicks of the game (game/Game.cs).
//   - As the board narrows, the drawn value (InspectRow.Shown) is either the whole value, the head of the value followed by …, or nothing (the board ran out left of the value). Only the head is never shown without … (4980 is not shown as 49)
//   - While narrowing, it passes through both a width that shows the whole value and a width that cuts it with …
// Frames are counted from when the game starts running.
using Lub;
using LiderCore;

class TestInspectFit : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    bool whole = false;
    bool cut = false;

    public void Init()
    {
        lider.Init(640, 360, overlay: true);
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
        if (lider.GameFrames() == 0)
            return;
        frames++;
        if (Test.Failed || frames < 20)
            return;
        var tree = lider.Inspector().Tree;
        if (frames == 20)
        {
            tree.Toggle("Stage");
            return;
        }
        if (frames < 23)
            return;
        InspectRow? rowOrNull = null;
        foreach (var r in tree.Rows)
            if (r.Key == "Stage.ClearTicks")
                rowOrNull = r;
        Test.Check(rowOrNull is { } row && row.Text == "4980", "the inspector does not show Stage.ClearTicks = 4980");
        if (Test.Failed)
            return;
        var shown = (rowOrNull ?? throw new Exception("no row")).Shown.Count > 0 ? (rowOrNull ?? throw new Exception("no row")).Shown[0] : "";
        var head = shown.EndsWith("…") ? shown.Slice(0, shown.ByteCount() - "…".ByteCount()) : "";
        if (shown == "4980")
            whole = true;
        else if (shown.EndsWith("…") && "4980".StartsWith(head))
            cut = true;
        else
            Test.Check(shown == "", $"the board {InspectView.PxW} px wide drew 4980 as '{shown}'");
        // Narrow the board by 2 px every frame (Prepare redraws it on the next frame)
        if (InspectView.PxW > 160)
        {
            InspectView.PxW = Math.Max(160, InspectView.PxW - 2);
            return;
        }
        Test.Check(whole, "the board never drew the whole value");
        Test.Check(cut, "the board never cut the value with …");
        Test.Pass();
    }
}
