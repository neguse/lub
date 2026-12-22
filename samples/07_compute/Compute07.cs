// A compute shader writes the corners of a triangle into a buffer, and the pass after it draws them.
// The game itself never has the corners.
// Run: lub samples/07_compute/Compute07.csproj
using Lub;
using Lubx;

class Compute07 : IGame
{
    // Three vertices of 4 floats: a position (x, y) and two parts of a color
    const int VertexBytes = 3 * 4 * 4;

    public void Init() { }

    public void Frame(float dt)
    {
        var source = Io.LoadText("data/07_gen_verts.cs.slang");
        if (source.Text is not { } text) return;

        var vertices = Gfx.UseBufferEmpty("compute_verts", VertexBytes);
        var generate = Gfx.UseComputeShader("gen", text, source.Version);
        if (Assets.Shader("render", "data/07_render.vs.slang", "data/07_render.fs.slang") is not { } draw) return;

        Gfx.Dispatch(generate, 1, 1, 1, [new Binding("out_verts", vertices)]);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.1f) });
        Gfx.Draw(draw, 3, [new Binding("verts", vertices)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
