namespace Lubx;

using Lub;
using TinySystem;

/// 形を、球や箱の足し引きで作る。
/// `Sdf` で元になる形を作り、`SdfShape` のメソッドをつないで動かしたり合わせたりして、`Mesh3d.SetSdf` で描く mesh にする。
///
/// ```
/// var body = Sdf.Sphere(0.72f).Move(new Vec3(0, -0.42f, 0));
/// var head = Sdf.Sphere(0.46f).Move(new Vec3(0, 0.48f, 0));
/// mesh3d.SetSdf(body.Smin(head, 0.22f).Paint(Color.Hex(0xC05030)), 64);
/// ```
///
/// 形はどれも原点を中心に作る。
/// 大きさは半分の長さ (中心から端まで) で渡す。
static class Sdf
{
    /// 球。
    public static SdfShape Sphere(float r) => Leaf(MeshSdfOp.Sphere, [r]);

    /// 箱。
    public static SdfShape Box(Vec3 halfSize) => Leaf(MeshSdfOp.Box, [halfSize.X, halfSize.Y, halfSize.Z]);

    /// 縁と角を半径 r で丸めた箱。外の大きさは `Box` と同じ。
    public static SdfShape RoundBox(Vec3 halfSize, float r) =>
        Leaf(MeshSdfOp.RoundBox, [halfSize.X, halfSize.Y, halfSize.Z, r]);

    /// 箱の 12 本の辺だけを残した枠。e は棒の太さの半分。
    public static SdfShape BoxFrame(Vec3 halfSize, float e) =>
        Leaf(MeshSdfOp.BoxFrame, [halfSize.X, halfSize.Y, halfSize.Z, e]);

    /// 軸ごとに半径の違う球。
    /// 面の位置は正しいが、離れた所の距離は近い値なので、`Round` や `Onion` の厚さは一様にならない。
    public static SdfShape Ellipsoid(Vec3 radii) => Leaf(MeshSdfOp.Ellipsoid, [radii.X, radii.Y, radii.Z]);

    /// a から b までの、端の丸い棒。
    public static SdfShape Capsule(Vec3 a, Vec3 b, float r) =>
        Leaf(MeshSdfOp.Capsule, [a.X, a.Y, a.Z, b.X, b.Y, b.Z, r]);

    /// a から b までの、太さの変わる端の丸い棒。半径は a で ra、b で rb。
    /// 角、しっぽ、指に使う。端の半径をそろえて折れ線の順に並べると、なめらかにつながった管になる。
    public static SdfShape RoundCone(Vec3 a, Vec3 b, float ra, float rb) =>
        Leaf(MeshSdfOp.RoundCone, [a.X, a.Y, a.Z, b.X, b.Y, b.Z, ra, rb]);

    /// a から b までの、端の平らな棒。
    public static SdfShape CappedCylinder(Vec3 a, Vec3 b, float r) =>
        Leaf(MeshSdfOp.CappedCylinder, [a.X, a.Y, a.Z, b.X, b.Y, b.Z, r]);

    /// a から b までの、太さの変わる端の平らな棒。半径は a で ra、b で rb。rb が 0 なら円錐。
    public static SdfShape CappedCone(Vec3 a, Vec3 b, float ra, float rb) =>
        Leaf(MeshSdfOp.CappedCone, [a.X, a.Y, a.Z, b.X, b.Y, b.Z, ra, rb]);

    /// Y 軸に沿った円柱の、上と下の縁を半径 e で丸めたもの。h は高さの半分。
    public static SdfShape RoundedCylinder(float r, float h, float e) => Leaf(MeshSdfOp.RoundedCylinder, [r, h, e]);

    /// XZ 平面に寝た輪。rMajor は輪の半径、rMinor は太さの半径。
    public static SdfShape Torus(float rMajor, float rMinor) => Leaf(MeshSdfOp.Torus, [rMajor, rMinor]);

