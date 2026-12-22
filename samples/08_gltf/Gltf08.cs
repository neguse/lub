// A box from a glTF file turns around, with a shader that shows the normals as colors.
// Run: lub samples/08_gltf/Gltf08.csproj
using Lub;
using Lubx;

class Gltf08 : IGame
{
    float angle = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        angle += dt * 0.96f;

        if (Assets.Shader("gltf_sh", "data/08_gltf.vs.slang", "data/08_gltf.fs.slang") is not { } shader) return;

        // Every call copies the whole mesh, which is little for a box. For a big one, see Gfx.KeepBuffer.
        var file = Io.LoadGltf("data/08_box.glb");
        if (file.Primitives.Count == 0) return;
        var box = file.Primitives[0].Mesh;
        var vertices = Gfx.UseBuffer("gltf_vb", Mesh.Interleave(box, MeshLayout.PositionNormal), file.Version);
        var indices = Gfx.UseIndices("gltf_ib", box.Indices, file.Version);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.15f) });
        Gfx.Draw(shader, box.Indices.Count,
            [new Binding("verts", vertices), new Binding("indices", indices), new Binding("mvp", Projection() * View(angle))],
            new DrawOptions { });
        Gfx.EndPass();
    }

    // The camera stands at the origin and looks along +z. The box is 3 in front of it.
    static Mat4 View(float angle) => Mat4.Translate(new Vec3(0, 0, 3)) * Mat4.RotateY(angle);

    // Perspective, made by hand: 2 is the focal length, and the depth goes from 0 (near) to 1 (far).
    // Mat4.PerspectiveLh makes the same from an angle.
    static Mat4 Projection()
    {
        var near = 0.1f;
        var far = 100f;
        return Mat4.Zero with
        {
            M00 = 2 / (16f / 9),
            M11 = 2,
            M22 = far / (far - near),
            M23 = -far * near / (far - near),
            M32 = 1,
        };
    }
}
