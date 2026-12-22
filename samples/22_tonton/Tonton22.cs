// Tonton sumo: two paper wrestlers fight by themselves on a ring that floats on springs, and the player taps the ring (tonton) to shake them.
// It shows three layers of a game AI in one bout, each one built on the physics below it: posture, steps and tactics (Wrestler.cs).
//
// Run: lub samples/22_tonton/Tonton22.csproj
// Click or tap the ring during a bout, or hold to tap again and again.
// With the word auto it is tapped by itself, and every result is printed: lub samples/22_tonton/Tonton22.csproj -- auto

using Lub;
using Lubx;

// What happens now. The wrestlers go home and wait, they fight, and then the result is shown.
union Scene(Ready, Fight, Result);
// Until and Start are ticks.
record struct Ready(int Until);
record struct Fight(int Start, bool IsTouching);
// Winner is null when both fell at the same time.
record struct Result(int Until, Wrestler? Winner, string Technique);

class Tonton22 : IGame
{
    const int Width = 640;
    const int Height = 360;
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";

    const int ReadyTicks = 45;
    const int ResultTicks = 90;
    const float TapImpulse = 12;
    // Ticks between two taps while the button is held
    const int TapRepeat = 9;
    // Ticks for which the place of a tap is marked
    const int MarkTicks = 10;

    static readonly Vec3 LookAt = new Vec3(0, 0.4f, 0);
    const float Fov = 40 * (Math.PI / 180);

    static readonly Color Clay = new Color(0.72f, 0.55f, 0.38f);
    static readonly Color Straw = new Color(0.92f, 0.88f, 0.78f);
    static readonly Color Cream = new Color(0.95f, 0.92f, 0.85f);

    // Red goes all out: he pushes hard and deep, and is easy to pull down. Blue waits: he pushes less, and answers a lean with a pull or a dodge.
    List<Wrestler> wrestlers =
    [
        new Wrestler
        {
            Index = 0,
            Name = "あか",
            HomeX = -0.9f,
            Color = new Color(0.86f, 0.28f, 0.24f),
            BodyColor = Color.Hex(0xC94434),
            Push = 9,
            Lean = 2,
            PulseHertz = 2.2f,
            PulsePhase = 0,
            Counter = 0.25f,
        },
        new Wrestler
        {
            Index = 1,
            Name = "あお",
            HomeX = 0.9f,
            Color = new Color(0.27f, 0.47f, 0.88f),
            BodyColor = Color.Hex(0x3E6ED8),
            Push = 7.5f,
            Lean = 1.2f,
            PulseHertz = 1.6f,
            PulsePhase = 2.1f,
            Counter = 0.7f,
        },
    ];

    FixedStep step = new FixedStep { };
    int ticks = 0;
    Scene scene = new Ready(ReadyTicks - 1);
    int bout = 1;
    bool auto = false;

    int lastTap = -TapRepeat;
    Vec3 mark = Vec3.Zero;
    int markTicks = 0;
    // How strong the camera shakes, 0 to 1
    float shake = 0;
    Vec3 eye = new Vec3(0, 3.6f, -5.4f);
    Mat4 ringPose = Mat4.Identity;

