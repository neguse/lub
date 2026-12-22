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
    // null: the next frame takes what Model() says
    SdfShape? snowman = null;
    float time = 0;
    bool waving = true;

    static SdfShape Model()
    {
        // A bone has a name and the joint that it turns around. Pose() moves it.
        var body = Sdf.Sphere(0.72f).Move(0, -0.42f, 0).Bone("body", new Vec3(0, -0.42f, 0));
        var head = Sdf.Sphere(0.46f).Move(0, 0.48f, 0).Bone("head", new Vec3(0, 0.10f, 0));
        // One stick with MirrorX would make two arms with one joint, so each arm is made by itself
        var left = Sdf.Capsule(new Vec3(0.56f, -0.32f, 0), new Vec3(1.04f, 0.24f, 0), 0.13f)
            .Bone("arm_l", new Vec3(0.56f, -0.32f, 0));
        var right = Sdf.Capsule(new Vec3(-0.56f, -0.32f, 0), new Vec3(-1.04f, 0.24f, 0), 0.13f)
            .Bone("arm_r", new Vec3(-0.56f, -0.32f, 0));
        // The eyes are hollows, and a hollow has the color of the shape that cuts it out
        var eyes = Sdf.Sphere(0.11f).Move(0.17f, 0.56f, -0.40f).MirrorX().Paint(Color.Hex(0x1E2130), 0, 0.15f);

        // Smin joins two shapes with a soft seam, and Ssub cuts one out with a soft edge
        return body.Smin(head, 0.22f).Smin(left, 0.10f).Smin(right, 0.10f).Paint(Color.Hex(0xE58B52)).Ssub(eyes, 0.06f);
    }

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt * 0.96f;

        // A new Model() takes the place of what was dragged in the window
        if (App.Reloaded()) snowman = null;
        var changed = snowman == null;
        var shape = snowman ?? Model();
        snowman = shape;

        Ui.SetNextWindow(10, 10, 300, 460);
        if (Ui.BeginWindow("sdf tuning"))
        {
            changed = SdfPanel.Draw(shape) || changed;
            Ui.Separator();
            waving = Ui.Checkbox("wave", waving);
            if (mesh.Data is { } data) Ui.Text($"verts: {data.Positions.Count}");
        }
        Ui.EndWindow();

        // Takes some milliseconds, so only when there is something new
        if (changed) mesh.Rebuild(Sdf.ToMesh(shape, Cells));

        renderer.Begin(new Camera { Eye = new Vec3(0, 0.55f, -3.1f), Target = new Vec3(0, 0.05f, 0), Fov = MathUtil.Radians(45) });
        renderer.Draw(mesh, Mat4.RotateY(-time * 0.7f), new Draw3dOptions { Bones = Pose() });
        renderer.End();

        // The window lies on the picture: Load keeps what is there
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        Ui.Render();
        Gfx.EndPass();
    }

    // How each bone is turned now
    List<float> Pose()
    {
        var swing = waving ? Math.Sin(time * 4) * 0.5f : 0;
        var nod = waving ? Math.Sin(time * 2) * 0.10f : 0;
        return Bones.Pack(mesh.Data, (bone, x, y, z) => bone switch
        {
            "arm_l" => Bones.PivotRot(x, y, z, Mat4.RotateZ(-swing)),
            "arm_r" => Bones.PivotRot(x, y, z, Mat4.RotateZ(swing)),
            "head" => Bones.PivotRot(x, y, z, Mat4.RotateZ(-nod)),
            _ => null,
        });
    }
}
