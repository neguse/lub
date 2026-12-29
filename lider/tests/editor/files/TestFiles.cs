// Checks the round trip with files.
//   - A CRLF file is saved with CRLF, and a file without a final newline gets one added on save
//   - FollowDisk copies only the lines changed outside into a doc that has no edits, keeps the cursor on the same character, and counts the doc as saved. It does not copy into a doc that has edits
//   - Restore puts a draft in as unsaved edits, and undo goes back to the original. A draft with the same text, or an empty draft, is not put in
//   - The removal count and position (Doc.Removed, DocView.RemovedAt) increase on each removal and on each insertion reverted by undo
//   - Every text has a ChangeId of its own: edits change it, undo and redo go back to the number of the text that they bring back, and another edit in the place of an undone one gets another number.
//     Saving makes the doc no longer Dirty, and undo makes it Dirty
//   - Undo takes back one takeover of the disk at a time, however fast they came
//   - A file that cannot be written or deleted is told until the next one that can. A text that was not saved stays Dirty, and keeps its file when it was to get another one
using Lub;
using LiderEditor;

class TestFiles : IGame
{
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
        if (Test.Failed || Sys.Seconds() < next)
            return;
        if (stage == 0)
        {
            var crlf = Ed.Open(Ed.Write("crlf.txt", "a\r\nb\r\n"));
            Test.Check(Ed.LineCount(crlf) == 2 && Ed.Line(crlf, 1) == "a", $"opened the CRLF file as {Ed.LineCount(crlf)} lines");
            Ed.Insert(crlf, "x");
            Ed.Save(crlf);
            Test.Check(Ed.Read("crlf.txt") == "xa\r\nb\r\n", $"saved the CRLF file as {Ed.Read("crlf.txt").Replace("\r", "\\r").Replace("\n", "\\n")}");
            var bare = Ed.Open(Ed.Write("bare.txt", "a\nb"));
            Ed.Save(bare);
            Test.Check(Ed.Read("bare.txt") == "a\nb\n", $"saved a file without the last newline as '{Ed.Read("bare.txt")}'");

            path = Ed.Write("Follow.cs", "class F\n{\n    int a;\n    int b;\n}\n");
            view = Ed.Open(path);
            Ed.SetCursor(view, 3, 5);
            Ed.FollowDisk(view);
        }
        else if (stage == 1)
        {
            // Rewrite line 3 outside and add one line (the modification time is in seconds, so the size also changes)
            _ = Io.SaveText(path, "class F\n{\n    int aa;\n    int z;\n    int b;\n}\n");
            var saves = Ed.SaveCount(view);
            Ed.FollowDisk(view);
            Test.Check(Ed.Line(view, 3) == "    int aa;" && Ed.Line(view, 4) == "    int z;" && Ed.Line(view, 5) == "    int b;", $"followed: {Ed.Line(view, 3)} / {Ed.Line(view, 4)}");
            Test.Check(!Ed.Dirty(view) && Ed.SaveCount(view) == saves + 1, "following the disk is not a save");
            // The cursor stays where the number of preceding non-whitespace characters is the same (before int on line 3)
            Ed.CheckCursor(view, 3, 5);
            // The last lines are gone, and then there are some again
            _ = Io.SaveText(path, "class F\n{\n    int aa;\n");
            Ed.FollowDisk(view);
            Test.Check(Ed.LineCount(view) == 3 && Ed.Line(view, 3) == "    int aa;", $"followed a file that ends earlier: {Ed.LineCount(view)} lines, {Ed.Line(view, 3)}");
            Ed.CheckCursor(view, 3, 5);
            _ = Io.SaveText(path, "class F\n{\n    int aa;\n    int z;\n}\n");
            Ed.FollowDisk(view);
            Test.Check(Ed.LineCount(view) == 5 && Ed.Line(view, 5) == "}", $"followed a file that ends later: {Ed.LineCount(view)} lines, {Ed.Line(view, 5)}");
            Ed.Insert(view, "c");
            _ = Io.SaveText(path, "changed\n");
            Ed.FollowDisk(view);
            Test.Check(Ed.Line(view, 1) == "class F", "followed the disk into an edited doc");
            Ed.Save(view);
            Ed.Type("y");
        }
        else if (stage == 2)
        {
            // Draft
            var draft = Ed.Write("draft.txt", "class F\n{\n    // draft\n}");
            var change = Ed.ChangeId(view);
            Test.Check(Ed.Restore(view, draft), "Restore did not take the draft");
            Test.Check(Ed.Dirty(view) && Ed.Line(view, 3) == "    // draft" && Ed.LineCount(view) == 4, $"restored: {Ed.Line(view, 3)}, {Ed.LineCount(view)} lines");
            Test.Check(!Ed.Restore(view, draft), "Restore took the same text again");
            Test.Check(!Ed.Restore(view, Ed.Write("empty.txt", "")), "Restore took an empty draft");
            Ed.Ctrl(Key.Z);
            Test.Check(Ed.ChangeId(view) == change && !Ed.Dirty(view), "undo did not go back to the saved text");
            Numbers();
            Takeovers();
            Ed.Focus(view);
        }
        else if (stage == 3)
        {
            var removed = Ed.RemovedCount(view);
            Ed.SetCursor(view, 3, 5);
            Ed.Press(Key.Delete);
            Test.Check(Ed.RemovedCount(view) == removed + 1, "Delete was not counted");
            Test.Check(Ed.RemovedAt(view).X == Ed.TextX(view) + 4 * Ed.CellW && Ed.RemovedAt(view).Y == Ed.LineY(view, 3), $"removed at {Ed.RemovedAt(view).X},{Ed.RemovedAt(view).Y}");
            Ed.Insert(view, "xyz");
        }
        else if (stage == 4)
        {
            var removed = Ed.RemovedCount(view);
            Ed.Ctrl(Key.Z);
            Test.Check(Ed.RemovedCount(view) == removed + 1, "undoing the insert was not counted");
        }
        else if (stage == 5)
        {
            // No file can be written below shut, which is a file itself now
            var kept = Ed.Open(Ed.Write("shut/Kept.cs", "class K\n{\n}\n"));
            Ed.Insert(kept, "// typed\n");
            Test.Check(Io.Remove("shut/Kept.cs") == null && Io.Remove("shut") == null, "cannot remove shut/Kept.cs");
            _ = Ed.Write("shut", "");
            Ed.Ctrl(Key.S);
            Test.Check(Ed.Dirty(kept) && Ed.SaveCount(kept) == 0, "a text that could not be saved counts as saved");
            Test.Check(Ed.Notice().StartsWith("shut/Kept.cs に書けません: "), $"told of the save: '{Ed.Notice()}'");
            Ed.AskDelete(kept);
            Ed.Type("y");
            Test.Check(Ed.Notice().StartsWith("shut/Kept.cs を消せません: ") && Ed.DeletedCount() == 0, $"told of the deletion: '{Ed.Notice()}', deleted {Ed.DeletedCount()}");
            Test.Check(Io.Remove("shut") == null, "cannot remove shut");
            Ed.Ctrl(Key.S);
            Test.Check(!Ed.Dirty(kept) && Ed.Notice() == "" && Ed.Read("shut/Kept.cs") == "// typed\nclass K\n{\n}\n", $"saved at last: '{Ed.Notice()}', '{Ed.Read("shut/Kept.cs")}'");

            Ed.Focus(view);
            Ed.Insert(view, "// more\n");
            Ed.SaveAs(view, "shut/Kept.cs/Other.cs");
            Test.Check(Ed.Path(view) == path && Ed.Dirty(view) && Ed.Notice() != "", $"saved below a file, as '{Ed.Path(view)}': '{Ed.Notice()}'");
            Ed.SaveAs(view, "Other.cs");
            Test.Check(Ed.Path(view) == "Other.cs" && !Ed.Dirty(view) && Ed.Notice() == "", $"saved as '{Ed.Path(view)}': '{Ed.Notice()}'");
            Test.Pass();
        }
        stage++;
        // Edits close to each other are undone as one
        next = Sys.Seconds() + 0.4f;
    }

    static void Numbers()
    {
        var doc = Ed.Open(Ed.Write("numbers.txt", "a\n"));
        var clean = Ed.ChangeId(doc);
        Ed.Insert(doc, "x");
        var typed = Ed.ChangeId(doc);
        Ed.Ctrl(Key.Z);
        Test.Check(typed != clean && Ed.ChangeId(doc) == clean, $"the text is number {clean}, {typed} after an edit and {Ed.ChangeId(doc)} after its undo");
        Ed.Ctrl(Key.Y);
        Test.Check(Ed.Line(doc, 1) == "xa" && Ed.ChangeId(doc) == typed, $"redo brought back '{Ed.Line(doc, 1)}' as number {Ed.ChangeId(doc)}, not {typed}");
        Ed.Ctrl(Key.Z);
        Ed.Insert(doc, "y");
        Test.Check(Ed.ChangeId(doc) != typed && Ed.ChangeId(doc) != clean, $"'ya' has the number of another text: {Ed.ChangeId(doc)}");
    }

    static void Takeovers()
    {
        var doc = Ed.Open(Ed.Write("twice.txt", "one\n"));
        Ed.FollowDisk(doc);
        _ = Ed.Write("twice.txt", "one two\n");
        Ed.FollowDisk(doc);
        _ = Ed.Write("twice.txt", "one two three\n");
        Ed.FollowDisk(doc);
        Test.Check(Ed.Line(doc, 1) == "one two three", $"followed: '{Ed.Line(doc, 1)}'");
        Ed.Ctrl(Key.Z);
        Test.Check(Ed.Line(doc, 1) == "one two", $"undo took back more than the last takeover: '{Ed.Line(doc, 1)}'");
    }
}
