namespace Lubx;

using Lub;

/// 箱や球などの形。集めて `Mesh3d.SetParts` に渡すと、1 つの mesh になる。
///
/// ```
/// house.SetParts([
///     Shapes.Box(new Vec3(0, 0.5f, 0), new Vec3(1, 0.5f, 1), Color.Hex(0x76816F)),
///     Shapes.Sphere(new Vec3(0, 1.5f, 0), 0.5f, Color.Hex(0xE85C5C)),
/// ]);
/// ```
///
/// 自分の shader で描くなら、`Mesh.PartsMesh` で mesh にして、`Mesh.Interleave` で頂点の列にする。
/// metallic と roughness の意味は `SdfShape.Paint` と同じ。
static class Shapes
{
    /// 三角形。
    public static MeshPart Tri(
        Vec3 a, Vec3 b, Vec3 c, Vec3 normal, Color color, float metallic = 0, float roughness = 0.8f) =>
        new MeshPart(MeshPartKind.Triangle, a, b, c, Vec3.Zero, normal, 0, 0, color, metallic, roughness);

    /// 四角形。a、b、c、d は縁に沿った順。
    public static MeshPart Quad(
        Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 normal, Color color, float metallic = 0, float roughness = 0.8f) =>
        new MeshPart(MeshPartKind.Quad, a, b, c, d, normal, 0, 0, color, metallic, roughness);

    /// 箱。halfSize は中心から面まで。
    public static MeshPart Box(Vec3 center, Vec3 halfSize, Color color, float metallic = 0, float roughness = 0.8f) =>
        new MeshPart(MeshPartKind.Box, center, halfSize, Vec3.Zero, Vec3.Zero, Vec3.Zero, 0, 0, color, metallic, roughness);

    /// 球。縦に rings 個、まわりに segs 個に分ける。
    public static MeshPart Sphere(
        Vec3 center, float radius, Color color, int rings = 12, int segs = 24, float metallic = 0, float roughness = 0.8f) =>
        new MeshPart(MeshPartKind.Sphere, center, new Vec3(radius, 0, 0), Vec3.Zero, Vec3.Zero, Vec3.Zero, rings, segs, color,
            metallic, roughness);

    /// 円柱。軸は y。まわりを segs 個に分ける。
    public static MeshPart Cylinder(
        Vec3 center, float radius, float height, Color color, int segs = 24, float metallic = 0, float roughness = 0.8f) =>
        new MeshPart(MeshPartKind.Cylinder, center, new Vec3(radius, height, 0), Vec3.Zero, Vec3.Zero, Vec3.Zero, 0, segs, color,
            metallic, roughness);
}
