namespace Lubx;

using Lub;
using TinySystem;

/// 文字の輪郭を mesh にして描く。
///
/// ```
/// MeshText title = new MeshText { Key = "title", Path = "data/font.ttf", LogicalW = 640, LogicalH = 360 };
/// ```
///
/// font を読めるまでは何も描かず、幅は 0。font を書き換えると、次の frame から新しい font になる。
/// いくら大きくしても縁がなめらかなので、題名のような大きい文字に使う。小さい文字は `Text` のほうが速い。
/// 位置は LogicalW × LogicalH の画面の px で、左上が原点、y は下。size は 1 em の px。
/// pass の中で描く。
class MeshText
{
    /// 資源の key の始まり。
    public required string Key;
    /// font の file。
    public required string Path;
    public required int LogicalW;
    public required int LogicalH;

    Dictionary<int, MeshTextGlyph> glyphs = [];
    // The font that the glyphs were made from
    int version = 0;
    bool isFont = false;

    /// font を読めたか。
    public bool Ready() => Load() != null;

    /// 文字を 1 つ描く。cp は文字の番号 (Unicode のコードポイント)。
    /// (x, y) は baseline の左端で、centered なら文字の真ん中。
    /// angle (ラジアン) だけ右に回す。
    public void Glyph(
        int cp, float x, float y, float size, float angle = 0, Color? tint = null, bool centered = false)
    {
        if (Load() is not { } font || Find(font, cp) is not { } glyph || glyph.Verts is not { } verts || glyph.Indices is not { } indices) return;
        var outline = new GpuList<Vec2>(verts, glyph.Outline.Count, false, glyph.Outline);
        var triangles = new GpuList<int>(indices, glyph.IndexCount, false, glyph.Triangles);
        var center = centered ? glyph.Center : Vec2.Zero;
        var (at, screen, color) = (new Vec2(x, y), new Vec2(LogicalW, LogicalH), tint ?? Color.White);
        var options = new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = Blends.Alpha };
        // The color goes by way of the corners, so that a glyph sends only one row of numbers to the GPU and not one for the pixels too
        Gpu.Draw(glyph.IndexCount, (i, k) => CornerOf(outline.At(i) - center, at, size, angle, screen, color), passed => passed, options, order: triangles);
    }

    // point is in em from the point that goes to `at`, with y up.
    static Corner<Color> CornerOf(Vec2 point, Vec2 at, float size, float angle, Vec2 screen, Color color)
    {
        var local = point * size;
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        var (x, y) = (at.X + (local.X * cos + local.Y * sin), at.Y - (local.Y * cos - local.X * sin));
        return new Corner<Color>(new Vec4(x / screen.X * 2 - 1, 1 - y / screen.Y * 2, 0, 1), color);
    }

    /// s の最初の文字を描く。引数は `Glyph` と同じ。
    public void Char(
        string s, float x, float y, float size, float angle = 0, Color? tint = null, bool centered = false)
    {
        if (s != "") Glyph(s.CodeAt(0), x, y, size, angle, tint, centered);
    }

    /// 1 行を描く。(x, baselineY) は baseline の左端。
    public void Text(string s, float x, float baselineY, float size, Color? tint = null)
    {
        if (Load() is not { } font) return;
        var pen = x;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            var cp = s.CodeAt(at);
            if (Find(font, cp) is not { } glyph) continue;
            Glyph(cp, pen, baselineY, size, 0, tint);
            pen += glyph.Advance * size;
        }
    }

    /// 1 行を、cx が真ん中になるように描く。
    public void TextCentered(string s, float cx, float baselineY, float size, Color? tint = null)
    {
        Text(s, cx - Width(s, size) * 0.5f, baselineY, size, tint);
    }

    /// 1 行の幅 (px)。
    public float Width(string s, float size)
    {
        if (Load() is not { } font) return 0;
        var width = 0f;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
        {
            if (Find(font, s.CodeAt(at)) is { } glyph) width += glyph.Advance;
        }
        return width * size;
    }

    // The font, while it is there. Its bytes are good only for this frame.
    Bytes? Load()
    {
        var file = Io.LoadBytes(Path);
        if (file.Data is { } found && file.Version != version)
        {
            version = file.Version;
            isFont = Font.Metrics(found) != null;
            glyphs = [];
        }
        Assets.Tell(Path, file.Data != null && !isFont ? "it is no TrueType font" : file.Error);
        return isFont ? file.Data : null;
    }

    // The glyph with its buffers declared for this frame. null for a character that the font does not have.
    MeshTextGlyph? Find(Bytes font, int cp)
    {
        if ((glyphs.GetOrNull(cp) ?? Make(font, cp)) is not { } glyph) return null;
        glyphs[cp] = glyph;
        if (glyph.IndexCount == 0) return glyph;
        glyph.Verts = Gfx.UseBuffer($"{Key}/v:{cp}", glyph.Outline, version);
        glyph.Indices = Gfx.UseIndices($"{Key}/i:{cp}", glyph.Triangles, version);
        return glyph;
    }

    static MeshTextGlyph? Make(Bytes font, int cp)
    {
        if (Font.GlyphMesh(font, cp) is not { } made) return null;
        var glyph = new MeshTextGlyph { Advance = made.Advance };
        if (made.Mesh.Positions.Count == 0) return glyph;
        var min = new Vec2(1e9f, 1e9f);
        var max = new Vec2(-1e9f, -1e9f);
        foreach (var position in made.Mesh.Positions)
        {
            var p = new Vec2(position.X, position.Y);
            glyph.Outline.Add(p);
            min = min.Min(p);
            max = max.Max(p);
        }
        glyph.Triangles = made.Mesh.Indices;
        glyph.IndexCount = made.Mesh.Indices.Count;
        glyph.Center = (min + max) * 0.5f;
        return glyph;
    }
}

/// `MeshText` が作った文字。空白は Advance だけで、三角形が無い。
class MeshTextGlyph
{
    /// 次の文字までの幅 (em)。
    public required float Advance;
    /// 文字を囲む長方形の真ん中 (em)。
    public Vec2 Center = Vec2.Zero;
    public List<Vec2> Outline = [];
    public List<int> Triangles = [];
    public int IndexCount = 0;
    /// この frame に宣言した buffer。
    public BufferRef? Verts = null;
    public BufferRef? Indices = null;
}
