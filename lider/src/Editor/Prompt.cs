// The bar at the bottom of a view that asks for a text (Lite XL's core/commandview.lua): what to find or to replace, a line, a file.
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

// What a prompt asks for
enum PromptKind { Find, ReplaceFind, ReplaceWith, GoToLine, OpenFile, FindFile, SaveAs }

class Prompt
{
    const int MaxSuggestions = 10;

    public required Editor Editor;
    public required PromptKind Kind;
    // The view it was opened from, and what was selected in it then
    public required DocView From;
    public required Selection Start;
    // Shows its own text
    public required DocView View;
    // What ReplaceWith replaces
    public required string Old;
    // Whether the text that Find looks for is there
    bool isFound = false;

    List<Suggestion> suggestions = [];
    // The chosen suggestion, and the first one that is shown (from 1)
    int chosen = 1;
    int firstShown = 1;
    // Change of the text for which the suggestions were made
    int suggestedFor = 0;
    // The text at the last step, without what a suggestion added
    string lastText = "";
    // What was typed before going through the earlier texts
    string? typed = null;
    // What GoToLine and FindFile look through
    List<Suggestion>? lines = null;
    List<string>? files = null;

    // A prompt in from that begins with text. isSelected tells whether typing replaces it
    public static Prompt Make(Editor editor, DocView from, PromptKind kind, string label, string text = "", bool isSelected = false, string old = "")
    {
        var prompt = new Prompt
        {
            Editor = editor,
            Kind = kind,
            From = from,
            Start = from.Doc.Selected(),
            View = new DocView { Doc = new Doc { SingleLine = true }, Metrics = editor.Metrics, Bar = true, Label = $"{label}: " },
            Old = old,
        };
        prompt.SetText(text, isSelected);
        return prompt;
    }

    public string GetText()
    {
        return View.Doc.GetText(1, 1, 1, Str.Huge);
    }

    void SetText(string text, bool isSelected)
    {
        lastText = text;
        View.Doc.Remove(1, 1, Str.Huge, Str.Huge);
        View.Doc.TextInput(text.Replace("\n", ""));
        if (isSelected)
            View.Doc.SetSelection(Str.Huge, Str.Huge, 1, 1);
    }

    // Closes it without an answer
    public void Cancel()
    {
        Editor.Prompt = null;
        if (Kind == PromptKind.Find)
            Back();
    }

    // Closes it and does what it was opened for
    public void Submit()
    {
        Suggestion? item = chosen <= suggestions.Count ? suggestions[chosen - 1] : null;
        var text = GetText();
        Editor.Prompt = null;
        switch (Kind)
        {
            case PromptKind.Find:
                Finding.Remember(Editor.Finding.Texts, text);
                if (!isFound)
                    Back();
                break;
            case PromptKind.ReplaceFind:
                Finding.Remember(Editor.Finding.Texts, text);
                Editor.Ask(Prompt.Make(Editor, From, PromptKind.ReplaceWith, $"Replace Text \"{text}\" With", text, true, text));
                break;
            case PromptKind.ReplaceWith:
                Finding.Remember(Editor.Finding.Replacements, text);
                if (Old != "")
                    Edits.Replace(From.Doc, Old, text);
                break;
            case PromptKind.GoToLine:
                GoToLine(item is { } place && place.Line > 0 ? place.Line : text.ToIntOrNull() ?? 0);
                break;
            case PromptKind.OpenFile:
                var full = Paths.Absolute(Editor.ProjectDir, text);
                Editor.Opened.Add(Paths.Exists(full) ? full : "");
                break;
            case PromptKind.FindFile:
                Editor.Opened.Add(Paths.Absolute(Editor.ProjectDir, item is { } file ? file.Text : text));
                break;
            case PromptKind.SaveAs:
                // A full path is taken too: LastDir offers one
                if (text != "")
                    Editor.SaveAs(From.Doc, Paths.Absolute(Editor.ProjectDir, Paths.ToProject(Editor.ProjectDir, text)));
                break;
        }
    }

    void GoToLine(int line)
    {
        if (line <= 0)
            return;
        From.Doc.SetCaret(line, 1);
        From.ScrollToLine(line);
    }

    // Selects the first match from where the search began, and what was selected then if there is none
    public void Preview()
    {
        if (Kind != PromptKind.Find)
            return;
        isFound = Editor.Finding.Find(From, Start.Line1, Start.Col1, GetText());
        if (!isFound)
            From.Doc.Select(Start);
    }

    void Back()
    {
        From.Doc.Select(Start);
        From.ScrollToMakeVisible(Start.Line1, Start.Col1);
    }

    // Suggestions --------------------------------------------------------------

    // Whether they are listed above the bar. Else up and down put them into it
    bool IsListed() => Kind switch
    {
        PromptKind.Find or PromptKind.ReplaceFind or PromptKind.ReplaceWith => false,
        PromptKind.GoToLine or PromptKind.OpenFile or PromptKind.FindFile or PromptKind.SaveAs => true,
    };

