namespace Lubx;

using Lub;
using TinySystem;

/// `Sdf` の形の数を、画面の部品 (`Ui`) で動かして確かめる。
///
/// ```
/// SdfPanel.Draw(shape);
/// mesh3d.SetSdf(shape, 64);
/// ```
///
/// 動かした数は `SdfShape.Params` に入るだけで、コードには残らない。気に入った数は、コードに書き写す。
static class SdfPanel
{
    // The two ends of a stick
    static readonly SdfNumbers Ends = new SdfNumbers(0, ["ax", "ay", "az", "bx", "by", "bz"], 0.01f);

    /// shape とその元の形の部品を、木にして置く。`Ui.BeginWindow` と `Ui.EndWindow` の間で呼ぶ。
    public static void Draw(SdfShape shape) => Node(shape, "/");

    // The path tells the parts of one shape from those of another, and stays the same when a shape is folded.
    static void Node(SdfShape shape, string path)
    {
        var name = shape.Name == "" ? Sdf.OpName(shape.Op) : $"{Sdf.OpName(shape.Op)} ({shape.Name})";
        if (!Ui.TreeNode($"{name}##{path}", true)) return;
        if (shape.Op == MeshSdfOp.Paint) Paint(shape, path);
        foreach (var numbers in NumbersOf(shape.Op)) Drag(shape, numbers, path);
        if (shape.A is { } a) Node(a, $"{path}a/");
        if (shape.B is { } b) Node(b, $"{path}b/");
        Ui.TreePop();
    }

    // What can be dragged. A color has parts of its own.
    static List<SdfNumbers> NumbersOf(MeshSdfOp op) => op switch
    {
        MeshSdfOp.Sphere => [new SdfNumbers(0, ["r"], 0.005f)],
        MeshSdfOp.Box => [new SdfNumbers(0, ["hx", "hy", "hz"], 0.005f)],
        MeshSdfOp.RoundBox or MeshSdfOp.BoxFrame => [new SdfNumbers(0, ["hx", "hy", "hz", "e"], 0.005f)],
        MeshSdfOp.Ellipsoid => [new SdfNumbers(0, ["rx", "ry", "rz"], 0.005f)],
        MeshSdfOp.Capsule or MeshSdfOp.CappedCylinder => [Ends, new SdfNumbers(6, ["r"], 0.005f)],
        MeshSdfOp.RoundCone or MeshSdfOp.CappedCone => [Ends, new SdfNumbers(6, ["ra", "rb"], 0.005f)],
        MeshSdfOp.Vesica => [Ends, new SdfNumbers(6, ["w"], 0.005f)],
        MeshSdfOp.RoundedCylinder => [new SdfNumbers(0, ["r", "h", "e"], 0.005f)],
        MeshSdfOp.Torus => [new SdfNumbers(0, ["rmajor", "rminor"], 0.005f)],
        MeshSdfOp.CappedTorus => [new SdfNumbers(0, ["angle", "rmajor", "rminor"], 0.005f)],
        MeshSdfOp.Link => [new SdfNumbers(0, ["le", "rmajor", "rminor"], 0.005f)],
        MeshSdfOp.HexPrism or MeshSdfOp.TriPrism => [new SdfNumbers(0, ["h", "depth"], 0.005f)],
        MeshSdfOp.Octahedron => [new SdfNumbers(0, ["s"], 0.005f)],
        MeshSdfOp.Pyramid => [new SdfNumbers(0, ["w", "h"], 0.005f)],
        MeshSdfOp.CutSphere => [new SdfNumbers(0, ["r", "h"], 0.005f)],
        MeshSdfOp.SolidAngle => [new SdfNumbers(0, ["angle", "r"], 0.005f)],
        MeshSdfOp.Rhombus => [new SdfNumbers(0, ["la", "lb", "h", "r"], 0.005f)],
        MeshSdfOp.Move => [new SdfNumbers(0, ["x", "y", "z"], 0.01f)],
        MeshSdfOp.Scale => [new SdfNumbers(0, ["s"], 0.005f)],
        MeshSdfOp.Elongate => [new SdfNumbers(0, ["hx", "hy", "hz"], 0.005f)],
        MeshSdfOp.Twist or MeshSdfOp.Bend => [new SdfNumbers(0, ["k"], 0.01f)],
        MeshSdfOp.Repeat => [new SdfNumbers(0, ["sx", "sy", "sz"], 0.005f)],
        MeshSdfOp.Revolve => [new SdfNumbers(0, ["o"], 0.005f)],
        MeshSdfOp.Extrude => [new SdfNumbers(0, ["h"], 0.005f)],
        MeshSdfOp.Displace => [new SdfNumbers(0, ["amp", "freq"], 0.005f)],
        MeshSdfOp.Onion => [new SdfNumbers(0, ["t"], 0.002f)],
        MeshSdfOp.Bone => [new SdfNumbers(0, ["px", "py", "pz"], 0.01f)],
        MeshSdfOp.Smin or MeshSdfOp.Ssub or MeshSdfOp.Smax => [new SdfNumbers(0, ["k"], 0.002f)],
        MeshSdfOp.Round or MeshSdfOp.UnionChamfer or MeshSdfOp.IntersectChamfer or MeshSdfOp.SubtractChamfer
            or MeshSdfOp.UnionStairs or MeshSdfOp.Pipe or MeshSdfOp.Engrave => [new SdfNumbers(0, ["r"], 0.002f)],
        MeshSdfOp.Groove or MeshSdfOp.Tongue => [new SdfNumbers(0, ["ra", "rb"], 0.002f)],
        // The four numbers of a rotation mean nothing one by one, and a count is not a number to drag
        MeshSdfOp.Rotate or MeshSdfOp.PolarRepeat => [],
        MeshSdfOp.Paint or MeshSdfOp.MirrorX or MeshSdfOp.MirrorY or MeshSdfOp.MirrorZ or MeshSdfOp.Union
            or MeshSdfOp.Subtract or MeshSdfOp.Intersect or MeshSdfOp.Xor => [],
    };

    static void Drag(SdfShape shape, SdfNumbers numbers, string path)
    {
        for (var i = 0; i < numbers.Fields.Count; i++)
        {
            var at = numbers.First + i;
            shape.Params[at] = Ui.DragFloat($"{numbers.Fields[i]}##{path}", shape.Params[at], numbers.Speed, 0, 0);
        }
    }

    static void Paint(SdfShape shape, string path)
    {
        var color = Ui.ColorEdit($"albedo##{path}", new Color(shape.Params[0], shape.Params[1], shape.Params[2]));
        shape.Params[0] = color.R;
        shape.Params[1] = color.G;
        shape.Params[2] = color.B;
        shape.Params[3] = Ui.SliderFloat($"metallic##{path}", shape.Params[3], 0, 1);
        shape.Params[4] = Ui.SliderFloat($"roughness##{path}", shape.Params[4], 0, 1);
    }
}

/// `SdfShape.Params` の First 番目から並ぶ数の名前。Speed は、mouse 1 画素で動く量。
record struct SdfNumbers(int First, List<string> Fields, float Speed);
