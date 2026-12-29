// A number that the mouse pulls is written anew over and over (Doc.Take, Doc.Rewrite), and saved without changing anything else in the file (Editor.SaveAsIs).
//   - However often it was written, it is one step for undo and redo, and nothing that was typed right before or after goes with it
//   - Putting it back leaves no trace: the text has its number (ChangeId) again, the cursor stands where it stood, and what was undone can still be redone
//   - Nothing counts as removed, and the file does not take the place of the text while it is held
//   - What is saved has the white space, the line ends and the end of the file that it had, also of the lines that were not formatted and beside other edits
//   - It asks before it writes over what another program wrote, and after yes it writes the same text
using Lub;
using LiderEditor;

class TestGrip : IGame
{
    const string Source = "class  A\n{\n  int a=40 ;\n\tint b = 2;\n}\n";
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
        IsOneStep();
        PutsBack();
        FollowsLater();
        SavesAsIs();
        Asks();
        Test.Pass();
    }

    // The doc of Source with the 40 taken
    static DocView Taken(string name, string source = Source)
    {
        var view = Ed.Open(Ed.Write(name, source));
        Ed.SetCursor(view, 3, 10);
        Ed.Take(view, 3, 9, 11);
        return view;
    }

    static void IsOneStep()
    {
        var view = Ed.Open(Ed.Write("step.cs", Source));
        Ed.SetCursor(view, 4, 1);
        Ed.Type("x");
        var typed = Ed.AllText(view);
        var removed = Ed.RemovedCount(view);
        Ed.Take(view, 3, 9, 11);
        List<string> numbers = ["41", "42", "143", "-7"];
        foreach (var text in numbers)
        {
            Ed.Rewrite(view, text);
            Test.Check(Ed.Line(view, 3) == $"  int a={text} ;", $"written {text}: '{Ed.Line(view, 3)}'");
        }
        Ed.LetGo(view);
        Test.Check(Ed.UndoesPull(view) && !Ed.RedoesPull(view), "the last step is no pull");
        Test.Check(Ed.RemovedCount(view) == removed, "a pull counts as a removal");
        var pulled = Ed.AllText(view);
        Ed.Type("y");
        Test.Check(!Ed.UndoesPull(view), "typing after a pull counts as the pull");
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.AllText(view) == pulled && Ed.UndoesPull(view), $"undo after typing: '{Ed.AllText(view)}'");
        removed = Ed.RemovedCount(view);
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.AllText(view) == typed && !Ed.UndoesPull(view) && Ed.RedoesPull(view), $"undo of the pull: '{Ed.AllText(view)}'");
        Ed.Ctrl(Key.Y);
        Test.Check(Ed.AllText(view) == pulled && Ed.UndoesPull(view), $"redo of the pull: '{Ed.AllText(view)}'");
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.RemovedCount(view) == removed, "undo and redo of a pull count as removals");
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.AllText(view) == Source, $"undo of what was typed before: '{Ed.AllText(view)}'");
    }

    static void PutsBack()
    {
        var view = Ed.Open(Ed.Write("back.cs", Source));
        Ed.SetCursor(view, 4, 1);
        Ed.Type("x");
        var typed = Ed.AllText(view);
        Ed.Ctrl(Key.Z);
        Ed.SetCursor(view, 3, 10);
        var change = Ed.ChangeId(view);
        Ed.Take(view, 3, 9, 11);
        Ed.Rewrite(view, "40");
        Test.Check(Ed.ChangeId(view) == change && !Ed.Dirty(view), "the same text counts as an edit");
        Ed.Rewrite(view, "4100");
        var other = Ed.ChangeId(view);
        Ed.Rewrite(view, "4100");
        Test.Check(other != change && Ed.ChangeId(view) == other && Ed.Dirty(view), "writing the same text again counts as another edit");
        Ed.Rewrite(view, "40");
        Test.Check(Ed.ChangeId(view) == change && !Ed.Dirty(view), "writing the first text is no way back");
        Ed.Rewrite(view, "7");
        Ed.PutBack(view);
        Ed.LetGo(view);
        Test.Check(Ed.AllText(view) == Source && Ed.ChangeId(view) == change && !Ed.Dirty(view) && !Ed.UndoesPull(view), $"put back: '{Ed.AllText(view)}'");
        Ed.CheckCursor(view, 3, 10);
        Ed.Ctrl(Key.Y);
        Test.Check(Ed.AllText(view) == typed, "what was undone before can not be redone");
    }

    static void FollowsLater()
    {
        var view = Taken("later.cs");
        Ed.FollowDisk(view);
        var outside = Source.Replace("b = 2", "b = 3");
        _ = Ed.Write("later.cs", outside);
        Ed.FollowDisk(view);
        Test.Check(Ed.AllText(view) == Source, "the file took the place of the text while a number was held");
        Ed.LetGo(view);
        Ed.FollowDisk(view);
        Test.Check(Ed.AllText(view) == outside, "the doc does not follow the file after a pull that changed nothing");
    }

    static void Saved(string name, string source, string want)
    {
        var view = Taken(name, source);
        Ed.Rewrite(view, "41");
        Test.Check(Ed.ContentAsIs(view) == want, $"while it is held, {name} would be saved as '{Ed.ContentAsIs(view).Replace("\r", "\\r")}'");
        Ed.LetGo(view);
        Ed.SaveAsIs(view);
        Test.Check(!Ed.Modal() && !Ed.Dirty(view) && Ed.Read(name) == want, $"{name} was saved as '{Ed.Read(name).Replace("\r", "\\r")}'");
        Ed.Ctrl(Key.Z);
        Ed.SaveAsIs(view);
        Test.Check(!Ed.Dirty(view) && Ed.Read(name) == source, $"{name} was saved after undo as '{Ed.Read(name).Replace("\r", "\\r")}'");
    }

    static void SavesAsIs()
    {
        Saved("plain.cs", Source, Source.Replace("40", "41"));
        var open = Source.Slice(0, Source.ByteCount() - 1);
        Saved("open.cs", open, open.Replace("40", "41"));
        var mixed = Source.Replace("{\n", "{\r\n").Replace("2;\n", "2;\r\n");
        Saved("mixed.cs", mixed, mixed.Replace("40", "41"));
        Saved("last.cs", "a\nb\n  int a=40", "a\nb\n  int a=41");

        // Beside other edits, which take the line end of the file
        var view = Ed.Open(Ed.Write("edits.cs", mixed));
        Ed.SetCursor(view, 1, 1);
        Ed.Type("//");
        Ed.Press(Key.Enter);
        Ed.Take(view, 4, 9, 11);
        Ed.Rewrite(view, "41");
        Ed.LetGo(view);
        Ed.SaveAsIs(view);
        Test.Check(Ed.Read("edits.cs") == $"//\r\n{mixed.Replace("40", "41")}", $"saved beside other edits as '{Ed.Read("edits.cs").Replace("\r", "\\r")}'");
        // The usual way to save still formats
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Read("edits.cs").Contains("    int a = 41;"), $"saved as usual as '{Ed.Read("edits.cs")}'");
    }

    static void Asks()
    {
        var view = Taken("asks.cs");
        var outside = Source.Replace("b = 2", "b = 3");
        _ = Ed.Write("asks.cs", outside);
        Ed.Rewrite(view, "41");
        Ed.LetGo(view);
        Ed.SaveAsIs(view);
        Test.Check(Ed.Modal() && Ed.Read("asks.cs") == outside && Ed.Dirty(view), "saving over another text did not ask");
        Ed.Type("y");
        Test.Check(!Ed.Modal() && !Ed.Dirty(view) && Ed.Read("asks.cs") == Source.Replace("40", "41"), $"y wrote '{Ed.Read("asks.cs")}'");
    }
}
