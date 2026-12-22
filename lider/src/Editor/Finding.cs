// What was looked for last, and where that search began. While the text is typed, the next match from there is selected.

namespace LiderEditor;

record struct Selection(int Line1, int Col1, int Line2, int Col2);

class Finding
{
    // The view in which the last search began, and what was selected in it then
    public DocView? From = null;
    Selection start = new Selection(1, 1, 1, 1);
    // null before the first search
    string? text = null;
    bool isFound = false;
    bool caseSensitive = false;
    // What was looked for and what was put in its place, newest first
    public List<string> Texts = [];
    public List<string> Replacements = [];

    // Begins a search in view. Returns the selected text
    public string Start(DocView view)
    {
        var (line1, col1, line2, col2) = view.Doc.GetSelection(false);
        From = view;
        start = new Selection(line1, col1, line2, col2);
        isFound = false;
        return view.Doc.GetText(line1, col1, line2, col2);
    }

    // Selects the first match of text from where the search began
    public void Preview(string typed)
    {
        text = typed;
        if (From is not { } view)
            return;
        isFound = typed != "" && Select(view, start.Line1, start.Col1, typed, false);
        if (!isFound)
            view.Doc.SetSelection(start.Line1, start.Col1, start.Line2, start.Col2);
    }

    // The search ends with the text that was typed. Where it is not found, the cursor goes back
    public void Accept()
    {
        if (!isFound)
            Back();
    }

    // Selects again what was selected when the search began
    public void Back()
    {
        if (From is not { } view)
            return;
        view.Doc.SetSelection(start.Line1, start.Col1, start.Line2, start.Col2);
        view.ScrollToMakeVisible(start.Line1, start.Col1);
    }

    // Selects the match after the selection of view, or the one before it
    public void Repeat(DocView view, bool backward)
    {
        if (text is not { } last)
            return;
        var (line1, col1, line2, col2) = view.Doc.GetSelection(true);
        _ = Select(view, backward ? line1 : line2, backward ? col1 : col2, last, backward);
    }

    public void ToggleCase()
    {
        caseSensitive = !caseSensitive;
    }

    bool Select(DocView view, int line, int col, string wanted, bool backward)
    {
        if (view.Doc.Find(line, col, wanted, !caseSensitive, true, backward) is not { } found)
            return false;
        view.Doc.SetSelection(found.L2, found.C2, found.L1, found.C1);
        view.ScrollToLine(found.L2, true, false);
        return true;
    }

    public static void Remember(List<string> list, string text)
    {
        list.Remove(text);
        list.Insert(0, text);
    }
}
