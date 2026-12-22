// One open file. The text, cursor and editing are held by the editor core's view (EditorHost, Id), and this exposes what lider looks at.
// lider holds the version the game is running (LiveLines) and the version that has been saved but not yet applied by a reload chunk.
// Saves, whether by the editor's Ctrl+S or by Save, are picked up by Sync from changes in the editor's save count.
using Lub;
using LiderEditor;

namespace LiderCore;

class Document
{
    public required string Path;
    // Id of the editor view
    public required int Id;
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

    static Document Make(string path, int id)
    {
        var document = new Document { Path = path, Id = id };
        document.LiveLines = document.Lines();
        document.saves = EditorHost.SaveCount(id);
        document.changeId = EditorHost.ChangeId(id);
        return document;
    }

    public static bool Booted = false;

    // Starts the editor core (from the second call on, only changes the column width and line height).
    // Starts loading the kana-kanji conversion dictionary (dict/mozc.dict: the mount lub edit gives) in the background
    public static void Boot(float cellW, float lineH)
    {
        var err = EditorHost.Init(cellW, lineH);
        if (err != "")
            Console.WriteLine($"editor: {err}");
        if (Booted)
            return;
        Booted = true;
        _ = EditorHost.ImeDict("dict/mozc.dict");
    }

    // The doc for a view (id) the editor opened. The path of an unnamed doc is ""
    public static Document Adopt(string path, int id)
    {
        return Document.Make(path, id);
    }

    public static Document? Open(string path)
    {
        if (!Booted)
            Boot(8, 16);
        var id = EditorHost.Open(path);
        if (id == 0)
            return null;
        return Document.Make(path, id);
    }

    public bool Dirty() => EditorHost.Dirty(Id);
    // Cursor line and byte column (both from 0)
    public int Line() => EditorHost.CursorLine(Id) - 1;
    public int Col() => EditorHost.CursorCol(Id) - 1;

    public int LineCount()
    {
        return EditorHost.LineCount(Id);
    }

    // Line number line (from 0, without the newline)
    public string Text(int line)
    {
        return EditorHost.Line(Id, line + 1);
    }

    public List<string> Lines()
    {
        List<string> lines = [];
        var n = LineCount();
        for (var i = 0; i < n; i++)
            lines.Add(Text(i));
        return lines;
    }

    // Picks up changes to the editor's text and saves (after passing keys, and every frame)
    public void Sync()
    {
        var id = EditorHost.ChangeId(Id);
        if (id != changeId)
        {
            changeId = id;
            Revision++;
        }
        var n = EditorHost.SaveCount(Id);
        if (n != saves)
        {
            saves = n;
            saved = Lines();
            Saved++;
            Revision++;
        }
    }

    public void Save()
    {
        EditorHost.Save(Id);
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
        var change = EditorHost.ChangeId(Id);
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

    // In the inline form, the number of lines inserted above line number line (from 1) (passed to EditorHost.SetGaps)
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
        EditorHost.Insert(Id, s);
        Sync();
    }

    public void MoveTo(int line, int col)
    {
        EditorHost.SetCursor(Id, line + 1, col + 1);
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
