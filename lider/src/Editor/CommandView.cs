// Input field in the strip at the bottom of the window (Lite XL's core/commandview.lua). Find, replace, go to line, open file, save as.
// Builds suggestions from the typed text, selects with up/down, and confirms with Return. Escape closes it.

using LiderCore;

namespace LiderEditor;

class Suggestion
{
    public string Text = "";
    public string Info = "";
    // Line of the go-to-line suggestion (0 = none)
    public int Line = 0;
}

// What the input field asks for (None while it is closed)
enum FieldKind { None, Find, ReplaceFind, ReplaceWith, GoToLine, OpenFile, FindFile, SaveAs }

class CommandView
{
    const int MaxSuggestions = 10;

    public required DocView View;
    public FieldKind Kind = FieldKind.None;
    public string Label = "";
    public bool ShowSuggestions = true;
    public bool Typeahead = true;
    public List<Suggestion> Suggestions = [];
    public int SuggestionIdx = 1;
    int suggestionsOffset = 1;
    float suggestionsHeight = 0;
    float selectionOffset = 0;
    int lastChangeId = 0;
    string lastText = "";
    string? saveSuggestion = null;

    // Data for the opened command
    public string ReplaceOld = "";
    public int GoToView = 0;
    List<Suggestion>? goToItems = null;
    List<string>? projectFiles = null;

    public bool IsOpen()
    {
        return Kind != FieldKind.None;
    }

    public string GetText()
    {
        return View.Doc.GetText(1, 1, 1, Str.Huge);
    }

    public void SetText(string text, bool select)
    {
        lastText = text;
        View.Doc.Remove(1, 1, Str.Huge, Str.Huge);
        View.Doc.TextInput(text.Replace("\n", ""));
        if (select)
            View.Doc.SetSelection(Str.Huge, Str.Huge, 1, 1);
    }

    public void Enter(string label, FieldKind kind, string? text, bool selectText, bool showSuggestions)
    {
        if (IsOpen())
            return;
        Kind = kind;
        ShowSuggestions = showSuggestions;
        Typeahead = true;
        if (text != null || selectText)
            SetText(text ?? "", selectText);
        EditorCore.SetActive(EditorCore.CommandId);
        UpdateSuggestions();
        Label = $"{label}: ";
        View.Label = Label;
    }

    public void Exit(bool submitted, bool inexplicit)
    {
        var kind = Kind;
        if (EditorCore.Active == EditorCore.CommandId)
            EditorCore.SetActive(EditorCore.LastActive);
        Kind = FieldKind.None;
        View.Doc = new Doc { SingleLine = true };
        Suggestions = [];
        goToItems = null;
        projectFiles = null;
        if (!submitted)
            Commands.CancelCommand(kind, !inexplicit);
        saveSuggestion = null;
        lastText = "";
    }

    public void Submit()
    {
        Suggestion? item = SuggestionIdx >= 1 && SuggestionIdx <= Suggestions.Count ? Suggestions[SuggestionIdx - 1] : null;
        var text = GetText();
        var kind = Kind;
        var old = ReplaceOld;
        var goTo = GoToView;
        Exit(true, false);
        Commands.SubmitCommand(kind, text, item, old, goTo);
    }

    public void Complete()
    {
        if (Suggestions.Count > 0)
            SetText(Suggestions[SuggestionIdx - 1].Text, false);
    }

    int Overflow(int n, int count)
    {
        if (count == 0)
            return 0;
        return ((n - 1) % count + count) % count + 1;
    }

    public void MoveSuggestionIdx(int dir)
    {
        if (ShowSuggestions)
        {
            SuggestionIdx = Overflow(SuggestionIdx + dir, Suggestions.Count);
            Complete();
            lastChangeId = View.Doc.ChangeId();
        }
        else
        {
            string? current = Suggestions.Count > 0 && SuggestionIdx >= 1 ? Suggestions[SuggestionIdx - 1].Text : null;
            var text = GetText();
            if (text == current)
            {
                var n = SuggestionIdx + dir;
                if (n == 0 && saveSuggestion is { } ss)
                    SetText(ss, false);
                else
                {
                    SuggestionIdx = Overflow(n, Suggestions.Count);
                    Complete();
                }
            }
            else
            {
                saveSuggestion = text;
                Complete();
            }
            lastChangeId = View.Doc.ChangeId();
            _ = Suggest(GetText());
        }
        var maxVisible = Math.Min(MaxSuggestions, Suggestions.Count);
        if (dir > 0)
        {
            if (suggestionsOffset + maxVisible < SuggestionIdx + 1)
                suggestionsOffset = SuggestionIdx - maxVisible + 1;
            else if (suggestionsOffset > SuggestionIdx)
                suggestionsOffset = SuggestionIdx;
        }
        else
        {
            if (suggestionsOffset > SuggestionIdx)
                suggestionsOffset = SuggestionIdx;
            else if (suggestionsOffset + maxVisible < SuggestionIdx + 1)
                suggestionsOffset = SuggestionIdx - maxVisible + 1;
        }
    }

    // Suggestions of the current command (search selects and shows the matches found here)
    List<Suggestion> Suggest(string text)
    {
        if (Kind == FieldKind.Find)
            EditorCore.Finding.Preview(text);
        return Kind switch
        {
            FieldKind.None => [],
            FieldKind.Find or FieldKind.ReplaceFind => Listed(EditorCore.Finding.Texts),
            FieldKind.ReplaceWith => Listed(EditorCore.Finding.Replacements),
            FieldKind.GoToLine => AllDigits(text) ? [] : FuzzyItems(GoToItems(), text, false),
            FieldKind.OpenFile or FieldKind.SaveAs => Listed(Paths.Suggest(EditorCore.ProjectDir, text)),
            FieldKind.FindFile => FuzzyFiles(text),
        };
    }

