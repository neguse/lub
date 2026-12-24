// Checks the bar at the bottom of a view, which asks for a text, and the one at its top, which asks whether to delete a file.
//   - Ctrl+F shows the search bar at the bottom of the window, searches for the typed text, and Return selects the match. F3 finds the next one, Shift+F3 the previous one
//   - Escape in the bar closes the bar and restores the selection from where the search started
//   - Ctrl+G goes to a line
//   - Ctrl+R replaces (everything if nothing is selected)
//   - The question is at the top of the view, an answer is chosen with left/right and given with Return, and y and n also answer. After answering, typing goes into the text
//   - Ctrl+N asks for a file without a name, and Ctrl+S in it asks for a name and saves
//   - Ctrl+O asks for a file by its path, and Ctrl+P for one by part of its name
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
        var path = Ed.Write("Bars.cs", Text);
        _ = Ed.Write("other.cs", "// other\npublic static class Other\n{\n}\n");
        var view = Ed.Open(path);

        Ed.Ctrl(Key.F);
        Test.Check(Ed.Modal(), "Ctrl+F did not open the find bar");
        var label = Ed.Command(view, "Find Text: ", 0);
        Test.Check(label >= 0 && Ed.CmdLine(label) == -1 && Ed.CmdY(label) > Ed.ViewH / 2, "the find bar is not drawn at the bottom");
        Ed.Type("return");
        Test.Check(Ed.Selection(view) == "return" && Ed.CursorLine(view) == 5, "typing did not preview the match");
        Ed.Press(Key.Enter);
        Test.Check(!Ed.Modal(), "Return did not close the find bar");
        Test.Check(Ed.CursorLine(view) == 5 && Ed.Selection(view) == "return", $"found '{Ed.Selection(view)}' on line {Ed.CursorLine(view)}");
        Ed.Press(Key.F3);
        Test.Check(Ed.CursorLine(view) == 9 && Ed.Selection(view) == "return", $"F3 found '{Ed.Selection(view)}' on line {Ed.CursorLine(view)}");
        Ed.Shift(Key.F3);
        Test.Check(Ed.CursorLine(view) == 5, $"Shift+F3 moved to line {Ed.CursorLine(view)}");

        // Escape closes the bar and restores the selection
        Ed.SetCursor(view, 1, 1);
        Ed.Ctrl(Key.F);
        Ed.Type("int");
        Test.Check(Ed.CursorLine(view) == 3, "the preview did not move to line 3");
        Ed.Press(Key.Escape);
        Test.Check(!Ed.Modal() && Ed.CursorLine(view) == 1 && Ed.CursorCol(view) == 1, "Escape did not restore the cursor");

        Ed.Ctrl(Key.G);
        Ed.Type("7");
        Ed.Press(Key.Enter);
        Ed.CheckCursor(view, 7, 1);

        // Replace (everything, since nothing is selected)
        Ed.SetCursor(view, 1, 1);
        Ed.Ctrl(Key.R);
        Ed.Type("int");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Modal(), "the replace bar did not ask for the new text");
        Ed.Mods(false, false);
        // The typed int is selected, so typing replaces it
        Ed.Type("long");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Line(view, 3) == "    long F()" && Ed.Line(view, 7) == "    long G()", $"replaced: {Ed.Line(view, 3)} / {Ed.Line(view, 7)}");

        // The confirmation bar
        Ed.AskDelete(view);
        Ed.Step();
        Test.Check(Ed.Modal(), "the question did not take the keys");
        var message = Ed.Command(view, "Bars.cs を消しますか", 0);
        Test.Check(message >= 0 && Ed.CmdLine(message) == -1 && Ed.CmdY(message) < Ed.ViewH / 2, "the question is not drawn at the top");
        Ed.Press(Key.Right);
        Ed.Press(Key.Enter);
        Test.Check(Test.Exists(path), "the answer to the right of yes deleted the file");
        Test.Check(!Ed.Modal(), "the question kept the keys after the answer");
        Ed.AskDelete(view);
        Ed.Type("n");
        Test.Check(Test.Exists(path) && !Ed.Modal(), "n is not no");
        Ed.AskDelete(view);
        Ed.Type("y");
        Test.Check(!Test.Exists(path) && !Ed.Modal(), "y did not delete the file");
        Ed.SetCursor(view, 1, 1);
        Ed.Type("x");
        Test.Check(Ed.Line(view, 1) == "xclass A", $"typed after the question: {Ed.Line(view, 1)}");

        // Ctrl+N, and saving under a name
        Ed.Ctrl(Key.N);
        var asked = Ed.TakeOpened();
        Test.Check(asked == "", $"Ctrl+N opened '{asked}'");
        var untitled = Ed.Open(asked);
        Ed.Type("z");
        Test.Check(Ed.Line(untitled, 1) == "z" && Ed.Line(view, 1) == "xclass A", $"typed into the new doc: {Ed.Line(untitled, 1)}");
        Test.Check(Ed.Dirty(untitled), "the new doc is not dirty");
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Modal(), "Ctrl+S on the new doc did not ask for a name");
        Ed.Type("made.cs");
        Ed.Press(Key.Enter);
        Test.Check(Ed.Path(untitled) == "made.cs" && !Ed.Dirty(untitled), $"saved the new doc as '{Ed.Path(untitled)}'");
        Test.Check(Ed.Read("made.cs") == "z\n", $"made.cs has '{Ed.Read("made.cs")}'");

        // Ctrl+O and Ctrl+P
        Ed.Focus(view);
        Ed.Ctrl(Key.O);
        Test.Check(Ed.Modal(), "Ctrl+O did not open the open bar");
        Ed.Type("other.cs");
        Ed.Press(Key.Enter);
        var other = Ed.TakeOpened();
        Test.Check(other == "other.cs" && Ed.Line(Ed.Open(other), 1) == "// other", $"Ctrl+O opened '{other}'");
        Ed.Focus(view);
        Ed.Ctrl(Key.P);
        Ed.Type("othe");
        Ed.Press(Key.Enter);
        var found = Ed.TakeOpened();
        Test.Check(found == other, $"Ctrl+P othe opened '{found}'");
        Test.Pass();
    }
}
