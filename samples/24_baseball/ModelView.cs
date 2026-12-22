using Lub;
using Lubx;

// Shows one player in every motion of the game, to look at the poses from all sides. The match waits meanwhile. F2 opens it.
class ModelView
{
    public bool IsOpen = false;
    bool showsViewPage = false;

    Motion motion = Motion.Swing;
    float time = 0.165f; // s
    bool plays = false;
    float speed = 0.25f;

    // In degrees
    float facing = 90;
    float orbit = 35;
    float elevation = 12;
    float distance = 5.5f;
    Team team = Team.Red;
    bool showsProps = true;
    bool showsGuides = true;

    Mesh3d box = new Mesh3d { Key = "bb24_debug_box" };

    const float Tick = 1 / 60f;

    static string NameOf(Motion motion) => motion switch
    {
        Motion.Idle => "Idle",
        Motion.Ready => "Ready",
        Motion.Run => "Run",
        Motion.Windup => "Pitch",
        Motion.Swing => "Swing",
        Motion.Reach => "High catch",
        Motion.Crouch => "Crouch",
        Motion.Throw => "Throw",
        Motion.Bind => "Bind pose",
    };

    // From where a motion is seen best.
    static float FacingFor(Motion motion) => motion switch
    {
        Motion.Swing => 90,
        Motion.Windup => 180,
        Motion.Run or Motion.Throw => 45,
        Motion.Idle or Motion.Ready or Motion.Reach or Motion.Crouch or Motion.Bind => 0,
    };

    public void Draw(Scene scene, Vec3 contact, float dt)
    {
        if (box.Data == null) MakeBox();
        if (plays) time = (time + Math.Min(dt, 0.1f) * speed) % Motions.SecondsOf(motion);
        DrawWindow();
        SetStudioLight(scene.Renderer);
        scene.Renderer.Begin(CameraNow());
        var floor = Mat4.Translate(new Vec3(0, -0.06f, 0)) * Mat4.Scale(new Vec3(12, 0.1f, 12));
        scene.Renderer.Draw(box, floor, new Draw3dOptions { Tint = new Color(0.27f, 0.29f, 0.31f) });
        DrawModel(scene, contact);
        scene.Renderer.End();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        Ui.Render();
        Gfx.EndPass();
    }

    void MakeBox()
    {
        List<float> mesh = [];
        Shapes.Box(mesh, 0, 0, 0, 1, 1, 1, new Color(1, 1, 1));
        box.Rebuild(Shapes3d.FromInterleaved(mesh));
    }

    void DrawWindow()
    {
        var (width, height) = Gfx.Size();
        Ui.SetNextWindow(12, 12, Math.Min(290, width - 24), Math.Min(332, height - 24));
        if (Ui.BeginWindow("Baseball model [F2]"))
        {
            Ui.Text("Match paused / same meshes and poses");
            if (Ui.Button("Return to match")) IsOpen = false;
            Ui.Separator();
            if (Ui.Button("Motion")) showsViewPage = false;
            Ui.SameLine();
            if (Ui.Button("View / display")) showsViewPage = true;
            if (showsViewPage) DrawViewPage();
            else DrawMotionPage();
        }
        Ui.EndWindow();
    }

    void DrawMotionPage()
    {
        var count = 0;
        foreach (var other in Enum.GetValues<Motion>())
        {
            if (count % 3 != 0) Ui.SameLine();
            count++;
            if (!Ui.Button(NameOf(other))) continue;
            motion = other;
            time = 0;
            facing = FacingFor(other);
        }
        Ui.Text($"Clip: {NameOf(motion)}");
        plays = Ui.Checkbox("Play / loop", plays);
        Ui.SameLine();
        if (Ui.Button("-1 frame")) StopAt(Math.Max(0, time - Tick));
        Ui.SameLine();
        if (Ui.Button("+1 frame")) StopAt(Math.Min(Motions.SecondsOf(motion), time + Tick));
        speed = Ui.SliderFloat("Speed", speed, 0.05f, 1);
        var moved = Ui.SliderFloat("Time (s)", time, 0, Motions.SecondsOf(motion));
        if (moved != time) StopAt(moved);
        if (motion == Motion.Swing)
        {
            if (Ui.Button("Stance")) StopAt(Batting.StancePhase * Batting.SwingSeconds);
            Ui.SameLine();
            if (Ui.Button("Contact")) StopAt(Batting.HitPhase * Batting.SwingSeconds);
            Ui.SameLine();
            if (Ui.Button("Follow-through")) StopAt(0.9f * Batting.SwingSeconds);
        }
        else if (motion == Motion.Windup || motion == Motion.Throw)
        {
            if (Ui.Button("Release")) StopAt(ReleaseSeconds());
        }
        Ui.Text("Yellow: chest / Cyan: face");
    }

