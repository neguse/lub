// The output of Mesh.Interleave is not corrupted by the lists of a mesh that are not in the layout, however large they are.
// If the uvs overwrote normals on the way to the engine, values of uvs would mix into the normals of the output.
using Lub;

class TestArenaNestedCall : IGame
{
    const int verts = 90000; // About 1 MB each of positions and normals
    const float normal = 0.25f;
    const float uv = 777.0f;
    const int stride = 8; // PN: position 3 + pad 1 + normal 3 + pad 1

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var mesh = new MeshData
        {
            Positions = Lists.Repeat(Vec3.Zero, verts),
            Normals = Lists.Repeat(Vec3.Splat(normal), verts),
            Uvs = Lists.Repeat(Vec2.Splat(uv), verts),
        };

        var o = Mesh.Interleave(mesh, MeshLayout.PositionNormal);
        Check.That(o.Count == verts * stride, $"unexpected output size {o.Count}");
        int corrupted = 0;
        for (int v = 0; v < verts; v++)
        {
            for (int k = 4; k <= 6; k++)
            {
                if (o[v * stride + k] != normal)
                    corrupted++;
            }
        }
        Check.That(corrupted == 0, $"corrupted_normal_floats={corrupted}");
        Check.Pass();
    }
}
