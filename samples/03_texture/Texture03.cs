// A triangle with a picture on it, read from a PNG file.
// Run: lub samples/03_texture/Texture03.csproj
using Lub;

// The same as V in data/03_tex.vs.slang. Uv is the place in the picture: (0, 0) is its upper left corner, (1, 1) the lower right.
record struct Vertex(Vec3 Position, float Pad0, Vec2 Uv, Vec2 Pad1);

class Texture03 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), 0, new Vec2(0.5f, 0), Vec2.Zero),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), 0, new Vec2(0, 1), Vec2.Zero),
        new Vertex(new Vec3(0.7f, -0.7f, 0), 0, new Vec2(1, 1), Vec2.Zero),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var vertex = Io.LoadText("data/03_tex.vs.slang");
        var fragment = Io.LoadText("data/03_tex.fs.slang");
        var image = Png.Load("data/03_tex.png");
        if (vertex.Text is not { } vs || fragment.Text is not { } fs || image.Pixels is not { } pixels) return;

        var shader = Gfx.UseShader("tex_shader", vs, fs, vertex.Version * 31 + fragment.Version);
        var vertices = Gfx.UseBuffer("tex_verts", Triangle, 1);
        var texture = Gfx.UseTexture(
            "tex_chk", image.Width, image.Height, image.Format, pixels, image.Version, new TextureOptions { });

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(shader, 3, [new Binding("verts", vertices), new Binding("diffuse", texture)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
