// Uses the editor's bars in lider's window: the one that asks for a text (search, go to line), and the one that asks whether to delete a file. Keys are fed through Workspace.Type.
//   - Ctrl+F shows the search bar at the bottom of the window, searches for the typed text, and Return selects the match. F3 finds the next one
//   - Ctrl+G goes to a line
//   - Escape while the bar is shown closes the bar, not the window
//   - The question is at the top of the window, can be answered with keys, and after answering, typing goes into the text
//   - Clicking a position on the board moves the cursor before the character there
using Lub;
using LiderCore;
using LiderEditor;

class TestFind : IGame
{
    LiderTest lider = new LiderTest { };
    const Key Return = Key.Enter;
    const Key Escape = Key.Escape;
    const Key Right = Key.Right;
    const Key F3 = Key.F3;
    bool ran = false;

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
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(path);
        var doc = lider.FocusFile();

        lider.PressInCode(Key.F, KeyMods.Ctrl);
        Ed.Step();
        Test.Check(Ed.Modal(), "Ctrl+F did not open the find bar");
        var label = Ed.Command(doc.View, "Find Text: ", w: PanelView.BasePxW, h: PanelView.BasePxH);
        Test.Check(label >= 0 && Ed.CmdLine(label) == -1 && Ed.CmdY(label) > PanelView.BasePxH / 2,
            "the find bar is not drawn at the bottom of the panel");
        lider.TypeInCode("return");
        lider.PressInCode(Return);
        Test.Check(!Ed.Modal(), "Return did not close the find bar");
        Test.Check(doc.Line() == 5 && Ed.Selection(doc.View) == "return", $"found '{Ed.Selection(doc.View)}' on line {doc.Line()}, want 'return' on 5");
        lider.PressInCode(F3);
        Test.Check(doc.Line() == 10 && Ed.Selection(doc.View) == "return", $"F3 found '{Ed.Selection(doc.View)}' on line {doc.Line()}, want 'return' on 10");

        lider.PressInCode(Key.G, KeyMods.Ctrl);
        lider.TypeInCode("3");
        lider.PressInCode(Return);
        Test.Check(doc.Line() == 2, $"Ctrl+G 3 moved to line {doc.Line()}, want 2");

        lider.PressInCode(Key.F, KeyMods.Ctrl);
        lider.PressInCode(Escape);
        Test.Check(!Ed.Modal() && w.Windows().Count == 1 && lider.FocusFile() == doc, "Escape on the find bar closed the window or left the bar open");

        Ed.AskDelete(doc.View);
        Ed.Step();
        Test.Check(Ed.Modal(), "the question did not take the keys");
        var message = Ed.Command(doc.View, $"{Ed.Path(doc.View)} を消しますか", w: PanelView.BasePxW, h: PanelView.BasePxH);
        Test.Check(message >= 0 && Ed.CmdLine(message) == -1 && Ed.CmdY(message) < PanelView.BasePxH / 2,
            "the question is not drawn at the top of the panel");
        lider.PressInCode(Right);
        lider.PressInCode(Return);
        Test.Check(Test.Exists(Ed.Path(doc.View)), "the answer to the right of yes deleted the file");
        Test.Check(!Ed.Modal(), "the question kept the keys after the answer");
        doc.MoveTo(0, 0);
        lider.TypeInCode("x");
        Test.Check(doc.Text(0).StartsWith("x//"), $"typed after the question: {doc.Text(0)}");

        ClickReturn(doc);

        lider.PressInCode(Escape);
        Test.Check(w.Windows().Count == 1, "Escape closed the window");
        lider.Run("window:close");
        Test.Check(w.Windows().Count == 0, "window:close did not close the window");
        Test.Pass();
    }

    // Click near the left edge of the r on line 11 `        return 2;`
    void ClickReturn(Document doc)
    {
        // Highlighting makes per-word commands, so look at the command for "        return" on line 11, including the leading indentation
        var i = Ed.Command(doc.View, "        return", 11, w: PanelView.BasePxW, h: PanelView.BasePxH);
        Test.Check(i >= 0, "no text command for line 11");
        if (Test.Failed)
            return;
        var cell = Ed.CmdW(i) / 14;
        var x = Ed.CmdX(i) + cell * 8.25f;
        var y = Ed.CmdY(i) + Ed.LineHeight(doc.View) * 0.5f;
        Ed.Click(doc.View, x, y);
        Test.Check(doc.Line() == 10 && doc.Col() == 8, $"clicked at {doc.Line()}:{doc.Col()}, want 10:8");
    }
}
