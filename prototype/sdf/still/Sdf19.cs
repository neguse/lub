// The snowman of samples/19_sdf as a function of a place. The GPU spreads a net over it in every frame, and Renderer3d draws the net like any other mesh.
using Lub;
using Lubx;

class Sdf19 : IGame
{
    // The longest side of the snowman is cut into this many cells. More of them show finer things and take longer.
    const int Cells = 71;

    Renderer3d renderer = new Renderer3d { Key = "sdf19", Background = new Color(0.09f, 0.09f, 0.12f) };
    Mesh3d mesh = new Mesh3d { Key = "sdf19" };
    float time = 0;
    bool waving = false;

    static SdfPoint Turn(SdfPoint p, Vec3 joint, float rad) => p.Move(joint).Rotate(new Vec3(0, 0, 1), rad).Move(-joint);

    static SdfSurface Model(SdfPoint p, float swing, float nod)
    {
        var body = p.Move(new Vec3(0, -0.42f, 0)).Sphere(0.72f);
        // What was a bone is a place that turns around a joint
        var face = Turn(p, new Vec3(0, 0.10f, 0), -nod);
        var head = face.Move(new Vec3(0, 0.48f, 0)).Sphere(0.46f);
        var left = Turn(p, new Vec3(0.56f, -0.32f, 0), -swing).Capsule(new Vec3(0.56f, -0.32f, 0), new Vec3(1.04f, 0.24f, 0), 0.13f);
        var right = Turn(p, new Vec3(-0.56f, -0.32f, 0), swing).Capsule(new Vec3(-0.56f, -0.32f, 0), new Vec3(-1.04f, 0.24f, 0), 0.13f);
        // The eyes are hollows, and a hollow has the color of the shape that cuts it out
        var eyes = face.MirrorX().Move(new Vec3(0.17f, 0.56f, -0.40f)).Sphere(0.11f).Paint(Color.Hex(0x1E2130), 0, 0.15f);

        // Smin joins two shapes with a soft seam, and Ssub cuts one out with a soft edge
        return body.Smin(head, 0.22f).Smin(left, 0.10f).Smin(right, 0.10f).Paint(Color.Hex(0xE58B52)).Ssub(eyes, 0.06f);
    }

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt * 0.96f;
        Sys.ProfileLines(App.Self, true);
        var spread = 0;
        foreach (var pass in Sys.TakeGpuPasses(App.Self)) if (pass.Target == "dispatch") spread++;
        Console.WriteLine($"calculated {spread}");
        var swing = waving ? Math.Sin(time * 4) * 0.5f : 0;
        var nod = waving ? Math.Sin(time * 2) * 0.10f : 0;

        // Three lists on the GPU: how far the surface is from every point of a grid, the squares of the net, and the corners of its triangles
        var field = SdfField.Of(new Vec3(-1.5f, -1.2f, -0.8f), new Vec3(1.5f, 1.0f, 0.8f), Cells);
        var far = Gpu.Fill("far", field.Points(), i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);
        var squares = Gpu.Collect("squares", field.Edges(), 20000, i => field.Square(far, i));
        var tips = Gpu.Fill("tips", field.CellCount(), i => field.Tip(p => Model(p, swing, nod), far, i));
        var corners = Gpu.Fill("corners", squares.Most * 6, i => field.Sharp(p => Model(p, swing, nod), tips, squares, i));
        mesh.SetList(corners);

        renderer.Begin(new Camera { Eye = new Vec3(0, 0.55f, -3.1f), Target = new Vec3(0, 0.05f, 0), Fov = MathUtil.Radians(45) });
        renderer.Draw(mesh, Mat4.RotateY(0.3f));
        renderer.End();
    }
}
