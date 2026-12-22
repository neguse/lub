// The bar at the top of a view that asks whether to delete a file (Lite XL's core/nagview.lua). Takes the keys until it is answered.
// Left/right selects the answer and Return confirms. y and n also answer, and Escape is "no".
using Lub;

namespace LiderEditor;

class Confirmation
{
    const float BorderWidth = 1;
    const float UnderlineWidth = 2;
    const float UnderlineMargin = 1;

    public required Editor Editor;
    // The view that shows it
    public required DocView From;
    // The full path of the file
    public required string Path;
    // The answer that Return gives now
    bool isYes = true;

    public void Turn()
    {
        isYes = !isYes;
    }

    // Closes it with the answer that is selected
    public void Confirm()
    {
        Answer(isYes);
    }

    public void Answer(bool yes)
    {
        Editor.Confirmation = null;
        if (yes && Io.Remove(Path) == null)
            Editor.Deleted.Add(Path);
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

    // Everything that decides how it is drawn, in one text
    public string Look() => $"{Path}|{isYes}";

    // Draws it at the top of a view that is w px wide
    public void Draw(DrawList list, float w)
    {
        var lh = list.Metrics.LineH;
        // A button is a line with half a line above and below, and its border
        var bh = 2 * lh + 2 * BorderWidth;
        var h = bh + 2 * Style.PaddingY;
        list.Rect(0, 0, w, h, Style.Nagbar);
        list.PushClip(Style.PaddingX, 0, w, h);
        _ = list.Text($"{Path} を消しますか", Style.PaddingX, Style.PaddingY + (bh - lh) / 2, Style.NagbarText);
        // From the right
        var no = DrawButton(list, "消さない", w, bh, !isYes);
        _ = DrawButton(list, "消す", no, bh, isYes);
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
