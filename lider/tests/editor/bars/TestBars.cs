// Checks the bar at the bottom of the window (CommandView) and the bar at the top (NagView).
//   - Ctrl+F shows the search bar at the bottom of the window, searches for the typed text, and Return selects the match. F3 finds the next one, Shift+F3 the previous one
//   - Escape in the bar closes the bar and restores the selection from where the search started
//   - Ctrl+G goes to a line
//   - Ctrl+R replaces (everything if nothing is selected)
//   - NagView appears at the top of the window, an answer is chosen with left/right and given with Return, and y and n also answer. After answering, typing goes into the text
//   - Ctrl+N opens a doc without a name (TakeOpened), and Ctrl+S asks for a name and saves
//   - Ctrl+O opens a file by typing its path, and Ctrl+P opens one by typing part of its name
using Lub;

class TestBars : IGame
{
    const string Text = "class A\n{\n    int F()\n    {\n        return 1;\n    }\n    int G()\n    {\n        return 2;\n    }\n}\n";
    bool ran = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (ran)
            return;
        ran = true;
        Ed.Boot();
        var path = Ed.Write("Bars.cs", Text);
        _ = Ed.Write("other.cs", "// other\npublic static class Other\n{\n}\n");
        var id = Ed.Open(path);

        Ed.Ctrl(Key.F);
        Test.Check(Ed.Modal(), "Ctrl+F did not open the find bar");
        var label = Ed.Command(id, "Find Text: ", 0);
        Test.Check(label >= 0 && Ed.CmdLine(label) == -1 && Ed.CmdY(label) > Ed.ViewH / 2, "the find bar is not drawn at the bottom");
        Ed.Type("return");
        Test.Check(Ed.Selection(id) == "return" && Ed.CursorLine(id) == 5, "typing did not preview the match");
        Ed.Press(Key.Enter);
        Test.Check(!Ed.Modal(), "Return did not close the find bar");
        Test.Check(Ed.CursorLine(id) == 5 && Ed.Selection(id) == "return", $"found '{Ed.Selection(id)}' on line {Ed.CursorLine(id)}");
        Ed.Press(Key.F3);
        Test.Check(Ed.CursorLine(id) == 9 && Ed.Selection(id) == "return", $"F3 found '{Ed.Selection(id)}' on line {Ed.CursorLine(id)}");
        Ed.Shift(Key.F3);
        Test.Check(Ed.CursorLine(id) == 5, $"Shift+F3 moved to line {Ed.CursorLine(id)}");

        // Escape closes the bar and restores the selection
        Ed.SetCursor(id, 1, 1);
        Ed.Ctrl(Key.F);
        Ed.Type("int");
        Test.Check(Ed.CursorLine(id) == 3, "the preview did not move to line 3");
        Ed.Press(Key.Escape);
        Test.Check(!Ed.Modal() && Ed.CursorLine(id) == 1 && Ed.CursorCol(id) == 1, "Escape did not restore the cursor");

        Ed.Ctrl(Key.G);
        Ed.Type("7");
        Ed.Press(Key.Enter);
        Ed.CheckCursor(id, 7, 1);

        // Replace (everything, since nothing is selected)
        Ed.SetCursor(id, 1, 1);
        Ed.Ctrl(Key.R);
        Ed.Type("int");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Modal(), "the replace bar did not ask for the new text");
        Ed.Mods(false, false);
        // The typed int is selected, so typing replaces it
        Ed.Type("long");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Line(id, 3) == "    long F()" && Ed.Line(id, 7) == "    long G()", $"replaced: {Ed.Line(id, 3)} / {Ed.Line(id, 7)}");

        // The confirmation bar
        Ed.Ask(id, "Check", "Answer this?", ["Yes", "No"]);
        Ed.Step();
        Test.Check(Ed.Modal(), "the NagView did not take the keys");
        var message = Ed.Command(id, "Answer this?", 0);
        Test.Check(message >= 0 && Ed.CmdLine(message) == -1 && Ed.CmdY(message) < Ed.ViewH / 2, "the NagView is not drawn at the top");
        Ed.Press(Key.Right);
        Ed.Press(Key.Enter);
        Test.Check(Ed.LastAnswer() == "No", $"answered '{Ed.LastAnswer()}', want 'No'");
        Test.Check(!Ed.Modal(), "the NagView kept the keys after the answer");
        Ed.Ask(id, "Check", "Again?", ["Yes", "No"]);
        Ed.Type("y");
        Test.Check(Ed.LastAnswer() == "Yes" && !Ed.Modal(), $"y answered '{Ed.LastAnswer()}'");
        Ed.SetCursor(id, 1, 1);
        Ed.Type("x");
        Test.Check(Ed.Line(id, 1) == "xclass A", $"typed after the NagView: {Ed.Line(id, 1)}");

        // Ctrl+N, and saving under a name
        Ed.Ctrl(Key.N);
        var untitled = Ed.TakeOpened();
        Test.Check(untitled > 0 && untitled != id && Ed.Path(untitled) == "", "Ctrl+N did not open a new doc");
        Ed.Type("z");
        Test.Check(Ed.Line(untitled, 1) == "z" && Ed.Line(id, 1) == "xclass A", $"typed into the new doc: {Ed.Line(untitled, 1)}");
        Test.Check(Ed.Dirty(untitled), "the new doc is not dirty");
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Modal(), "Ctrl+S on the new doc did not ask for a name");
        Ed.Type("made.cs");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Path(untitled) == "made.cs" && !Ed.Dirty(untitled), $"saved the new doc as '{Ed.Path(untitled)}'");
        Test.Check(Ed.Read("made.cs") == "z\n", $"made.cs has '{Ed.Read("made.cs")}'");

        // Ctrl+O and Ctrl+P
        Ed.Focus(id);
        Ed.Ctrl(Key.O);
        Test.Check(Ed.Modal(), "Ctrl+O did not open the open bar");
        Ed.Type("other.cs");
        Ed.Press(Key.Enter);
        var other = Ed.TakeOpened();
        Test.Check(other > 0 && Ed.Line(other, 1) == "// other", $"Ctrl+O opened '{Ed.Path(other)}'");
        Ed.Focus(id);
        Ed.Ctrl(Key.P);
        Ed.Type("othe");
        Ed.Press(Key.Enter);
        var found = Ed.TakeOpened();
        Test.Check(found > 0 && Ed.Path(found) == Ed.Path(other), $"Ctrl+P othe opened '{Ed.Path(found)}'");
        Test.Check(Ed.LastError() == "", $"error: {Ed.LastError()}");
        Test.Pass();
    }
}
