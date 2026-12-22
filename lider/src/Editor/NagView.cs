// Confirmation strip at the top of the window (Lite XL's core/nagview.lua). Takes keys until answered.
// Left/right selects the answer and Return confirms. y and n also answer, and Escape is "no".

namespace LiderEditor;

class NagRequest
{
    public string Title = "";
    public string Message = "";
    public List<string> Options = [];
    public required int Yes;
    public required int No;
    // What to do on answer (0 = nothing, 1 = delete the view's file, 2 = delete the file)
    public int Action = 0;
    public int View = 0;
    public string Path = "";
}

class NagView
{
    public const int ActionNone = 0;
    public const int ActionDeleteView = 1;
    public const int ActionDeleteFile = 2;

    const float BorderWidth = 1;
    const float UnderlineWidth = 2;
    const float UnderlineMargin = 1;

    public bool Visible = false;
    public bool ForceFocus = false;
    public NagRequest? Current = null;
    public int Hovered = 0;
    List<NagRequest> queue = [];
    // The last chosen answer
    public string LastAnswer = "";

    public void Show(NagRequest request)
    {
        queue.Add(request);
        Next();
    }

    void Next()
    {
        if (queue.Count > 0)
        {
            var current = queue[0];
            Current = current;
            queue.RemoveAt(0);
            Visible = true;
            Hovered = current.Yes;
            ForceFocus = true;
            EditorCore.SetActive(EditorCore.NagId);
            EditorCore.Redraw = true;
        }
        else
        {
            ForceFocus = false;
            Current = null;
            EditorCore.RestoreActive();
            Visible = false;
        }
    }

    public void ChangeHovered(int i)
    {
        if (i != Hovered)
        {
            Hovered = i;
            EditorCore.Redraw = true;
        }
    }

    public void PreviousEntry()
    {
        if (Current is not { } current)
            return;
        var hover = Hovered != 0 ? Hovered : 1;
        ChangeHovered(hover == 1 ? current.Options.Count : hover - 1);
    }

    public void NextEntry()
    {
        if (Current is not { } current)
            return;
        var hover = Hovered != 0 ? Hovered : 1;
        ChangeHovered(hover == current.Options.Count ? 1 : hover + 1);
    }

    public void SelectYes()
    {
        if (Current is not { } current)
            return;
        ChangeHovered(current.Yes);
        Select();
    }

    public void SelectNo()
    {
        if (Current is not { } current)
            return;
        ChangeHovered(current.No);
        Select();
    }

    public void Select()
    {
        if (Current is not { } r || Hovered < 1 || Hovered > r.Options.Count)
            return;
        var yes = Hovered == r.Yes;
        LastAnswer = r.Options[Hovered - 1];
        if (yes && r.Action == ActionDeleteView)
        {
            if (Paths.Remove(r.Path))
                EditorCore.Deleted.Add(r.View);
        }
        else if (yes && r.Action == ActionDeleteFile)
            _ = Paths.Remove(r.Path);
        Next();
    }

    public void OnTextInput(string text)
    {
        if (!Visible)
            return;
        var t = text.ToLowerAscii();
        if (t == "y")
            SelectYes();
        else if (t == "n")
            SelectNo();
    }

    public string Signature()
    {
        return $"{(Current is { } current ? current.Title : "")}|{Hovered}";
    }

    // Draws it at the top edge of a view that is w px wide
    public void Draw(DrawList list, float w)
    {
        if (Current is not { } current)
            return;
        var lh = list.Metrics.LineH;
        var lines = current.Message.SplitBy("\n");
        // A button is a line with half a line above and below, and its border
        var bh = 2 * lh + 2 * BorderWidth;
        var inside = Math.Max(lines.Count * lh, bh);
        var h = inside + 2 * Style.PaddingY;
        list.Rect(0, 0, w, h, Style.Nagbar);
        list.PushClip(Style.PaddingX, 0, w, h);
        var y = Style.PaddingY + (inside - lines.Count * lh) / 2;
        foreach (var line in lines)
        {
            _ = list.Text(line, Style.PaddingX, y, Style.NagbarText);
            y += lh;
        }
        // The answers, from the right
        var bx = w;
        var by = h - bh - Style.PaddingY;
        for (var i = current.Options.Count; i >= 1; i--)
        {
            var text = current.Options[i - 1];
            var bw = list.Metrics.Width(text) + 2 * BorderWidth + Style.PaddingX;
            bx = bx - bw - Style.PaddingX;
            var button = new Area(bx + BorderWidth, by + BorderWidth, bw - 2 * BorderWidth, bh - 2 * BorderWidth);
            list.Rect(bx, by, bw, bh, Style.NagbarText);
            list.Rect(button.X, button.Y, button.W, button.H, Style.Nagbar);
            if (i == Hovered)
                list.Rect(button.X + UnderlineMargin, button.Y + button.H - UnderlineMargin - UnderlineWidth, button.W - 2 * UnderlineMargin, UnderlineWidth, Style.NagbarText);
            _ = list.TextIn(button, text, Style.NagbarText, Align.Center);
        }
        list.PopClip();
    }
}
