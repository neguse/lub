// A triangle with a picture on it, read from a PNG file.
// Run: lub samples/03_texture/Texture03.csproj
using Lub;

// Uv is the place in the picture: (0, 0) is its upper left corner, (1, 1) the lower right
record struct Vertex(Vec3 Position, Vec2 Uv);

class Texture03 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), new Vec2(0.5f, 0)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), new Vec2(0, 1)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), new Vec2(1, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        // The file is read again when it is saved. Pixels is null while it can not be read.
        var image = Png.Load("data/03_tex.png");
        if (image.Pixels is not { } pixels) return;
        var texture = Gfx.UseTexture(
            "tex_chk", image.Width, image.Height, image.Format, pixels, image.Version, new TextureOptions { });

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        // A pixel gets its place in the picture, and reads the color there
        Gpu.Draw(3, (i, k) => Corner(Triangle[i]), uv => Gpu.Sample(texture, uv),
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static Corner<Vec2> Corner(Vertex vertex) => new Corner<Vec2>(Vec4.FromVec3(vertex.Position, 1), vertex.Uv);
}
