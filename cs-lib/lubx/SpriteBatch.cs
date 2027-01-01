namespace Lubx;

using Lub;
using TinySystem;

/// 2D の絵をまとめて描く。
///
/// ```
/// batch.Begin();
/// batch.Quad(atlas, src, x, y, w, h);
/// Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
/// batch.Flush();
/// Gfx.EndPass();
/// ```
///
/// 位置は LogicalW × LogicalH の画面の px で、左上が原点、y は下。window の大きさが違えば、引き伸ばして描く。
/// tint は絵の色に掛ける色で、null ならそのままの色。
/// 同じ Atlas の絵は 1 回の draw になる。重なりは呼んだ順ではなく、Atlas が `Begin` の後に初めて出た順で、同じ Atlas の中だけが呼んだ順。
/// 違う Atlas の絵を呼んだ順に重ねるには、重ねる順に `Begin` から `Flush` までを分ける。
class SpriteBatch
{
    /// 絵 1 つが `Gfx.FrameData` で使う float の数 (Instanced のとき)。
    public const int InstanceStride = 14;

    // The two triangles of a sprite, by its corners: top left, top right, bottom left, bottom right
    static readonly List<int> Triangles = [0, 1, 2, 1, 3, 2];

    const int DiscSize = 64;
    static readonly Atlas White = new Atlas { Key = "lubx_white" };
    static readonly Atlas Ball = new Atlas { Key = "lubx_disc" };

    /// 資源の key の始まり。
    public required string Key;
    public required int LogicalW;
    public required int LogicalH;
    /// true なら絵ごとに 1 組の値を送り、false なら頂点を 6 個送る。見え方は同じ。
    public bool Instanced = true;
    /// target にある絵への重ね方。
    /// null なら混ぜずに上書きする。
    public Blend? Blend = Blends.Alpha;

    Dictionary<string, SpriteLayer> layers = [];
    // The layers that have something in them, in the order in which they are drawn
    List<SpriteLayer> order = [];
    // The layer of the last sprite, which mostly takes the next one too
    SpriteLayer? last = null;

    /// 描かない frame が続くときに呼ぶ。
    /// 何もしない。絵を描く関数は、描く frame に GPU へ渡る。
    public void Ensure()
    {
    }

    /// 絵を集め始める。前に集めたものは捨てる。
    public void Begin()
    {
        foreach (var layer in order)
        {
            layer.Sprites.Clear();
            layer.Vertices.Clear();
            layer.Open = false;
        }
        order.Clear();
        last = null;
    }

    /// atlas の src の範囲を、(x, y) が左上になるように置く。
    public void Quad(Atlas atlas, Rect src, float x, float y, float w, float h, Color? tint = null)
    {
        Put(atlas, src, new Vec2(x + w * 0.5f, y + h * 0.5f), new Vec2(w, h), new Vec2(1, 0), tint ?? Color.White);
    }

    /// atlas の src の範囲を、(cx, cy) が真ん中になるように、radians だけ右に回して置く。
    public void Sprite(
        Atlas atlas, Rect src, float cx, float cy, float w, float h, float radians, Color? tint = null)
    {
        var rot = new Vec2(Math.Cos(radians), Math.Sin(radians));
        Put(atlas, src, new Vec2(cx, cy), new Vec2(w, h), rot, tint ?? Color.White);
    }

    /// `Sprite` に、角度の代わりに、絵の右の辺が向く方向を渡す。right の長さは 1。
    /// たくさんの絵を回すとき、方向を持っておけば、毎 frame cos と sin を求めなくてよい。
    public void SpriteFacing(
        Atlas atlas, Rect src, float cx, float cy, float w, float h, Vec2 right, Color? tint = null)
    {
        Put(atlas, src, new Vec2(cx, cy), new Vec2(w, h), right, tint ?? Color.White);
    }

    /// 1 色の長方形を、(x, y) が左上になるように置く。
    public void Rect(float x, float y, float w, float h, Color? tint = null)
    {
        Quad(WhiteAtlas(), new Rect(0, 0, 4, 4), x, y, w, h, tint);
    }

    /// 1 色の円を、(cx, cy) が真ん中になるように置く。r は半径。
    public void Disc(float cx, float cy, float r, Color? tint = null)
    {
        Sprite(DiscAtlas(), new Rect(0, 0, DiscSize, DiscSize), cx, cy, r * 2, r * 2, 0, tint);
    }

