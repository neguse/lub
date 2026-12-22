namespace Lubx;

using Lub;
using TinySystem;

/// 基本の形の mesh。`Mesh3d.Rebuild` に渡す。
/// 大きさは `Renderer3d.Draw` に渡す行列で、色は `Draw3dOptions.Tint` で決める。頂点の色は白。
static class Shapes3d
{
    /// `Shapes` で作った頂点の列を mesh にする。
    /// 色の A は捨てる。
    public static MeshData FromInterleaved(List<float> vertices)
    {
        var mesh = new MeshData { };
        for (var i = 0; i < vertices.Count / Shapes.Stride; i++)
        {
            var at = i * Shapes.Stride;
            mesh.Positions.Add(new Vec3(vertices[at], vertices[at + 1], vertices[at + 2]));
            mesh.Normals.Add(new Vec3(vertices[at + 4], vertices[at + 5], vertices[at + 6]));
            mesh.Colors.Add(new Vec3(vertices[at + 8], vertices[at + 9], vertices[at + 10]));
            mesh.Indices.Add(i);
        }
        return mesh;
    }

    /// 立方体。中心は原点で、辺の長さは 2。
    public static MeshData Cube()
    {
        // The directions of the edges of each face
        List<CubeFace> faces = [
            new CubeFace(new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1)),
            new CubeFace(new Vec3(-1, 0, 0), new Vec3(0, 0, 1), new Vec3(0, 1, 0)),
            new CubeFace(new Vec3(0, 1, 0), new Vec3(0, 0, 1), new Vec3(1, 0, 0)),
            new CubeFace(new Vec3(0, -1, 0), new Vec3(1, 0, 0), new Vec3(0, 0, 1)),
            new CubeFace(new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec3(0, 1, 0)),
            new CubeFace(new Vec3(0, 0, -1), new Vec3(0, 1, 0), new Vec3(1, 0, 0)),
        ];
        var mesh = new MeshData { };
        foreach (var face in faces)
        {
            var first = mesh.Positions.Count;
            Add(mesh, face.Normal - face.U - face.V, face.Normal);
            Add(mesh, face.Normal + face.U - face.V, face.Normal);
            Add(mesh, face.Normal + face.U + face.V, face.Normal);
            Add(mesh, face.Normal - face.U + face.V, face.Normal);
            Triangle(mesh, first, first + 1, first + 2);
            Triangle(mesh, first, first + 2, first + 3);
        }
        return mesh;
    }

    /// 円柱。中心は原点で、高さは 1 (y が -0.5 から 0.5)、半径は 1。
    /// まわりを sides 個に分ける。
    public static MeshData Cylinder(int sides)
    {
        var mesh = new MeshData { };
        for (var i = 0; i < sides; i++)
        {
            var side = Around(i, sides);
            Add(mesh, side + new Vec3(0, -0.5f, 0), side);
            Add(mesh, side + new Vec3(0, 0.5f, 0), side);
        }
        for (var i = 0; i < sides; i++)
        {
            var low = i * 2;
            var nextLow = (i + 1) % sides * 2;
            Triangle(mesh, low, low + 1, nextLow + 1);
            Triangle(mesh, low, nextLow + 1, nextLow);
        }
        Lid(mesh, sides, new Vec3(0, 1, 0));
        Lid(mesh, sides, new Vec3(0, -1, 0));
        return mesh;
    }

    // The top or the bottom of the cylinder.
    static void Lid(MeshData mesh, int sides, Vec3 up)
    {
        var center = mesh.Positions.Count;
        Add(mesh, up * 0.5f, up);
        for (var i = 0; i < sides; i++) Add(mesh, Around(i, sides) + up * 0.5f, up);
        for (var i = 0; i < sides; i++)
        {
            var a = center + 1 + i;
            var b = center + 1 + (i + 1) % sides;
            if (up.Y > 0) Triangle(mesh, center, a, b);
            else Triangle(mesh, center, b, a);
        }
    }

    /// 球。中心は原点で、半径は 1。
    /// 縦に stacks 個、まわりに slices 個に分ける。
    public static MeshData Sphere(int stacks, int slices)
    {
        var mesh = new MeshData { };
        for (var stack = 0; stack <= stacks; stack++)
        {
            var down = (float)stack / stacks * Math.PI;
            var y = Math.Cos(down);
            var r = Math.Sin(down);
            for (var slice = 0; slice <= slices; slice++)
            {
                var side = Around(slice, slices);
                var p = new Vec3(side.X * r, y, side.Z * r);
                Add(mesh, p, p);
            }
        }
        for (var stack = 0; stack < stacks; stack++)
        {
            for (var slice = 0; slice < slices; slice++)
            {
                var a = stack * (slices + 1) + slice;
                var b = a + slices + 1;
                Triangle(mesh, a, b, a + 1);
                Triangle(mesh, a + 1, b, b + 1);
            }
        }
        return mesh;
    }

    // The point of the unit circle around y at step i of count.
    static Vec3 Around(int i, int count)
    {
        var angle = (float)i / count * Math.PI * 2;
        return new Vec3(Math.Cos(angle), 0, Math.Sin(angle));
    }

    static void Add(MeshData mesh, Vec3 position, Vec3 normal)
    {
        mesh.Positions.Add(position);
        mesh.Normals.Add(normal);
        mesh.Colors.Add(Vec3.One);
    }

    static void Triangle(MeshData mesh, int a, int b, int c)
    {
        mesh.Indices.Add(a);
        mesh.Indices.Add(b);
        mesh.Indices.Add(c);
    }
}

/// `Shapes3d.Cube` の 1 つの面。U と V は辺の向き。
record struct CubeFace(Vec3 Normal, Vec3 U, Vec3 V);
