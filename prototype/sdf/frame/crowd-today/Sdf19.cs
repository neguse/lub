// A snowman put together from balls and sticks (a signed distance field, SDF), which waves its arms.
// The window has every number of it. Drag them, or change Model() and save.
// Run: lub samples/19_sdf/Sdf19.csproj
using Lub;
using Lubx;

class Sdf19 : IGame
{
    // The longest side of the snowman is cut into this many cells. More of them show finer things and take longer.
    const int Cells = 64;

    Renderer3d renderer = new Renderer3d { Key = "sdf19", Background = new Color(0.09f, 0.09f, 0.12f) };
    Mesh3d mesh = new Mesh3d { Key = "sdf19" };
    SdfShape? snowman = null;
    float time = 0;
    bool waving = true;

    static SdfShape Model()
    {
        // A bone has a name and the joint that it turns around. Pose() moves it.
        var body = Sdf.Sphere(0.72f).Move(new Vec3(0, -0.42f, 0)).Bone("body", new Vec3(0, -0.42f, 0));
        var head = Sdf.Sphere(0.46f).Move(new Vec3(0, 0.48f, 0)).Bone("head", new Vec3(0, 0.10f, 0));
        // One stick with MirrorX would make two arms with one joint, so each arm is made by itself
        var left = Sdf.Capsule(new Vec3(0.56f, -0.32f, 0), new Vec3(1.04f, 0.24f, 0), 0.13f)
            .Bone("arm_l", new Vec3(0.56f, -0.32f, 0));
        var right = Sdf.Capsule(new Vec3(-0.56f, -0.32f, 0), new Vec3(-1.04f, 0.24f, 0), 0.13f)
            .Bone("arm_r", new Vec3(-0.56f, -0.32f, 0));
        // The eyes are hollows, and a hollow has the color of the shape that cuts it out
        var eyes = Sdf.Sphere(0.11f).Move(new Vec3(0.17f, 0.56f, -0.40f)).MirrorX().Paint(Color.Hex(0x1E2130), 0, 0.15f);

        // Smin joins two shapes with a soft seam, and Ssub cuts one out with a soft edge
        return body.Smin(head, 0.22f).Smin(left, 0.10f).Smin(right, 0.10f).Paint(Color.Hex(0xE58B52)).Ssub(eyes, 0.06f);
    }

    public void Init() { }

    public void Frame(float dt)
    {
        Probe.Tick();
        time += dt * 0.96f;

        // A new Model() takes the place of what was dragged in the window
        if (App.JustLoaded()) snowman = Model();
        if (snowman is not { } shape) return;

        // Makes a mesh only when a number has changed
        mesh.SetSdf(shape, Cells);

        renderer.Begin(new Camera { Eye = new Vec3(0, 3.2f, -8.5f), Target = new Vec3(0, 0.2f, 0), Fov = MathUtil.Radians(45) });
        for (var k = 0; k < 12; k++) renderer.Draw(mesh, Mat4.Translate(new Vec3((k % 4 - 1.5f) * 2.4f, 0, (k / 4 - 1) * 2.4f)), new Draw3dOptions { Bones = Pose(k) });
        renderer.End();

    }

    // How each bone is turned now
    List<float> Pose(int k)
    {
        var swing = waving ? Math.Sin(time * 4 + k) * 0.5f : 0;
        var nod = waving ? Math.Sin(time * 2 + k) * 0.10f : 0;
        return Bones.Pack(mesh.Data, bone => bone.Name switch
        {
            "arm_l" => Bones.PivotRot(bone.Pivot, Mat4.RotateZ(-swing)),
            "arm_r" => Bones.PivotRot(bone.Pivot, Mat4.RotateZ(swing)),
            "head" => Bones.PivotRot(bone.Pivot, Mat4.RotateZ(-nod)),
            _ => null,
        });
    }
}
