// Incremental fuzzy search that looks up files, declarations and commands in one field.
// Commands are looked up by name. Starting with ">" lists only commands.
// What was chosen among the commands, and what was typed when the field asks for something (Question), waits in TakeAnswer for lider to act on.
// Selecting a candidate with up/down shows that location in a window (opening one temporarily if there is none). Return confirms, and Escape goes back to where it was before opening.
// On confirm, the location at the time of opening is kept in the Workspace history (Ctrl+- goes back).
using Lub;
using LiderEditor;

namespace LiderCore;

class SearchItem
{
    // Text to match (the path from Root for files, Type.Member for declarations)
    public string Text = "";
    public string Path = "";
    // Declaration line (from 0). -1 for files
    public int Line = -1;
    // Location shown on the right (the declaration's file and line)
    public string Where = "";
    // Creates this file on confirm
    public bool Create = false;
    // An image or sound file (shown on a board, not in a window)
    public bool Asset = false;
    // A file with unsaved edits
    public bool Dirty = false;
    // Name of the command (empty if not a command)
    public string Command = "";
}

// A command by its name. Label says what it does (shown in the search; empty for the commands of the editor, which it does not list).
// Repeats: it runs again while its key is held. OverField: it also works while an input field of the editor is shown
record struct CommandInfo(string Name, string Label, bool Repeats = false, bool OverField = false);

// What the field asks for other than a place to go to
enum AskedName
{
    // The command whose key is to change
    Command,
    Arrangement,
    State,
}

// The key for a command. The field takes no text: lider takes the next key that is pressed
record struct AskedKey(string Command);

// A new value for what is at Path
record struct AskedValue(string Path);

union Question(AskedName, AskedKey, AskedValue);

// A command was chosen, to be run
record struct ChosenCommand(string Name);

// What was typed or chosen for a question
record struct Reply(Question Question, string Text);

union Answer(ChosenCommand, Reply);

// Declarations of one file and the version when it was read
class ScannedFile
{
    public int Version = -1;
    public int Revision = -1;
    // Version that changed while typing, and the time it was noticed
    public int ChangedRevision = -1;
    public float ChangedAt = 0;
    public List<SearchItem> Items = [];
    public List<Declaration> Declarations = [];
}

// As content, the search board (drawn by SearchView; it has no picture to copy to the display)
class Search
{
    // Window showing the search (focus is put on it while shown; set by whoever places it; if none, focus does not move)
    public Window? Window = null;
    // The non-Code window that had focus before the search was shown
    Window? focusFrom = null;

    // When the field is shown as a specific prompt (asking for text, or asking to choose a command), a description of what to enter (empty otherwise)
    public string Prompt = "";
    Question? question = null;
    Answer? answer = null;
    // The commands to look up (Lider sets them)
    public List<CommandInfo> Commands = [];

    // Shows the field as a prompt for the question. A command is chosen from the list, anything else is typed
    public void Ask(Workspace w, string prompt, Question asked)
    {
        Open(w, IsChosen(asked) ? ">" : "");
        Prompt = prompt;
        question = asked;
        Filter(w);
    }

    static bool IsChosen(Question asked) => asked is AskedName name && name == AskedName.Command;

    // The command that waits for its key (null if none does)
    public string? KeyFor() => Shown && question is AskedKey key ? key.Command : null;

    // What was chosen or typed since the last call (null if nothing)
    public Answer? TakeAnswer()
    {
        var taken = answer;
        answer = null;
        return taken;
    }

    public const int MaxResults = 10;

    public bool Shown = false;
    public string Query = "";
    public int Selected = 0;
    public List<SearchItem> Results = [];
    Dictionary<string, ScannedFile> scanned = [];
    // The same files in the order they were read, for Find
    List<ScannedFile> files = [];
    // The tab that had focus before the search, and the tab opened temporarily by selection
    Document? origin = null;
    Document? opened = null;
    // Cursor and top line of that file before the selected candidate was shown
    Document? moved = null;
    int movedLine = 0;
    int movedCol = 0;
    int movedFirst = 0;
    bool dirty = false;
    // When to reload without waiting for typing to finish
    bool forced = false;
    const float QuietSeconds = 0.5f;
    // Location at the time the search was opened
    Place? from = null;
    // Whether some files have not been read yet
    bool pending = false;
    // Word whose definition to jump to (once reading is done and there is exactly one declaration, jumps there directly)
    string? jumpWord = null;

