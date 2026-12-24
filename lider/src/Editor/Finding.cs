// What was looked for last, and how. It outlives the prompt in which it was typed.

namespace LiderEditor;

class Finding
{
    // What was typed last ("" before the first search)
    string text = "";
    bool caseSensitive = false;
    // What was looked for and what was put in its place, the latest first
    public List<string> Texts = [];
    public List<string> Replacements = [];

    // Selects the first match of typed behind line and col. false if there is none
    public bool Find(DocView view, int line, int col, string typed)
    {
        text = typed;
        return Select(view, line, col, false);
    }

    // Selects the match after the selection of view, or the one before it
    public void Repeat(DocView view, bool backward)
    {
        var (line1, col1, line2, col2) = view.Doc.GetSelection(true);
        _ = Select(view, backward ? line1 : line2, backward ? col1 : col2, backward);
    }

    public void ToggleCase()
    {
        caseSensitive = !caseSensitive;
    }

    bool Select(DocView view, int line, int col, bool backward)
    {
        if (text == "" || view.Doc.Find(line, col, text, !caseSensitive, true, backward) is not { } found)
            return false;
        view.Doc.SetSelection(found.L2, found.C2, found.L1, found.C1);
        view.ScrollToLine(found.L2);
        return true;
    }

    // Puts text at the head of the list
    public static void Remember(List<string> list, string text)
    {
        list.Remove(text);
        list.Insert(0, text);
    }
}
