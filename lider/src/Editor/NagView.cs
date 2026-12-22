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
    float showHeight = 0;
    float targetHeight = 0;
    public float SizeX = 800;
    // The last chosen answer
    public string LastAnswer = "";

    public void Show(NagRequest request)
    {
        queue.Add(request);
        Next();
    }

    List<string> MessageLines()
    {
        List<string> lines = [];
        if (Current is { } current)
            foreach (var l in current.Message.SplitBy("\n"))
                lines.Add(l);
        return lines;
    }

    float MessageHeight()
    {
        return MessageLines().Count * DrawList.FontHeight();
    }

    float ButtonsHeight()
    {
        var lh = DrawList.FontHeight();
        return lh + 2 * BorderWidth + lh;
    }

    void Next()
    {
        if (queue.Count > 0)
        {
            var current = queue[0];
            Current = current;
            queue.RemoveAt(0);
            Visible = true;
            targetHeight = Math.Max(MessageHeight(), ButtonsHeight());
            Hovered = current.Yes;
            ForceFocus = true;
            EditorCore.SetActive(EditorCore.NagId);
            EditorCore.Redraw = true;
        }
        else
        {
            ForceFocus = false;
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

    public void Update()
    {
        if (!Visible && showHeight <= 0)
            return;
        if (Visible && EditorCore.Active == EditorCore.NagId && Current != null)
            showHeight = targetHeight + 2 * Style.PaddingY;
        else
        {
            showHeight = 0;
            Current = null;
        }
    }

    public string Signature()
    {
        return $"{(Current is { } current ? current.Title : "")}|{Hovered}";
    }

    // Drawn at the top edge of the window
    public void Draw(float w)
    {
        if ((!Visible && showHeight <= 0) || Current is not { } current)
            return;
        SizeX = w;
        float ox = 0;
        float oy = 0;
        DrawList.Rect(ox, oy, SizeX, showHeight, Style.Nagbar);
        ox += Style.PaddingX;
        DrawList.PushClip(ox, oy, SizeX, showHeight);
        if (queue.Count > 0)
        {
            ox = DrawList.DrawAligned(Style.Font, Style.NagbarText, $"[{queue.Count}]", 0, ox, oy, SizeX, showHeight);
            ox += Style.PaddingX;
        }
        var lh = DrawList.FontHeight();
        var lines = MessageLines();
        oy = oy + Style.PaddingY + (targetHeight - MessageHeight()) / 2;
        foreach (var line in lines)
        {
            _ = DrawList.DrawText(Style.Font, line, ox, oy, Style.NagbarText);
            oy += lh;
        }
        // Lays out the answer buttons from the right
        var bh = ButtonsHeight();
        var bx = SizeX;
        var by = showHeight - bh - Style.PaddingY;
        for (var i = current.Options.Count; i >= 1; i--)
        {
            var text = current.Options[i - 1];
            var bw = DrawList.Width(text) + 2 * BorderWidth + Style.PaddingX;
            bx = bx - bw - Style.PaddingX;
            var fw = bw - 2 * BorderWidth;
            var fh = bh - 2 * BorderWidth;
            var fx = bx + BorderWidth;
            var fy = by + BorderWidth;
            DrawList.Rect(bx, by, bw, bh, Style.NagbarText);
            DrawList.Rect(fx, fy, fw, fh, Style.Nagbar);
            if (i == Hovered)
                DrawList.Rect(fx + UnderlineMargin, fy + fh - UnderlineMargin - UnderlineWidth, fw - 2 * UnderlineMargin, UnderlineWidth, Style.NagbarText);
            _ = DrawList.DrawAligned(Style.Font, Style.NagbarText, text, 1, fx, fy, fw, fh);
        }
        DrawList.PopClip();
    }
}
