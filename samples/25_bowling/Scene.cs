using Lub;
using Lubx;

// Draws the hall, the lane, the pins and the ball.
class Scene
{
    Renderer3d renderer = new Renderer3d { Key = "bw25" };
    Mesh3d pinMesh = new Mesh3d { Key = "bw25_pin" };
    Mesh3d ballMesh = new Mesh3d { Key = "bw25_ball" };
    Mesh3d hallMesh = new Mesh3d { Key = "bw25_hall" };
    Mesh3d cube = new Mesh3d { Key = "bw25_cube" };

    public void MakeModels()
    {
        pinMesh.SetSdf(Rack.PinShape(), 64);
        ballMesh.SetSdf(Ball.Model(), 64);
        hallMesh.SetData(Hall.Model());
        cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
    }

    public void Draw(WorldRef3d world, Stage stage, Throw aim, Rack rack, View view)
    {
        SetLight(view);
        renderer.Begin(new Camera { Eye = view.Eye, Target = view.Target, Fov = view.Fov, Near = 0.05f, Far = 80 });
        DrawLane();
        foreach (var pin in rack.Standing())
        {
            if (world.StateOf(pin.Key) is { } state) DrawModel(pinMesh, Renderer3d.PoseMat(state));
        }
        switch (stage)
        {
            case Stage.Aim or Stage.Angle or Stage.Hook or Stage.Power:
                DrawBall(Mat4.Translate(new Vec3(aim.X, Ball.Radius, 0)));
                break;
            case Stage.Roll or Stage.Settle:
                if (world.StateOf(Ball.Key) is { } state) DrawBall(Renderer3d.PoseMat(state));
                break;
            case Stage.Score or Stage.End:
                break;
        }
        DrawGuide(stage, aim);
        renderer.End();
    }

    // A dark hall, with the light on the lane.
    // Set in every frame, so that a number changed here shows at once.
    void SetLight(View view)
    {
        renderer.Light.Dir = new Vec3(-0.20f, 1, -0.45f);
        renderer.Light.Color = new Color(1, 0.88f, 0.70f);
        renderer.Light.Intensity = 2;
        renderer.Sky.Top = new Color(0.32f, 0.45f, 0.66f);
        renderer.Sky.Bottom = new Color(0.10f, 0.09f, 0.09f);
        renderer.Sky.Intensity = 0.65f;
        renderer.Background = new Color(0.045f, 0.075f, 0.12f);
        renderer.Ssao.Radius = 0.12f;
        renderer.Ssao.Strength = 0.65f;
        renderer.Bloom.Strength = 0.22f;
        renderer.Vignette = 0.22f;
        // The shadow map covers only what the camera looks at, which makes the shadows sharp
        renderer.Shadow.Center = new Vec3(0, 0, Math.Clamp(view.Target.Z, 3, Lane.PinZ));
        renderer.Shadow.Extent = 7;
    }

    void DrawModel(Mesh3d mesh, Mat4 model)
    {
        var light = renderer.Lighting();
        renderer.Draw(mesh, model, new Draw3dOptions { Pixels = Gpu.Pixels<Renderer3dLit, Color>(lit => Surface.Color(lit, light, false)) });
    }

    void DrawBall(Mat4 model)
    {
        var light = renderer.Lighting();
        renderer.Draw(ballMesh, model, new Draw3dOptions { Pixels = Gpu.Pixels<Renderer3dLit, Color>(lit => Surface.Color(lit, light, true)) });
    }

    void DrawBox(Vec3 center, Vec3 halfSize, Color color)
    {
        renderer.Draw(cube, Mat4.Translate(center) * Mat4.Scale(halfSize), new Draw3dOptions { Tint = color });
    }

    void DrawLane()
    {
        DrawModel(hallMesh, Mat4.Identity);
        // The floor around the lanes
        DrawBox(new Vec3(0, -0.7f, 9), new Vec3(6, 0.05f, 14), new Color(0.10f, 0.10f, 0.13f));
        foreach (var part in Lane.Parts)
        {
            if (part.Color is { } color) DrawBox(part.Center, part.HalfSize, color);
        }
        // The foul line
        DrawBox(new Vec3(0, 0.001f, 0), new Vec3(Lane.HalfWidth, 0.0015f, 0.012f), new Color(0.15f, 0.15f, 0.17f));
        // The marks to aim with: a row of dots, and arrows in the form of a V
        for (var i = 0; i < 7; i++)
        {
            var x = (i - 3) * 0.1365f;
            DrawMark(new Vec3(x, 0.001f, 2.13f), 0.014f);
            DrawMark(new Vec3(x, 0.001f, 4.88f - Math.Abs(i - 3) * 0.406f), 0.026f);
        }
    }

    // A small square on the boards that stands on a corner.
    void DrawMark(Vec3 center, float halfSize)
    {
        var model = Mat4.Translate(center) * Mat4.RotateY(-Math.PI / 4) * Mat4.Scale(new Vec3(halfSize, 0.0015f, halfSize));
        renderer.Draw(cube, model, new Draw3dOptions { Tint = new Color(0.35f, 0.20f, 0.12f) });
    }

    // Points on the boards that show about where the throw goes. It is a drawing of the numbers, not a look ahead with the physics.
    void DrawGuide(Stage stage, Throw aim)
    {
        if (stage != Stage.Angle && stage != Stage.Hook && stage != Stage.Power) return;
        var points = stage == Stage.Power ? 5 + (int)(aim.Power * 8) : 12;
        for (var i = 0; i < points; i++)
        {
            var z = 1 + i * 1.15f;
            var curve = aim.Hook * 1.3e-4f * Math.Pow(Math.Max(0, z - 6), 2);
            var x = aim.X + Math.Sin(aim.Angle) * z - curve;
            if (Math.Abs(x) > Lane.HalfWidth) break;
            var model = Mat4.Translate(new Vec3(x, 0.004f, z)) * Mat4.Scale(new Vec3(0.016f, 0.002f, 0.028f));
            renderer.Draw(cube, model, new Draw3dOptions { Tint = new Color(1, 1, 1, 0.4f), Blend = Blends.Alpha });
        }
        if (stage != Stage.Power) return;
        // The power is a column that grows beside the lane
        DrawBox(new Vec3(0.95f, 0.30f, -0.2f), new Vec3(0.035f, 0.28f, 0.035f), new Color(0.12f, 0.12f, 0.15f));
        var half = 0.26f * aim.Power;
        DrawBox(new Vec3(0.95f, 0.02f + half, -0.2f), new Vec3(0.026f, half, 0.026f),
            new Color(0.9f, 0.25f + 0.5f * (1 - aim.Power), 0.15f));
    }
}
