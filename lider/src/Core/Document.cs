// One open file: its text in the editor (View), beside the version the game is running (LiveLines) and the version that has been saved but not yet applied by a reload chunk.
// Saves, whether by the editor's Ctrl+S or by Save, are picked up by Sync from changes in the save count of the text.
using Lub;
using LiderEditor;

namespace LiderCore;

class Document
{
    // The path as the list of files has it ("" for a file without a name)
    public required string Path;
    // The view that edits it
    public required DocView View;
    // The version the game is running: the last loaded content, or the content applied by a reload chunk after a save (shown in the back layer as the old version of changed lines)
    public List<string> LiveLines = [];
    // Content that has been saved but not yet applied by a reload chunk
    List<string>? saved = null;
    int saves = 0;
    int changeId = 0;
    // Incremented whenever the text or LiveLines changes (the window boards and search reload on it)
    public int Revision = 0;
    // Number of saves picked up, and number of times saved content entered the game (the reload was applied)
    public int Saved = 0;
    public int Landed = 0;

    public static Document Make(string path, DocView view)
    {
        var document = new Document { Path = path, View = view };
        document.LiveLines = document.Lines();
        document.saves = view.Doc.Saves;
        document.changeId = view.Doc.ChangeId();
        return document;
    }

    public bool Dirty() => View.Doc.IsDirty();
    // Cursor line and byte column (both from 0)
    public int Line() => View.Doc.Selected().Line1 - 1;
    public int Col() => View.Doc.Selected().Col1 - 1;

    public int LineCount() => View.Doc.Lines.Count;

    // Line number line (from 0, without the newline; "" if there is none)
    public string Text(int line) => line >= 0 && line < LineCount() ? View.Doc.Lines[line] : "";

    // The lines as they are now
    public List<string> Lines() => [.. View.Doc.Lines];

    // Picks up changes to the editor's text and saves (after passing keys, and every frame)
    public void Sync()
    {
        var change = View.Doc.ChangeId();
        if (change != changeId)
        {
            changeId = change;
            Revision++;
        }
        if (saves != View.Doc.Saves)
        {
            saves = View.Doc.Saves;
            saved = Lines();
            Saved++;
            Revision++;
        }
    }

    public void Save()
    {
        View.Doc.Save();
        Sync();
    }

    // The game took in saved source: what was saved before that is what it runs now.
    // Returns the fields whose initial value changed with it and is not taken over by running objects ("Type.Field")
    public List<string> Reloaded()
    {
        Sync();
        if (saved is not { } lines)
            return [];
        var changed = Declarations.ChangedValues(LiveLines, lines);
        LiveLines = lines;
        saved = null;
        Landed++;
        Revision++;
        return changed;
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
    int liveLanded = -1;

    void MatchLive()
    {
        var change = View.Doc.ChangeId();
        if (change == liveChange && Landed == liveLanded)
            return;
        live = LineDiff.Match(LiveLines, Lines());
        liveChange = change;
        liveLanded = Landed;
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

    // Types at the cursor (may contain newlines)
    public void Type(string s)
    {
        View.Doc.TextInput(s);
        Sync();
    }

    public void MoveTo(int line, int col)
    {
        View.Doc.SetCaret(line + 1, col + 1);
    }

    // Moves to the first occurrence of text (false if there is none)
    public bool Find(string text)
    {
        var n = LineCount();
        for (var i = 0; i < n; i++)
        {
            if (Text(i).IndexOrNull(text) is { } at)
            {
                MoveTo(i, at);
                return true;
            }
        }
        return false;
    }
}