    // Jumps to the declaration of the word at the cursor. If there is not exactly one, leaves the search open with that word entered
    public void Jump(Workspace w)
    {
        if (w.Focus() is not { } doc)
            return;
        var word = WordAt(doc.Text(doc.Line()), doc.Col());
        Open(w, word);
        if (word != "")
            jumpWord = word;
        Refresh(w);
    }

    // The word at col in line (or just left of it)
    public static string WordAt(string line, int col)
    {
        var start = Math.Min(col, line.ByteCount());
        if (start == line.ByteCount() || !IsWordChar(line.ByteAt(start)))
            start--;
        if (start < 0 || !IsWordChar(line.ByteAt(start)))
            return "";
        var end = start;
        while (start > 0 && IsWordChar(line.ByteAt(start - 1)))
            start--;
        while (end + 1 < line.ByteCount() && IsWordChar(line.ByteAt(end + 1)))
            end++;
        return line.Slice(start, end - start + 1);
    }

    static bool IsWordChar(int c)
    {
        return Lexer.IsNameByte(c);
    }

    // Declarations of the file at path (empty if not read)
    public List<Declaration> DeclarationsIn(string path)
    {
        return scanned.GetOrNull(path) is { } file ? file.Declarations : [];
    }

    // Name of the method containing line line (from 1) of path ("" if not read or outside a method)
    public string MethodAt(string path, int line)
    {
        var name = "";
        foreach (var d in DeclarationsIn(path))
            if (d.IsCode && d.Line + 1 <= line)
                name = d.Name;
        return name;
    }

    // Declarations of a name (Member of Type.Member also matches). Called every frame, so it allocates nothing
    public SearchItem? Find(string name)
    {
        var n = name.ByteCount();
        foreach (var file in files)
            foreach (var item in file.Items)
            {
                if (item.Text == name)
                    return item;
                var t = item.Text.ByteCount();
                if (t > n && item.Text.ByteAt(t - n - 1) == '.' && item.Text.EndsWith(name))
                    return item;
            }
        return null;
    }

    // The declaration of the field that a line of Workspace.ReloadNotes is about (null if the files read so far do not have it).
    // The reason names it when it is a field of an object: "Game.all[0]: Actor.Hp has another type, ...". Otherwise the value itself is named: "Game.score: it has another type, ..."
    public SearchItem? FindNoted(string note)
    {
        var words = note.SplitBy(": ");
        var reason = words.Count > 1 ? words[1].SplitBy(" ")[0] : "";
        return FindMember(reason) ?? FindMember(words[0].SplitBy(" ")[0].SplitBy("[")[0]);
    }

    // The member in a name as the program has it, with its namespace before it or members of members after it: the first "Type.Member" in it that is declared
    SearchItem? FindMember(string name)
    {
        var parts = name.SplitBy(".");
        for (var i = 0; i + 1 < parts.Count; i++)
            if (Find($"{parts[i]}.{parts[i + 1]}") is { } item)
                return item;
        return null;
    }

    // Jumps to line line of path (from 0; -1 just opens the file)
    public void GoToPlace(Workspace w, string path, int line)
    {
        origin = w.Focus();
        from = w.Here();
        Preview(w, new SearchItem { Path = path, Line = line });
        Finish(w);
    }

    // Jumps to the declaration of a name (does nothing if there is none)
    public void GoTo(Workspace w, string name)
    {
        forced = true;
        Refresh(w);
        forced = false;
        if (Find(name) is not { } item)
            return;
        origin = w.Focus();
        from = w.Here();
        Preview(w, item);
        Finish(w);
    }

    public void Open(Workspace w, string query = "")
    {
        Shown = true;
        Query = query;
        Prompt = "";
        question = null;
        answer = null;
        jumpWord = null;
        from = w.Here();
        Selected = 0;
        origin = w.Focus();
        opened = null;
        moved = null;
        dirty = true;
        if (Window is { } window && w.Focused() != window)
        {
            focusFrom = w.Focused() != w.FocusWindow ? w.Focused() : null;
            w.FocusTo(window);
        }
        Refresh(w);
    }

    // Restores focus when the search closes: to the opened Code on confirm, or to the window from before the search on cancel
    void Unfocus(Workspace w, bool committed)
    {
        if (Window == null || w.Focused() != Window)
            return;
        w.FocusCode();
        if (!committed && focusFrom is { } ff && w.ScreenOf(ff) != null)
            w.FocusTo(ff);
        focusFrom = null;
    }