    /// XY 平面に立つ、途切れた輪。+Y から左右に angle ラジアンずつ残す (π なら全部)。
    /// 笑った口は、Z 軸のまわりに π 回して下に向ける。
    public static SdfShape CappedTorus(float angle, float rMajor, float rMinor) =>
        Leaf(MeshSdfOp.CappedTorus, [angle, rMajor, rMinor]);

    /// 鎖の輪。XY 平面に立つ輪を、Y に le ずつ伸ばしたもの。
    public static SdfShape Link(float le, float rMajor, float rMinor) => Leaf(MeshSdfOp.Link, [le, rMajor, rMinor]);

    /// Z 軸に沿った六角柱。h は中心から平らな上の辺まで、depth は奥行きの半分。
    public static SdfShape HexPrism(float h, float depth) => Leaf(MeshSdfOp.HexPrism, [h, depth]);

    /// Z 軸に沿った、頂点が上の正三角柱。頂点は y = h、底は y = -h / 2、depth は奥行きの半分。
    /// 離れた所の距離は `Ellipsoid` と同じく近い値。
    public static SdfShape TriPrism(float h, float depth) => Leaf(MeshSdfOp.TriPrism, [h, depth]);

    /// 正八面体。s は中心から頂点まで。
    public static SdfShape Octahedron(float s) => Leaf(MeshSdfOp.Octahedron, [s]);

    /// 四角錐。底は y = 0 にあり、辺の半分が w、頂点は (0, h, 0)。
    public static SdfShape Pyramid(float w, float h) => Leaf(MeshSdfOp.Pyramid, [w, h]);

    /// 半径 r の球の、y = h より上だけ。
    public static SdfShape CutSphere(float r, float h) => Leaf(MeshSdfOp.CutSphere, [r, h]);

    /// 半径 r の球の、+Y から angle ラジアンまでの部分。頂点が原点にあり、底が球の面の円錐。
    public static SdfShape SolidAngle(float angle, float r) => Leaf(MeshSdfOp.SolidAngle, [angle, r]);

    /// XZ 平面のひし形を Y に厚くしたもの。la と lb は x と z の対角線の半分、h は厚さの半分、r は角の丸み。
    public static SdfShape Rhombus(float la, float lb, float h, float r) => Leaf(MeshSdfOp.Rhombus, [la, lb, h, r]);

    /// a と b でとがり、真ん中の半径が w のレンズ。葉、花びら、目に使う。
    public static SdfShape Vesica(Vec3 a, Vec3 b, float w) =>
        Leaf(MeshSdfOp.Vesica, [a.X, a.Y, a.Z, b.X, b.Y, b.Z, w]);

    static SdfShape Leaf(MeshSdfOp op, List<float> numbers) => new SdfShape { Op = op, Params = numbers };

    /// 形を mesh にする。
    /// n は、一番長い辺に並べる格子点の数で、4 から 512 まで。大きいほど細かく、遅い。
    /// `Bone` を付けた形なら、骨の重みも作る。skinK は、骨の境目の重みを混ぜる幅で、0 なら混ぜない。
    public static MeshData ToMesh(SdfShape shape, int n, float skinK = 0.1f)
    {
        var nodes = Nodes(shape);
        return Mesh.SdfMesh(nodes, nodes.Count - 1, n, skinK);
    }

    /// 形を、`Mesh.SdfMesh` に渡す節の列にする。根は最後の節。
    public static List<SdfNode> Nodes(SdfShape shape)
    {
        List<SdfNode> nodes = [];
        _ = Flatten(shape, nodes);
        return nodes;
    }

    // Adds the children before their parent, and gives the place of the shape in the list.
    static int Flatten(SdfShape shape, List<SdfNode> nodes)
    {
        var a = shape.A is { } first ? Flatten(first, nodes) : -1;
        var b = shape.B is { } second ? Flatten(second, nodes) : -1;
        nodes.Add(new SdfNode(shape.Op, a, b, [.. shape.Params], shape.Name));
        return nodes.Count - 1;
    }

