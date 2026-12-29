// The snowman of samples/19_sdf as a function of a place. The GPU spreads a net over it in every frame, and Renderer3d draws the net like any other mesh.
using Lub;
using Lubx;

class Sdf19 : IGame
{
    // The longest side of the snowman is cut into this many cells. More of them show finer things and take longer.
    const int Cells = 71;

    Renderer3d renderer = new Renderer3d { Key = "sdf19", Background = new Color(0.09f, 0.09f, 0.12f) };
    List<Mesh3d> meshes = [];
    float time = 0;
    bool waving = true;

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

    public void Init()
    {
        for (var k = 0; k < 12; k++) meshes.Add(new Mesh3d { Key = $"snowman {k}" });
    }

    public void Frame(float dt)
    {
        Probe.Tick();
        time += dt * 0.96f;
        var field = SdfField.Of(new Vec3(-1.5f, -1.2f, -0.8f), new Vec3(1.5f, 1.0f, 0.8f), Cells);
        for (var k = 0; k < 12; k++)
        {
            var swing = Math.Sin(time * 4 + k) * 0.5f;
            var nod = Math.Sin(time * 2 + k) * 0.10f;
            var far = Gpu.Fill($"far {k}", field.Points(), i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);
            var squares = Gpu.Collect($"squares {k}", field.Edges(), 9000, i => field.Square(far, i));
            var corners = Gpu.Fill($"corners {k}", squares.Most * 6, i => field.Dressed(p => Model(p, swing, nod), far, squares, i));
            meshes[k].SetList(corners);
        }
        renderer.Begin(new Camera { Eye = new Vec3(0, 3.2f, -8.5f), Target = new Vec3(0, 0.2f, 0), Fov = MathUtil.Radians(45) });
        for (var k = 0; k < 12; k++) renderer.Draw(meshes[k], Mat4.Translate(new Vec3((k % 4 - 1.5f) * 2.4f, 0, (k / 4 - 1) * 2.4f)));
        renderer.End();
    }
}