    /// 集めた絵を描く。pass の中で呼ぶ。
    public void Flush()
    {
        var options = new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = Blend };
        var screen = new Vec2(LogicalW, LogicalH);
        var triangles = new GpuList<int>(Gfx.UseIndices($"{Key}/quad", Triangles, 1), Triangles.Count, false, Triangles);
        foreach (var layer in order)
        {
            if (TextureOf(layer) is not { } texture) continue;
            var (sprites, vertices) = (layer.Sprites, layer.Vertices);
            if (Instanced) Gpu.Draw(Triangles.Count, (i, k) => CornerOf(sprites[k], i, screen), spot => ColorOf(spot, texture), options, many: sprites.Count, order: triangles);
            else Gpu.Draw(vertices.Count, (i, k) => Placed(vertices[i], screen), spot => ColorOf(spot, texture), options);
        }
    }

    // Corner i of a sprite, in the order that Triangles counts them in.
    static Corner<SpriteSpot> CornerOf(SpriteInstance sprite, int i, Vec2 screen)
    {
        var (isRight, isBottom) = (i == 1 || i == 3, i >= 2);
        var (x, y) = ((isRight ? 0.5f : -0.5f) * sprite.Size.X, (isBottom ? 0.5f : -0.5f) * sprite.Size.Y);
        var (cos, sin) = (sprite.Rot.X, sprite.Rot.Y);
        var uv = new Vec2(isRight ? sprite.Uv.Z : sprite.Uv.X, isBottom ? sprite.Uv.W : sprite.Uv.Y);
        return Placed(new SpriteVertex(sprite.Center + new Vec2(x * cos - y * sin, x * sin + y * cos), uv, sprite.Tint), screen);
    }

    static Corner<SpriteSpot> Placed(SpriteVertex vertex, Vec2 screen) => new Corner<SpriteSpot>(
        new Vec4(vertex.Position.X / screen.X * 2 - 1, 1 - vertex.Position.Y / screen.Y * 2, 0, 1), new SpriteSpot(vertex.Uv, vertex.Tint));

    // null where there is next to nothing to see.
    static Color? ColorOf(SpriteSpot spot, TextureRef texture)
    {
        var (there, tint) = (Gpu.Sample(texture, spot.Uv), spot.Tint);
        var alpha = there.A * tint.A;
        return alpha < 0.004f ? null : new Color(there.R * tint.R, there.G * tint.G, there.B * tint.B, alpha);
    }

    // Text may have added glyphs to the atlas after the layer was opened.
    static TextureRef? TextureOf(SpriteLayer layer)
    {
        if (layer.Atlas.Changed()) layer.Atlas.Ensure();
        return layer.Atlas.Texture;
    }

    // rot is the cosine and the sine of the angle.
    void Put(Atlas atlas, Rect src, Vec2 center, Vec2 size, Vec2 rot, Color tint)
    {
        if (LayerOf(atlas) is not { } layer) return;
        var u0 = (float)src.X / atlas.W;
        var v0 = (float)src.Y / atlas.H;
        var u1 = (float)(src.X + src.W) / atlas.W;
        var v1 = (float)(src.Y + src.H) / atlas.H;
        if (Instanced)
        {
            layer.Sprites.Add(new SpriteInstance(center, size, rot, new Vec4(u0, v0, u1, v1), tint));
            return;
        }
        var right = rot * (size.X * 0.5f);
        var down = new Vec2(-rot.Y, rot.X) * (size.Y * 0.5f);
        var topLeft = new SpriteVertex(center - right - down, new Vec2(u0, v0), tint);
        var topRight = new SpriteVertex(center + right - down, new Vec2(u1, v0), tint);
        var bottomRight = new SpriteVertex(center + right + down, new Vec2(u1, v1), tint);
        var bottomLeft = new SpriteVertex(center - right + down, new Vec2(u0, v1), tint);
        layer.Vertices.Add(topLeft);
        layer.Vertices.Add(topRight);
        layer.Vertices.Add(bottomRight);
        layer.Vertices.Add(topLeft);
        layer.Vertices.Add(bottomRight);
        layer.Vertices.Add(bottomLeft);
    }

    // null while the atlas is not loaded.
    SpriteLayer? LayerOf(Atlas atlas)
    {
        if (last is { } open && open.Atlas == atlas) return open;
        var layer = layers.GetOrNull(atlas.Key) ?? new SpriteLayer { Atlas = atlas };
        layers[atlas.Key] = layer;
        if (!layer.Open)
        {
            if (!atlas.Ready()) return null;
            layer.Atlas = atlas;
            layer.Open = true;
            order.Add(layer);
        }
        last = layer;
        return layer;
    }

    static Atlas WhiteAtlas()
    {
        if (White.W == 0) White.SetPixels(4, 4, Lists.Repeat((byte)255, 4 * 4 * 4));
        return White;
    }

    static Atlas DiscAtlas()
    {
        if (Ball.W > 0) return Ball;
        List<byte> pixels = [];
        for (var y = 0; y < DiscSize; y++)
        {
            for (var x = 0; x < DiscSize; x++)
            {
                var fromCenter = new Vec2((x + 0.5f) / DiscSize * 2 - 1, (y + 0.5f) / DiscSize * 2 - 1).Length();
                // The edge is one pixel wide
                var alpha = MathUtil.Saturate((1 - fromCenter) * DiscSize * 0.5f);
                pixels.Add(255);
                pixels.Add(255);
                pixels.Add(255);
                pixels.Add((byte)(int)(alpha * 255));
            }
        }
        Ball.SetPixels(DiscSize, DiscSize, pixels);
        return Ball;
    }
}

/// `SpriteBatch` が 1 つの Atlas から描くもの。
class SpriteLayer
{
    public required Atlas Atlas;
    public List<SpriteInstance> Sprites = [];
    public List<SpriteVertex> Vertices = [];
    /// `Begin` の後に、絵を 1 つでも置いたか。
    public bool Open = false;
}

/// 絵 1 つ。Rot は角度の cos と sin、Uv は Atlas の中の左上と右下。
record struct SpriteInstance(Vec2 Center, Vec2 Size, Vec2 Rot, Vec4 Uv, Color Tint);

/// 絵の角 1 つ。
record struct SpriteVertex(Vec2 Position, Vec2 Uv, Color Tint);

/// 絵の pixel が受け取るもの。Uv は Atlas の中の場所。
record struct SpriteSpot(Vec2 Uv, Color Tint);
