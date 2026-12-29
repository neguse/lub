// Another program writes the file of an open doc: lider does not write over a text that it has not read without asking.
//   - A doc with edits: saving asks first. While it asks, and after no, neither the file nor the doc changes, and the next saving asks again. After yes the file has the text of the doc. Return answers no
//   - After no, undoing the edits brings in the text of the file, and saving that asks nothing
//   - Nothing is asked if the file has the same text as before, or the one that is about to be written
//   - Saving under another name asks if a file is there with another text
//   - What a doc without edits takes over is the whole file: its text, its line endings, and a file that comes up for a doc that had only a name. A file that is still being written is left until it is whole
//   - A doc whose text is not the saved one has edits, also when it was undone to before the save and edited there
//   - The question goes away unanswered when its view loses the keys: nobody would see it
using Lub;
using LiderEditor;

class TestOutside : IGame
{
    const string Before = "one\ntwo\n";
    const string Outside = "one\ntwo from outside\n";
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
        Asks();
        AsksNothing();
        SavesAs();
        TakesOver();
        KnowsEdits();
        GoesAway();
        Test.Pass();
    }

    // An open file with a typed x in front, over which another program wrote text
    static DocView Edited(string name, string text)
    {
        var view = Ed.Open(Ed.Write(name, Before));
        Ed.FollowDisk(view);
        Ed.Type("x");
        _ = Ed.Write(name, text);
        Ed.FollowDisk(view);
        Test.Check(Ed.AllText(view) == $"x{Before}", $"{name}: the edited text became '{Ed.AllText(view)}'");
        return view;
    }

    static void Asks()
    {
        var view = Edited("asks.txt", Outside);
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Modal(), "saving over another text did not ask");
        Test.Check(Ed.Read("asks.txt") == Outside && Ed.Dirty(view), $"wrote before the answer: '{Ed.Read("asks.txt")}'");
        var question = Ed.Command(view, "外の変更を上書きしますか");
        var way = Ed.Command(view, "undo で全部戻すと、外の本文になります");
        Test.Check(question >= 0 && Ed.CmdLine(question) == -1 && Ed.CmdY(question) < Ed.CmdY(way) && Ed.CmdY(way) < Ed.ViewH / 2, "the question and the way back are not drawn at the top");
        way = Ed.Command(view, "undo で全部戻すと、外の本文になります", 0, 400);
        var textEnd = 0f;
        for (var i = 0; i < way; i++)
            if (Ed.CmdKind(i) == DrawKind.Clip)
                textEnd = Ed.CmdX(i) + Ed.CmdW(i);
        var yes = Ed.CmdX(Ed.Command(view, "上書きする", 0, 400));
        Test.Check(textEnd < yes, $"in a narrow view the text goes to {textEnd}, and the answer starts at {yes}");
        Ed.Type("n");
        Kept(view, "n");
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Modal(), "the next saving did not ask");
        Ed.Press(Key.Enter);
        Kept(view, "Return");
        Ed.Ctrl(Key.S);
        Ed.Type("y");
        Test.Check(!Ed.Modal() && !Ed.Dirty(view) && Ed.Read("asks.txt") == $"x{Before}", $"y wrote '{Ed.Read("asks.txt")}'");
        Ed.Type("z");
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && Ed.Read("asks.txt") == $"xz{Before}", $"saving again wrote '{Ed.Read("asks.txt")}'");

        view = Edited("back.txt", Outside);
        Ed.Ctrl(Key.S);
        Ed.Type("n");
        Ed.Ctrl(Key.Z);
        Ed.FollowDisk(view);
        Test.Check(Ed.AllText(view) == Outside && !Ed.Dirty(view), $"undoing the edits brought '{Ed.AllText(view)}'");
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && Ed.Read("back.txt") == Outside, $"saving what was taken over wrote '{Ed.Read("back.txt")}'");
    }

    static void Kept(DocView view, string answer)
    {
        Test.Check(!Ed.Modal(), $"{answer} did not answer");
        Test.Check(Ed.Read("asks.txt") == Outside && Ed.AllText(view) == $"x{Before}" && Ed.Dirty(view), $"after {answer} the file has '{Ed.Read("asks.txt")}', the doc '{Ed.AllText(view)}'");
    }

    static void AsksNothing()
    {
        var same = Edited("same.txt", Before);
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && !Ed.Dirty(same) && Ed.Read("same.txt") == $"x{Before}", "asked for a file that was written again with its text");
        var agreed = Edited("agreed.txt", $"x{Before}");
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && !Ed.Dirty(agreed), "asked for a file that has the text of the doc");
        var gone = Edited("gone.txt", Outside);
        _ = Io.Remove("gone.txt");
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && !Ed.Dirty(gone) && Ed.Read("gone.txt") == $"x{Before}", "asked for a file that is gone");
    }

    static void SavesAs()
    {
        var view = Ed.Open(Ed.Write("from.txt", Before));
        _ = Ed.Write("to.txt", Outside);
        Ed.SaveAs(view, "to.txt");
        Test.Check(Ed.Modal() && Ed.Command(view, "もうある file を上書きしますか") >= 0 && Ed.Command(view, "to.txt") >= 0, "saving under the name of another file did not ask");
        Ed.Type("n");
        Test.Check(Ed.Read("to.txt") == Outside && Ed.Path(view) == "from.txt", $"n saved as '{Ed.Path(view)}'");
        Ed.SaveAs(view, "to.txt");
        Ed.Type("y");
        Test.Check(Ed.Read("to.txt") == Before && Ed.Path(view) == "to.txt" && !Ed.Dirty(view), $"y saved '{Ed.Read("to.txt")}' as '{Ed.Path(view)}'");
        _ = Ed.Write("copy.txt", Before);
        Ed.SaveAs(view, "copy.txt");
        Test.Check(!Ed.Modal() && Ed.Path(view) == "copy.txt", "asked for another file with the same text");
        Ed.SaveAs(view, "fresh.txt");
        Test.Check(!Ed.Modal() && Ed.Path(view) == "fresh.txt" && Ed.Read("fresh.txt") == Before, "asked for a file that is not there");
    }

    static void TakesOver()
    {
        var view = Ed.Open(Ed.Write("ends.txt", Before));
        Ed.FollowDisk(view);
        _ = Ed.Write("ends.txt", "one\r\ntwo\r\n");
        Ed.FollowDisk(view);
        Test.Check(!Ed.Dirty(view), "other line endings made the doc dirty");
        Ed.Type("x");
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Modal() && Ed.Read("ends.txt") == "xone\r\ntwo\r\n", $"after the line endings had changed, saved '{Ed.Read("ends.txt").Replace("\r", "\\r")}'");

        // The program empties the file before it writes the new text
        var half = Ed.Open(Ed.Write("half.txt", Before));
        Ed.FollowDisk(half);
        Ed.SetCursor(half, 2, 3);
        _ = Ed.Write("half.txt", "");
        Ed.LookAtDisk(half);
        Test.Check(Ed.AllText(half) == Before, $"took over half a file: '{Ed.AllText(half)}'");
        _ = Ed.Write("half.txt", Outside);
        Ed.FollowDisk(half);
        Test.Check(Ed.AllText(half) == Outside, $"the whole file is '{Ed.AllText(half)}' in the doc");
        Ed.CheckCursor(half, 2, 3);

        _ = Io.Remove("later.txt");
        var named = Ed.Open("later.txt");
        Ed.FollowDisk(named);
        _ = Ed.Write("later.txt", Outside);
        Ed.FollowDisk(named);
        Test.Check(Ed.AllText(named) == Outside && !Ed.Dirty(named), $"a file that came up is '{Ed.AllText(named)}' in the doc");
    }

    static void KnowsEdits()
    {
        var view = Ed.Open(Ed.Write("undone.txt", Before));
        Ed.Type("x");
        Ed.Ctrl(Key.S);
        Ed.Ctrl(Key.Z);
        Ed.Press(Key.Delete);
        Test.Check(Ed.AllText(view) == "ne\ntwo\n" && Ed.Dirty(view), $"'{Ed.AllText(view)}' counts as saved");
        Ed.FollowDisk(view);
        Test.Check(Ed.AllText(view) == "ne\ntwo\n", "the file took the place of a text that was not saved");
    }

    static void GoesAway()
    {
        var view = Edited("left.txt", Outside);
        Ed.Ctrl(Key.S);
        var other = Ed.Open(Ed.Write("right.txt", Before));
        Test.Check(!Ed.Modal(), "the question went on in a view without the keys");
        Ed.Type("y");
        Test.Check(Ed.Read("left.txt") == Outside && Ed.Line(other, 1) == "yone", $"y in another view: left.txt has '{Ed.Read("left.txt")}', the view '{Ed.Line(other, 1)}'");
        Ed.Focus(view);
        Ed.Ctrl(Key.S);
        Test.Check(Ed.Modal(), "saving did not ask again");
        Ed.Blur();
        Test.Check(!Ed.Modal() && Ed.Read("left.txt") == Outside, "the question went on without a view that has the keys");
    }
}
