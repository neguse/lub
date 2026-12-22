using Lub;
using Lubx;

// How the scene is looked at. Inspect shows the parts inside of the head instead of its cover and the glass.
// Glow is how bright the chute shines after a prize, from 1 down to 0.
record struct SceneView(bool FromSide, bool Inspect, float Glow);

// Draws the machine and what is in it.
class Scene
{
    static readonly Color Cream = new Color(0.93f, 0.92f, 0.89f);
    static readonly Color Red = new Color(0.83f, 0.22f, 0.35f);
    static readonly Color Dark = new Color(0.17f, 0.20f, 0.24f);
    static readonly Color Felt = new Color(0.78f, 0.84f, 0.83f);
    // Brighter than white, so that they glow
    static readonly Color Tube = new Color(1.3f, 1.7f, 1.8f);
    static readonly Color Marker = new Color(2.0f, 1.1f, 0.1f);

    const float PostX = Field.HalfWidth + 0.022f;
    const float PostZ = Field.HalfDepth + 0.028f;
    static readonly Vec3 PostSize = new Vec3(0.009f, 0.40f, 0.009f);

    // The body of the machine. Only the picture has it; what the prizes touch is in Field.
    static readonly List<CabinetPart> Cabinet = [
        // The panel behind the glass, light enough to see the prizes in front of it
        new CabinetPart(new Vec3(0, 0.39f, -0.48f), new Vec3(0.38f, 0.40f, 0.01f), new Color(0.40f, 0.56f, 0.60f)),
        new CabinetPart(new Vec3(0, 0.61f, -0.465f), new Vec3(0.37f, 0.006f, 0.003f), Cream),
        // The base and the top
        new CabinetPart(new Vec3(0, -0.33f, 0), new Vec3(0.42f, 0.29f, Field.HalfDepth + 0.05f), Cream),
        new CabinetPart(new Vec3(0, -0.06f, 0), new Vec3(0.425f, 0.022f, Field.HalfDepth + 0.055f), Red),
        new CabinetPart(new Vec3(0, 0.85f, 0), new Vec3(0.42f, 0.055f, Field.HalfDepth + 0.05f), Cream),
        new CabinetPart(new Vec3(0, 0.80f, Field.HalfDepth + 0.046f), new Vec3(0.42f, 0.008f, 0.006f), Red),
        // The lamp under the top, and the desk with the buttons
        new CabinetPart(new Vec3(0, 0.792f, 0), new Vec3(0.32f, 0.003f, 0.35f), new Color(2.1f, 2.0f, 1.85f)),
        new CabinetPart(new Vec3(0, -0.105f, 0.49f), new Vec3(0.435f, 0.035f, 0.13f), Cream),
        new CabinetPart(new Vec3(0, -0.065f, 0.49f), new Vec3(0.39f, 0.005f, 0.115f), Red),
        // The door where the prizes come out
        new CabinetPart(new Vec3(0.20f, -0.285f, 0.506f), new Vec3(0.15f, 0.095f, 0.003f), Dark),
        new CabinetPart(new Vec3(0.20f, -0.19f, 0.512f), new Vec3(0.16f, 0.006f, 0.006f), Red),
        // The posts at the corners, and a tube of light on each side
        new CabinetPart(new Vec3(-PostX, 0.39f, -PostZ), PostSize, Cream),
        new CabinetPart(new Vec3(-PostX, 0.39f, PostZ), PostSize, Cream),
        new CabinetPart(new Vec3(PostX, 0.39f, -PostZ), PostSize, Cream),
        new CabinetPart(new Vec3(PostX, 0.39f, PostZ), PostSize, Cream),
        new CabinetPart(new Vec3(-0.375f, 0.39f, -0.455f), new Vec3(0.003f, 0.38f, 0.004f), Tube),
        new CabinetPart(new Vec3(0.375f, 0.39f, -0.455f), new Vec3(0.003f, 0.38f, 0.004f), Tube),
        // The upper edges of the fences, which are hard to see without them
        new CabinetPart(new Vec3(0.20f, 0.14f, 0.10f), new Vec3(0.175f, 0.002f, 0.006f), Cream),
        new CabinetPart(new Vec3(0.025f, 0.14f, 0.275f), new Vec3(0.006f, 0.002f, 0.175f), Cream),
        // The floor
        new CabinetPart(new Vec3(0, -0.02f, -0.175f), new Vec3(Field.HalfWidth, 0.02f, 0.275f), Felt),
        new CabinetPart(new Vec3(-0.175f, -0.02f, 0.275f), new Vec3(0.20f, 0.02f, 0.175f), Felt),
        new CabinetPart(new Vec3(-0.20f, -0.05f, 0.275f), new Vec3(0.175f, 0.05f, 0.175f), Dark),
    ];

