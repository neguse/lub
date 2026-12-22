// Title band: tabs and name from the left, marks at the right end (close mark etc.).
// Used for window titles and screen name tags.
using Lub;
using Lubx;
using LiderCore;

class TitleView
{
    // Close mark
    public const string Close = "×";

    public required string Key;
    public required SpriteBatch Batch;
    DeclareGap gap = new DeclareGap { };
    // Names of the tabs to lay out, and the shown tab (empty for bands without tabs)
    public List<string> Tabs = [];
    public int Tab = 0;
    // Name shown after the tabs
    public string Label = "";
    // Marks laid out from the right end to the left (each takes a width equal to the band height)
    public List<string> Marks = [];
    // Mark being pointed at (-1 if none)
    public int Lit = -1;
    // Whether it has focus
    public bool Focused = false;
    // Band width (px)
    public int PxW = 1;
    public TextureRef? Texture = null;
    string drawn = "";
    // Left ends and widths of the last drawn tabs (px)
    List<float> tabX = [];
    List<float> tabW = [];

    public static TitleView Make(string key)
    {
        return new TitleView
        {
            Key = key,
            Batch = new SpriteBatch { Key = key, LogicalW = 1, LogicalH = PanelView.TitlePx },
        };
    }

    // Mark at a horizontal position in the band (0..1) ("" if none)
    public string MarkAt(float u)
    {
        var i = MarkIndexAt(u);
        return i >= 0 ? Marks[i] : "";
    }

    public int MarkIndexAt(float u)
    {
        var fromRight = (1 - u) * PxW / PanelView.TitlePx;
        return fromRight >= 0 && fromRight < Marks.Count ? (int)fromRight : -1;
    }

    // Horizontal position in the band (0..1) of the middle of mark
    public float MarkU(string mark)
    {
        return 1 - ((Marks.IndexOrNull(item => item == mark) ?? -1) + 0.5f) * PanelView.TitlePx / PxW;
    }

    // Left end of the i-th tab (px; 0 before drawing)
    public float TabX(int i)
    {
        return i < tabX.Count ? tabX[i] : 0;
    }

    // Tab at a horizontal position in the band (0..1) (-1 if none)
    public int TabAt(float u)
    {
        var x = u * PxW;
        for (var i = 0; i < tabX.Count; i++)
            if (x >= tabX[i] && x < tabX[i] + tabW[i])
                return i;
        return -1;
    }

    // Declares the texture and redraws if the content changed (call outside the pass to the display)
    public void Prepare(MonoText text)
    {
        if (gap.Lapsed())
            drawn = "";
        var density = text.Density;
        Batch.LogicalW = PxW;
        Texture = Assets.RenderTarget($"{Key}_tex", PxW * density, PanelView.TitlePx * density, GfxPixelFormat.Rgba8);
        _ = Batch.Ensure();
        text.Glyphs.Ensure();
        // TODO(tcs): a long text with values in it: is a list of its parts the best way to write it?
        // TODO(tcs): give this list a name: [ … ] needs a place with a type
        var state = [
            Label,
            "\n",
            Tabs.Join("\n"),
            "\n",
            Marks.Join("\n"),
            "\n",
            $"{Tab}",
            $"{Focused}",
            $"{Lit}",
            $"{PxW}",
            "x",
            $"{density}",
            $"{text.Version}",
        ].Join("");
        if (Texture == null || state == drawn)
            return;
        drawn = state;
        Gfx.BeginPass(new PassOptions { Target = Texture, ClearColor = new Color(0, 0, 0, 0) });
        Batch.Begin();
        var ink = Focused ? Theme.Ink : Theme.Muted;
        var y = (PanelView.TitlePx - text.LineH) * 0.5f;
        var side = PanelView.TitlePx;
        var right = PxW - side * Marks.Count;
        // SpriteBatch draws in the order atlases are first used, so fill first (transparent) even when nothing is pointed at
        Batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        // Background of the pointed mark: red for the close mark, the accent color for others
        if (Lit >= 0 && Lit < Marks.Count)
            Batch.Rect(PxW - side * (Lit + 1) + 3, 3, side - 6, side - 6,
                Marks[Lit] == Close ? new Color(0.9f, 0.3f, 0.35f, 1) : new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.8f));
        // Tabs lay out their names, and only the shown tab gets a brighter background. The name follows after them
        tabX.Clear();
        tabW.Clear();
        var x = 4.0f;
        for (var i = 0; i < Tabs.Count; i++)
        {
            var label = Tabs[i];
            var w = (Cells.Before(label, label.ByteCount()) + 2) * text.CellW;
            tabX.Add(x);
            tabW.Add(w);
            Batch.Rect(x, 3, w, side - 6, i == Tab ? Theme.TabCurrent : new Color(0, 0, 0, 0));
            text.Draw(Batch, label, x + text.CellW, y, i == Tab ? ink : Theme.Muted, 0, right);
            x += w + 2;
        }
        if (Label != "")
            text.Draw(Batch, Label, x + text.CellW, y, ink, 0, right);
        for (var i = 0; i < Marks.Count; i++)
        {
            var cells = Cells.Before(Marks[i], Marks[i].ByteCount());
            text.Draw(Batch, Marks[i], PxW - side * (i + 0.5f) - cells * text.CellW * 0.5f, y, ink);
        }
        Batch.Flush();
        Gfx.EndPass();
    }
}
