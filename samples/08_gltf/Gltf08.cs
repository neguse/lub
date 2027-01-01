// A box from a glTF file turns around, and its normals are shown as colors.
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

        var file = Io.LoadGltf("data/08_box.glb");
        if (file.Primitives.Count == 0) return;
        var box = file.Primitives[0].Mesh;
        var toScreen = Projection() * View(angle);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.15f) });
        // Indices says which vertex each corner of a triangle is. The lists of the mesh go to the GPU in every frame, which is little for a box.
        // 12_sfb keeps its vertices there.
        Gpu.Draw(box.Indices.Count, (i, k) => Corner(box, box.Indices[i], toScreen), normal => Shown(normal), new DrawOptions { });
        Gfx.EndPass();
    }

    static Corner<Vec3> Corner(MeshData mesh, int vertex, Mat4 toScreen) =>
        new Corner<Vec3>(toScreen * Vec4.FromVec3(mesh.Positions[vertex], 1), mesh.Normals[vertex]);

    // Each part of a normal goes from -1 to 1, and each part of a color from 0 to 1
    static Color Shown(Vec3 normal)
    {
        var color = normal.Normalize() * 0.5f + Vec3.Splat(0.5f);
        return new Color(color.X, color.Y, color.Z);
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
