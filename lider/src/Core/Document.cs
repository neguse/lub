// One open file: its text in the editor (View), beside the version the game is running (LiveLines).
using Lub;
using LiderEditor;

namespace LiderCore;

// A text that is no news to the user when the game takes it in, because a pull at a handle has made it.
// Field is the field ("Type.Field") that the running objects have the new value of already ("" for none)
record struct QuietText(string Text, string Field);

class Document
{
    // The view that edits it
    public required DocView View;
    // The version the game is running: the file as it was opened, or as it was at the last reload (shown in the back layer as the old version of changed lines)
    public List<string> LiveLines = [];
    // The content of the file with these lines (null if there was no file)
    string? liveContent = null;
    // The file as it was read last from the disk, and its text
    FileStat? fileSeen = null;
    string? file = null;
    int changeId = 0;
    int saves = 0;
    // Incremented whenever the text or LiveLines changes (the window boards and search reload on it)
    public int Revision = 0;
    // What the window answers with light and sound: those changes, the saves, and the times that saved content entered the game (the reload was applied).
    // A pull at a handle counts in none of them
    public int Lights = 0;
    public int Saved = 0;
    public int Landed = 0;
    // What the last pull at a handle gave to the game (null if something else has reached it since)
    public QuietText? Quiet = null;

    public static Document Make(DocView view)
    {
        var document = new Document { View = view };
        document.LiveLines = document.Lines();
        document.liveContent = view.Doc.OnDisk;
        document.saves = view.Doc.Saves;
        document.changeId = view.Doc.ChangeId();
        return document;
    }

    // "" for a file without a name
    public string Path() => View.Doc.Path;

    public bool Dirty() => View.Doc.IsDirty();
    // Cursor line and byte column (both from 0)
    public int Line() => View.Doc.Selected().Line1 - 1;
    public int Col() => View.Doc.Selected().Col1 - 1;

    public int LineCount() => View.Doc.Lines.Count;

    // Line number line (from 0, without the newline; "" if there is none)
    public string Text(int line) => line >= 0 && line < LineCount() ? View.Doc.Lines[line] : "";

    // The lines as they are now
    public List<string> Lines() => [.. View.Doc.Lines];

    // Picks up what the editor changed in the text, and its saves. true if it was saved. isQuiet: a pull at a handle did that
    public bool Sync(bool isQuiet = false)
    {
        var change = View.Doc.ChangeId();
        var isSaved = saves != View.Doc.Saves;
        if (change == changeId && !isSaved)
            return false;
        changeId = change;
        saves = View.Doc.Saves;
        Revision++;
        if (isQuiet)
            return isSaved;
        Lights++;
        if (isSaved)
            Saved++;
        return isSaved;
    }

    // The game took in source. It runs given in the place of this file, or what is on the disk now (null). Another program may have written that, and the text here can be another one.
    // Returns the fields whose initial value changed with it and is not taken over by running objects ("Type.Field")
    public List<string> Reloaded(DeclarationReader reader, string? given)
    {
        if ((given ?? OnDisk()) is not { } text || text == liveContent)
            return [];
        liveContent = text;
        var lines = Doc.SplitFile(text).Lines;
        var changed = reader.ChangedValues(LiveLines, lines);
        LiveLines = lines;
        Revision++;
        if (Quiet is { } quiet && quiet.Text == text)
            return changed.Where(name => name != quiet.Field);
        Quiet = null;
        Lights++;
        Landed++;
        return changed;
    }

    // The text of the file. The game can take in new source in every frame, so only a file that has changed is read again
    string? OnDisk()
    {
        var now = Io.Stat(Path());
        if (now != fileSeen)
        {
            fileSeen = now;
            file = Io.LoadText(Path()).Text;
        }
        return file;
    }

    // Text line → LiveLines line (-1 for changed and added lines). Rebuilt when the text or LiveLines changes
    List<int> live = [];
    bool differs = false;
    // In the inline form, the running version's unmatched lines to insert (from 0), and the text line above which each is inserted (from 1; line count + 1 is below the last line).
    // gaps[line] is the number of lines inserted above line number line
    List<int> inlineOld = [];
    List<int> inlineAt = [];
    List<int> gaps = [];
    int liveChange = -1;
    int liveRevision = -1;

    void MatchLive()
    {
        var change = View.Doc.ChangeId();
        if (change == liveChange && Revision == liveRevision)
            return;
        live = LineDiff.Match(LiveLines, Lines());
        liveChange = change;
        liveRevision = Revision;
        // The mapping is increasing, so if the line counts are equal and every line matches, the content is the same
        differs = live.Count != LiveLines.Count;
        foreach (var l in live)
            if (l < 0)
                differs = true;
        // Unmatched running-version lines between matched lines are inserted above the block on the side of the next matched line (below the last line if there is none)
        inlineOld.Clear();
        inlineAt.Clear();
        gaps = Lists.Repeat(0, live.Count + 2);
        var prevNew = -1;
        var prevOld = -1;
        for (var line = 0; line <= live.Count; line++)
        {
            var o = line < live.Count ? live[line] : LiveLines.Count;
            if (o < 0)
                continue;
            for (var k = prevOld + 1; k < o; k++)
            {
                inlineOld.Add(k);
                inlineAt.Add(prevNew + 2);
                gaps[prevNew + 2]++;
            }
            prevNew = line;
            prevOld = o;
        }
    }

    // For line number line (from 0), its line in the version the game is running (from 0; -1 for changed and added lines).
    // Even when lines are added or deleted, lines with the same content map to the same line of the running version
    public int LiveLine(int line)
    {
        MatchLive();
        return line >= 0 && line < live.Count ? live[line] : -1;
    }

    // LiveLine for every line of the text
    public List<int> LiveMap()
    {
        MatchLive();
        return live;
    }

    // In the inline form, the number of lines inserted above line number line (from 1) (passed to DocView.SetGaps)
    public List<int> InlineGaps()
    {
        MatchLive();
        return gaps;
    }

    // In the inline form, the running version's lines to insert (from 0, top to bottom) and the text line above which each is inserted (from 1)
    public List<int> InlineOld()
    {
        MatchLive();
        return inlineOld;
    }

    public List<int> InlineAt()
    {
        MatchLive();
        return inlineAt;
    }

    // Whether the text differs from the version the game is running (has changed, added or deleted lines)
    public bool Differs()
    {
        MatchLive();
        return differs;
    }

    // Whether the line differs from the version the game is running (changed and added lines)
    public bool LineChanged(int line)
    {
        return LiveLine(line) < 0;
    }

    public void MoveTo(int line, int col)
    {
        View.Doc.SetCaret(line + 1, col + 1);
    }
}
