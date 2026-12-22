// When a line moves between layers (raised to the front by typing, sunk to the surface when a reload is applied), it moves over PanelView.MoveSeconds instead of switching instantly.
//   - A typed line starts moving to the front and finishes moving after MoveSeconds
//   - After saving and a reload being applied, the line starts moving to the surface, and Step on the frame where it finishes returns the number of lines that finished sinking
//   - Lines that were never drawn before (drawn for the first time, or brought into view by scrolling) do not move
using Lub;
using LiderCore;
using LiderEditor;

class TestLayers : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        frames++;
        if (failed || frames != 3)
            return;
        Lider.FocusGame();
        var text = MonoText.Make("test_layers_mono", "data/UDEVGothic-Regular.ttf", 15);
        Document.Boot(text.CellW, text.LineH);
        var doc = Document.Open(Options.TestFile) ?? throw new Exception("no open");
        var log = new TraceLog { };
        var panel = PanelView.Make("test_layers", doc.Id);
        _ = panel.Prepare(doc, text, log);
        Check(!panel.Moving(5), "a line moved on the first draw");

        doc.MoveTo(4, Utf8.Bytes(doc.Text(4)));
        doc.Type("x");
        EditorHost.Step();
        _ = panel.Prepare(doc, text, log);
        Check(panel.Moving(5) && panel.MovingToFront(5), "the typed line 5 did not start to float");
        Check(!panel.Moving(4), "an untouched line moved");
        Check(panel.Step(PanelView.MoveSeconds * 0.5f) == 0 && panel.Moving(5), "the floating line stopped halfway");
        Check(panel.Step(PanelView.MoveSeconds) == 0 && !panel.Moving(5), "the floating line did not arrive or counted as sunk");

        doc.Save();
        doc.Reloaded();
        _ = panel.Prepare(doc, text, log);
        Check(panel.Moving(5) && !panel.MovingToFront(5), "the reloaded line 5 did not start to sink");
        var sank = panel.Step(PanelView.MoveSeconds + 0.01f);
        Check(sank == 1 && !panel.Moving(5), $"sinking ended with {sank} lines, want 1");
        Check(panel.SankAt > EditorHost.LineY(doc.Id, 5) && panel.SankAt < EditorHost.LineY(doc.Id, 6),
            $"the sunk lines are at y {panel.SankAt}, not on line 5");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
