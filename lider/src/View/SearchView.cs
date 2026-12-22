// Search (Search) board: shows the typed text and the candidates one per line. Placed in front of the panels.
using Lub;
using Lubx;

namespace LiderCore;

class SearchView
{
    const int RowH = 26;
    const int Pad = 8;
    const int PxW = PanelView.BasePxW;
    const int PxH = (Search.MaxResults + 1) * RowH + Pad * 2;
    public const float W = PanelView.BaseW;
    const float H = W * PxH / PxW;
    const float R = Space.R - 0.2f;

    SpriteBatch batch = new SpriteBatch { Key = "lider_search", LogicalW = PxW, LogicalH = PxH };
    TextureRef? texture = null;
    string drawn = "";
    DeclareGap gap = new DeclareGap { };
    // Number of lines used (typed text and candidates)
    int rows = 1;

    // Declares the texture and redraws if the content changed (call outside the pass to the display)
    public void Prepare(Search search, MonoText text)
    {
        _ = batch.Ensure();
        text.Glyphs.Ensure();
        texture = Assets.RenderTarget("lider_search", PxW * text.Density, PxH * text.Density, GfxPixelFormat.Rgba8);
        if (gap.Lapsed())
            drawn = "";
        rows = search.Results.Count + 1;
        // TODO(tcs): a long text with values in it: is a list of its parts the best way to write it?
        // TODO(tcs): give this list a name: [ … ] needs a place with a type
        var key = [
            search.Query,
            "\n",
            search.Prompt,
            "\n",
            $"{search.Selected}",
            "\n",
            $"{text.Version}",
            "\n",
            $"{text.Density}",
        ].Join("");
        foreach (var item in search.Results)
            key = $"{key}{item.Text}{(item.Dirty ? " *" : "")}\t{item.Where}\n";
        if (texture == null || key == drawn)
            return;
        drawn = key;
        Gfx.BeginPass(new PassOptions { Target = texture, ClearColor = new Color(0, 0, 0, 0) });
        batch.Begin();
        // SpriteBatch draws in the order atlases are first used, so fill before the text
        batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        var ink = Theme.Ink;
        var dim = Theme.Muted;
        var top = (RowH - text.LineH) * 0.5f;
        text.Draw(batch, ">", Pad * 2, Pad + top, Theme.Accent);
        text.Draw(batch, $"{search.Query}_", Pad * 2 + text.CellW * 2, Pad + top, ink);
        // For input that asks the user to type text, show what to type on the right
        var asking = Cells.Before(search.Prompt, search.Prompt.ByteCount());
        if (asking > 0)
            text.Draw(batch, search.Prompt, PxW - Pad * 2 - asking * text.CellW, Pad + top, dim);
        for (var i = 0; i < search.Results.Count; i++)
        {
            var item = search.Results[i];
            var y = Pad + (i + 1) * RowH;
            if (i == search.Selected)
                batch.Rect(Pad, y + 1, PxW - Pad * 2, RowH - 2, Theme.Selected);
            text.Draw(batch, item.Dirty ? $"{item.Text} *" : item.Text, Pad * 2, y + top, ink, 0, PxW - Pad);
            var cells = Cells.Before(item.Where, item.Where.ByteCount());
            if (cells > 0)
                text.Draw(batch, item.Where, PxW - Pad * 2 - cells * text.CellW, y + top, dim);
        }
        batch.Flush();
        Gfx.EndPass();
    }

    // Height with the current number of lines
    public float Height(float scale)
    {
        return H * ((float)(rows * RowH + Pad * 2) / PxH) * scale;
    }

    // Whether ray hits the board placed with the middle of its top edge at (angle, top)
    public bool Hit(Ray ray, float angle, float top, float scale)
    {
        var k = R / Space.R;
        var h = Height(scale);
        return Space.HitCurved(ray, angle, (top - h * 0.5f) * k, R, W * scale * k, h * k) != null;
    }

    // Drawn with the middle of the top edge at cylinder (angle, top)
    public void Draw(Mat4 vp, float angle, float top, float scale)
    {
        if (texture is not { } t)
            return;
        var k = R / Space.R;
        var used = (float)(rows * RowH + Pad * 2) / PxH;
        var h = H * used * scale;
        Theme.Plate(vp, Theme.Surface, angle, (top - h * 0.5f) * k, R + 0.003f, W * scale * k, h * k);
        Quad3d.Curved(vp, t, new Color(1, 1, 1), angle, (top - h * 0.5f) * k, R, W * scale * k, h * k, 0, used);
    }
}
