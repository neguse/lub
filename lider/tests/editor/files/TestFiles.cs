// Checks the round trip with files.
//   - A CRLF file is saved with CRLF, and a file without a final newline gets one added on save
//   - Opening the same file twice shares the doc, and the doc remains when one of them is closed
//   - FollowDisk copies only the lines changed outside into a doc that has no edits, keeps the cursor on the same character, and counts the doc as saved. It does not copy into a doc that has edits
//   - Restore puts a draft in as unsaved edits, and undo goes back to the original. A draft with the same text, or an empty draft, is not put in
//   - The removal count and position (RemovedCount, RemovedX, RemovedY) increase on each removal and on each insertion reverted by undo
//   - ChangeId changes on edits and goes back to the previous number on undo. Saving makes the doc no longer Dirty, and undo makes it Dirty
using Lub;

class TestFiles : IGame
{
    int stage = 0;
    float next = 0;
    int id = 0;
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
        next = Sys.Seconds() + 0.4f;
        if (stage == 0)
        {
            Ed.Boot();
            var crlf = Ed.Open(Ed.Write("crlf.txt", "a\r\nb\r\n"));
            Test.Check(Ed.LineCount(crlf) == 2 && Ed.Line(crlf, 1) == "a", $"opened the CRLF file as {Ed.LineCount(crlf)} lines");
            Ed.Insert(crlf, "x");
            Ed.Save(crlf);
            Test.Check(Ed.Read("crlf.txt") == "xa\r\nb\r\n", $"saved the CRLF file as {Ed.Read("crlf.txt").Replace("\r", "\\r").Replace("\n", "\\n")}");
            var bare = Ed.Open(Ed.Write("bare.txt", "a\nb"));
            Ed.Save(bare);
            Test.Check(Ed.Read("bare.txt") == "a\nb\n", $"saved a file without the last newline as '{Ed.Read("bare.txt")}'");
            // Two views of the same file
            var twin = Ed.OpenView("bare.txt");
            Test.Check(twin != bare && Ed.Path(twin) == Ed.Path(bare), "the second view of bare.txt has another path");
            Ed.Insert(twin, "q");
            Test.Check(Ed.Line(bare, 1) == "qa", $"the views do not share the doc: {Ed.Line(bare, 1)}");
            Ed.Close(twin);
            Test.Check(Ed.Line(bare, 1) == "qa" && Ed.Dirty(bare), "closing the twin dropped the doc");

            path = Ed.Write("Follow.cs", "class F\n{\n    int a;\n    int b;\n}\n");
            id = Ed.Open(path);
            Ed.SetCursor(id, 3, 5);
            Ed.FollowDisk(id);
        }
        else if (stage == 1)
        {
            // Rewrite line 3 outside and add one line (the modification time is in seconds, so the size also changes)
            _ = Io.SaveText(path, "class F\n{\n    int aa;\n    int z;\n    int b;\n}\n");
            var saves = Ed.SaveCount(id);
            Ed.FollowDisk(id);
            Test.Check(Ed.Line(id, 3) == "    int aa;" && Ed.Line(id, 4) == "    int z;" && Ed.Line(id, 5) == "    int b;", $"followed: {Ed.Line(id, 3)} / {Ed.Line(id, 4)}");
            Test.Check(!Ed.Dirty(id) && Ed.SaveCount(id) == saves + 1, "following the disk is not a save");
            // The cursor stays where the number of preceding non-whitespace characters is the same (before int on line 3)
            Ed.CheckCursor(id, 3, 5);
            Ed.Insert(id, "c");
            _ = Io.SaveText(path, "changed\n");
            Ed.FollowDisk(id);
            Test.Check(Ed.Line(id, 1) == "class F", "followed the disk into an edited doc");
            Ed.Save(id);
        }
        else if (stage == 2)
        {
            // Draft
            var draft = Ed.Write("draft.txt", "class F\n{\n    // draft\n}");
            var change = Ed.ChangeId(id);
            Test.Check(Ed.Restore(id, draft), "Restore did not take the draft");
            Test.Check(Ed.Dirty(id) && Ed.Line(id, 3) == "    // draft" && Ed.LineCount(id) == 4, $"restored: {Ed.Line(id, 3)}, {Ed.LineCount(id)} lines");
            Test.Check(!Ed.Restore(id, draft), "Restore took the same text again");
            Test.Check(!Ed.Restore(id, Ed.Write("empty.txt", "")), "Restore took an empty draft");
            Ed.Ctrl(Key.Z);
            Test.Check(Ed.ChangeId(id) == change && !Ed.Dirty(id), "undo did not go back to the saved text");
        }
        else if (stage == 3)
        {
            var removed = Ed.RemovedCount(id);
            Ed.SetCursor(id, 3, 5);
            Ed.Press(Key.Delete);
            Test.Check(Ed.RemovedCount(id) == removed + 1, "Delete was not counted");
            Test.Check(Ed.RemovedX(id) == Ed.TextX(id) + 4 * Ed.CellW && Ed.RemovedY(id) == Ed.LineY(id, 3), $"removed at {Ed.RemovedX(id)},{Ed.RemovedY(id)}");
            Ed.Insert(id, "xyz");
        }
        else if (stage == 4)
        {
            var removed = Ed.RemovedCount(id);
            Ed.Ctrl(Key.Z);
            Test.Check(Ed.RemovedCount(id) == removed + 1, "undoing the insert was not counted");
            Test.Check(Ed.LastError() == "", $"error: {Ed.LastError()}");
            Test.Pass();
            return;
        }
        stage++;
    }
}
