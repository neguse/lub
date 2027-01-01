namespace Lubx;

using Lub;
using TinySystem;

/// 描き先の全部を、ゲームの fragment shader で塗る。
/// 描いた絵から次の絵を作るとき (ぼかす、色を変える、重ねる、画面に出す) に使う。
///
/// ```
/// Fill invert = new Fill { Key = "invert", Path = "data/invert.fs.slang" };
///
/// invert.Draw(Gfx.MainTex, [new Binding("scene", scene)]);
/// ```
///
/// shader は `TEXCOORD0` で uv を受ける。
/// uv は描き先の左上が (0, 0)、右下が (1, 1)。texture の uv と同じなので、描き先と同じ uv で読んだ絵は、どの backend でも同じ向きに出る。
/// shader を読めるまでは何も描かない。file を書き換えると、次の frame から新しい shader になる。
class Fill
{
    // Two triangles over the area
    const string Vs = """
        struct FillUniforms {
          float4 fill_area; // x, y, width and height in the target, which is 1 x 1
        };
        ConstantBuffer<FillUniforms> fill;

        static const float2 corners[6] = {float2(0, 1), float2(1, 1), float2(1, 0),
                                          float2(0, 1), float2(1, 0), float2(0, 0)};

        struct VSOut {
          float2 uv : TEXCOORD0;
          float4 pos : SV_Position;
        };

        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          VSOut o;
          o.uv = corners[vid];
          float2 at = fill.fill_area.xy + fill.fill_area.zw * o.uv;
          o.pos = float4(at.x * 2.0 - 1.0, 1.0 - at.y * 2.0, 0.0, 1.0);
          return o;
        }
        """;

    static readonly Vec4 All = new Vec4(0, 0, 1, 1);

    /// shader の key。
    public required string Key;
    /// fragment shader の file。`Source` に書くなら null。
    public string? Path = null;
    /// fragment shader のソース。file から読むなら null。
    /// `static readonly` に置いた `Fill` は、ソースを直して保存すると新しい shader になる。
    /// ゲームの object が持つ `Fill` は、保存しても前のソースのまま残る。
    public string? Source = null;

    /// shader を読めたか。
    public bool Ready() => Shader() != null;

    /// target を塗る。pass の外で呼ぶ。
    /// area は、塗る範囲の x、y、幅、高さ。target の全部を (0, 0, 1, 1) とする。
    /// blend は、前の絵への重ね方。
    /// どちらかを渡すと、塗らない所や下の絵は前のまま残る。どちらも無ければ、target の前の絵は消える。
    public void Draw(TextureRef target, List<Binding> bindings, Vec4? area = null, Blend? blend = null)
    {
        if (Shader() is not { } shader) return;
        Gfx.BeginPass(new PassOptions
        {
            Target = target,
            Load = area == null && blend == null ? GfxLoadAction.Clear : GfxLoadAction.Load,
        });
        Gfx.Draw(shader, 6, [new Binding("fill_area", area ?? All), .. bindings], new DrawOptions
        {
            Cull = GfxCull.None,
            Depth = false,
            Blend = blend,
        });
        Gfx.EndPass();
    }

    /// target を、ゲームの関数で塗る。pass の外で呼ぶ。
    /// `pixel` は、uv から色を出す関数を `Gpu.Pixels<Vec2, Color>` で値にしたもの。uv、area、blend は `Draw` と同じ。
    ///
    /// ```
    /// Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Gpu.Sample(scene, uv) with { R = 1 }));
    /// ```
    public static void Paint(TextureRef target, GpuPixels<Vec2> pixel, Vec4? area = null, Blend? blend = null)
    {
        var painted = area ?? All;
        Gfx.BeginPass(new PassOptions
        {
            Target = target,
            Load = area == null && blend == null ? GfxLoadAction.Clear : GfxLoadAction.Load,
        });
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Corner(i, painted)), pixel, new DrawOptions
        {
            Cull = GfxCull.None,
            Depth = false,
            Blend = blend,
        });
        Gfx.EndPass();
    }

    // The same corners as Vs
    static Corner<Vec2> Corner(int i, Vec4 area)
    {
        var uv = new Vec2(i == 1 || i == 2 || i == 4 ? 1 : 0, i == 0 || i == 1 || i == 3 ? 1 : 0);
        return new Corner<Vec2>(new Vec4((area.X + area.Z * uv.X) * 2 - 1, 1 - (area.Y + area.W * uv.Y) * 2, 0, 1), uv);
    }

    ShaderRef? Shader()
    {
        if (Source is { } written) return Gfx.UseShader(Key, Vs, written);
        if (Path is not { } path) return null;
        var file = Io.LoadText(path);
        Assets.Tell(path, file.Error);
        return file.Text is { } text ? Gfx.UseShader(Key, Vs, text) : null;
    }
}
