namespace Lubx;

using Lub;
using TinySystem;

/// GPU で描く mesh。`Renderer3d.Draw` に渡す。
/// 形は、`Sdf` で作ったものを `SetSdf`、`Shapes` の部品を `SetParts`、`Io.LoadGltf` などの mesh を `SetData` で入れる。
/// どれも形を覚えるだけで、GPU には描くときに送るので、`Init` でも呼べる。
///
/// ```
/// if (App.JustLoaded())
/// {
///     snowman.SetSdf(Snowman(), 48);
///     house.SetParts(House());
/// }
/// ```
///
/// 頂点は `MeshLayout.PositionNormalColor`、骨のある mesh では `MeshLayout.PositionNormalColorSkin` の並びになる。
/// そのうち骨の番号 2 つは、float ではなく `int` として入る。
class Mesh3d
{
    /// 資源の key。頂点は `<Key>/vb`、index は `<Key>/ib`。
    public required string Key;
    /// いまの mesh。まだ入れていなければ null。
    public MeshData? Data = null;
    /// 宣言した頂点と index。`Ensure` が決め、mesh が無ければ null。
    public BufferRef? Vb = null;
    public BufferRef? Ib = null;
    public int IndexCount = 0;
    /// 頂点の数。
    public int VertexCount = 0;
    /// 骨があるか。
    public bool Skinned = false;

    // What the mesh was made of. null when it was given as it is.
    MeshSource? source = null;
    // Made again from these when the buffers were swept
    List<float> verts = [];
    int version = 0;
    string vbKey = "";
    string ibKey = "";

    // Counts the meshes of all, so that a new Mesh3d of a used key does not take up an old version
    static int meshes = 0;

    /// `Sdf` の形を入れる。
    /// 前と同じ形なら何もしない。細かい形を作り直すと、その frame は長くかかる。
    /// n と skinK は `Sdf.ToMesh` と同じ。
    public void SetSdf(SdfShape shape, int n, float skinK = 0.1f)
    {
        var next = new MeshSource { Nodes = Sdf.Nodes(shape), N = n, SkinK = skinK };
        if (source is { } made && made.IsSame(next)) return;
        SetData(Mesh.SdfMesh(next.Nodes, next.Nodes.Count - 1, n, skinK));
        source = next;
    }

    /// `Shapes` の部品を、1 つの mesh にして入れる。
    /// 前と同じ部品なら何もしない。
    public void SetParts(List<MeshPart> parts)
    {
        var next = new MeshSource { Parts = [.. parts] };
        if (source is { } made && made.IsSame(next)) return;
        SetData(Mesh.PartsMesh(parts));
        source = next;
    }

    /// mesh をそのまま入れる。
    /// 呼ぶたびに GPU に送り直すので、形が変わったときだけ呼ぶ。
    public void SetData(MeshData data)
    {
        Data = data;
        Skinned = data.Bones.Count > 0;
        IndexCount = data.Indices.Count;
        source = null;
        verts = Mesh.Interleave(data, Skinned ? MeshLayout.PositionNormalColorSkin : MeshLayout.PositionNormalColor);
        VertexCount = verts.Count / (Skinned ? 20 : 16);
        // The number of a bone is an int for the corners (SkinnedCorner), and the layout has it as a float
        if (Skinned)
        {
            for (var at = 16; at < verts.Count; at += 20)
            {
                verts[at] = Bits.ToFloat((int)verts[at]);
                verts[at + 2] = Bits.ToFloat((int)verts[at + 2]);
            }
        }
        meshes += 1;
        version = meshes;
        vbKey = $"{Key}/vb";
        ibKey = $"{Key}/ib";
    }

    /// GPU が計算した頂点を、3 つで三角 1 つとして入れる。
    /// 列はその frame のものなので、毎 frame 入れる。
    public void SetList(GpuList<MeshCorner> corners)
    {
        Data = null;
        source = null;
        Skinned = false;
        IndexCount = corners.Most;
        VertexCount = corners.Most;
        Vb = corners.Buffer;
        Ib = null;
    }

    /// 描く mesh があるか。
    public bool Ready() => IndexCount > 0;

    /// buffer を宣言する。
    /// `Renderer3d` は描く前に呼ぶ。
    /// 描かない frame が続くときに呼んでおくと、次に描く frame で GPU に送り直さない。
    public void Ensure()
    {
        if (Data is not { } data || !Ready()) return;
        Vb = Gfx.UseBuffer(vbKey, verts, version);
        Ib = Gfx.UseIndices(ibKey, data.Indices, version);
    }
}

/// GPU が計算する頂点。`MeshLayout.PositionNormalColor` と同じ並び。
record struct MeshCorner(Vec3 At, float Pad0, Vec3 Normal, float Pad1, Vec3 Color, float Pad2, Vec2 MetalRough, Vec2 Pad3)
{
    public static MeshCorner Of(Vec3 at, Vec3 normal, Vec3 color, float metallic, float roughness) => new MeshCorner(at, 0, normal, 0, color, 0, new Vec2(metallic, roughness), Vec2.Zero);
}

/// `Mesh3d` が、前と同じ形かを比べるために覚えるもの。
class MeshSource
{
    public List<SdfNode> Nodes = [];
    public int N = 0;
    public float SkinK = 0;
    public List<MeshPart> Parts = [];

    public bool IsSame(MeshSource other)
    {
        if (N != other.N || SkinK != other.SkinK) return false;
        if (Nodes.Count != other.Nodes.Count || Parts.Count != other.Parts.Count) return false;
        for (var i = 0; i < Parts.Count; i++)
        {
            if (Parts[i] != other.Parts[i]) return false;
        }
        for (var i = 0; i < Nodes.Count; i++)
        {
            if (!IsSameNode(Nodes[i], other.Nodes[i])) return false;
        }
        return true;
    }

    static bool IsSameNode(SdfNode a, SdfNode b)
    {
        if (a.Op != b.Op || a.A != b.A || a.B != b.B || a.Name != b.Name || a.Params.Count != b.Params.Count) return false;
        for (var i = 0; i < a.Params.Count; i++)
        {
            if (a.Params[i] != b.Params[i]) return false;
        }
        return true;
    }
}