    Renderer3d renderer = new Renderer3d { Key = "cg23" };
    Dictionary<BearKind, Mesh3d> bearMeshes = [
        (BearKind.Brown, new Mesh3d { Key = "cg_bear0" }),
        (BearKind.Pink, new Mesh3d { Key = "cg_bear1" }),
        (BearKind.Cream, new Mesh3d { Key = "cg_bear2" }),
    ];
    Mesh3d cylinder = new Mesh3d { Key = "cg_rod_cylinder" };
    Mesh3d ball = new Mesh3d { Key = "cg_rod_sphere" };
    Mesh3d headMesh = new Mesh3d { Key = "cg_head" };
    Mesh3d cube = new Mesh3d { Key = "cg_cube" };
    bool made = false;

    // The models are made once, and again when the code of a running game has changed.
    public void MakeModels()
    {
        if (made && !App.Reloaded()) return;
        foreach (var (kind, mesh) in bearMeshes.Pairs()) mesh.Rebuild(Sdf.ToMesh(Bears.Model(kind), 56));
        cylinder.Rebuild(Shapes3d.Cylinder(32));
        ball.Rebuild(Shapes3d.Sphere(16, 32));
        headMesh.Rebuild(Sdf.ToMesh(HeadModel(), 56));
        cube.Rebuild(Shapes3d.Cube());
        made = true;
    }

    // A dome on a ring.
    static SdfShape HeadModel()
    {
        var dome = Sdf.Sphere(0.105f)
            .Intersect(Sdf.Box(0.11f, 0.055f, 0.11f).Move(0, 0.055f, 0))
            .Paint(Color.Hex(0xF2F2F4), 0.1f, 0.4f);
        var ring = Sdf.Torus(0.095f, 0.032f).Paint(Color.Hex(0xE0405A), 0.2f, 0.5f);
        return dome.Smin(ring, 0.015f);
    }

    public void Draw(WorldRef3d world, Crane crane, Bears bears, SceneView view)
    {
        SetLight();
        renderer.Begin(CameraOf(world, view));
        foreach (var part in Cabinet) DrawBox(part.Center, part.HalfSize, part.Color);
        if (view.Glow > 0)
        {
            DrawBox(new Vec3(-0.20f, 0.005f, 0.275f), new Vec3(0.178f, 0.006f + 0.02f * view.Glow, 0.178f),
                new Color(1.6f, 1.5f, 0.7f + 0.7f * view.Glow));
        }
        DrawCrane(world, crane, view.Inspect);
        foreach (var bear in bears.All)
        {
            if (world.StateOf(bear.Key) is { } state) renderer.Draw(bearMeshes[bear.Kind], Renderer3d.PoseMat(state));
        }
        if (view.Inspect)
        {
            DrawContacts(world, Crane.RightClaw);
            DrawContacts(world, Crane.LeftClaw);
        }
        else
        {
            DrawGlass();
        }
        renderer.End();
    }

    // A dim arcade, with the light from the top of the machine.
    // Set in every frame, so that a number changed here shows at once.
    void SetLight()
    {
        renderer.Light.Dir = new Vec3(0.3f, 0.85f, 0.65f);
        renderer.Light.Intensity = 1.8f;
        renderer.Sky.Top = new Color(0.82f, 0.88f, 0.94f);
        renderer.Sky.Bottom = new Color(0.42f, 0.40f, 0.43f);
        renderer.Sky.Intensity = 0.8f;
        renderer.Ssao.Radius = 0.06f;
        renderer.Ssao.Strength = 0.45f;
        renderer.Background = new Color(0.055f, 0.075f, 0.10f);
        renderer.Shadow.Center = new Vec3(0, 0.3f, 0);
        renderer.Shadow.Extent = 1.2f;
    }

    static Camera CameraOf(WorldRef3d world, SceneView view)
    {
        var eye = view.FromSide ? new Vec3(-2.05f, 0.60f, 0.05f) : new Vec3(-0.015f, 0.60f, 2.05f);
        var target = new Vec3(0, 0.25f, 0);
        if (view.Inspect && world.StateOf(Crane.Head) is { } head)
        {
            eye = head.Position + new Vec3(-0.25f, 0.10f, 0.85f);
            target = head.Position + new Vec3(0, -0.10f, 0);
        }
        // On a high and narrow screen the whole width of the machine has to be seen
        var (width, height) = Gfx.Size();
        var degrees = Math.Clamp(42 * (4 / 3f) * height / width, 42, 80);
        return new Camera { Eye = eye, Target = target, Fov = MathUtil.Radians(degrees), Near = 0.1f, Far = 50 };
    }

    void DrawCube(Mat4 model, Color color)
    {
        renderer.Draw(cube, model, new Draw3dOptions { Tint = color });
    }

    void DrawBox(Vec3 center, Vec3 halfSize, Color color)
    {
        DrawCube(Mat4.Translate(center) * Mat4.Scale(halfSize), color);
    }

