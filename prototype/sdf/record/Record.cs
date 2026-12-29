// Throwaway. Every word of Sdf, once as the tree and once as the function of a place. same.c asks src/sdf.c about the tree at the same points.
using Lub;
using Lubx;
using TinySystem;

class Record : IGame
{
    Random random = new Random { Seed = 7 };

    float Next() => random.NextSingle() * 2.6f - 1.3f;

    int differ = 0;

    // The function writes the tree that someone would write by hand
    void Case(string name, SdfShape tree, Func<SdfPoint, SdfSurface> shape)
    {
        if (SdfTape.TreeOf(shape) is not { } said)
        {
            differ++;
            Console.WriteLine($"{name}: no tree");
            return;
        }
        var (a, b) = (Sdf.Nodes(tree), Sdf.Nodes(said));
        var same = a.Count == b.Count;
        for (var i = 0; same && i < a.Count; i++)
        {
            same = a[i].Op == b[i].Op && a[i].A == b[i].A && a[i].B == b[i].B && a[i].Name == b[i].Name && a[i].Params.Count == b[i].Params.Count;
            for (var k = 0; same && k < a[i].Params.Count; k++) same = a[i].Params[k] == b[i].Params[k];
        }
        if (!same) differ++;
        Console.WriteLine($"{name}: {(same ? "the same" : "DIFFERENT")}, {a.Count} and {b.Count} nodes");
    }

