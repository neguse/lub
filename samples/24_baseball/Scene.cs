using Lub;
using Lubx;

// Draws the match. The model view draws with it too, so what it shows are the same meshes.
class Scene
{
    public Renderer3d Renderer = new Renderer3d
    {
        Key = "bb24",
        Ssao = new Renderer3dSsao { Enabled = false },
        Bloom = new Renderer3dBloom { Enabled = false },
        Shadow = new Renderer3dShadow { Size = 512 },
    };
    Dictionary<Team, Mesh3d> players = [
        (Team.Red, new Mesh3d { Key = "bb24_char0" }),
        (Team.Blue, new Mesh3d { Key = "bb24_char1" }),
    ];
    Mesh3d stadium = new Mesh3d { Key = "bb24_field" };
    Mesh3d ball = new Mesh3d { Key = "bb24_ball" };
    Mesh3d bat = new Mesh3d { Key = "bb24_bat" };
    Mesh3d glove = new Mesh3d { Key = "bb24_glove" };
    bool made = false;

    public static Color ColorOf(Team team) => team switch
    {
        Team.Red => Color.Hex(0xD94038),
        Team.Blue => Color.Hex(0x4073E0),
    };

    // The meshes are made once, and again when the code of a running game has changed.
    public void MakeMeshes()
    {
        if (made && !App.Reloaded()) return;
        foreach (var (team, mesh) in players.Pairs()) mesh.Rebuild(Sdf.ToMesh(Body.Model(ColorOf(team)), 48, 0.025f));
        stadium.Rebuild(Stadium.Make());
        List<float> sphere = [];
        Shapes.Sphere(sphere, 0, 0, 0, Ball.Radius, new Color(0.96f, 0.96f, 0.94f), 8, 12);
        ball.Rebuild(Shapes3d.FromInterleaved(sphere));
        var grip = Sdf.Capsule(new Vec3(0, 0, 0.08f), new Vec3(0, 0, 0.45f), 0.035f).Paint(Color.Hex(0x283648));
        var barrel = Sdf.Capsule(new Vec3(0, 0, 0.40f), new Vec3(0, 0, 0.94f), 0.075f).Paint(Color.Hex(0xDDA75F), 0, 0.4f);
        bat.Rebuild(Sdf.ToMesh(grip.Smin(barrel, 0.06f), 40));
        var palm = Sdf.Sphere(0.17f).Subtract(Sdf.Sphere(0.14f).Move(0, 0, 0.11f));
        var thumb = Sdf.Capsule(new Vec3(-0.12f, -0.08f, 0), new Vec3(-0.15f, 0.10f, 0.04f), 0.06f);
        glove.Rebuild(Sdf.ToMesh(palm.Smin(thumb, 0.04f).Paint(Color.Hex(0xAD683B), 0, 0.75f), 32));
        made = true;
    }

    public void Draw(Match match, Shot shot)
    {
        SetSunlight(shot.Target);
        Renderer.Begin(new Camera { Eye = shot.Eye, Target = shot.Target, Fov = shot.Fov, Near = 0.3f, Far = 180 });
        Renderer.Draw(stadium, Mat4.Identity);
        foreach (var fielder in match.Fielders.All)
        {
            var hasBall = match.BallVisible && fielder == match.Fielders.Holder;
            DrawPlayer(fielder.At, match.FacingOf(fielder), match.Board.Fielding(), match.PoseOf(fielder), true, hasBall);
        }
        if (match.Batter.AtPlate) DrawBatter(match);
        foreach (var runner in match.Runners.All) DrawRunner(match, runner);
        if (match.Runners.Retired is { } retired)
        {
            var facing = (Field.Base(1) - retired.At).Yaw();
            DrawPlayer(retired.At, facing, match.Board.Batting, Motions.Idle(match.Time), false, false);
        }
        if (match.BallVisible && match.Fielders.Holder == null) DrawLooseBall(match.Ball.Position, shot.Eye);
        Renderer.End();
    }

