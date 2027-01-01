// A triangle. The GPU draws it with two functions of the game: one says where each corner is, and one what color each pixel gets.
// Save this file with another number in it, and the next frame is drawn with that.
// Run: lub samples/01_triangle/Triangle01.csproj
using Lub;

class Triangle01 : IGame
{
    // (-1, -1) is the lower left of the screen and (1, 1) the upper right
    static readonly List<Vec3> Triangle = [
        new Vec3(0, 0.5f, 0),
        new Vec3(-0.5f, -0.5f, 0),
        new Vec3(0.5f, -0.5f, 0),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        // i is the number of the corner. k is 0, because the triangle is drawn once: 17_flappy draws a cube three times.
        Gpu.Draw(3, (i, k) => Corner(i), passed => Paint(), new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    // Runs for each corner. Behind the place stands what the corner passes to the pixels. These need nothing, so it is a 0.
    static Corner<int> Corner(int i) => new Corner<int>(Vec4.FromVec3(Triangle[i], 1), 0);

    // Runs for each pixel of the triangle
    static Color Paint() => new Color(1, 0.5f, 0);
}
