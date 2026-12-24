// The output of Mesh.Interleave is not corrupted by the lists of a mesh that are not in the layout, however large they are.
// If the uvs overwrote normals on the way to the engine, values of uvs would mix into the normals of the output.
using Lub;

class TestArenaNestedCall : IGame
{
    const int Verts = 90000; // About 1 MB each of positions and normals
    const float Normal = 0.25f;
    const float Uv = 777.0f;
    const int Stride = 8; // PN: position 3 + pad 1 + normal 3 + pad 1

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var mesh = new MeshData
        {
            Positions = Lists.Repeat(Vec3.Zero, Verts),
            Normals = Lists.Repeat(Vec3.Splat(Normal), Verts),
            Uvs = Lists.Repeat(Vec2.Splat(Uv), Verts),
        };

        var o = Mesh.Interleave(mesh, MeshLayout.PositionNormal);
        Check.That(o.Count == Verts * Stride, $"unexpected output size {o.Count}");
        int corrupted = 0;
        for (int v = 0; v < Verts; v++)
        {
            for (int k = 4; k <= 6; k++)
            {
                if (o[v * Stride + k] != Normal)
                    corrupted++;
            }
        }
        Check.That(corrupted == 0, $"corrupted_normal_floats={corrupted}");
        Check.Pass();
    }
}
