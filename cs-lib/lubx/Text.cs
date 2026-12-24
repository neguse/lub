namespace Lubx;

using Lub;
using TinySystem;

/// 決まった大きさの文字を `SpriteBatch` で描く。
///
/// ```
/// Text font = new Text { Key = "font", Path = "data/font.ttf", Px = 16 };
/// ```
///
/// font を読めるまでは何も描かず、幅や高さは 0。font を書き換えると、次の frame から新しい font になる。
/// 使った文字だけを font から画像にして、覚えておく。
/// 位置は `SpriteBatch` と同じ画面の px で、y は baseline。
/// font に無い文字は飛ばす。別の font で補うなら、ゲームが文字ごとに Text を選ぶ。
/// 折り返しはしない。
class Text
{
    /// 資源の key の始まり。
    public required string Key;
    /// font の file。
    public required string Path;
    /// 1 em の px。
    public required float Px;
    /// 文字の画像を置く広さ。一辺の px。
    /// 足りないと、入らない文字は描かない。
    public int AtlasSize = 256;

    // A new glyph sends its page to the GPU again, so a page is not made larger than this
    const int MaxPageSize = 256;
    List<TextPage> pages = [];
    Dictionary<int, TextGlyph> glyphs = [];
    // The characters that the font does not have, or that found no place
    HashSet<int> missing = [];
    // The space between two characters (em), by the pair
    Dictionary<TextPair, float> kerns = [];
    // The font and the size that all of this was made from. metrics is null when the file is no font.
    int version = 0;
    float madePx = 0;
    FontMetrics? metrics = null;

    /// font を読めたか。
    public bool Ready() => Load() != null;

    /// baseline から上の端まで (px、正)。
    public float Ascent() => Metrics().Ascent * Px;

    /// baseline から下の端まで (px、負)。
    public float Descent() => Metrics().Descent * Px;

    /// 次の行の baseline まで (px)。
    public float LineHeight()
    {
        var m = Metrics();
        return (m.Ascent - m.Descent + m.LineGap) * Px;
    }

    /// 1 行の幅 (px)。
    public float Width(string s, float scale = 1)
    {
        if (Load() is not { } font) return 0;
        var width = 0f;
        int? before = null;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            var cp = s.CodeAt(at);
            if (Find(font, cp) is not { } glyph) continue;
            width += Kern(font, before, cp);
            width += glyph.Advance;
            before = cp;
        }
        return width * scale;
    }

    /// 1 行を描く。(x, y) は baseline の左端。
    public void Draw(SpriteBatch batch, string s, float x, float y, Color? tint = null, float scale = 1)
    {
        if (Load() is not { } font) return;
        var pen = x;
        int? before = null;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            var cp = s.CodeAt(at);
            if (Find(font, cp) is not { } glyph) continue;
            pen += Kern(font, before, cp) * scale;
            Put(batch, glyph, pen, y, tint, scale);
            pen += glyph.Advance * scale;
            before = cp;
        }
    }

    /// 文字を 1 つ描く。cp は文字の番号 (Unicode のコードポイント)。
    /// 同じ幅で数字を並べるときのように、置く場所を自分で決めるのに使う。
    public void DrawGlyph(SpriteBatch batch, int cp, float x, float y, Color? tint = null)
    {
        if (Load() is { } font && Find(font, cp) is { } glyph) Put(batch, glyph, x, y, tint, 1);
    }

    /// 次の文字までの幅 (px)。font に無い文字なら 0。
    public float GlyphAdvance(int cp) => Load() is { } font && Find(font, cp) is { } glyph ? glyph.Advance : 0;

    /// 文字の画像を宣言する。
    /// 描かない frame が続くときに呼んでおくと、次に描く frame で GPU に送り直さない。
    public void Ensure()
    {
        if (!Ready()) return;
        foreach (var page in pages) page.Atlas.Ensure();
    }

    // The font, while it is there. Its bytes are good only for this frame.
    Bytes? Load()
    {
        var file = Io.LoadBytes(Path);
        if (file.Data is { } found && (file.Version != version || Px != madePx)) StartOver(found, file.Version);
        Assets.Tell(Path, file.Data != null && metrics == null ? "it is no TrueType font" : file.Error);
        return metrics == null ? null : file.Data;
    }

    // Drops what was made from another font, or for another size.
    void StartOver(Bytes font, int fontVersion)
    {
        version = fontVersion;
        madePx = Px;
        metrics = Font.Metrics(font);
        glyphs = [];
        missing = [];
        kerns = [];
        pages = [TextPage.Make(Key, Math.Min(AtlasSize, MaxPageSize))];
    }

    FontMetrics Metrics() => Ready() && metrics is { } known ? known : new FontMetrics(0, 0, 0);

    static void Put(SpriteBatch batch, TextGlyph glyph, float x, float y, Color? tint, float scale)
    {
        var src = glyph.Src;
        if (src.W == 0) return;
        batch.Quad(glyph.Page.Atlas, src,
            x + glyph.OffsetX * scale, y + glyph.OffsetY * scale, src.W * scale, src.H * scale, tint);
    }

    float Kern(Bytes font, int? before, int cp)
    {
        if (before is not { } left) return 0;
        var pair = new TextPair(left, cp);
        if (kerns.GetOrNull(pair) is { } known) return known * Px;
        var kern = Font.Kern(font, left, cp);
        kerns[pair] = kern;
        return kern * Px;
    }

    TextGlyph? Find(Bytes font, int cp)
    {
        if (glyphs.GetOrNull(cp) is { } known) return known;
        if (missing.Contains(cp)) return null;
        if (Render(font, cp) is not { } glyph)
        {
            missing.Add(cp);
            return null;
        }
        glyphs[cp] = glyph;
        return glyph;
    }

    TextGlyph? Render(Bytes font, int cp)
    {
        if (Font.Glyph(font, cp, Px) is not { } image) return null;
        var page = pages[pages.Count - 1];
        var src = page.Add(image);
        var perSide = AtlasSize / page.Size;
        if (src == null && pages.Count < perSide * perSide)
        {
            page = TextPage.Make($"{Key}_{pages.Count}", page.Size);
            src = page.Add(image);
            if (src != null) pages.Add(page);
        }
        if (src is not { } place)
        {
            Console.WriteLine($"lubx.Text: atlas full, glyph dropped: {cp}");
            return null;
        }
        return new TextGlyph
        {
            Page = page,
            Src = place,
            OffsetX = image.OffsetX,
            OffsetY = image.OffsetY,
            Advance = image.Advance,
        };
    }
}