    // Called every frame while shown (picks up declarations from files that finished reading and from changed files)
    public void Refresh(Workspace w)
    {
        pending = false;
        foreach (var path in w.Files)
            dirty = Scan(w, path) || dirty;
        if (dirty)
        {
            dirty = false;
            Filter(w);
        }
        if (jumpWord is { } jw && !pending)
            TryJump(w, jw);
    }

    // If exactly one declaration has exactly the name word, jumps there. If there is none or several, leaves the search open
    void TryJump(Workspace w, string word)
    {
        jumpWord = null;
        SearchItem? only = null;
        foreach (var path in w.Files)
            if (scanned.GetOrNull(path) is { } file)
                foreach (var item in file.Items)
                    if (item.Text == word || item.Text.EndsWith($".{word}"))
                    {
                        if (only != null)
                            return;
                        only = item;
                    }
        if (only is not { } found)
            return;
        Preview(w, found);
        Finish(w);
    }

    ScannedFile FileAt(string path)
    {
        if (scanned.GetOrNull(path) is { } known)
            return known;
        var file = new ScannedFile { };
        scanned[path] = file;
        files.Add(file);
        return file;
    }

    bool Scan(Workspace w, string path)
    {
        var file = FileAt(path);
        List<string> lines = [];
        if (w.DocAt(path) is { } doc)
        {
            if (file.Revision == doc.Revision)
                return false;
            // While the search is not shown, does not reload until typing finishes (does not wait on the first read)
            if (file.ChangedRevision != doc.Revision)
            {
                file.ChangedRevision = doc.Revision;
                file.ChangedAt = Sys.Seconds();
            }
            if (!Shown && !forced && file.Revision >= 0 && Sys.Seconds() - file.ChangedAt < QuietSeconds)
                return false;
            file.Revision = doc.Revision;
            lines = doc.Lines();
        }
        else
        {
            var loaded = Io.LoadText(path);
            if (loaded.Status == IoStatus.Pending)
                pending = true;
            if (loaded.Status != IoStatus.Ready || loaded.Text is not { } text || loaded.Version == file.Version)
                return false;
            file.Version = loaded.Version;
            lines = TextBuffer.Lines(text);
        }
        file.Items.Clear();
        file.Declarations = Declarations.Scan(lines);
        foreach (var d in file.Declarations)
            file.Items.Add(new SearchItem { Text = d.Name, Path = path, Line = d.Line, Where = $"{w.Relative(path)}:{d.Line + 1}" });
        return true;
    }

    // Keeps up to MaxResults, highest score first. If the text is empty, lists only files
    void Filter(Workspace w)
    {
        List<int> scores = [];
        Results.Clear();
        if (question is { } q && !IsChosen(q))
            return;
        // Starting with ">" lists only commands
        if (Query.StartsWith(">"))
        {
            RankCommands(w.Editor.Keymap, Query.Slice(1).Trim(), scores);
            Selected = Math.Min(Selected, Math.Max(0, Results.Count - 1));
            return;
        }
        foreach (var path in w.Files)
            RankByQuery(new SearchItem { Text = w.Relative(path), Path = path, Dirty = w.DocAt(path) is { } doc && doc.Dirty() }, scores);
        foreach (var path in w.AssetFiles)
            RankByQuery(new SearchItem { Text = w.Relative(path), Path = path, Asset = true }, scores);
        if (Query.Trim() != "")
            foreach (var path in w.Files)
                if (scanned.GetOrNull(path) is { } file)
                    foreach (var item in file.Items)
                        RankByQuery(item, scores);
        if (Query.Trim() != "")
            RankCommands(w.Editor.Keymap, Query, scores);
        OfferCreate(w);
        Selected = Math.Min(Selected, Math.Max(0, Results.Count - 1));
    }

    // If the typed text works as a new file name, adds a create candidate at the end
    void OfferCreate(Workspace w)
    {
        var name = Query.Trim();
        if (name.EndsWith(".cs"))
            name = name.Slice(0, name.ByteCount() - 3);
        if (!IsTypeName(name))
            return;
        var path = w.PathOf($"{name}.cs");
        if (w.Files.Contains(path))
            return;
        if (Results.Count == MaxResults)
            Results.RemoveAt(MaxResults - 1);
        Results.Add(new SearchItem { Text = $"{name}.cs", Path = path, Where = "新しく作る", Create = true });
    }

    static bool IsTypeName(string name)
    {
        return name != "" && !Lexer.IsDigit(name.ByteAt(0)) && Lexer.NameEnd(name, 0) == name.ByteCount();
    }

