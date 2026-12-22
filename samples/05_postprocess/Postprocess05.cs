// Two passes: a triangle is drawn into a texture, and a second shader puts that texture over the whole screen.
// Run: lub samples/05_postprocess/Postprocess05.csproj
using Lub;
using Lubx;

// The same as V in data/05_offscreen.vs.slang
record struct Vertex(Vec3 Position, float Pad, Color Color);

// The same as V in data/05_post.vs.slang
record struct ScreenVertex(Vec2 Position, Vec2 Uv);

class Postprocess05 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), 0, new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), 0, new Color(0, 1, 0)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), 0, new Color(0, 0, 1)),
    ];

    // Two triangles that cover the screen, which goes from (-1, -1) at the lower left to (1, 1).
    // Uv (0, 0) is the upper left of the texture, so this shows it upside down.
    static readonly List<ScreenVertex> Screen = [
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, -1), new Vec2(1, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, 1), new Vec2(0, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var flat = new DrawOptions { Depth = false, Cull = GfxCull.None };

        // Assets.Shader does what 01 to 04 did by hand: it reads both files and compiles them again when one is saved
        var scene = Assets.RenderTarget("rt_scene", 256, 256, GfxPixelFormat.Rgba8);
        if (Assets.Shader("off_shader", "data/05_offscreen.vs.slang", "data/05_offscreen.fs.slang") is not { } draw) return;
        var triangle = Gfx.UseBuffer("off_verts", Triangle, 1);
        Gfx.BeginPass(new PassOptions { Target = scene, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(draw, 3, [new Binding("verts", triangle)], flat);
        Gfx.EndPass();

        if (Assets.Shader("post_shader", "data/05_post.vs.slang", "data/05_post.fs.slang") is not { } post) return;
        var screen = Gfx.UseBuffer("post_verts", Screen, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(post, 6, [new Binding("verts", screen), new Binding("scene", scene)], flat);
        Gfx.EndPass();
    }
}
