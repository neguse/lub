namespace Lubx;

using Lub;
using TinySystem;

/// 骨のある mesh を動かす行列。
/// どの骨をどう動かすかはゲームが決め、ここでは `Mesh3d` と `Renderer3d` が読む並びにする。
/// 骨は `Sdf` の `Bone` か glTF の skin で付ける。
static class Bones
{
    /// 1 つの mesh に付けられる骨の数。shader の `float4x4 bones[16]` と同じ。
    public const int Max = 16;

    /// (px, py, pz) を中心に rot で回す行列。
    public static Mat4 PivotRot(float px, float py, float pz, Mat4 rot) =>
        Mat4.Translate(new Vec3(px, py, pz)) * rot * Mat4.Translate(new Vec3(-px, -py, -pz));

    /// 骨の行列を mesh の骨の順に並べる。`Draw3dOptions.Bones` に渡す。
    /// pose は骨の名前と付け根の位置 (`PivotRot` にそのまま渡せる) から行列を作る。null を返した骨は動かない。
    /// mesh が null (`Mesh3d.Data` に何も入っていない) なら、どの骨も動かない。
    public static List<float> Pack(MeshData? mesh, Func<string, float, float, float, Mat4?> pose)
    {
        List<SdfBone> bones = mesh is { } made ? made.Bones : [];
        List<float> packed = [];
        for (var i = 0; i < Max; i++)
        {
            var matrix = Mat4.Identity;
            if (i < bones.Count)
            {
                var bone = bones[i];
                matrix = pose(bone.Name, bone.Pivot.X, bone.Pivot.Y, bone.Pivot.Z) ?? Mat4.Identity;
            }
            foreach (var part in matrix.ToList()) packed.Add(part);
        }
        return packed;
    }
}