    /// op の名前。`SdfPanel` に出る。
    public static string OpName(MeshSdfOp op) => op switch
    {
        MeshSdfOp.Sphere => "sphere",
        MeshSdfOp.Box => "box",
        MeshSdfOp.Capsule => "capsule",
        MeshSdfOp.Torus => "torus",
        MeshSdfOp.RoundCone => "round_cone",
        MeshSdfOp.RoundBox => "round_box",
        MeshSdfOp.BoxFrame => "box_frame",
        MeshSdfOp.Ellipsoid => "ellipsoid",
        MeshSdfOp.CappedCylinder => "capped_cylinder",
        MeshSdfOp.CappedCone => "capped_cone",
        MeshSdfOp.RoundedCylinder => "rounded_cylinder",
        MeshSdfOp.CappedTorus => "capped_torus",
        MeshSdfOp.Link => "link",
        MeshSdfOp.HexPrism => "hex_prism",
        MeshSdfOp.TriPrism => "tri_prism",
        MeshSdfOp.Octahedron => "octahedron",
        MeshSdfOp.Pyramid => "pyramid",
        MeshSdfOp.CutSphere => "cut_sphere",
        MeshSdfOp.SolidAngle => "solid_angle",
        MeshSdfOp.Rhombus => "rhombus",
        MeshSdfOp.Vesica => "vesica",
        MeshSdfOp.Move => "move",
        MeshSdfOp.Rotate => "rotate",
        MeshSdfOp.Scale => "scale",
        MeshSdfOp.MirrorX => "mirror_x",
        MeshSdfOp.MirrorY => "mirror_y",
        MeshSdfOp.MirrorZ => "mirror_z",
        MeshSdfOp.Elongate => "elongate",
        MeshSdfOp.Twist => "twist",
        MeshSdfOp.Bend => "bend",
        MeshSdfOp.Repeat => "repeat",
        MeshSdfOp.PolarRepeat => "polar_repeat",
        MeshSdfOp.Revolve => "revolve",
        MeshSdfOp.Extrude => "extrude",
        MeshSdfOp.Displace => "displace",
        MeshSdfOp.Round => "round",
        MeshSdfOp.Onion => "onion",
        MeshSdfOp.Paint => "paint",
        MeshSdfOp.Bone => "bone",
        MeshSdfOp.Union => "union",
        MeshSdfOp.Smin => "smin",
        MeshSdfOp.Subtract => "subtract",
        MeshSdfOp.Ssub => "ssub",
        MeshSdfOp.Intersect => "intersect",
        MeshSdfOp.Smax => "smax",
        MeshSdfOp.Xor => "xor",
        MeshSdfOp.UnionChamfer => "union_chamfer",
        MeshSdfOp.IntersectChamfer => "intersect_chamfer",
        MeshSdfOp.SubtractChamfer => "subtract_chamfer",
        MeshSdfOp.UnionStairs => "union_stairs",
        MeshSdfOp.Groove => "groove",
        MeshSdfOp.Tongue => "tongue",
        MeshSdfOp.Pipe => "pipe",
        MeshSdfOp.Engrave => "engrave",
    };
}

/// `Sdf` の形。
/// メソッドは自分を変えずに、新しい形を返す。1 つの形を何か所で使ってもよい。
class SdfShape
{
    public required MeshSdfOp Op;
    /// Op の数。並びは `SdfNode` にある。`SdfPanel` はここを書き換える。
    public required List<float> Params;
    /// 元になる形。`Sdf` で作ったものには無い。
    public SdfShape? A = null;
    /// 2 つを合わせる Op の、もう 1 つの形。
    public SdfShape? B = null;
    /// `Bone` の名前。ほかでは空。
    public string Name = "";

    SdfShape Then(MeshSdfOp op, List<float> numbers) => new SdfShape { Op = op, Params = numbers, A = this };

