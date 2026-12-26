// Checks that a .cs is formatted when it is saved (the rules themselves are tested with tcs).
//   - The same text is in the file and in the view, on every way to save. Other files, and a .cs with a mistake in its grammar, are saved as they are
//   - The cursor and the selection stay at the same characters, and the line of the cursor where it is on the screen
//   - One undo takes back the formatting and nothing else
//   - A file that cannot be written leaves the text as it is
// In the texts, | is the cursor, and ^ the other end of the selection.
using Lub;
using LiderCore;
using LiderEditor;

class TestFormat : IGame
{
    const string Crooked = "class A{\n  int a=1;\n}\n";
    const string Straight = "class A\n{\n    int a = 1;\n}\n";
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
        Ways();
        Cursors();
        Undo();
        Scroll();
        CannotWrite();
        Test.Pass();
    }

    void Ways()
    {
        var view = Ed.Open(Ed.Write("Ways.cs", Crooked));
        Ed.Ctrl(Key.S);
        Saved(view, "Ways.cs", Straight);
        Test.Check(Ed.SaveCount(view) == 1, $"one save counts as {Ed.SaveCount(view)}");
        // Under another name, and a new file
        Ed.SaveAs(Ed.Open(Ed.Write("Ways.txt", Crooked)), "Other.cs");
        Test.Check(Ed.Read("Other.cs") == Straight, $"saved as another file: '{Ed.Read("Other.cs")}'");
        var fresh = Ed.Open("");
        Ed.Insert(fresh, Crooked);
        Ed.SaveAs(fresh, "Fresh.cs");
        Test.Check(Ed.Read("Fresh.cs") == $"{Straight}\n", $"saved a new file: '{Ed.Read("Fresh.cs")}'");

        Same("Text.txt", Crooked);
        Same("Mistake.cs", "class A{\n  int a=;\n}\n");
        var source = "static partial class A{\n  public static partial int One();\n}\n";
        Same("Library.cs", source);
        var library = Ed.Open(Ed.Write("Library.ref.cs", source));
        Ed.Save(library);
        Saved(library, "Library.ref.cs", "static partial class A\n{\n    public static partial int One();\n}\n");
        var crlf = Ed.Open(Ed.Write("Crlf.cs", Crooked.Replace("\n", "\r\n")));
        Ed.Save(crlf);
        Saved(crlf, "Crlf.cs", Straight.Replace("\n", "\r\n"));
    }

    // A file with this name is saved as it is
    void Same(string name, string text)
    {
        var view = Ed.Open(Ed.Write(name, text));
        Ed.Insert(view, " ");
        Ed.Save(view);
        Saved(view, name, $" {text}");
    }

    void Saved(DocView view, string name, string text)
    {
        Test.Check(Ed.Read(name) == text, $"wrote {name} as '{Ed.Read(name)}'");
        Test.Check(!Ed.Dirty(view), $"{name} is not saved");
        Test.Check(Ed.AllText(view) == text.Replace("\r\n", "\n"), $"{name} is shown as '{Ed.AllText(view)}'");
    }

    void Cursors()
    {
        // At a character, on either side of the space that goes in or out
        Moves("class A\n{\n    int a|=1;\n}\n", "class A\n{\n    int a| = 1;\n}\n");
        Moves("class A\n{\n    int a=|1;\n}\n", "class A\n{\n    int a =| 1;\n}\n");
        Moves("class A\n{\n    int a  =  |1;\n}\n", "class A\n{\n    int a = |1;\n}\n");
        Moves("class A\n{\n    int a| =  1;\n}\n", "class A\n{\n    int a| = 1;\n}\n");
        Moves("class A{|\n}\n", "class A\n{|\n}\n");
        Moves("class A|{\n}\n", "class A|\n{\n}\n");
        Moves("class A\n{\n int a=1;|\n}\n", "class A\n{\n    int a = 1;|\n}\n");
        // Behind the end of the line, and in front of its first character
        Moves("class A\n{\n int a=1;  |\n}\n", "class A\n{\n    int a = 1;|\n}\n");
        Moves("class A\n{\n  |int a = 1;\n}\n", "class A\n{\n    |int a = 1;\n}\n");
        Moves("class A\n{\n         |  int a = 1;\n}\n", "class A\n{\n    |int a = 1;\n}\n");
        Moves("class A\n{\n  |      int a = 1;\n}\n", "class A\n{\n  |  int a = 1;\n}\n");
        // On a line with nothing on it
        Moves("class A{\n\n  |\n\n int a = 1;\n}\n", "class A\n{\n\n|\n\n    int a = 1;\n}\n");
        Moves("|\n\nclass A{\n}\n", "|\n\nclass A\n{\n}\n");
        Moves("class A{\n}\n\n|\n", "class A\n{\n}\n\n|\n");
        Moves("class A{\n}|\n", "class A\n{\n}|\n");
        // A character of more than one byte
        Moves("class A{\n string a=\"あい|う\";\n}\n", "class A\n{\n    string a = \"あい|う\";\n}\n");
        // A selection, in both directions
        Moves("class A{\n int ^a=1;\n int |b=2;\n}\n", "class A\n{\n    int ^a = 1;\n    int |b = 2;\n}\n");
        Moves("class A{\n int |a=1;\n int ^b=2;\n}\n", "class A\n{\n    int |a = 1;\n    int ^b = 2;\n}\n");
        Moves("^class A{\n int a=1;\n}|\n", "^class A\n{\n    int a = 1;\n}|\n");
    }

    void Moves(string before, string after)
    {
        var view = Ed.Open(Ed.Write("Moves.cs", before.Replace("|", "").Replace("^", "")));
        var (line, col) = Find(before, "|");
        var (line2, col2) = Find(before, before.Contains("^") ? "^" : "|");
        Ed.Select(view, line, col, line2, col2);
        Ed.Save(view);
        Saved(view, "Moves.cs", after.Replace("|", "").Replace("^", ""));
        var (wantLine, wantCol) = Find(after, "|");
        var (wantLine2, wantCol2) = Find(after, after.Contains("^") ? "^" : "|");
        Ed.CheckSelection(view, wantLine, wantCol, wantLine2, wantCol2);
    }

    // The place of mark, without the other mark
    static (int Line, int Col) Find(string text, string mark)
    {
        var lines = text.Replace(mark == "|" ? "^" : "|", "").SplitBy("\n");
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].IndexOrNull(mark) is { } at)
                return (i + 1, at + 1);
        throw new Exception($"no {mark} in '{text}'");
    }

    void Undo()
    {
        var view = Ed.Open(Ed.Write("Undo.cs", Straight));
        Ed.SetCursor(view, 3, 14);
        var removed = Ed.RemovedCount(view);
        // All of it at once: what is typed is one edit, and the formatting another
        Ed.Text("+2");
        Ed.Ctrl(Key.S);
        Saved(view, "Undo.cs", "class A\n{\n    int a = 1 + 2;\n}\n");
        Ed.CheckCursor(view, 3, 18);
        Test.Check(Ed.RemovedCount(view) == removed, "the formatting shows as something that was removed");
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.Line(view, 3) == "    int a = 1+2;" && Ed.Dirty(view), $"undoing the formatting left '{Ed.AllText(view)}'");
        Ed.CheckCursor(view, 3, 16);
        Ed.Ctrl(Key.Y);
        Test.Check(Ed.Line(view, 3) == "    int a = 1 + 2;" && !Ed.Dirty(view), $"redoing the formatting left '{Ed.AllText(view)}'");
        Ed.CheckCursor(view, 3, 18);
        Ed.Ctrl(Key.Z);
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.AllText(view) == Straight, $"undoing what was typed left '{Ed.AllText(view)}'");
    }

    void Scroll()
    {
        List<string> lines = [];
        for (var i = 0; i < 100; i++)
            lines.Add($"class C{i}{{\n}}\n");
        var view = Ed.Open(Ed.Write("Scroll.cs", lines.Join("")));
        // The cursor is on the screen
        Ed.SetCursor(view, 101, 1);
        Ed.Step();
        var y = Ed.LineY(view, 101);
        Ed.Save(view);
        Ed.Step();
        Ed.CheckCursor(view, 151, 1);
        Test.Check(Ed.LineY(view, 151) == y, $"the line of the cursor went from {y} to {Ed.LineY(view, 151)}");

        // It is elsewhere
        Ed.Ctrl(Key.Z);
        Ed.SetCursor(view, 1, 1);
        Ed.Step();
        Ed.ScrollToTop(view, 101);
        Ed.Step();
        var first = Ed.Line(view, Ed.FirstLine(view));
        Ed.Save(view);
        Ed.Step();
        Test.Check(first != "" && Ed.Line(view, Ed.FirstLine(view)) == first.Replace("{", ""), $"the first line on the screen went from '{first}' to '{Ed.Line(view, Ed.FirstLine(view))}'");
    }

    void CannotWrite()
    {
        // No file can be written below shut, which is a file itself
        _ = Ed.Write("shut", "");
        var view = Ed.Open(Ed.Write("Shut.cs", Crooked));
        var change = Ed.ChangeId(view);
        Ed.SaveAs(view, "shut/Shut.cs");
        Test.Check(Ed.Notice() != "" && Ed.ChangeId(view) == change && Ed.AllText(view) == Crooked, $"a file that could not be written changed the text to '{Ed.AllText(view)}'");
    }
}
