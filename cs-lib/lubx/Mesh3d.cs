namespace Lubx;

using Lub;
using TinySystem;

/// GPU に送った mesh。`Renderer3d.Draw` で描く。
/// 形は `Mesh.SdfMesh`、`Io.LoadGltf`、`Sdf.ToMesh`、`Shapes3d` で作り、`Rebuild` で入れる。
/// 頂点は `MeshLayout.PositionNormalColor`、骨のある mesh では `MeshLayout.PositionNormalColorSkin` の並びになる。
class Mesh3d
{
    /// 資源の key。頂点は `<Key>/vb`、index は `<Key>/ib`。
    public required string Key;
    /// 最後に `Rebuild` に渡した mesh。
    public MeshData? Data = null;
    public BufferRef? Vb = null;
    public BufferRef? Ib = null;
    public int IndexCount = 0;
    /// 骨があるか。
    public bool Skinned = false;

    // Made again from these when the buffers were swept
    List<float> verts = [];
    int version = 0;
    string vbKey = "";
    string ibKey = "";

    // Counts the calls of all meshes, so that a new Mesh3d of a used key does not take up an old version
    static int rebuilds = 0;

    /// mesh を取り替える。
    /// 呼ぶたびに GPU に送るので、形が変わったときだけ、1 frame に 1 度まで呼ぶ。
    public void Rebuild(MeshData data)
    {
        Data = data;
        Skinned = data.Bones.Count > 0;
        IndexCount = data.Indices.Count;
        verts = Mesh.Interleave(data, Skinned ? MeshLayout.PositionNormalColorSkin : MeshLayout.PositionNormalColor);
        rebuilds += 1;
        version = rebuilds;
        vbKey = $"{Key}/vb";
        ibKey = $"{Key}/ib";
        _ = Ready();
    }

    /// 描けるか。
    /// 描ける mesh は buffer を宣言し直すので、描く frame では毎回呼ぶ (`Renderer3d.Draw` が呼ぶ)。
    public bool Ready()
    {
        if (Data is not { } data || IndexCount == 0) return false;
        Vb = Gfx.UseBuffer(vbKey, verts, version);
        Ib = Gfx.UseIndices(ibKey, data.Indices, version);
        return true;
    }
}