    // Looks up commands by name. Shows what each does and its assigned keys on the right
    void RankCommands(Keymap keys, string query, List<int> scores)
    {
        foreach (var command in Commands)
        {
            var stroke = keys.ShownOf(command.Name);
            Rank(new SearchItem { Text = command.Name, Where = $"{command.Label}{(stroke != "" ? $"  [{stroke}]" : "")}", Command = command.Name }, scores, query);
        }
    }

    void RankByQuery(SearchItem item, List<int> scores)
    {
        Rank(item, scores, Query);
    }

    void Rank(SearchItem item, List<int> scores, string query)
    {
        var score = Fuzzy.Match(item.Text, query, false);
        if (score == Fuzzy.NoMatch)
            return;
        var at = Results.Count;
        while (at > 0 && scores[at - 1] < score)
            at--;
        if (at >= MaxResults)
            return;
        if (Results.Count == MaxResults)
        {
            Results.RemoveAt(MaxResults - 1);
            scores.RemoveAt(MaxResults - 1);
        }
        Results.Add(item);
        scores.Add(score);
        for (var i = Results.Count - 1; i > at; i--)
        {
            Results[i] = Results[i - 1];
            scores[i] = scores[i - 1];
        }
        Results[at] = item;
        scores[at] = score;
    }

    public void Type(Workspace w, string text)
    {
        Query = $"{Query}{text}";
        Selected = 0;
        Filter(w);
    }

    public void Backspace(Workspace w)
    {
        if (Query == "")
            return;
        Query = Query.Slice(0, Query.PreviousAt(Query.ByteCount()));
        Selected = 0;
        Filter(w);
    }

    // Selects the candidate one up or down and shows its location
    public void Move(Workspace w, int by)
    {
        if (Results.Count == 0)
            return;
        Selected = (Selected + by + Results.Count) % Results.Count;
        Preview(w, Results[Selected]);
    }

    // Moves to the selected candidate and closes
    public void Commit(Workspace w)
    {
        if (question is { } q && !IsChosen(q))
        {
            var typed = Query.Trim();
            Cancel(w);
            if (typed != "")
                answer = new Reply(q, typed);
            return;
        }
        if (Results.Count == 0)
        {
            Cancel(w);
            return;
        }
        var item = Results[Selected];
        if (item.Command != "")
        {
            // Goes back to where it was before the search opened
            Cancel(w);
            answer = question is { } asked ? new Reply(asked, item.Command) : new ChosenCommand(item.Command);
            return;
        }
        if (item.Create)
        {
            Cancel(w);
            w.Create(item.Path, item.Text.Slice(0, item.Text.ByteCount() - 3));
            return;
        }
        Preview(w, item);
        Finish(w);
    }

    void Finish(Workspace w)
    {
        w.Remember(from);
        w.Jumps++;
        moved = null;
        opened = null;
        Shown = false;
        Unfocus(w, true);
    }

    public void Cancel(Workspace w)
    {
        Undo(w);
        w.ShownAsset = "";
        Restore(w);
        moved = null;
        opened = null;
        Shown = false;
        Unfocus(w, false);
    }

    // Returns focus to the tab from when it was opened (leaves it as is if that tab is already closed)
    void Restore(Workspace w)
    {
        if (origin is { } originNow && w.WindowOf(originNow) != null)
            w.Show(originNow);
    }

    void Preview(Workspace w, SearchItem item)
    {
        Undo(w);
        w.ShownAsset = item.Asset ? item.Path : "";
        if (item.Create || item.Asset || item.Command != "")
            return;
        var had = w.DocAt(item.Path) is { } open && w.WindowOf(open) != null;
        w.FocusOn(item.Path);
        if (w.Focus() is not { } doc)
            return;
        opened = had ? null : doc;
        if (item.Line < 0)
            return;
        moved = doc;
        movedLine = doc.Line();
        movedCol = doc.Col();
        movedFirst = doc.View.FirstVisibleLine();
        doc.MoveTo(item.Line, 0);
        doc.View.ScrollToTop(Math.Max(1, item.Line + 1 - Workspace.ContextLines));
    }

    void Undo(Workspace w)
    {
        if (moved is { } m)
        {
            m.MoveTo(movedLine, movedCol);
            m.View.ScrollToTop(movedFirst);
            moved = null;
        }
        if (opened is { } openedNow)
        {
            w.CloseTabOf(openedNow);
            opened = null;
            Restore(w);
        }
    }
}
