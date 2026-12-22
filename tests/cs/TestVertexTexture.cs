// A vertex shader samples a LUB_TEXTURE2D (neguse/lub#68).
// Samples a 2x1 texture in the vertex shader, and outputs as the vertex color the color of texel 0 for the left-half quad and of texel 1 for the right-half quad.
// Reads back the 2x1 target to check.
using Lub;

class TestVertexTexture : IGame
{
    bool done = false;
    int frames = 0;

    static readonly List<byte> texels = [255, 64, 0, 255, 0, 128, 255, 255];

    // 2 triangles (6 vertices).
    // All vertices have the same uv, so the quad is a single color
    static void Quad(List<float> v, float x0, float x1, float u)
    {
        List<float> xs = [x0, x1, x1, x0, x1, x0];
        List<float> ys = [-1, -1, 1, -1, 1, 1];
        for (var i = 0; i < 6; i++)
        {
            v.Add(xs[i]);
            v.Add(ys[i]);
            v.Add(u);
            v.Add(0.5f);
        }
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (done)
        {
            Check.Pass();
            return;
        }
        frames++;
        Check.That(frames < 300, "read_texture never became ready");
        var vsFile = Io.LoadText("data/test_vertex_texture.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_vertex_texture.fs.slang");
        var fsOrNull = fsFile.Text;
        Check.That(vsOrNull != null && fsOrNull != null, "shader source missing");
        if (vsOrNull is not { } vs || fsOrNull is not { } fs) return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var texOpts = new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        var tex = Gfx.UseTexture("tex", 2, 1, GfxPixelFormat.Rgba8, texels, 1, texOpts);
        var rt = Gfx.UseTextureEmpty("rt", 2, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        List<float> verts = [];
        Quad(verts, -1, 0, 0.25f);
        Quad(verts, 0, 1, 0.75f);
        var vb = Gfx.UseBuffer("vb", verts, 1);

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
        Gfx.Draw(sh, 12, [new Binding("verts", vb), new Binding("tex", tex)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
        Gfx.EndPass();

        // Queue it in the 1st frame, then poll until the result arrives
        if (frames == 1) _ = Gfx.RequestRead("test", rt, 1);
        if (Gfx.TakeRead("test") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 2 && read.Height == 1 && read.Format == GfxPixelFormat.Rgba8 && read.Stride == 8, "unexpected readback shape");
        for (var i = 0; i < 8; i++)
        {
            var got = read.Pixels.At(i);
            Check.That(Math.Abs(got - texels[i]) <= 1, $"byte {i + 1}: got {got}, want {texels[i]}");
        }
        done = true;
    }
}
