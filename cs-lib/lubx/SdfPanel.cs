namespace Lubx;

using Lub;
using TinySystem;

/// `Sdf` の形の数を、画面の部品 (`Ui`) で動かして確かめる。
///
/// ```
/// if (SdfPanel.Draw(shape)) mesh3d.Rebuild(Sdf.ToMesh(shape, 64));
/// ```
///
/// 動かした数は `SdfShape.Params` に入るだけで、コードには残らない。気に入った数は、コードに書き写す。
static class SdfPanel
{
    // The fields that begin with the two ends of a stick
    static readonly List<string> Ends = ["ax", "ay", "az", "bx", "by", "bz"];

    /// shape とその元の形の部品を、木にして置く。`Ui.BeginWindow` と `Ui.EndWindow` の間で呼ぶ。
    /// どれかの数が変わった frame は true。
    public static bool Draw(SdfShape shape) => Node(shape, "/");

    // The path tells the parts of one shape from those of another, and stays the same when a shape is folded.
    static bool Node(SdfShape shape, string path)
    {
        var name = shape.Name == "" ? Sdf.OpName(shape.Op) : $"{Sdf.OpName(shape.Op)} ({shape.Name})";
        if (!Ui.TreeNode($"{name}##{path}", true)) return false;
        var changed = Numbers(shape, path);
        if (shape.A is { } a) changed = Node(a, $"{path}a/") || changed;
        if (shape.B is { } b) changed = Node(b, $"{path}b/") || changed;
        Ui.TreePop();
        return changed;
    }

    static bool Numbers(SdfShape shape, string path) => shape.Op switch
    {
        MeshSdfOp.Sphere => Drag(shape, 0, ["r"], 0.005f, path),
        MeshSdfOp.Box => Drag(shape, 0, ["hx", "hy", "hz"], 0.005f, path),
        MeshSdfOp.RoundBox or MeshSdfOp.BoxFrame => Drag(shape, 0, ["hx", "hy", "hz", "e"], 0.005f, path),
        MeshSdfOp.Ellipsoid => Drag(shape, 0, ["rx", "ry", "rz"], 0.005f, path),
        MeshSdfOp.Capsule or MeshSdfOp.CappedCylinder =>
            Drag(shape, 0, Ends, 0.01f, path) | Drag(shape, 6, ["r"], 0.005f, path),
        MeshSdfOp.RoundCone or MeshSdfOp.CappedCone =>
            Drag(shape, 0, Ends, 0.01f, path) | Drag(shape, 6, ["ra", "rb"], 0.005f, path),
        MeshSdfOp.Vesica => Drag(shape, 0, Ends, 0.01f, path) | Drag(shape, 6, ["w"], 0.005f, path),
        MeshSdfOp.RoundedCylinder => Drag(shape, 0, ["r", "h", "e"], 0.005f, path),
        MeshSdfOp.Torus => Drag(shape, 0, ["rmajor", "rminor"], 0.005f, path),
        MeshSdfOp.CappedTorus => Drag(shape, 0, ["angle", "rmajor", "rminor"], 0.005f, path),
        MeshSdfOp.Link => Drag(shape, 0, ["le", "rmajor", "rminor"], 0.005f, path),
        MeshSdfOp.HexPrism or MeshSdfOp.TriPrism => Drag(shape, 0, ["h", "depth"], 0.005f, path),
        MeshSdfOp.Octahedron => Drag(shape, 0, ["s"], 0.005f, path),
        MeshSdfOp.Pyramid => Drag(shape, 0, ["w", "h"], 0.005f, path),
        MeshSdfOp.CutSphere => Drag(shape, 0, ["r", "h"], 0.005f, path),
        MeshSdfOp.SolidAngle => Drag(shape, 0, ["angle", "r"], 0.005f, path),
        MeshSdfOp.Rhombus => Drag(shape, 0, ["la", "lb", "h", "r"], 0.005f, path),
        MeshSdfOp.Move => Drag(shape, 0, ["x", "y", "z"], 0.01f, path),
        MeshSdfOp.Scale => Drag(shape, 0, ["s"], 0.005f, path),
        MeshSdfOp.Elongate => Drag(shape, 0, ["hx", "hy", "hz"], 0.005f, path),
        MeshSdfOp.Twist or MeshSdfOp.Bend => Drag(shape, 0, ["k"], 0.01f, path),
        MeshSdfOp.Repeat => Drag(shape, 0, ["sx", "sy", "sz"], 0.005f, path),
        MeshSdfOp.Revolve => Drag(shape, 0, ["o"], 0.005f, path),
        MeshSdfOp.Extrude => Drag(shape, 0, ["h"], 0.005f, path),
        MeshSdfOp.Displace => Drag(shape, 0, ["amp", "freq"], 0.005f, path),
        MeshSdfOp.Onion => Drag(shape, 0, ["t"], 0.002f, path),
        MeshSdfOp.Paint =>
            Albedo(shape, path) | Slide(shape, 3, "metallic", path) | Slide(shape, 4, "roughness", path),
        MeshSdfOp.Bone => Drag(shape, 0, ["px", "py", "pz"], 0.01f, path),
        MeshSdfOp.Smin or MeshSdfOp.Ssub or MeshSdfOp.Smax => Drag(shape, 0, ["k"], 0.002f, path),
        MeshSdfOp.Round or MeshSdfOp.UnionChamfer or MeshSdfOp.IntersectChamfer or MeshSdfOp.SubtractChamfer
            or MeshSdfOp.UnionStairs or MeshSdfOp.Pipe or MeshSdfOp.Engrave => Drag(shape, 0, ["r"], 0.002f, path),
        MeshSdfOp.Groove or MeshSdfOp.Tongue => Drag(shape, 0, ["ra", "rb"], 0.002f, path),
        // The four numbers of a rotation mean nothing one by one, and a count is not a number to drag
        MeshSdfOp.Rotate or MeshSdfOp.PolarRepeat => false,
        MeshSdfOp.MirrorX or MeshSdfOp.MirrorY or MeshSdfOp.MirrorZ or MeshSdfOp.Union or MeshSdfOp.Subtract
            or MeshSdfOp.Intersect or MeshSdfOp.Xor => false,
    };

    // One part for each field, for the numbers from first on. speed is the change for a pixel of the mouse.
    static bool Drag(SdfShape shape, int first, List<string> fields, float speed, string path)
    {
        var changed = false;
        for (var i = 0; i < fields.Count; i++)
        {
            var value = shape.Params[first + i];
            changed = Put(shape, first + i, Ui.DragFloat($"{fields[i]}##{path}", value, speed, 0, 0)) || changed;
        }
        return changed;
    }

    static bool Slide(SdfShape shape, int index, string field, string path) =>
        Put(shape, index, Ui.SliderFloat($"{field}##{path}", shape.Params[index], 0, 1));

    static bool Albedo(SdfShape shape, string path)
    {
        var color = Ui.ColorEdit($"albedo##{path}", new Color(shape.Params[0], shape.Params[1], shape.Params[2]));
        return Put(shape, 0, color.R) | Put(shape, 1, color.G) | Put(shape, 2, color.B);
    }

    static bool Put(SdfShape shape, int index, float value)
    {
        if (shape.Params[index] == value) return false;
        shape.Params[index] = value;
        return true;
    }
}
