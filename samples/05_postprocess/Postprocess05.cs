// Two passes: a triangle is drawn into a texture, and a second shader puts that texture over the whole screen.
// Run: lub samples/05_postprocess/Postprocess05.csproj
using Lub;
using Lubx;

// The same as V in data/05_offscreen.vs.slang
record struct Vertex(Vec3 Position, float Pad, Color Color);

class Postprocess05 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), 0, new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), 0, new Color(0, 1, 0)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), 0, new Color(0, 0, 1)),
    ];

    // Runs a shader for every pixel of a target
    Fill post = new Fill { Key = "post_shader", Path = "data/05_post.fs.slang" };

    public void Init() { }

    public void Frame(float dt)
    {
        // Assets.Shader does what 01 to 04 did by hand: it reads both files and compiles them again when one is saved
        var scene = Assets.RenderTarget("rt_scene", 256, 256, GfxPixelFormat.Rgba8);
        if (Assets.Shader("off_shader", "data/05_offscreen.vs.slang", "data/05_offscreen.fs.slang") is not { } draw) return;
        var triangle = Gfx.UseBuffer("off_verts", Triangle, 1);
        Gfx.BeginPass(new PassOptions { Target = scene, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(draw, 3, [new Binding("verts", triangle)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        post.Draw(Gfx.MainTex, [new Binding("scene", scene)]);
    }
}
