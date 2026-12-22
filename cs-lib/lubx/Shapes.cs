namespace Lubx;

using Lub;
using TinySystem;

/// 形を、三角形の頂点の列にして dst の後ろに足す。
/// 1 つの頂点は Stride 個の float で、shader の次の struct と同じ並び。`Gfx.UseBuffer` か `Gfx.FrameData` でそのまま渡せる。
///
/// ```
/// struct Vertex { float3 pos; float pad0; float3 normal; float pad1; float4 color; };
/// ```
///
/// index は無く、`dst.Count / Shapes.Stride` 個の頂点をそのまま描く。
/// `Mesh3d` に入れるなら `Shapes3d.FromInterleaved` で直す。
static class Shapes
{
    /// 1 つの頂点の float の数。
    public const int Stride = 12;

    /// 頂点を 1 つ。
    public static void Vertex(List<float> dst, Vec3 position, Vec3 normal, Color color)
    {
        dst.Add(position.X);
        dst.Add(position.Y);
        dst.Add(position.Z);
        dst.Add(0);
        dst.Add(normal.X);
        dst.Add(normal.Y);
        dst.Add(normal.Z);
        dst.Add(0);
        dst.Add(color.R);
        dst.Add(color.G);
        dst.Add(color.B);
        dst.Add(color.A);
    }

    /// 三角形。
    public static void Tri(List<float> dst, Vec3 a, Vec3 b, Vec3 c, Vec3 normal, Color color)
    {
        Vertex(dst, a, normal, color);
        Vertex(dst, b, normal, color);
        Vertex(dst, c, normal, color);
    }

    /// 四角形。a、b、c、d は縁に沿った順。
    public static void Quad(List<float> dst, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 normal, Color color)
    {
        Tri(dst, a, b, c, normal, color);
        Tri(dst, a, c, d, normal, color);
    }

    /// 箱。中心は (cx, cy, cz)、辺の長さは (sx, sy, sz)。
    public static void Box(
        List<float> dst, float cx, float cy, float cz, float sx, float sy, float sz, Color color)
    {
        var x0 = cx - sx * 0.5f;
        var x1 = cx + sx * 0.5f;
        var y0 = cy - sy * 0.5f;
        var y1 = cy + sy * 0.5f;
        var z0 = cz - sz * 0.5f;
        var z1 = cz + sz * 0.5f;

        // The digits say which side of x, y and z the corner is on
        var p000 = new Vec3(x0, y0, z0);
        var p100 = new Vec3(x1, y0, z0);
        var p010 = new Vec3(x0, y1, z0);
        var p110 = new Vec3(x1, y1, z0);
        var p001 = new Vec3(x0, y0, z1);
        var p101 = new Vec3(x1, y0, z1);
        var p011 = new Vec3(x0, y1, z1);
        var p111 = new Vec3(x1, y1, z1);

        Quad(dst, p000, p010, p110, p100, new Vec3(0, 0, -1), color);
        Quad(dst, p001, p101, p111, p011, new Vec3(0, 0, 1), color);
        Quad(dst, p000, p001, p011, p010, new Vec3(-1, 0, 0), color);
        Quad(dst, p100, p110, p111, p101, new Vec3(1, 0, 0), color);
        Quad(dst, p010, p011, p111, p110, new Vec3(0, 1, 0), color);
        Quad(dst, p000, p100, p101, p001, new Vec3(0, -1, 0), color);
    }

    /// 球。中心は (cx, cy, cz)、半径は r。
    /// 縦に rings 個、まわりに segs 個に分ける。
    public static void Sphere(
        List<float> dst, float cx, float cy, float cz, float r, Color color, int rings = 12, int segs = 24)
    {
        var center = new Vec3(cx, cy, cz);
        for (var ring = 0; ring < rings; ring++)
        {
            var low = -Math.PI * 0.5f + (float)ring / rings * Math.PI;
            var high = -Math.PI * 0.5f + (float)(ring + 1) / rings * Math.PI;
            for (var seg = 0; seg < segs; seg++)
            {
                var from = (float)seg / segs * Math.PI * 2;
                var to = (float)(seg + 1) / segs * Math.PI * 2;
                var a = Direction(from, low);
                var b = Direction(to, low);
                var c = Direction(to, high);
                var d = Direction(from, high);
                List<Vec3> corners = [a, b, c, a, c, d];
                foreach (var corner in corners) Vertex(dst, center + corner * r, corner, color);
            }
        }
    }

    // The point of the unit sphere at an angle around y and an angle up from the horizon.
    static Vec3 Direction(float around, float up) =>
        new Vec3(Math.Cos(around) * Math.Cos(up), Math.Sin(up), Math.Sin(around) * Math.Cos(up));
}
