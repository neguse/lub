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
    public const int InstanceStride = 16;

    const string InstancedVs = """
        struct Uniforms { float4 params; };
        ConstantBuffer<Uniforms> u;
        struct Corner { float2 at; float2 uv; };
        struct Sprite { float2 pos; float2 size; float2 rot; float2 pad; float4 uv; float4 color; };
        StructuredBuffer<Corner> verts;
        StructuredBuffer<Sprite> insts;
        struct VSOut { float2 uv : TEXCOORD0; float4 color : COLOR; float4 pos : SV_Position; };
        [shader("vertex")]
        VSOut vs_main(uint vid : LUB_VERTEX_ID, uint iid : LUB_INSTANCE_ID) {
            Corner c = verts[vid];
            Sprite i = insts[iid];
            float2 local = c.at * i.size;
            float2 p = i.pos + float2(local.x * i.rot.x - local.y * i.rot.y, local.x * i.rot.y + local.y * i.rot.x);
            VSOut o;
            o.pos = float4(p.x / u.params.x * 2.0 - 1.0, 1.0 - p.y / u.params.y * 2.0, 0.0, 1.0);
            o.uv = lerp(i.uv.xy, i.uv.zw, c.uv);
            o.color = i.color;
            return o;
        }
        """;

    const string VertexVs = """
        struct Uniforms { float4 params; };
        ConstantBuffer<Uniforms> u;
        struct Vertex { float2 pos; float2 uv; float4 color; };
        StructuredBuffer<Vertex> verts;
        struct VSOut { float2 uv : TEXCOORD0; float4 color : COLOR; float4 pos : SV_Position; };
        [shader("vertex")]
        VSOut vs_main(uint vid : LUB_VERTEX_ID) {
            Vertex i = verts[vid];
            VSOut o;
            o.pos = float4(i.pos.x / u.params.x * 2.0 - 1.0, 1.0 - i.pos.y / u.params.y * 2.0, 0.0, 1.0);
            o.uv = i.uv;
            o.color = i.color;
            return o;
        }
        """;

    const string Fs = """
        LUB_TEXTURE2D(atlas);
        struct FSIn { float2 uv : TEXCOORD0; float4 color : COLOR; };
        [shader("fragment")]
        float4 fs_main(FSIn i) : SV_Target {
            float4 c = LUB_SAMPLE(atlas, i.uv) * i.color;
            if (c.a < 0.004) discard;
            return c;
        }
        """;

    // The corners of a sprite of size 1 around its center, and where in the source they are, as a triangle strip
    static readonly List<Vec4> Corners = [
        new Vec4(-0.5f, -0.5f, 0, 0),
        new Vec4(0.5f, -0.5f, 1, 0),
        new Vec4(-0.5f, 0.5f, 0, 1),
        new Vec4(0.5f, 0.5f, 1, 1),
    ];

    const int DiscSize = 64;
    static Atlas? white = null;
    static Atlas? disc = null;

    /// 資源の key の始まり。
    public required string Key;
    public required int LogicalW;
    public required int LogicalH;
    /// true なら絵ごとに 1 組の値を送り、false なら頂点を 6 個送る。見え方は同じ。
    public bool Instanced = true;

    Dictionary<string, SpriteLayer> layers = [];
    // The layers that have something in them, in the order in which they are drawn
    List<SpriteLayer> order = [];
    // The layer of the last sprite, which mostly takes the next one too
    SpriteLayer? last = null;

    /// shader を宣言する。
    /// 描かない frame が続くときに呼んでおくと、次に描く frame で compile し直さない。
    public void Ensure()
    {
        _ = UseShader();
    }

    // The source is always the same, so all batches share one shader.
    ShaderRef UseShader() => Instanced
        ? Gfx.UseShader("lubx/sprite/instanced", InstancedVs, Fs, 1)
        : Gfx.UseShader("lubx/sprite/legacy", VertexVs, Fs, 1);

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

    /// `Sprite` に、角度の cos と sin、色の 4 つの値を別々に渡す。
    /// 角度の変わらない絵をたくさん置くとき、cos と sin を 1 度だけ求めておける。
    public void SpriteColor(
        Atlas atlas, Rect src, float cx, float cy, float w, float h, float cos, float sin,
        float r, float g, float b, float a)
    {
        Put(atlas, src, new Vec2(cx, cy), new Vec2(w, h), new Vec2(cos, sin), new Color(r, g, b, a));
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
    /// blend が null なら `Blends.Alpha`。
    public void Flush(Blend? blend = null)
    {
        var shader = UseShader();
        var options = new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = blend ?? Blends.Alpha };
        var screen = new Binding("params", new Vec4(LogicalW, LogicalH, 0, 0));
        if (!Instanced)
        {
            foreach (var layer in order)
            {
                if (TextureOf(layer) is not { } texture) continue;
                var verts = new Binding("verts", Gfx.FrameData(layer.Vertices));
                Gfx.Draw(shader, layer.Vertices.Count, [verts, new Binding("atlas", texture), screen], options);
            }
            return;
        }
        var corner = new Binding("verts", Gfx.UseBuffer($"{Key}/quad", Corners, 1));
        options.Primitive = GfxPrimitive.TriangleStrip;
        foreach (var layer in order)
        {
            if (TextureOf(layer) is not { } texture) continue;
            var sprites = new Binding("insts", Gfx.FrameData(layer.Sprites));
            Gfx.Draw(shader, Corners.Count, [corner, sprites, new Binding("atlas", texture), screen], options,
                layer.Sprites.Count);
        }
    }

    // Text may have added glyphs to the atlas after the layer was opened.
    static TextureRef? TextureOf(SpriteLayer layer)
    {
        if (layer.Atlas.Changed()) _ = layer.Atlas.Ensure();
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
            layer.Sprites.Add(new SpriteInstance(center, size, rot, Vec2.Zero, new Vec4(u0, v0, u1, v1), tint));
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
            if (!atlas.Ensure()) return null;
            layer.Atlas = atlas;
            layer.Open = true;
            order.Add(layer);
        }
        last = layer;
        return layer;
    }

    static Atlas WhiteAtlas()
    {
        var atlas = white ?? Atlas.FromPixels("lubx_white", 4, 4, Lists.Repeat((byte)255, 4 * 4 * 4), 1);
        white = atlas;
        return atlas;
    }

    static Atlas DiscAtlas()
    {
        if (disc is { } made) return made;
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
        var atlas = Atlas.FromPixels("lubx_disc", DiscSize, DiscSize, pixels, 1);
        disc = atlas;
        return atlas;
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

/// 絵 1 つ。shader の `Sprite` と同じ並び。
/// Rot は角度の cos と sin、Uv は Atlas の中の左上と右下。
record struct SpriteInstance(Vec2 Center, Vec2 Size, Vec2 Rot, Vec2 Pad, Vec4 Uv, Color Tint);

/// 絵の角 1 つ。shader の `Vertex` と同じ並び。
record struct SpriteVertex(Vec2 Position, Vec2 Uv, Color Tint);