    public void Init()
    {
        var a = new Vec3(-0.2f, -0.3f, 0.1f);
        var b = new Vec3(0.3f, 0.5f, -0.2f);
        var by = new Vec3(0.2f, -0.1f, 0.3f);
        var axis = new Vec3(0.3f, 1, 0.2f);
        var red = new Color(0.9f, 0.2f, 0.1f);
        var blue = new Color(0.1f, 0.3f, 0.8f);
        var half = new Vec3(0.5f, 0.3f, 0.4f);
        Case("sphere", Sdf.Sphere(0.6f), p => p.Sphere(0.6f));
        Case("box", Sdf.Box(half), p => p.Box(half));
        Case("round_box", Sdf.RoundBox(half, 0.1f), p => p.RoundBox(half, 0.1f));
        Case("box_frame", Sdf.BoxFrame(half, 0.05f), p => p.BoxFrame(half, 0.05f));
        Case("ellipsoid", Sdf.Ellipsoid(half), p => p.Ellipsoid(half));
        Case("capsule", Sdf.Capsule(a, b, 0.2f), p => p.Capsule(a, b, 0.2f));
        Case("round_cone", Sdf.RoundCone(a, b, 0.3f, 0.1f), p => p.RoundCone(a, b, 0.3f, 0.1f));
        Case("round_cone_in", Sdf.RoundCone(a, b, 1.3f, 0.1f), p => p.RoundCone(a, b, 1.3f, 0.1f));
        Case("capped_cylinder", Sdf.CappedCylinder(a, b, 0.3f), p => p.CappedCylinder(a, b, 0.3f));
        Case("capped_cone", Sdf.CappedCone(a, b, 0.4f, 0.1f), p => p.CappedCone(a, b, 0.4f, 0.1f));
        Case("rounded_cylinder", Sdf.RoundedCylinder(0.5f, 0.3f, 0.1f), p => p.RoundedCylinder(0.5f, 0.3f, 0.1f));
        Case("torus", Sdf.Torus(0.6f, 0.2f), p => p.Torus(0.6f, 0.2f));
        Case("capped_torus", Sdf.CappedTorus(1.1f, 0.6f, 0.15f), p => p.CappedTorus(1.1f, 0.6f, 0.15f));
        Case("link", Sdf.Link(0.2f, 0.4f, 0.1f), p => p.Link(0.2f, 0.4f, 0.1f));
        Case("hex_prism", Sdf.HexPrism(0.5f, 0.3f), p => p.HexPrism(0.5f, 0.3f));
        Case("tri_prism", Sdf.TriPrism(0.5f, 0.3f), p => p.TriPrism(0.5f, 0.3f));
        Case("octahedron", Sdf.Octahedron(0.7f), p => p.Octahedron(0.7f));
        Case("pyramid", Sdf.Pyramid(0.5f, 0.8f), p => p.Pyramid(0.5f, 0.8f));
        Case("cut_sphere", Sdf.CutSphere(0.7f, 0.2f), p => p.CutSphere(0.7f, 0.2f));
        Case("solid_angle", Sdf.SolidAngle(0.6f, 0.8f), p => p.SolidAngle(0.6f, 0.8f));
        Case("rhombus", Sdf.Rhombus(0.6f, 0.4f, 0.1f, 0.05f), p => p.Rhombus(0.6f, 0.4f, 0.1f, 0.05f));
        Case("vesica", Sdf.Vesica(a, b, 0.2f), p => p.Vesica(a, b, 0.2f));

        Case("move", Sdf.Box(half).Move(by), p => p.Move(by).Box(half));
        Case("rotate", Sdf.Box(half).Rotate(axis, 0.7f), p => p.Rotate(axis, 0.7f).Box(half));
        Case("rotate_then_move", Sdf.Box(half).Rotate(axis, 0.7f).Move(by), p => p.Move(by).Rotate(axis, 0.7f).Box(half));
        Case("scale", Sdf.Box(half).Smin(Sdf.Sphere(0.4f).Move(by), 0.2f).Scale(1.4f), p => p.Scale(1.4f, q => q.Box(half).Smin(q.Move(by).Sphere(0.4f), 0.2f)));
        Case("mirror", Sdf.Sphere(0.3f).Move(new Vec3(0.4f, 0.3f, 0.2f)).MirrorX().MirrorY().MirrorZ(), p => p.MirrorZ().MirrorY().MirrorX().Move(new Vec3(0.4f, 0.3f, 0.2f)).Sphere(0.3f));
        Case("elongate", Sdf.Torus(0.4f, 0.1f).Elongate(by * new Vec3(1, -1, 1)), p => p.Elongate(by * new Vec3(1, -1, 1)).Torus(0.4f, 0.1f));
        Case("twist", Sdf.Box(half).Twist(1.2f), p => p.Twist(1.2f).Box(half));
        Case("bend", Sdf.Box(half).Bend(0.8f), p => p.Bend(0.8f).Box(half));
        Case("repeat", Sdf.Sphere(0.12f).Repeat(new Vec3(0.4f, 0, 0.5f), 2, 0, 1), p => p.Repeat(new Vec3(0.4f, 0, 0.5f), 2, 0, 1).Sphere(0.12f));
        Case("polar_repeat", Sdf.Sphere(0.15f).Move(new Vec3(0.7f, 0, 0)).PolarRepeat(5), p => p.PolarRepeat(5).Move(new Vec3(0.7f, 0, 0)).Sphere(0.15f));
        Case("revolve", Sdf.Box(new Vec3(0.1f, 0.4f, 0.1f)).Revolve(0.5f), p => p.Revolve(0.5f).Box(new Vec3(0.1f, 0.4f, 0.1f)));
        Case("extrude", Sdf.Torus(0.5f, 0.1f).Rotate(Vec3.Right, 1.5f).Extrude(0.3f), p => p.Extrude(0.3f, q => q.Rotate(Vec3.Right, 1.5f).Torus(0.5f, 0.1f)));
        Case("displace", Sdf.Sphere(0.6f).Displace(0.1f, 3, 4, 5), p => p.Displace(0.1f, 3, 4, 5, q => q.Sphere(0.6f)));
        Case("round", Sdf.Box(half).Round(0.1f), p => p.Box(half).Round(0.1f));
        Case("onion", Sdf.Box(half).Onion(0.05f), p => p.Box(half).Onion(0.05f));

        var one = Sdf.Box(half).Paint(red, 1, 0.3f);
        var two = Sdf.Sphere(0.45f).Move(by).Paint(blue, 0, 0.6f);
        Case("paint", one.Paint(blue), p => p.Box(half).Paint(red, 1, 0.3f).Paint(blue));
        Case("half_painted", one.Smin(Sdf.Sphere(0.45f).Move(by), 0.3f).Paint(blue, 0.5f, 0.1f), p => p.Box(half).Paint(red, 1, 0.3f).Smin(p.Move(by).Sphere(0.45f), 0.3f).Paint(blue, 0.5f, 0.1f));
        Case("union", one.Union(two), p => One(p).Union(Two(p)));
        Case("smin", one.Smin(two, 0.3f), p => One(p).Smin(Two(p), 0.3f));
        Case("subtract", one.Subtract(two), p => One(p).Subtract(Two(p)));
        Case("ssub", one.Ssub(two, 0.2f), p => One(p).Ssub(Two(p), 0.2f));
        Case("intersect", one.Intersect(two), p => One(p).Intersect(Two(p)));
        Case("smax", one.Smax(two, 0.2f), p => One(p).Smax(Two(p), 0.2f));
        Case("xor", one.Xor(two), p => One(p).Xor(Two(p)));
        Case("union_chamfer", one.UnionChamfer(two, 0.1f), p => One(p).UnionChamfer(Two(p), 0.1f));
        Case("intersect_chamfer", one.IntersectChamfer(two, 0.1f), p => One(p).IntersectChamfer(Two(p), 0.1f));
        Case("subtract_chamfer", one.SubtractChamfer(two, 0.1f), p => One(p).SubtractChamfer(Two(p), 0.1f));
        Case("union_stairs", one.UnionStairs(two, 0.2f, 4), p => One(p).UnionStairs(Two(p), 0.2f, 4));
        Case("groove", one.Groove(two, 0.05f, 0.04f), p => One(p).Groove(Two(p), 0.05f, 0.04f));
        Case("tongue", one.Tongue(two, 0.05f, 0.04f), p => One(p).Tongue(Two(p), 0.05f, 0.04f));
        Case("pipe", one.Pipe(two, 0.05f), p => One(p).Pipe(Two(p), 0.05f));
        Case("engrave", one.Engrave(two, 0.05f), p => One(p).Engrave(Two(p), 0.05f));
        Case("control: another number", Sdf.Sphere(0.6f), p => p.Sphere(0.61f));
        Case("control: another order", Sdf.Box(half).Rotate(axis, 0.7f).Move(by), p => p.Rotate(axis, 0.7f).Move(by).Box(half));
        Case("a formula", Sdf.Sphere(0.6f), p => p.Sphere(0.6f).Union(new SdfSurface(p.At.Y, 0, Vec3.Zero, 0, 0, 1, 1000)));
        Console.WriteLine($"{differ} differ");
    }

    static SdfSurface One(SdfPoint p) => p.Box(new Vec3(0.5f, 0.3f, 0.4f)).Paint(new Color(0.9f, 0.2f, 0.1f), 1, 0.3f);
    static SdfSurface Two(SdfPoint p) => p.Move(new Vec3(0.2f, -0.1f, 0.3f)).Sphere(0.45f).Paint(new Color(0.1f, 0.3f, 0.8f), 0, 0.6f);

    public void Frame(float dt) { }
}
