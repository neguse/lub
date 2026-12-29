// When a line moves between layers (raised to the front by typing, sunk to the surface when a reload is applied), it moves over PanelView.MoveSeconds instead of switching instantly.
//   - A typed line starts moving to the front and finishes moving after MoveSeconds
//   - After saving and a reload being applied, the line starts moving to the surface, and Step on the frame where it finishes returns the number of lines that finished sinking
//   - Lines that were never drawn before (drawn for the first time, or brought into view by scrolling) do not move
using Lub;
using LiderCore;
using LiderEditor;

class TestLayers : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed || frames != 3)
            return;
        lider.FocusGame();
        var text = MonoText.Make("test_layers_mono", "data/UDEVGothic-Regular.ttf", 15);
        var doc = Ed.OpenFile(Options.TestFile, text);
        var log = new TraceLog { };
        var panel = PanelView.Make("test_layers", doc);
        Ed.Prepare(panel, text, log);
        Test.Check(!panel.Moving(5), "a line moved on the first draw");

        doc.MoveTo(4, doc.Text(4).ByteCount());
        Ed.Put(doc, "x");
        Ed.Step();
        Ed.Prepare(panel, text, log);
        Test.Check(panel.Moving(5) && panel.MovingToFront(5), "the typed line 5 did not start to float");
        Test.Check(!panel.Moving(4), "an untouched line moved");
        Test.Check(panel.Step(PanelView.MoveSeconds * 0.5f) == 0 && panel.Moving(5), "the floating line stopped halfway");
        Test.Check(panel.Step(PanelView.MoveSeconds) == 0 && !panel.Moving(5), "the floating line did not arrive or counted as sunk");

        Ed.SaveFile(doc);
        _ = doc.Reloaded(new DeclarationReader { }, null);
        Ed.Prepare(panel, text, log);
        Test.Check(panel.Moving(5) && !panel.MovingToFront(5), "the reloaded line 5 did not start to sink");
        var sank = panel.Step(PanelView.MoveSeconds + 0.01f);
        Test.Check(sank == 1 && !panel.Moving(5), $"sinking ended with {sank} lines, want 1");
        Test.Check(panel.SankAt > Ed.LineY(doc.View, 5) && panel.SankAt < Ed.LineY(doc.View, 6),
            $"the sunk lines are at y {panel.SankAt}, not on line 5");
        Test.Pass();
    }
}