    SdfShape With(SdfShape b, MeshSdfOp op, List<float> numbers) =>
        new SdfShape { Op = op, Params = numbers, A = this, B = b };

    /// by だけ動かす。
    public SdfShape Move(Vec3 by) => Then(MeshSdfOp.Move, [by.X, by.Y, by.Z]);

    /// axis のまわりに rad ラジアン回す。
    public SdfShape Rotate(Vec3 axis, float rad)
    {
        var q = Quat.FromAxisAngle(axis, rad);
        return Then(MeshSdfOp.Rotate, [q.X, q.Y, q.Z, q.W]);
    }

    /// s 倍の大きさにする。
    public SdfShape Scale(float s) => Then(MeshSdfOp.Scale, [s]);

    /// x が正の側を、負の側にも映す。
    public SdfShape MirrorX() => Then(MeshSdfOp.MirrorX, []);

    /// y が正の側を、負の側にも映す。
    public SdfShape MirrorY() => Then(MeshSdfOp.MirrorY, []);

    /// z が正の側を、負の側にも映す。
    public SdfShape MirrorZ() => Then(MeshSdfOp.MirrorZ, []);

    /// 原点で切り開いて、軸ごとに両側へ by ずつ離し、間を切り口の形で埋める。
    /// 球から角の丸い箱、輪からトラックの形ができる。
    public SdfShape Elongate(Vec3 by) => Then(MeshSdfOp.Elongate, [by.X, by.Y, by.Z]);

    /// Y 軸のまわりに、高さ 1 ごとに k ラジアンねじる。
    /// 強くねじると、面が荒れる。
    public SdfShape Twist(float k) => Then(MeshSdfOp.Twist, [k]);

    /// X 軸に沿って、長さ 1 ごとに k ラジアン、+Y のほうへ曲げる。
    /// 強く曲げると、面が荒れる。
    public SdfShape Bend(float k) => Then(MeshSdfOp.Bend, [k]);

    /// 間隔 spacing で、軸ごとに両側へ nx、ny、nz 個ずつ並べる (原点のものを入れて 2n + 1 個)。
    /// 間隔が 0 の軸には並べない。
    /// 間隔の半分からはみ出す形は、隣との境に切れ目が出る。
    public SdfShape Repeat(Vec3 spacing, int nx, int ny, int nz) =>
        Then(MeshSdfOp.Repeat, [spacing.X, spacing.Y, spacing.Z, nx, ny, nz]);

    /// Y 軸のまわりに n 個並べる。花びら、歯車の歯、光の筋に使う。
    /// 1 つ目が自分なので、+X の側に置いておく。隣の 360 / n 度にはみ出すと、境に切れ目が出る。
    public SdfShape PolarRepeat(int n) => Then(MeshSdfOp.PolarRepeat, [n]);

    /// z = 0 の切り口を X に o ずらし、Y 軸のまわりに 1 周させた形。壺、コップ、瓶、ドーナツができる。
    /// 切り口は x >= -o の側に置く。
    public SdfShape Revolve(float o) => Then(MeshSdfOp.Revolve, [o]);

    /// z = 0 の切り口を、Z の両側へ h ずつ伸ばした形。縁はとがるので、丸めるなら `Round`。
    public SdfShape Extrude(float h) => Then(MeshSdfOp.Extrude, [h]);

    /// 面を noise で最大 amp だけでこぼこにする。岩、雲、木の幹に使う。
    /// freq は長さ 1 の中の波の数、octaves は重ねる細かさの数 (1 から 8)、seed は模様の番号。
    /// amp を大きくしすぎると、面が荒れる。
    public SdfShape Displace(float amp, float freq, int octaves, int seed) =>
        Then(MeshSdfOp.Displace, [amp, freq, octaves, seed]);

    /// 面を r だけ外へふくらませ、角を丸める。負なら内へけずる。
    public SdfShape Round(float r) => Then(MeshSdfOp.Round, [r]);

