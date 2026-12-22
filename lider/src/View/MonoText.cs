// Monospace text rendering.
// Draws one character at a time with lubx's Text (glyph atlas) and places it in fixed-width columns (columns line up even if the font is not monospace).
// Full-width characters take 2 columns.
using Lub;
using Lubx;

namespace LiderCore;

class MonoText
{
    public required Text Glyphs;
    // Column width and line height are in logical px. Glyphs are built with 1 logical px as Density pixels
    public required float CellW;
    public required float LineH;
    public required int Density;
    // Increases each time a character is drawn for the first time.
    // The glyph atlas reaches the GPU after the frame it was drawn in, so textures drawn with it are redrawn on the next frame
    public int Version = 0;
    // Drawn characters (codepoints) and their advance widths in the font
    Dictionary<int, float> seen = [];
    // One-character strings drawn when the density is not 1 (codepoint → string; not recreated every frame)
    Dictionary<int, string> chars = [];

    public static MonoText Make(string key, string ttfPath, float px, int density = 1)
    {
        // The atlas is 1024 px square so it is enough even for code containing kanji (about 3000 characters at 15 px)
        var glyphs = Text.Make(key, ttfPath, px * density, 1024 * density);
        var monoText = new MonoText
        {
            Density = density,
            Glyphs = glyphs,
            // Width of digits (digits are usually uniform even in a non-monospace font)
        CellW = glyphs.Width("0") / density,
            // Line height is rounded to an integer number of logical px, independent of density (if the font's line height is fractional, line bands do not land on pixel boundaries and changed lines alone cannot be redrawn)
        LineH = Math.Round(glyphs.LineHeight / density),
        };
        // Printable ASCII is put in the atlas up front (so typed letters, digits, and symbols do not cause every drawn texture to be redrawn)
        for (var cp = 33; cp < 127; cp++)
            monoText.seen[cp] = glyphs.GlyphAdvance(cp) / density;
        return monoText;
    }

    // Snap to the pixel grid (so glyph bitmaps are not blurred by linear interpolation)
    float Snap(float v)
    {
        return Math.Floor(v * Density + 0.5f) / Density;
    }

    // (x, y) is the top left of the line.
    // Places one character (codepoint) in the middle of 2 columns if full-width, otherwise of 1 column (Utf8.CellWidth).
    // Characters whose column's left edge is left of minX or whose right edge is right of maxX are not drawn (clipping)
    public void Draw(SpriteBatch batch, string s, float x, float y, Color color, float minX = -1e9f, float maxX = 1e9f)
    {
        var baseline = y + Glyphs.Ascent / Density;
        var cell = 0;
        var at = 0;
        while (at < Utf8.Bytes(s))
        {
            // ASCII is 1 byte per column (no UTF-8 decoding)
            int cp = Utf8.At(s, at);
            var n = 1;
            var cells = 1;
            if (cp >= 128)
            {
                n = Utf8.RuneBytes(Utf8.At(s, at));
                cp = Utf8.CodeAt(s, at);
                cells = Utf8.CellWidth(cp);
            }
            var left = x + cell * CellW;
            if (cp != ' ' && left >= minX && left + cells * CellW <= maxX)
            {
                var wOrNull = seen.GetOrNull(cp);
                if (wOrNull == null)
                {
                    var wNow = Glyphs.GlyphAdvance(cp) / Density;
                    wOrNull = wNow;
                    seen[cp] = wNow;
                    Version++;
                }
                var w = wOrNull ?? throw new Exception("no w");
                var gx = left + (cells * CellW - w) * 0.5f;
                if (Density == 1)
                    _ = Glyphs.DrawGlyph(batch, cp, gx, baseline, color);
                else
                {
                    var oneOrNull = chars.GetOrNull(cp);
                    if (oneOrNull == null)
                    {
                        var oneNow = Utf8.Sub(s, at, n);
                        oneOrNull = oneNow;
                        chars[cp] = oneNow;
                    }
                    var one = oneOrNull ?? throw new Exception("no one");
                    Glyphs.Draw(batch, one, Snap(gx), Snap(baseline), color, 1.0f / Density);
                }
            }
            at += n;
            cell += cells;
        }
    }
}
