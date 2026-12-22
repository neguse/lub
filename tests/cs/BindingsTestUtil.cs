// Shader, render target and readback shared by the Bindings tests.
// draw paints one pixel of the cell (xy = pixel, zw = target width and height).
using Lub;

static class BindingsTestUtil
{
    public const string Vs = """

        struct VsUniforms { float4 cell; };
        ConstantBuffer<VsUniforms> vu;
        static const float2 quad[6] = {float2(0, 0), float2(1, 0), float2(1, 1),
                                       float2(0, 0), float2(1, 1), float2(0, 1)};
        struct VSOut { float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 p = (vu.cell.xy + quad[vid]) / vu.cell.zw;
          VSOut o;
          o.pos = float4(p.x * 2.0 - 1.0, 1.0 - p.y * 2.0, 0.0, 1.0);
          return o;
        }
        """;

    public static DrawOptions Flat() => new DrawOptions { Depth = false, Cull = GfxCull.None };

    public static TextureRef Target(string key, int w, int h)
    {
        return Gfx.UseTextureEmpty(key, w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
    }

    public static void EmptyMainPass()
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
    }

    // Gives a name of a list that is kept another value.
    public static void Set(List<Binding> bindings, string name, BindingValue value)
    {
        if (bindings.IndexOrNull(b => b.Name == name) is { } at) bindings[at] = new Binding(name, value);
        else bindings.Add(new Binding(name, value));
    }

    // The 1 pixel high picture, once it is there. ask: ask for it in this frame.
    public static Bytes? Read(string key, TextureRef texture, bool ask)
    {
        var read = Gfx.TakeRead(key);
        if (ask) _ = Gfx.RequestRead(key, texture, 1);
        return read is { } picture ? picture.Pixels : null;
    }

    public static bool Is(Bytes bytes, int offset, int r, int g, int b) =>
        Near(bytes.At(offset), r) && Near(bytes.At(offset + 1), g) && Near(bytes.At(offset + 2), b);

    static bool Near(int v, int want) => v >= want - 2 && v <= want + 2;
}