    void StopAt(float seconds)
    {
        time = seconds;
        plays = false;
    }

    // When the ball leaves the hand.
    float ReleaseSeconds() =>
        motion == Motion.Windup ? Motions.WindupRelease * Motions.SecondsOf(Motion.Windup) : Motions.ThrowReleaseSeconds;

    void DrawViewPage()
    {
        facing = Ui.SliderFloat("Body yaw", facing, 0, 360);
        if (Ui.Button("Front")) orbit = facing;
        Ui.SameLine();
        if (Ui.Button("Side")) orbit = (facing + 90) % 360;
        Ui.SameLine();
        if (Ui.Button("Back")) orbit = (facing + 180) % 360;
        orbit = Ui.SliderFloat("Camera orbit", orbit, 0, 360);
        elevation = Ui.SliderFloat("Elevation", elevation, -10, 80);
        distance = Ui.SliderFloat("Distance", distance, 3.5f, 10);
        team = Ui.SliderInt("Team", team == Team.Red ? 0 : 1, 0, 1) == 0 ? Team.Red : Team.Blue;
        showsProps = Ui.Checkbox("Bat / glove", showsProps);
        showsGuides = Ui.Checkbox("Direction guides", showsGuides);
        if (!showsGuides) return;
        Ui.Text("World: red +X / blue +Z");
        Ui.Text("Root: white / Chest: yellow");
        Ui.Text("Face: cyan / dots: forward");
    }

    static void SetStudioLight(Renderer3d renderer)
    {
        renderer.Light.Dir = new Vec3(-0.65f, 1, 0.45f);
        renderer.Light.Intensity = 1.8f;
        renderer.Light.Color = new Color(1, 1, 1);
        renderer.Sky.Intensity = 0.7f;
        renderer.Background = new Color(0.19f, 0.22f, 0.26f);
        renderer.Shadow.Center = Vec3.Zero;
        renderer.Shadow.Extent = 6;
    }

    Camera CameraNow()
    {
        var around = MathUtil.Radians(orbit);
        var up = MathUtil.Radians(elevation);
        // Beside the player, who then stands to the right of the window
        var target = new Vec3(0, 1.1f, 0) + new Vec3(Math.Cos(around), 0, -Math.Sin(around)) * (distance * 0.20f);
        var way = new Vec3(Math.Sin(around) * Math.Cos(up), Math.Sin(up), Math.Cos(around) * Math.Cos(up));
        return new Camera { Eye = target + way * distance, Target = target, Fov = MathUtil.Radians(38), Near = 0.1f, Far = 40 };
    }

    void DrawModel(Scene scene, Vec3 contact)
    {
        var phase = time / Motions.SecondsOf(motion);
        var pose = Motions.Of(motion, Motions.IsOnce(motion) ? phase : time, phase * 2 * Math.PI, contact);
        var root = Mat4.RotateY(MathUtil.Radians(facing));
        var hasBall = motion switch
        {
            Motion.Windup or Motion.Throw => time <= ReleaseSeconds(),
            Motion.Reach or Motion.Crouch => true,
            Motion.Idle or Motion.Ready or Motion.Run or Motion.Swing or Motion.Bind => false,
        };
        var swings = motion == Motion.Swing;
        scene.DrawPlayer(Vec3.Zero, MathUtil.Radians(facing), team, pose, showsProps && !swings, showsProps && hasBall);
        if (showsProps && swings) scene.DrawBat(root * Batting.Bat(phase, contact));
        if (!showsGuides) return;
        DrawGuide(scene, Mat4.RotateY(Math.PI / 2), new Vec3(0, 0.03f, 0), new Color(1, 0.1f, 0.1f));
        DrawGuide(scene, Mat4.Identity, new Vec3(0, 0.03f, 0), new Color(0.15f, 0.35f, 1));
        DrawGuide(scene, root, new Vec3(0, 0.08f, 0), new Color(1, 1, 1));
        var rig = Rig.Make(pose);
        DrawGuide(scene, root * rig.Matrices["torso"], new Vec3(0, Body.WaistY, 0), new Color(1, 0.8f, 0));
        DrawGuide(scene, root * rig.Matrices["head"], new Vec3(0, Body.NeckY, 0), new Color(0, 1, 1));
    }

    // A stick to the front with a dot at its end.
    void DrawGuide(Scene scene, Mat4 place, Vec3 from, Color color)
    {
        var stick = Mat4.Translate(from + new Vec3(0, 0, 0.55f)) * Mat4.Scale(new Vec3(0.025f, 0.025f, 1.1f));
        scene.Renderer.Draw(box, place * stick, new Draw3dOptions { Tint = color });
        scene.DrawDot(place * Mat4.Translate(from + new Vec3(0, 0, 1.1f)) * Mat4.Scale(Vec3.Splat(0.45f)), color);
    }
}