/// 文字 1 つの画像と、置き方。
class TextGlyph
{
    public required TextPage Page;
    /// Page の中の範囲。空白では大きさが 0。
    public required Rect Src;
    /// baseline の左端から、画像の左上まで (px)。
    public required int OffsetX;
    public required int OffsetY;
    /// 次の文字までの幅 (px)。
    public required float Advance;
}

/// 続いた 2 つの文字。
record struct TextPair(int Left, int Right);

/// 文字の画像を並べた 1 枚。左上から右へ、行を変えながら詰める。
class TextPage
{
    public required Atlas Atlas;
    public required int Size;
    /// Rgba8 の画素。
    public required List<byte> Pixels;

    // Where the next glyph goes. A pixel is left free between the glyphs.
    int penX = 1;
    int penY = 1;
    int rowH = 0;

    public static TextPage Make(string key, int size)
    {
        var pixels = Lists.Repeat((byte)0, size * size * 4);
        var atlas = new Atlas { Key = key };
        atlas.SetPixels(size, size, pixels);
        return new TextPage { Atlas = atlas, Size = size, Pixels = pixels };
    }

    /// 文字の画像を置き、置いた範囲を返す。
    /// もう入らなければ null。
    public Rect? Add(GlyphBitmap image)
    {
        if (image.Width == 0 || image.Height == 0) return new Rect(0, 0, 0, 0);
        if (penX + image.Width + 1 > Size)
        {
            penX = 1;
            penY += rowH + 1;
            rowH = 0;
        }
        if (penX + image.Width + 1 > Size || penY + image.Height + 1 > Size) return null;
        var place = new Rect(penX, penY, image.Width, image.Height);
        for (var y = 0; y < place.H; y++)
        {
            for (var x = 0; x < place.W; x++)
            {
                var at = ((place.Y + y) * Size + place.X + x) * 4;
                Pixels[at] = 255;
                Pixels[at + 1] = 255;
                Pixels[at + 2] = 255;
                Pixels[at + 3] = image.Coverage[y * place.W + x];
            }
        }
        penX += place.W + 1;
        rowH = Math.Max(rowH, place.H);
        Atlas.SetPixels(Size, Size, Pixels);
        return place;
    }
}
