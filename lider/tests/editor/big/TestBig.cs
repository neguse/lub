// A file of 20000 lines (600 KB): what one key does to all of it takes no longer than a moment, and the text is right after it.
//   - The end is shown, which needs the colors of all lines in front of it
//   - Select all and copy, paste at the end, undo of that
//   - Delete all, undo of that
//   - A line break in the middle, and a change of every line on disk
using Lub;
using LiderEditor;

class TestBig : IGame
{
    const int LineCount = 20000;
    // Far more than any of them needs, also on a machine that has other work
    const float Longest = 0.5f;
    int stage = 0;
    float next = 0;
    DocView view = new DocView { Doc = new Doc { }, Metrics = new Metrics { } };
    string path = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        // Edits close to each other are undone as one
        if (Test.Failed || Sys.Seconds() < next)
            return;
        Step();
        stage++;
        next = Sys.Seconds() + 0.4f;
    }

    void Step()
    {
        var from = Sys.Seconds();
        switch (stage)
        {
            case 0:
                path = Ed.Write("big.csx", TextOf("a"));
                break;
            case 1:
                view = Ed.Open(path);
                Check("opening", from, LineCount, 7, "        a[7] = 7 * 2;");
                Ed.FollowDisk(view);
                break;
            case 2:
                Ed.ScrollToTop(view, LineCount - 5);
                _ = Ed.Draw(view);
                Check("showing the end", from, LineCount, 7, "        a[7] = 7 * 2;");
                break;
            case 3:
                Ed.Ctrl(Key.A);
                Ed.Ctrl(Key.C);
                Check("copying all", from, LineCount, 7, "        a[7] = 7 * 2;");
                Ed.SetCursor(view, LineCount + 1, 1);
                break;
            case 4:
                Ed.Ctrl(Key.V);
                Check("pasting all", from, LineCount * 2 - 1, LineCount + 6, "        a[7] = 7 * 2;");
                break;
            case 5:
                Ed.Ctrl(Key.Z);
                Check("undoing the paste", from, LineCount, LineCount, $"        a[{LineCount}] = {LineCount} * 2;");
                Test.Check(!Ed.Dirty(view), "the text is not that of the file again");
                Ed.Ctrl(Key.A);
                break;
            case 6:
                Ed.Press(Key.Delete);
                Check("deleting all", from, 1, 1, "");
                break;
            case 7:
                Ed.Ctrl(Key.Z);
                Check("undoing the deletion", from, LineCount, 7, "        a[7] = 7 * 2;");
                Ed.SetCursor(view, 7, 9);
                break;
            case 8:
                Ed.Press(Key.Enter);
                Check("a line break", from, LineCount + 1, 8, "        a[7] = 7 * 2;");
                Ed.Save(view);
                _ = Io.SaveText(path, TextOf("other"));
                break;
            default:
                Ed.FollowDisk(view);
                Check("a change of all lines on disk", from, LineCount, 7, "        other[7] = 7 * 2;");
                Test.Pass();
                break;
        }
    }

    static string TextOf(string word)
    {
        List<string> lines = [];
        for (var i = 1; i <= LineCount; i++)
            lines.Add($"        {word}[{i}] = {i} * 2;\n");
        return lines.Join("");
    }

    // What began at from has taken no longer than it may, and has left so many lines, with text in one of them
    void Check(string what, float from, int lines, int line, string text)
    {
        var took = Sys.Seconds() - from;
        Console.WriteLine($"{what}: {took * 1000} ms");
        Test.Check(took < Longest, $"{what} took {took} s");
        Test.Check(Ed.LineCount(view) == lines && Ed.Line(view, line) == text, $"after {what}: {Ed.LineCount(view)} lines, line {line} is '{Ed.Line(view, line)}'");
    }
}
