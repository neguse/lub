// The bar at the top of a view that asks before a file is lost (Lite XL's core/nagview.lua). Takes the keys until it is answered.
// Left/right selects the answer and Return confirms. y and n also answer, and Escape is "no".
using Lub;

namespace LiderEditor;

// What is done to the file after yes
enum ConfirmationKind { Delete, Overwrite, OverwriteAsIs }

class Confirmation
{
    const float BorderWidth = 1;
    const float UnderlineWidth = 2;
    const float UnderlineMargin = 1;

    public required Editor Editor;
    public required ConfirmationKind Kind;
    // The view that shows it
    public required DocView From;
    // The full path of the file
    public required string Path;
    // The answer that Return gives now
    public required bool IsYes;

    public void Turn()
    {
        IsYes = !IsYes;
    }

    // Closes it with the answer that is selected
    public void Confirm()
    {
        Answer(IsYes);
    }

    public void Answer(bool yes)
    {
        Editor.Confirmation = null;
        if (!yes)
            return;
        switch (Kind)
        {
            case ConfirmationKind.Delete:
                if (Editor.Delete(Path))
                    Editor.Deleted.Add(Path);
                break;
            case ConfirmationKind.Overwrite:
                Editor.Overwrite(From, Path, true);
                break;
            case ConfirmationKind.OverwriteAsIs:
                Editor.Overwrite(From, Path, false);
                break;
        }
    }

    public void Text(string text)
    {
        switch (text.ToLowerAscii())
        {
            case "y": Answer(true); break;
            case "n": Answer(false); break;
            default: break;
        }
    }

    // What it asks, and what else can be done
    List<string> Lines() => Kind switch
    {
        ConfirmationKind.Delete => [$"{Path} を消しますか"],
        ConfirmationKind.Overwrite or ConfirmationKind.OverwriteAsIs => Path == From.Doc.Path ? ["外の変更を上書きしますか", "undo で全部戻すと、外の本文になります"] : ["もうある file を上書きしますか", Path],
    };

    (string Yes, string No) Answers() => Kind switch
    {
        ConfirmationKind.Delete => ("消す", "消さない"),
        ConfirmationKind.Overwrite or ConfirmationKind.OverwriteAsIs => ("上書きする", "しない"),
    };

    // Everything that decides how it is drawn, in one text
    public string Look() => $"{Kind}|{Path}|{IsYes}";

    // Draws it at the top of a view that is w px wide
    public void Draw(DrawList list, float w)
    {
        var lh = list.Metrics.LineH;
        // A button is a line with half a line above and below, and its border
        var bh = 2 * lh + 2 * BorderWidth;
        var h = bh + 2 * Style.PaddingY;
        list.Rect(0, 0, w, h, Style.Nagbar);
        var (yes, no) = Answers();
        // From the right
        var left = DrawButton(list, no, w, bh, !IsYes);
        left = DrawButton(list, yes, left, bh, IsYes);
        // In a narrow view the text ends before the buttons
        list.PushClip(Style.PaddingX, 0, left - 2 * Style.PaddingX, h);
        var lines = Lines();
        for (var i = 0; i < lines.Count; i++)
            _ = list.Text(lines[i], Style.PaddingX, Style.PaddingY + (bh - lines.Count * lh) / 2 + i * lh, Style.NagbarText);
        list.PopClip();
    }

    // Draws the button of an answer, h px high, to the left of right. Returns its left edge
    static float DrawButton(DrawList list, string text, float right, float h, bool isSelected)
    {
        var w = list.Metrics.Width(text) + 2 * BorderWidth + Style.PaddingX;
        var x = right - w - Style.PaddingX;
        var y = Style.PaddingY;
        var inside = new Area(x + BorderWidth, y + BorderWidth, w - 2 * BorderWidth, h - 2 * BorderWidth);
        list.Rect(x, y, w, h, Style.NagbarText);
        list.Rect(inside.X, inside.Y, inside.W, inside.H, Style.Nagbar);
        if (isSelected)
            list.Rect(inside.X + UnderlineMargin, inside.Y + inside.H - UnderlineMargin - UnderlineWidth, inside.W - 2 * UnderlineMargin, UnderlineWidth, Style.NagbarText);
        _ = list.TextIn(inside, text, Style.NagbarText, Align.Center);
        return x;
    }
}
