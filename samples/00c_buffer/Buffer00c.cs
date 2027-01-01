// A buffer on the GPU, declared in every frame. Nothing draws it here: 12_sfb keeps the vertices of its sphere in one.
// Run: lub samples/00c_buffer/Buffer00c.csproj
using Lub;

class Buffer00c : IGame
{
    static readonly List<Vec3> Triangle = [
        new Vec3(0, 0.5f, 0),
        new Vec3(-0.5f, -0.5f, 0),
        new Vec3(0.5f, -0.5f, 0),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        // The list is only read when the version is another one than in the last frame
        _ = Gfx.UseBuffer("tri", Triangle, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.EndPass();
    }
}