    /// 面だけを厚さ t の殻にする。中は空で、`Subtract` などで切ると見える。
    public SdfShape Onion(float t) => Then(MeshSdfOp.Onion, [t]);

    /// 色と質感を付ける。
    /// metallic は金属か (0 か 1)、roughness は表面のざらつき (0 から 1)。
    /// 先に付けたものが残る。`Smin` などでは、形と同じように混ざる。`Subtract` の切り口は、けずったほうの色になる。
    public SdfShape Paint(Color color, float metallic = 0, float roughness = 0.8f) =>
        Then(MeshSdfOp.Paint, [color.R, color.G, color.B, metallic, roughness]);

    /// 骨を付ける。自分の全部が、この骨で動く。
    /// pivot は付け根の位置。
    /// 骨と骨の境目の重みは、面からの近さで決まる (`Sdf.ToMesh` の skinK)。
    /// `MirrorX` の内側に付けると左右が 1 つの骨になるので、別々に動かすものは外側で 1 つずつ付ける。
    public SdfShape Bone(string name, Vec3 pivot) =>
        new SdfShape { Op = MeshSdfOp.Bone, Params = [pivot.X, pivot.Y, pivot.Z], A = this, Name = name };

    /// b と合わせる。
    public SdfShape Union(SdfShape b) => With(b, MeshSdfOp.Union, []);

    /// b と合わせ、境目を幅 k でなめらかにつなぐ。
    public SdfShape Smin(SdfShape b, float k) => With(b, MeshSdfOp.Smin, [k]);

    /// b をけずり取る。
    public SdfShape Subtract(SdfShape b) => With(b, MeshSdfOp.Subtract, []);

    /// b をけずり取り、縁を幅 k で丸める。
    public SdfShape Ssub(SdfShape b, float k) => With(b, MeshSdfOp.Ssub, [k]);

    /// b と重なる所だけを残す。
    public SdfShape Intersect(SdfShape b) => With(b, MeshSdfOp.Intersect, []);

    /// b と重なる所だけを残し、縁を幅 k で丸める。
    public SdfShape Smax(SdfShape b, float k) => With(b, MeshSdfOp.Smax, [k]);

    /// どちらか片方だけの所を残す。
    public SdfShape Xor(SdfShape b) => With(b, MeshSdfOp.Xor, []);

    /// b と合わせ、境目を幅 r の 45 度の面でつなぐ。
    public SdfShape UnionChamfer(SdfShape b, float r) => With(b, MeshSdfOp.UnionChamfer, [r]);

    /// b と重なる所だけを残し、縁を幅 r で面取りする。
    public SdfShape IntersectChamfer(SdfShape b, float r) => With(b, MeshSdfOp.IntersectChamfer, [r]);

    /// b をけずり取り、縁を幅 r で面取りする。
    public SdfShape SubtractChamfer(SdfShape b, float r) => With(b, MeshSdfOp.SubtractChamfer, [r]);

    /// b と合わせ、境目を幅 r の階段の形でつなぐ。n は階段を刻む数。
    public SdfShape UnionStairs(SdfShape b, float r, int n) => With(b, MeshSdfOp.UnionStairs, [r, n]);

    /// b の面に沿って、深さ ra、幅の半分が rb の溝を掘る。
    public SdfShape Groove(SdfShape b, float ra, float rb) => With(b, MeshSdfOp.Groove, [ra, rb]);

    /// b の面に沿って、高さ ra、幅の半分が rb の帯を盛る。
    public SdfShape Tongue(SdfShape b, float ra, float rb) => With(b, MeshSdfOp.Tongue, [ra, rb]);

    /// b の面と交わる線に沿った、半径 r の管だけにする。
    public SdfShape Pipe(SdfShape b, float r) => With(b, MeshSdfOp.Pipe, [r]);

    /// b の面に沿って、深さ r の V 字の溝を彫る。
    public SdfShape Engrave(SdfShape b, float r) => With(b, MeshSdfOp.Engrave, [r]);
}
