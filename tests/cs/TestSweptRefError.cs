// Passing a reference (old ref) to a resource that was swept after its declarations stopped to draw bindings or as a BeginPass target is an error, instead of silently dropping the binding.
// Even after redeclaring with the same key, the old ref stays an error; use the new ref returned by the declaration.
using Lub;

class TestSweptRefError : IGame
{
    const int sweep = 2;

    int frame = 0;
    BufferRef? buf = null;
    TextureRef? tex = null;
    ShaderRef? shader = null;
    static readonly List<float> verts = [-1, -1, 3, -1, -1, 3];

    public void Init()
    {
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = sweep });
    }

    void DrawSwept()
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(shader ?? throw new Exception("no shader"), 3, [new Binding("verts", buf ?? throw new Exception("no buf"))], new DrawOptions { Cull = GfxCull.None });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        var vsOrNull = Io.LoadText("data/test_swept_ref_error.vs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_swept_ref_error.fs.slang").Text;
        if (vsOrNull is not { } vs || fsOrNull is not { } fs)
            return;
        if (frame == 1)
        {
            buf = Gfx.UseBuffer("swept_buf", verts, 1);
            tex = Gfx.UseTextureEmpty("swept_tex", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
            return;
        }
        // frame 2..5: do not declare (only the shader is declared every frame to keep it alive)
        var shaderNow = Gfx.UseShader("swept_sh", vs, fs, 1);
        shader = shaderNow;
        if (frame < 6)
            return;

        // One expected error per callback.
        // Check the error and the binding name separately
        if (frame == 6)
        {
            Check.Error("draw with a swept buffer must say swept", "swept");
            DrawSwept();
        }
        else if (frame == 7)
        {
            Check.Error("draw with a swept buffer must name the binding", "verts");
            DrawSwept();
        }
        else if (frame == 8)
        {
            Check.Error("begin_pass with a swept texture must say swept", "swept");
            Gfx.BeginPass(new PassOptions { Target = tex, ClearColor = new Color(0, 0, 0) });
        }
        else if (frame == 9)
        {
            Check.Error("begin_pass with a swept texture must name the target", "target");
            Gfx.BeginPass(new PassOptions { Target = tex, ClearColor = new Color(0, 0, 0) });
        }
        else if (frame == 10)
        {
            Redeclare();
            Check.Error("draw with the old buffer ref after redeclaring must say swept", "swept");
            DrawSwept();
        }
        else if (frame == 11)
        {
            Redeclare();
            Check.Error("begin_pass with the old texture ref after redeclaring must say swept", "swept");
            Gfx.BeginPass(new PassOptions { Target = tex, ClearColor = new Color(0, 0, 0) });
        }
        else
        {
            // The new ref returned by the declaration can be used
            var newBuf = Gfx.UseBuffer("swept_buf", verts, 1);
            var newTex = Gfx.UseTextureEmpty("swept_tex", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
            Gfx.BeginPass(new PassOptions { Target = newTex, ClearColor = new Color(0, 0, 0) });
            Gfx.Draw(shaderNow, 3, [new Binding("verts", newBuf)], new DrawOptions { Cull = GfxCull.None });
            Gfx.EndPass();
            Check.Pass();
        }
    }

    static void Redeclare()
    {
        _ = Gfx.UseBuffer("swept_buf", verts, 1);
        _ = Gfx.UseTextureEmpty("swept_tex", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
    }
}
