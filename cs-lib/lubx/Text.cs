namespace Lubx;

using Lub;
using TinySystem;

/// 決まった大きさの文字を `SpriteBatch` で描く。
/// 使った文字だけを font から画像にして、覚えておく。
/// 位置は `SpriteBatch` と同じ画面の px で、y は baseline。
/// font に無い文字は飛ばす。別の font で補うなら、ゲームが文字ごとに Text を選ぶ。
/// 折り返しはしない。
class Text
{
    /// 1 em の px。
    public required float Px;
    /// baseline から上の端まで (px、正)。
    public required float Ascent;
    /// baseline から下の端まで (px、負)。
    public required float Descent;
    /// 次の行の baseline まで (px)。
    public required float LineHeight;

    /// 資源の key の始まり。
    public required string Key;
    /// font の file。
    public required string TtfPath;
    /// 文字の画像を置く広さ。一辺の px。
    public required int AtlasSize;

    // A new glyph sends its page to the GPU again, so a page is not made larger than this
    const int maxPageSize = 256;
    List<TextPage> pages = [];
    // null for a character that the font does not have, or that found no place
    Dictionary<int, TextGlyph?> glyphs = [];
    // The space between two characters (em), by the pair
    Dictionary<TextPair, float> kerns = [];

    /// ttfPath の font から作る。font は、もう読めていなければならない。
    /// atlasSize は文字の画像を置く広さで、一辺の px。足りないと、入らない文字は描かない。
    public static Text Make(string key, string ttfPath, float px, int atlasSize = 256)
    {
        var metrics = Font.Metrics(LoadFont(ttfPath));
        return new Text
        {
            Px = px,
            Ascent = metrics.Ascent * px,
            Descent = metrics.Descent * px,
            LineHeight = (metrics.Ascent - metrics.Descent + metrics.LineGap) * px,
            Key = key,
            TtfPath = ttfPath,
            AtlasSize = atlasSize,
            pages = [TextPage.Make(key, Math.Min(atlasSize, maxPageSize))],
        };
    }

    // Bytes are good only for the frame, so the font is asked for each time.
    static Bytes LoadFont(string path) =>
        Io.LoadBytes(path).Data ?? throw new Exception($"the font {path} is not loaded");

    /// 1 行の幅 (px)。
    public float Width(string s, float scale = 1)
    {
        var width = 0f;
        int? before = null;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            var cp = s.CodeAt(at);
            if (Find(cp) is not { } glyph) continue;
            width += Kern(before, cp);
            width += glyph.Advance;
            before = cp;
        }
        return width * scale;
    }

    /// 1 行を描く。(x, y) は baseline の左端。
    public void Draw(SpriteBatch batch, string s, float x, float y, Color? tint = null, float scale = 1)
    {
        var pen = x;
        int? before = null;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            var cp = s.CodeAt(at);
            if (Find(cp) is not { } glyph) continue;
            pen += Kern(before, cp) * scale;
            Put(batch, glyph, pen, y, tint, scale);
            pen += glyph.Advance * scale;
            before = cp;
        }
    }

    /// 文字を 1 つ描き、次の文字までの幅 (px) を返す。cp は文字の番号 (Unicode のコードポイント)。
    /// font に無い文字なら、描かずに 0。
    /// 同じ幅で数字を並べるときのように、置く場所を自分で決めるのに使う。
    public float DrawGlyph(SpriteBatch batch, int cp, float x, float y, Color? tint = null)
    {
        if (Find(cp) is not { } glyph) return 0;
        Put(batch, glyph, x, y, tint, 1);
        return glyph.Advance;
    }

    /// 次の文字までの幅 (px)。font に無い文字なら 0。
    public float GlyphAdvance(int cp) => Find(cp) is { } glyph ? glyph.Advance : 0;

    /// 文字の画像を宣言する。
    /// 描かない frame が続くときに呼んでおくと、次に描く frame で GPU に送り直さない。
    public void Ensure()
    {
        foreach (var page in pages) _ = page.Atlas.Ensure();
    }

    static void Put(SpriteBatch batch, TextGlyph glyph, float x, float y, Color? tint, float scale)
    {
        var src = glyph.Src;
        if (src.W == 0) return;
        batch.Quad(glyph.Page.Atlas, src,
            x + glyph.OffsetX * scale, y + glyph.OffsetY * scale, src.W * scale, src.H * scale, tint);
    }

    float Kern(int? before, int cp)
    {
        if (before is not { } left) return 0;
        var pair = new TextPair(left, cp);
        var kern = kerns.GetOrNull(pair) ?? Font.Kern(LoadFont(TtfPath), left, cp);
        kerns[pair] = kern;
        return kern * Px;
    }

    TextGlyph? Find(int cp)
    {
        if (!glyphs.ContainsKey(cp)) glyphs[cp] = Render(cp);
        return glyphs[cp];
    }

    TextGlyph? Render(int cp)
    {
        if (Font.Glyph(LoadFont(TtfPath), cp, Px) is not { } image) return null;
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
        return new TextPage { Atlas = Atlas.FromPixels(key, size, size, pixels), Size = size, Pixels = pixels };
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
        Atlas.UpdatePixels(Pixels);
        return place;
    }
}
