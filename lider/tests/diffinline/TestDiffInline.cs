// Inline form while the text differs from the running version (switched from side by side with code:diff-side).
//   - Above changed lines, as many lines are left blank as there are unmatched lines in the running version. Deleted lines are inserted above the next line
//   - Lines below the blank space are drawn lower by that much. The line at a pressed point is also determined counting the blank lines
//   - The side-by-side boards are not shown. When a reload is applied and the difference disappears, the blank lines disappear too
using Lub;
using LiderCore;
using LiderEditor;

class TestDiffInline : IGame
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
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        var window = w.FocusWindow ?? throw new Exception("no focus window");
        var doc = window.Code().Doc();
        var panel = Lider.Panel(window);
        var id = window.Code().ViewId();
        var lh = EditorHost.LineHeight(id);
        if (frames == 6)
        {
            _ = Lider.Run("code:diff-side");
            // Delete Hp = 1 (line 8) and change Hp = 2 to Hp = 20
            doc.MoveTo(6, doc.Text(6).ByteCount());
            for (var i = 0; i < doc.Text(7).ByteCount() + 1; i++)
            {
                EditorHost.Key(Keys.Delete, true);
                EditorHost.Key(Keys.Delete, false);
            }
            doc.MoveTo(7, doc.Text(7).ByteCount() - 1);
            doc.Type("0");
            EditorHost.Step();
        }
        if (frames == 8)
        {
            Check(doc.Text(7) == "        Hp = 20;" && doc.Text(8) == "    }", $"the edit went wrong: {doc.Text(7)} / {doc.Text(8)}");
            Check(!PanelView.SideBySide && panel.Inline && !panel.OldShown, "code:diff-side did not switch to inline");
            var olds = doc.InlineOld();
            Check(olds.Count == 2 && olds[0] == 7 && olds[1] == 8 && doc.InlineAt()[0] == 8 && doc.InlineAt()[1] == 8,
                "the live lines Hp = 1 and Hp = 2 are not above line 8");
            Check(Math.Abs(EditorHost.LineY(id, 8) - EditorHost.LineY(id, 7) - 3 * lh) < 0.01f, "line 8 is not 2 rows lower");
            Check(Math.Abs(EditorHost.LineY(id, 9) - EditorHost.LineY(id, 8) - lh) < 0.01f, "line 9 does not follow line 8");
            Check(Math.Abs(panel.InlineY(doc, 0) - (EditorHost.LineY(id, 8) - 2 * lh)) < 0.01f
                && Math.Abs(panel.InlineY(doc, 1) - (EditorHost.LineY(id, 8) - lh)) < 0.01f, "the live lines are not in the gap");
            EditorHost.Click(id, EditorHost.TextX(id) + 4, EditorHost.LineY(id, 8) + lh * 0.5f);
            Check(EditorHost.CursorLine(id) == 8, $"clicking line 8 went to line {EditorHost.CursorLine(id)}");
            EditorHost.Click(id, EditorHost.TextX(id) + 4, EditorHost.LineY(id, 9) + lh * 0.5f);
            Check(EditorHost.CursorLine(id) == 9, $"clicking line 9 went to line {EditorHost.CursorLine(id)}");
            doc.Save();
            doc.Reloaded();
        }
        if (frames == 10)
        {
            Check(!panel.Inline && Math.Abs(EditorHost.LineY(id, 8) - EditorHost.LineY(id, 7) - lh) < 0.01f, "the gap is left after the reload");
            _ = Lider.Run("code:diff-side");
            if (!failed)
            {
                Console.WriteLine("PASS");
                App.Quit(0);
            }
        }
    }

    void Press(int key)
    {
        lider.OnEvent(new KeyDownEvent(key, 0, 0, 0));
        lider.OnEvent(new KeyUpEvent(key, 0, 0, 0));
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