    static List<Suggestion> Listed(List<string> texts) => texts.Select(text => new Suggestion { Text = text });

    static bool AllDigits(string text)
    {
        for (var i = 0; i < text.ByteCount(); i++)
            if (!Lexer.IsDigit(text.ByteAt(i)))
                return false;
        return true;
    }

    List<Suggestion> GoToItems()
    {
        if (goToItems is { } gti)
            return gti;
        List<Suggestion> items = [];
        if (EditorCore.ViewOf(GoToView) is { } view)
            for (var i = 1; i <= view.Doc.Lines.Count; i++)
                items.Add(new Suggestion { Text = view.Doc.Lines[i - 1], Line = i, Info = $"line: {i}" });
        goToItems = items;
        return items;
    }

    // Items matching query, highest score first (ties keep the original order)
    static List<Suggestion> FuzzyItems(List<Suggestion> items, string query, bool files)
    {
        List<Suggestion> scored = [];
        List<int> scores = [];
        foreach (var item in items)
        {
            var score = Fuzzy.Match(item.Text, query, files);
            if (score == Fuzzy.NoMatch)
                continue;
            var at = scored.Count;
            while (at > 0 && scores[at - 1] < score)
                at--;
            scored.Insert(at, item);
            scores.Insert(at, score);
        }
        return scored;
    }

    List<Suggestion> FuzzyFiles(string query)
    {
        var pf = projectFiles ?? Paths.ProjectFiles(EditorCore.ProjectDir) ?? [];
        projectFiles = pf;
        var items = Listed(pf);
        if (query != "")
            return FuzzyItems(items, query, true);
        // If empty, recently opened files (from the second, with the first one last) followed by all files
        List<Suggestion> res = [];
        var recents = EditorCore.VisitedFiles;
        for (var i = 1; i < recents.Count; i++)
            res.Add(new Suggestion { Text = recents[i] });
        if (recents.Count > 0)
            res.Add(new Suggestion { Text = recents[0] });
        foreach (var item in FuzzyItems(items, "", true))
            res.Add(item);
        return res;
    }

    void UpdateSuggestions()
    {
        Suggestions = Suggest(GetText());
        SuggestionIdx = 1;
        suggestionsOffset = 1;
    }

    float SuggestionLineHeight()
    {
        return View.Metrics.LineH + Style.PaddingY;
    }

    public void Update()
    {
        View.Update(EditorCore.IsActive(View));
        if (EditorCore.Active != EditorCore.CommandId && IsOpen())
            Exit(false, true);
        if (lastChangeId != View.Doc.ChangeId())
        {
            UpdateSuggestions();
            if (Typeahead && Suggestions.Count >= SuggestionIdx && SuggestionIdx >= 1)
            {
                var current = GetText();
                var suggested = Suggestions[SuggestionIdx - 1].Text;
                if (lastText.ByteCount() < current.ByteCount() && suggested.StartsWith(current))
                {
                    SetText(suggested, false);
                    View.Doc.SetSelection(1, current.ByteCount() + 1, 1, Str.Huge);
                }
                lastText = current;
            }
            lastChangeId = View.Doc.ChangeId();
        }
        View.BarGutter = View.Metrics.Width(Label) + Style.PaddingX;
        var slh = SuggestionLineHeight();
        suggestionsHeight = ShowSuggestions ? Math.Min(Suggestions.Count, MaxSuggestions) * slh : 0;
        selectionOffset = (SuggestionIdx - suggestionsOffset + 1) * slh;
        View.SizeY = EditorCore.Active == EditorCore.CommandId ? View.Metrics.LineH + Style.PaddingY * 2 : 0;
    }

    // Draws the strip at the bottom edge of the window (lider paints the strip background in the command frame)
    public void Draw(DrawList list, float w, float h)
    {
        var barH = Math.Max(View.SizeY, View.Metrics.LineH + Style.PaddingY * 2);
        View.SizeX = w;
        View.SizeY = barH;
        View.PosX = 0;
        View.PosY = h - barH;
        list.PushClip(0, h - barH, w, barH);
        View.Draw(list, EditorCore.IsActive(View));
        list.PopClip();
    }

    // Draws the suggestion box above the strip (drawn after the strip)
    public void DrawSuggestions(DrawList list)
    {
        if (!ShowSuggestions)
            return;
        var lh = SuggestionLineHeight();
        var dh = Style.DividerSize;
        var x = View.LineX();
        var bh = Math.Ceiling(suggestionsHeight);
        var rx = View.PosX;
        var ry = View.PosY - bh - dh;
        var rw = View.SizeX;
        list.PushClip(rx, ry, rw, bh);
        if (Suggestions.Count > 0)
        {
            list.Rect(rx, ry, rw, bh, Style.Background3);
            list.Rect(rx, ry - dh, rw, dh, Style.Divider);
            list.Rect(rx, View.PosY - selectionOffset - dh, rw, lh, Style.LineHighlight);
        }
        var first = Math.Max(suggestionsOffset, 1);
        var last = Math.Min(suggestionsOffset + MaxSuggestions, Suggestions.Count);
        for (var i = first; i <= last; i++)
        {
            var item = Suggestions[i - 1];
            var color = i == SuggestionIdx ? Style.Accent : Style.Text;
            var y = View.PosY - (i - first + 1) * lh - dh;
            _ = list.TextIn(new Area(x, y, 0, lh), item.Text, color, Align.Left);
            if (item.Info != "")
                _ = list.TextIn(new Area(x, y, View.SizeX - x - Style.PaddingX, lh), item.Info, Style.Dim, Align.Right);
        }
        list.PopClip();
    }
}