    Renderer3d renderer = new Renderer3d { Key = "tt22" };
    Mesh3d cube = new Mesh3d { Key = "tt_cube" };
    Mesh3d cylinder = new Mesh3d { Key = "tt_cyl" };
    List<Mesh3d> darumas = [new Mesh3d { Key = "tt_daruma0" }, new Mesh3d { Key = "tt_daruma1" }];
    MeshText? loadedText = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
        auto = App.Args().Contains("auto");
    }

    public void Frame(float dt)
    {
        if (cube.Data == null)
        {
            cube.Rebuild(Shapes3d.Cube());
            cylinder.Rebuild(Shapes3d.Cylinder(28));
        }
        step.Add(dt);
        while (step.Next())
        {
            Tick();
            ticks++;
        }
        // Nothing has a place before the first tick
        if (ticks == 0) return;

        DrawWorld();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        if (LoadText() is { } text) DrawText(text);
        Gfx.EndPass();
    }

    // --- Game ---

    void Tick()
    {
        shake = shake > 0.001f ? shake * 0.85f : shake;
        markTicks = Math.Max(markTicks - 1, 0);
        eye = new Vec3(Math.Sin(ticks * 1.7f) * 0.05f * shake, 3.6f + Math.Sin(ticks * 2.3f) * 0.03f * shake, -5.4f);

        var world = Phys3d.World("tonton",
            new WorldOptions3d { Gravity = new Vec3(0, -10, 0), FixedDt = step.TickDt() });
        Phys3d.Begin(world);
        Ring.DeclareGround(world);
        var ring = Ring.Declare(world);
        Ring.Hold(ring);
        var red = wrestlers[0];
        var blue = wrestlers[1];
        var redBody = red.Declare(world, bout);
        var blueBody = blue.Declare(world, bout);
        red.State = Phys3d.BodyState(redBody);
        blue.State = Phys3d.BodyState(blueBody);
        Control(red, redBody, blue, blueBody);
        Control(blue, blueBody, red, redBody);
        Referee();
        if (scene is Fight && TappedPlace() is { } place) Tap(ring, place);
        Phys3d.Step(world, step.TickDt());

        ringPose = Renderer3d.PoseMat(Phys3d.BodyState(ring));
        red.Follow(Phys3d.BodyState(redBody));
        blue.Follow(Phys3d.BodyState(blueBody));
        if (scene is Fight fight) scene = fight with { IsTouching = Collide(fight) };
    }

    void Control(Wrestler wrestler, BodyRef3d body, Wrestler opponent, BodyRef3d opponentBody)
    {
        wrestler.Breathe(ticks * step.TickDt());
        if (scene is Fight) wrestler.Fight(body, opponent, opponentBody, ticks);
        else wrestler.GoHome(body);
    }

    // Leads from one scene to the next.
    void Referee()
    {
        switch (scene)
        {
            case Ready ready:
                if (ticks < ready.Until) break;
                scene = new Fight(ticks, false);
                Clap(1);
                break;
            case Fight fight:
                if (ticks == fight.Start + 9) Clap(0.93f);
                foreach (var wrestler in wrestlers) wrestler.DownTicks = wrestler.IsDown() ? wrestler.DownTicks + 1 : 0;
                if (wrestlers.Any(wrestler => wrestler.HasLost())) Finish();
                break;
            case Result result:
                if (ticks < result.Until) break;
                if (result.Winner is { } winner) winner.Wins++;
                foreach (var wrestler in wrestlers) wrestler.DownTicks = 0;
                bout++;
                scene = new Ready(ticks + ReadyTicks);
                break;
        }
    }

    void Finish()
    {
        var result = new Result(ticks + ResultTicks, null, "とりなおし");
        if (wrestlers.FirstOrNull(wrestler => !wrestler.HasLost()) is { } winner)
        {
            var loser = wrestlers[1 - winner.Index];
            result = result with { Winner = winner, Technique = TechniqueName(winner.Tactic, loser.IsOut()) };
        }
        scene = result;
        shake = 1;
        // The crowd
        Audio.Play(Sfx.Noise(0.7f, 0.28f, 0xbeef));
        Audio.Play(Sfx.Blip(520, 780, 0.22f, 0.22f));
        if (auto)
        {
            var index = result.Winner is { } w ? w.Index : -1;
            Console.WriteLine($"tonton: winner={index} kimarite={result.Technique} stars=[{wrestlers[0].Wins},{wrestlers[1].Wins}] frame={ticks}");
        }
    }

    // The name of a victory (kimarite) comes from what the winner did last and from how the loser lost: out of the ring, or on the ground.
    static string TechniqueName(Tactic tactic, bool isOut) => (tactic, isOut) switch
    {
        (Tactic.Pull, true) => "ひきおとし",
        (Tactic.Pull, false) => "はたきこみ",
        (Tactic.Dodge, true) => "おくりだし",
        (Tactic.Dodge, false) => "つきおとし",
        (Tactic.Push or Tactic.Brace, true) => "おしだし",
        (Tactic.Push or Tactic.Brace, false) => "おしたおし",
    };

    // The wooden clappers that open a bout
    static void Clap(float pitch)
    {
        Audio.Play(Sfx.Blip(2400, 2100, 0.05f, 0.35f), pitch: pitch);
    }

    // True while the wrestlers touch. The moment they meet is heard and felt.
    bool Collide(Fight fight)
    {
        var way = wrestlers[1].State.Position - wrestlers[0].State.Position;
        var isTouching = way.X * way.X + way.Z * way.Z < Wrestler.TouchDistance * Wrestler.TouchDistance;
        if (isTouching && !fight.IsTouching)
        {
            Audio.Play(Sfx.Noise(0.12f, 0.45f));
            Audio.Play(Sfx.Blip(90, 55, 0.07f, 0.3f));
            shake = Math.Max(shake, 0.6f);
        }
        return isTouching;
    }

    // --- Taps ---

    // Where the ring is tapped in this tick, null if it is not.
    Vec3? TappedPlace()
    {
        if (auto)
        {
            if (ticks % 24 != 12) return null;
            var angle = ticks * 7919 % 628 / 100.0f;
            var distance = Ring.Radius * (0.45f + ticks * 337 % 50 / 100.0f);
            return new Vec3(Math.Cos(angle) * distance, Ring.TopY, Math.Sin(angle) * distance);
        }
        var isHeld = Input.MouseDown() && ticks - lastTap >= TapRepeat;
        if (!step.MousePressed() && !isHeld) return null;
        // The ring may be tilted, but the plane in which it lies at rest is close enough
        if (PointerRay().IntersectPlane(new Vec3(0, Ring.TopY, 0), Vec3.Up) is not { } far) return null;
        var place = PointerRay().At(far) with { Y = Ring.TopY };
        return place.X * place.X + place.Z * place.Z > Ring.Radius * Ring.Radius * 1.1f ? null : place;
    }

    // From the camera through the pointer.
    Ray PointerRay()
    {
        var (width, height) = Gfx.Size();
        var pointer = Input.MousePos();
        var x = pointer.X / width * 2 - 1;
        var y = 1 - pointer.Y / height * 2;
        var forward = (LookAt - eye).Normalize();
        var right = Vec3.Up.Cross(forward).Normalize();
        var up = forward.Cross(right);
        var reach = Math.Tan(Fov / 2);
        var aspect = (float)width / height;
        return Ray.Toward(eye, forward + right * (x * reach * aspect) + up * (y * reach));
    }

    void Tap(BodyRef3d ring, Vec3 place)
    {
        lastTap = ticks;
        Audio.Play(Sfx.Blip(150, 45, 0.09f, 0.5f));
        Audio.Play(Sfx.Noise(0.05f, 0.18f));
        Phys3d.AddImpulseAt(ring, new Vec3(0, -TapImpulse, 0), place);
        mark = place;
        markTicks = MarkTicks;
        shake = 1;
    }

    // --- Picture ---

    void DrawWorld()
    {
        // A bright day outdoors, in which the red and the blue stand out
        renderer.Background = new Color(0.05f, 0.05f, 0.08f);
        renderer.Light.Dir = new Vec3(-0.4f, 1, -0.55f);
        renderer.Sky.Top = new Color(0.45f, 0.52f, 0.62f);
        renderer.Sky.Bottom = new Color(0.16f, 0.14f, 0.13f);
        renderer.Shadow.Center = new Vec3(0, 0.3f, 0);
        renderer.Shadow.Extent = 3.5f;
        renderer.Begin(new Camera { Eye = eye, Target = LookAt, Fov = Fov, Far = 50 });

        renderer.Draw(cube, Mat4.Translate(Ring.GroundCenter) * Mat4.Scale(Ring.GroundHalfSize),
            new Draw3dOptions { Tint = new Color(0.10f, 0.10f, 0.13f) });
        DrawDisc(Mat4.Translate(Ring.BaseCenter), Ring.BaseRadius, Ring.BaseHeight, new Color(0.16f, 0.15f, 0.19f));
        DrawRing();
        foreach (var wrestler in wrestlers) DrawWrestler(wrestler, wrestlers[1 - wrestler.Index]);
        if (markTicks > 0)
        {
            // A circle that grows and is gone. A color above 1 blooms.
            var radius = 0.22f * (2 - (float)markTicks / MarkTicks);
            DrawDisc(Mat4.Translate(mark + new Vec3(0, 0.03f, 0)), radius, 0.01f, new Color(1.6f, 1.5f, 0.9f));
        }
        renderer.End();
    }

    void DrawRing()
    {
        DrawDisc(ringPose, Ring.Radius, Ring.Height, Clay);
        // Thin discs on the top make the circle of straw, and two bars the lines at which the wrestlers start
        var top = Ring.Height * 0.5f;
        DrawDisc(ringPose * Mat4.Translate(new Vec3(0, top + 0.005f, 0)), Ring.Radius * 0.98f, 0.01f, Straw);
        DrawDisc(ringPose * Mat4.Translate(new Vec3(0, top + 0.015f, 0)), Ring.Radius * 0.86f, 0.01f, Clay);
        DrawStartLine(-0.22f);
        DrawStartLine(0.22f);
    }

    void DrawStartLine(float x)
    {
        renderer.Draw(cube,
            ringPose * Mat4.Translate(new Vec3(x, Ring.Height * 0.5f + 0.025f, 0)) * Mat4.Scale(new Vec3(0.02f, 0.004f, 0.3f)),
            new Draw3dOptions { Tint = Straw });
    }

    // The cylinder has the radius 1 and the height 1.
    void DrawDisc(Mat4 pose, float radius, float height, Color color)
    {
        renderer.Draw(cylinder, pose * Mat4.Scale(new Vec3(radius, height, radius)), new Draw3dOptions { Tint = color });
    }

    void DrawWrestler(Wrestler wrestler, Wrestler opponent)
    {
        // The shape is made of numbers in Daruma.cs, so it is made again when they were changed
        var mesh = darumas[wrestler.Index];
        if (!mesh.Ready() || App.Reloaded()) mesh.Rebuild(Daruma.Make(wrestler.BodyColor));
        if (mesh.Data is not { } data) return;

        // The capsule turns around itself as it likes. That is not shown: the daruma leans as the capsule does, and always looks at the opponent.
        var position = wrestler.State.Position;
        var way = opponent.State.Position - position;
        var squash = wrestler.SquashTicks / 8.0f * 0.22f;
        var model = Mat4.Translate(position) * LeanTo(wrestler.Up()) * Mat4.RotateY(-Math.Atan2(way.X, way.Z))
            * Mat4.Scale(new Vec3(1 + squash * 0.6f, 1 - squash, 1 + squash * 0.6f));
        var seconds = (ticks - 1) * step.TickDt();
        renderer.Draw(mesh, model, new Draw3dOptions { Bones = Daruma.BoneMatrices(data, wrestler, seconds) });
    }

    // The shortest turn from upright to up. When it stands upright there is no axis to turn around.
    static Mat4 LeanTo(Vec3 up)
    {
        var axis = Vec3.Up.Cross(up);
        var sine = axis.Length();
        return sine > 1e-5f ? Quat.FromAxisAngle(axis / sine, Math.Atan2(sine, up.Y)).ToMat4() : Mat4.Identity;
    }

    // --- Text ---

    // null until the font is loaded.
    MeshText? LoadText()
    {
        var file = Io.LoadBytes(FontPath);
        if (file.Data == null) return null;
        if (loadedText is { } loaded && loaded.Version == file.Version) return loaded;
        loadedText = new MeshText
        {
            Key = "tonton_mtext",
            TtfPath = FontPath,
            Version = file.Version,
            LogicalW = Width,
            LogicalH = Height,
        };
        return loadedText;
    }

    void DrawText(MeshText text)
    {
        var middle = Width / 2;
        var red = wrestlers[0];
        var blue = wrestlers[1];
        text.TextCentered($"{red.Name}　{red.Wins} - {blue.Wins}　{blue.Name}", middle, 348, 20, Cream);
        switch (scene)
        {
            case Ready:
                break;
            case Fight fight:
                if (ticks - 1 - fight.Start < 50) text.TextCentered("はっけよい", middle, 120, 44, new Color(0.98f, 0.85f, 0.4f));
                foreach (var wrestler in wrestlers) DrawThought(text, wrestler);
                break;
            case Result result:
                if (result.Winner is { } winner)
                {
                    text.TextCentered($"{winner.Name}のかち", middle, 112, 36, Color.White.Lerp(winner.Color, 0.4f));
                    text.TextCentered(result.Technique, middle, 150, 24, Cream);
                }
                else text.TextCentered(result.Technique, middle, 124, 32, Cream);
                break;
        }
    }

    // What a wrestler wants to do now, above his head
    void DrawThought(MeshText text, Wrestler wrestler)
    {
        if (renderer.ViewProj is not { } viewProj) return;
        var position = wrestler.State.Position;
        if (Camera3d.Project(viewProj, position.X, position.Y + 1.5f, position.Z, Width, Height) is not { } at) return;
        var (word, color) = wrestler.Tactic switch
        {
            Tactic.Push => ("おす", new Color(1, 0.66f, 0.25f)),
            Tactic.Pull => ("ひく", new Color(0.35f, 0.9f, 0.9f)),
            Tactic.Dodge => ("いなす", new Color(0.45f, 0.9f, 0.45f)),
            Tactic.Brace => ("ためる", new Color(0.75f, 0.75f, 0.78f)),
        };
        text.TextCentered(word, at.X, at.Y, 16, color);
    }
}