    // A sunny afternoon. Set in every frame, because the model view has another light.
    void SetSunlight(Vec3 target)
    {
        Renderer.Light.Dir = new Vec3(-0.65f, 1, 0.45f);
        Renderer.Light.Intensity = 2.2f;
        Renderer.Light.Color = new Color(1, 0.88f, 0.70f);
        Renderer.Sky.Top = new Color(0.43f, 0.61f, 0.85f);
        Renderer.Sky.Bottom = new Color(0.22f, 0.28f, 0.20f);
        Renderer.Sky.Intensity = 0.7f;
        Renderer.Background = new Color(0.57f, 0.73f, 0.83f);
        // The whole field is too large for one shadow map, so only what the camera looks at has shadows
        Renderer.Shadow.Center = target.Ground();
        Renderer.Shadow.Extent = 30;
    }

    void DrawBatter(Match match)
    {
        var holdsBat = match.Batter.Swing != null || match.Stage switch
        {
            Stage.BetweenPitches or Stage.Windup or Stage.Pitch or Stage.Call => true,
            Stage.Intro or Stage.Live or Stage.Change or Stage.End => false,
        };
        var phase = match.Batter.Swing ?? Batting.StancePhase;
        var pose = holdsBat ? Batting.SwingPose(phase, match.Batter.Contact) : Motions.Idle(match.Time);
        DrawPlayer(Batting.Spot, Batting.Yaw, match.Board.Batting, pose, false, false);
        if (holdsBat) Renderer.Draw(bat, Batting.BatAtPlate(phase, match.Batter.Contact));
    }

    void DrawRunner(Match match, Runner runner)
    {
        var facing = (runner.Runs() ? runner.Next() - runner.At : -runner.At).Yaw();
        var pose = runner.Runs() ? Motions.Run(runner.RunPhase) : Motions.Idle(match.Time);
        // The one who has just hit still swings, and drops the bat
        if (runner == match.Runners.Batter && match.Play is { } play && play.Time < 0.24f)
        {
            var phase = match.Batter.Swing ?? 1;
            var part = MathUtil.Smoothstep(0.10f, 0.24f, play.Time);
            pose = Batting.SwingPose(phase, match.Batter.Contact).Lerp(pose, part);
            facing = MathUtil.Lerp(Batting.Yaw, facing, part);
            if (play.Time < 0.10f)
                Renderer.Draw(bat, Mat4.Translate(runner.At - Batting.Spot) * Batting.BatAtPlate(phase, match.Batter.Contact));
        }
        DrawPlayer(runner.At, facing, match.Board.Batting, pose, false, false);
    }

    // Far away the ball is drawn larger, or nobody would see it.
    void DrawLooseBall(Vec3 at, Vec3 eye)
    {
        var scale = Math.Max(1, at.Distance(eye) * 0.03f);
        Renderer.Draw(ball, Mat4.Translate(at + new Vec3(0, Ball.Radius * (scale - 1), 0)) * Mat4.Scale(Vec3.Splat(scale)));
    }

    public void DrawPlayer(Vec3 at, float facing, Team team, Pose pose, bool hasGlove, bool hasBall)
    {
        if (!IsSeen(at)) return;
        var place = Mat4.Translate(at) * Mat4.RotateY(facing);
        var rig = Rig.Make(pose);
        var player = players[team];
        Renderer.Draw(player, place, new Draw3dOptions { Bones = rig.Pack(player) });
        if (hasGlove) Renderer.Draw(glove, place * Mat4.Translate(rig.LeftHand));
        if (hasBall) Renderer.Draw(ball, place * Mat4.Translate(rig.Ball));
    }

    // Whether the camera can see something of a player who stands there.
    bool IsSeen(Vec3 at)
    {
        if (Renderer.ViewProj is not { } viewProj) return true;
        var clip = viewProj * new Vec4(at.X, 1, at.Z, 1);
        return clip.W > 0 && Math.Abs(clip.X) <= clip.W + 5 && Math.Abs(clip.Y) <= clip.W + 5;
    }

    public void DrawBat(Mat4 model)
    {
        Renderer.Draw(bat, model);
    }

    // A small ball of one color, for marks.
    public void DrawDot(Mat4 model, Color color)
    {
        Renderer.Draw(ball, model, new Draw3dOptions { Tint = color });
    }
}
