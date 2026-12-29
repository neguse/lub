// Inline form while the text differs from the running version (switched from side by side with code:diff-side).
//   - Above changed lines, as many lines are left blank as there are unmatched lines in the running version. Deleted lines are inserted above the next line
//   - Lines below the blank space are drawn lower by that much. The line at a pressed point is also determined counting the blank lines
//   - The side-by-side boards are not shown. When a reload is applied and the difference disappears, the blank lines disappear too
using Lub;
using LiderCore;
using LiderEditor;

class TestDiffInline : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;

    public void Init()
    {
        lider.Init(1280, 720);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (Test.Failed)
            return;
        frames++;
        var w = lider.Work();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        var window = lider.FocusWindow();
        var doc = window.Code().Doc();
        var panel = lider.Panel(window);
        var view = window.Code().View();
        var lh = Ed.LineHeight(view);
        if (frames == 6)
        {
            lider.Run("code:diff-side");
            // Delete Hp = 1 (line 8) and change Hp = 2 to Hp = 20
            doc.MoveTo(6, doc.Text(6).ByteCount());
            for (var i = 0; i < doc.Text(7).ByteCount() + 1; i++)
            {
                Ed.Press(Key.Delete);
            }
            doc.MoveTo(7, doc.Text(7).ByteCount() - 1);
            Ed.Put(doc, "0");
            Ed.Step();
        }
        if (frames == 8)
        {
            Test.Check(doc.Text(7) == "        Hp = 20;" && doc.Text(8) == "    }", $"the edit went wrong: {doc.Text(7)} / {doc.Text(8)}");
            Test.Check(!lider.DiffBeside() && panel.Inline && !panel.OldShown, "code:diff-side did not switch to inline");
            var olds = doc.InlineOld();
            Test.Check(olds.Count == 2 && olds[0] == 7 && olds[1] == 8 && doc.InlineAt()[0] == 8 && doc.InlineAt()[1] == 8,
                "the live lines Hp = 1 and Hp = 2 are not above line 8");
            Test.Check(Math.Abs(Ed.LineY(view, 8) - Ed.LineY(view, 7) - 3 * lh) < 0.01f, "line 8 is not 2 rows lower");
            Test.Check(Math.Abs(Ed.LineY(view, 9) - Ed.LineY(view, 8) - lh) < 0.01f, "line 9 does not follow line 8");
            Test.Check(Math.Abs(panel.InlineY(0) - (Ed.LineY(view, 8) - 2 * lh)) < 0.01f
                && Math.Abs(panel.InlineY(1) - (Ed.LineY(view, 8) - lh)) < 0.01f, "the live lines are not in the gap");
            Ed.Click(view, Ed.TextX(view) + 4, Ed.LineY(view, 8) + lh * 0.5f);
            Test.Check(Ed.CursorLine(view) == 8, $"clicking line 8 went to line {Ed.CursorLine(view)}");
            Ed.Click(view, Ed.TextX(view) + 4, Ed.LineY(view, 9) + lh * 0.5f);
            Test.Check(Ed.CursorLine(view) == 9, $"clicking line 9 went to line {Ed.CursorLine(view)}");
            Ed.SaveFile(doc);
            _ = doc.Reloaded(new DeclarationReader { }, null);
        }
        if (frames == 10)
        {
            Test.Check(!panel.Inline && Math.Abs(Ed.LineY(view, 8) - Ed.LineY(view, 7) - lh) < 0.01f, "the gap is left after the reload");
            lider.Run("code:diff-side");
            Test.Pass();
        }
    }
}