    List<Suggestion> Suggest(string text) => Kind switch
    {
        PromptKind.Find or PromptKind.ReplaceFind => Listed(Editor.Finding.Texts),
        PromptKind.ReplaceWith => Listed(Editor.Finding.Replacements),
        PromptKind.GoToLine => AllDigits(text) ? [] : FuzzyItems(Lines(), text, false),
        PromptKind.OpenFile or PromptKind.SaveAs => Listed(Paths.Suggest(Editor.ProjectDir, text)),
        PromptKind.FindFile => FuzzyFiles(text),
    };

    static List<Suggestion> Listed(List<string> texts) => texts.Select(text => new Suggestion { Text = text });

    static bool AllDigits(string text)
    {
        for (var i = 0; i < text.ByteCount(); i++)
            if (!Lexer.IsDigit(text.ByteAt(i)))
                return false;
        return true;
    }

    List<Suggestion> Lines()
    {
        if (lines is { } known)
            return known;
        List<Suggestion> items = [];
        for (var i = 1; i <= From.Doc.Lines.Count; i++)
            items.Add(new Suggestion { Text = From.Doc.Lines[i - 1], Line = i, Info = $"line: {i}" });
        lines = items;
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
        var all = files ?? Paths.ProjectFiles(Editor.ProjectDir) ?? [];
        files = all;
        if (query != "")
            return FuzzyItems(Listed(all), query, true);
        // If empty, the files that had the focus (from the second, with the first one last) followed by all files
        var recent = Editor.Recent.Where(view => view.Doc.Path != "").Select(view => Paths.ToProject(Editor.ProjectDir, view.Doc.Path));
        return Listed([.. recent.Skip(1), .. recent.Take(1), .. FuzzyItems(Listed(all), "", true).Select(item => item.Text)]);
    }

    public void Complete()
    {
        if (suggestions.Count > 0)
            SetText(suggestions[chosen - 1].Text, false);
    }

    // n, from 1 to count, going on at the other end
    static int Wrapped(int n, int count) => ((n - 1) % count + count) % count + 1;

    // Goes to the suggestion by steps away
    public void Choose(int by)
    {
        if (suggestions.Count == 0)
            return;
        if (IsListed())
        {
            chosen = Wrapped(chosen + by, suggestions.Count);
            Complete();
        }
        else
        {
            var text = GetText();
            if (text != suggestions[chosen - 1].Text)
            {
                typed = text;
                Complete();
            }
            else if (chosen + by == 0 && typed is { } before)
                SetText(before, false);
            else
            {
                chosen = Wrapped(chosen + by, suggestions.Count);
                Complete();
            }
            Preview();
        }
        suggestedFor = View.Doc.ChangeId();
        var shown = Math.Min(MaxSuggestions, suggestions.Count);
        firstShown = Math.Clamp(firstShown, chosen - shown + 1, chosen);
    }

    // Follows the text: makes the suggestions anew, and completes what was typed with the first of them
    public void Step()
    {
        if (suggestedFor == View.Doc.ChangeId())
            return;
        Preview();
        var text = GetText();
        suggestions = Suggest(text);
        chosen = 1;
        firstShown = 1;
        if (lastText.ByteCount() < text.ByteCount() && suggestions.Count > 0 && suggestions[0].Text.StartsWith(text))
        {
            SetText(suggestions[0].Text, false);
            View.Doc.SetSelection(1, text.ByteCount() + 1, 1, Str.Huge);
        }
        lastText = text;
        suggestedFor = View.Doc.ChangeId();
    }

    // Drawing ------------------------------------------------------------------

    // Everything that decides how it is drawn, in one text
    public string Look() => $"{View.Label}{GetText()}|{View.Doc.Selections.Select(at => $"{at}").Join(",")}|{chosen}|{suggestions.Count}";

    // Draws it at the bottom of a view of w x h px, with the suggestions above
    public void Draw(DrawList list, float w, float h)
    {
        var bar = View.Metrics.LineH + Style.PaddingY * 2;
        View.PosY = h - bar;
        View.SizeX = w;
        View.SizeY = bar;
        list.PushClip(0, View.PosY, w, bar);
        View.Draw(list, true);
        list.PopClip();
        if (IsListed())
            DrawSuggestions(list);
    }

    void DrawSuggestions(DrawList list)
    {
        var lh = View.Metrics.LineH + Style.PaddingY;
        var dh = Style.DividerSize;
        var w = View.SizeX;
        var bottom = View.PosY - dh;
        var h = Math.Ceiling(Math.Min(suggestions.Count, MaxSuggestions) * lh);
        list.PushClip(0, bottom - h, w, h);
        if (suggestions.Count > 0)
        {
            list.Rect(0, bottom - h, w, h, Style.Background3);
            list.Rect(0, bottom - h - dh, w, dh, Style.Divider);
            list.Rect(0, bottom - (chosen - firstShown + 1) * lh, w, lh, Style.LineHighlight);
        }
        var x = View.LineX();
        for (var i = firstShown; i <= Math.Min(firstShown + MaxSuggestions, suggestions.Count); i++)
        {
            var item = suggestions[i - 1];
            var y = bottom - (i - firstShown + 1) * lh;
            _ = list.TextIn(new Area(x, y, 0, lh), item.Text, i == chosen ? Style.Accent : Style.Text, Align.Left);
            if (item.Info != "")
                _ = list.TextIn(new Area(x, y, w - x - Style.PaddingX, lh), item.Info, Style.Dim, Align.Right);
        }
        list.PopClip();
    }
}