    void DrawCrane(WorldRef3d world, Crane crane, bool inspect)
    {
        // Two rails, the beam that runs on them, and the carriage that runs on the beam
        DrawBox(new Vec3(-0.34f, 0.76f, 0), new Vec3(0.012f, 0.012f, Field.HalfDepth), Dark);
        DrawBox(new Vec3(0.34f, 0.76f, 0), new Vec3(0.012f, 0.012f, Field.HalfDepth), Dark);
        DrawBox(new Vec3(0, 0.76f, crane.Z), new Vec3(0.34f, 0.010f, 0.010f), Dark);
        DrawBox(new Vec3(crane.X, 0.775f, crane.Z), new Vec3(0.05f, 0.025f, 0.05f), Red);

        if (world.StateOf(Crane.Head) is not { } head || world.StateOf(Crane.RightClaw) is not { } right
            || world.StateOf(Crane.LeftClaw) is not { } left || world.StateOf(Crane.Plunger) is not { } plunger) return;
        DrawCube(Between(crane.Carriage(), Crane.WireEnd(head), 0.005f), Dark);
        if (!inspect) renderer.Draw(headMesh, Renderer3d.PoseMat(head));
        DrawClaw(right, 1);
        DrawClaw(left, -1);
        if (!inspect) return;
        DrawCube(Renderer3d.PoseMat(plunger) * Mat4.Scale(Vec3.Splat(0.01f)), Marker);
        DrawLink(plunger, right);
        DrawLink(plunger, left);
    }

    void DrawClaw(BodyState3d claw, float side)
    {
        var pose = Renderer3d.PoseMat(claw);
        DrawCube(pose * Mat4.Translate(Claw.PlateCenter(side)) * Mat4.Scale(Claw.PlateHalfSize), new Color(0.27f, 0.29f, 0.35f));
        foreach (var rod in Claw.Rods) DrawRod(pose, Claw.OnSide(rod.A, side), Claw.OnSide(rod.B, side), rod.Radius);
    }

    // A cylinder with a ball at each end is just the capsule that the physics has.
    void DrawRod(Mat4 pose, Vec3 a, Vec3 b, float radius)
    {
        var steel = new Draw3dOptions { Tint = new Color(0.72f, 0.74f, 0.78f) };
        // The cylinder is 1 high, and what Between places is 2 high
        renderer.Draw(cylinder, pose * Between(a, b, radius) * Mat4.Scale(new Vec3(1, 2, 1)), steel);
        renderer.Draw(ball, pose * Mat4.Translate(a) * Mat4.Scale(Vec3.Splat(radius)), steel);
        renderer.Draw(ball, pose * Mat4.Translate(b) * Mat4.Scale(Vec3.Splat(radius)), steel);
    }

    // The link is a joint without a body, so it is a dashed line.
    void DrawLink(BodyState3d plunger, BodyState3d claw)
    {
        var from = plunger.Position;
        var way = claw.Position + claw.Rotation * new Vec3(0, Claw.LeverY, 0) - from;
        for (var i = 0; i < 6; i++)
            DrawCube(Between(from + way * (i / 6f), from + way * ((i + 0.5f) / 6), 0.0015f), Marker);
    }

    void DrawContacts(WorldRef3d world, string claw)
    {
        if (Phys3d.FindBody(world, claw) is not { } body) return;
        foreach (var contact in Phys3d.BodyContacts(body))
        {
            // A contact is also there when two shapes are only near
            if (contact.PointCount > 0 && contact.Separation <= 0.002f) DrawBox(contact.Point, Vec3.Splat(0.003f), Marker);
        }
    }

    // The glass at the sides, and the fences at the chute.
    // The glass in front and at the back would only take light from the picture, and its edges show where it is.
    void DrawGlass()
    {
        var glass = new Color(0.75f, 0.85f, 0.95f, 0.006f);
        var fence = new Color(0.85f, 0.9f, 1, 0.045f);
        DrawPane(new Vec3(-Field.HalfWidth - 0.006f, 0.31f, 0), new Vec3(0.005f, 0.31f, Field.HalfDepth), glass);
        DrawPane(new Vec3(Field.HalfWidth + 0.006f, 0.31f, 0), new Vec3(0.005f, 0.31f, Field.HalfDepth), glass);
        DrawPane(new Vec3(0.20f, 0.07f, 0.10f), new Vec3(0.175f, 0.07f, 0.005f), fence);
        DrawPane(new Vec3(0.025f, 0.07f, 0.275f), new Vec3(0.005f, 0.07f, 0.175f), fence);
    }

    void DrawPane(Vec3 center, Vec3 halfSize, Color color)
    {
        renderer.Draw(cube, Mat4.Translate(center) * Mat4.Scale(halfSize), new Draw3dOptions { Tint = color, Blend = Blends.Alpha });
    }

    // Puts a mesh that is 2 high and stands on the y axis between two points.
    static Mat4 Between(Vec3 a, Vec3 b, float radius)
    {
        var way = b - a;
        var length = way.Length();
        var turn = Mat4.Identity;
        if (length > 1e-6f)
        {
            var direction = way * (1 / length);
            var axis = Vec3.Up.Cross(direction);
            var sine = axis.Length();
            if (sine > 1e-6f) turn = Quat.FromAxisAngle(axis * (1 / sine), Math.Atan2(sine, direction.Y)).ToMat4();
            else if (direction.Y < 0) turn = Mat4.RotateX(Math.PI);
        }
        return Mat4.Translate((a + b) * 0.5f) * turn * Mat4.Scale(new Vec3(radius, length * 0.5f, radius));
    }
}

record struct CabinetPart(Vec3 Center, Vec3 HalfSize, Color Color);
