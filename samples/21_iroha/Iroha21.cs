// Iroha Suika: balls with a letter fall into a container, and two balls with the same letter that touch become one ball with the next letter,
// in the order い→ろ→は→に→ほ→へ→と. The game is over when a ball stays above the line.
//
// Run: lub samples/21_iroha/Iroha21.csproj
// With the word auto it plays by itself: lub samples/21_iroha/Iroha21.csproj -- auto

using Lub;
using Lubx;

// What the balls of one level have in common. The radius is in meters.
record struct BallKind(string Letter, float Radius, Color Color);

class Ball
{
    // Names its body in the physics
    public required string Key;
    // Its kind is Iroha21.Kinds[Level]
    public required int Level;
    // Where it appeared. The body is made anew when this changes, so the ball keeps it apart from where it is now.
    public required Vec2 Start;
    public required Vec2 At;
    public float Angle = 0;
    // Seconds since it appeared
    public float Age = 0;
    // Seconds that it has been above the line
    public float OverTime = 0;
    public bool Merged = false;
}

// What is made from the font file
class Fonts
{
    public required int Version;
    // Small text, from an image of the letters
    public required Text Small;
    // Large and turning letters, from their outlines
    public required MeshText Large;
}

class Iroha21 : IGame
{
    const int Width = 640;
    const int Height = 360;
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";

    // The world is in meters, with the middle of the floor at (0, 0)
    const float PixelsPerMeter = 100;
    const float HalfWidth = 1.15f;
    const float WallTop = 3.2f;
    const float LineY = 2.45f;
    const float DropY = 2.85f;

    static readonly List<BallKind> Kinds =
    [
        new BallKind("い", 0.13f, new Color(0.91f, 0.36f, 0.36f)),
        new BallKind("ろ", 0.17f, new Color(0.93f, 0.60f, 0.34f)),
        new BallKind("は", 0.22f, new Color(0.93f, 0.83f, 0.36f)),
        new BallKind("に", 0.28f, new Color(0.49f, 0.80f, 0.42f)),
        new BallKind("ほ", 0.36f, new Color(0.36f, 0.72f, 0.91f)),
        new BallKind("へ", 0.46f, new Color(0.50f, 0.45f, 0.93f)),
        new BallKind("と", 0.58f, new Color(0.83f, 0.36f, 0.91f)),
    ];
    // The levels that can be dropped. A level that is here more often comes more often.
    static readonly List<int> DropLevels = [0, 0, 0, 1, 1, 2];

    static readonly Color WallColor = new Color(0.35f, 0.32f, 0.42f);
    static readonly Color Ink = new Color(0.12f, 0.10f, 0.14f, 0.9f);

    Camera2d camera = new Camera2d
    {
        LogicalW = Width,
        LogicalH = Height,
        Ppm = PixelsPerMeter,
        OriginX = Width / 2,
        OriginY = 344,
    };
    SpriteBatch batch = new SpriteBatch { Key = "iroha_sprite", LogicalW = Width, LogicalH = Height };
    // Lies over the letters of the balls, which are drawn after the first batch
    SpriteBatch overlay = new SpriteBatch { Key = "iroha_sprite", LogicalW = Width, LogicalH = Height };
    Fonts? loadedFonts = null;

    Random random = new Random { Seed = 0x1234567 };
    bool auto = false;
    float time = 0;

    List<Ball> balls = [];
    int spawned = 0;
    int nextLevel = 0;
    // Seconds until the next ball can be dropped
    float cooldown = 0;
    int score = 0;
    int best = 0;
    bool over = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
        auto = App.Args().Contains("auto");
    }

    public void Frame(float dt)
    {
        time += dt;
        dt = Math.Min(dt, 0.1f);
        if (LoadFonts() is not { } fonts) return;

        var radius = Kinds[nextLevel].Radius;
        var room = HalfWidth - radius;
        var dropX = Math.Clamp(camera.MouseWorld().X, -room, room);
        var pressed = Input.MousePressed() || Input.KeyPressed(Key.Space);
        cooldown -= dt;
        if (auto && !over && cooldown <= 0)
        {
            pressed = true;
            dropX = (random.NextSingle() * 2 - 1) * room;
        }
        if (pressed && over) Restart();
        else if (pressed && cooldown <= 0) Drop(dropX);

        Simulate(dt);
        Draw(fonts, dropX, radius);
    }

    // null until the font file is loaded. When the file changes, everything is made anew.
    Fonts? LoadFonts()
    {
        var file = Io.LoadBytes(FontPath);
        if (file.Data == null) return null;
        if (loadedFonts is { } loaded && loaded.Version == file.Version) return loaded;
        loadedFonts = new Fonts
        {
            Version = file.Version,
            Small = Text.Make("iroha_hud", FontPath, 20),
            Large = new MeshText
            {
                Key = "iroha_mesh",
                TtfPath = FontPath,
                Version = file.Version,
                LogicalW = Width,
                LogicalH = Height,
            },
        };
        return loadedFonts;
    }

    void Restart()
    {
        balls = [];
        score = 0;
        over = false;
        cooldown = 0.3f;
    }

    void Drop(float x)
    {
        Spawn(new Vec2(x, DropY), nextLevel);
        nextLevel = random.Pick(DropLevels);
        cooldown = 0.45f;
        _ = Audio.Play(Sfx.Blip(420, 260, 0.06f, 0.3f));
    }

    void Spawn(Vec2 at, int level)
    {
        balls.Add(new Ball { Key = $"ball:{spawned}", Level = level, Start = at, At = at });
        spawned++;
    }

    // The world and everything in it is declared in every frame. A ball that is not declared any more is gone.
    void Simulate(float dt)
    {
        var world = Phys2d.World("iroha", new WorldOptions2d { Gravity = new Vec2(0, -10), FixedDt = 1 / 120.0f });
        Phys2d.Begin(world);
        DeclareContainer(world);
        var bodies = balls.Select(ball => DeclareBall(world, ball));
        _ = Phys2d.Step(world, dt);

        Dictionary<string, Ball> byKey = [];
        for (var i = 0; i < balls.Count; i++)
        {
            var ball = balls[i];
            var state = Phys2d.BodyState(bodies[i]);
            ball.At = state.Position;
            ball.Angle = state.Angle;
            ball.Age += dt;
            byKey[ball.Key] = ball;
        }

        if (over) return;
        Merge(Phys2d.Contacts(world, Phys2dEventKind.Begin), byKey);
        CheckLine(dt);
    }

    static void DeclareContainer(WorldRef2d world)
    {
        var container = Phys2d.Body(world, "arena", new BodyOptions2d { });
        _ = Phys2d.Shape(container, "floor",
            new BoxShape2d { HalfSize = new Vec2(HalfWidth + 0.3f, 0.1f), Center = new Vec2(0, -0.1f) },
            new ShapeOptions { Friction = 0.5f });
        var wall = new Vec2(0.1f, WallTop / 2);
        _ = Phys2d.Shape(container, "wall_l",
            new BoxShape2d { HalfSize = wall, Center = new Vec2(-HalfWidth - wall.X, wall.Y) },
            new ShapeOptions { Friction = 0.3f });
        _ = Phys2d.Shape(container, "wall_r",
            new BoxShape2d { HalfSize = wall, Center = new Vec2(HalfWidth + wall.X, wall.Y) },
            new ShapeOptions { Friction = 0.3f });
    }

    static BodyRef2d DeclareBall(WorldRef2d world, Ball ball)
    {
        var body = Phys2d.Body(world, ball.Key,
            new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = ball.Start });
        _ = Phys2d.Shape(body, "c",
            new CircleShape2d { Radius = Kinds[ball.Level].Radius },
            new ShapeOptions { Friction = 0.35f, Restitution = 0.12f, ContactEvents = true });
        return body;
    }

    // Two balls of one level that began to touch become one ball of the next level. Two of the last level just disappear.
    void Merge(List<ContactEvent2d> contacts, Dictionary<string, Ball> byKey)
    {
        foreach (var contact in contacts)
        {
            if (byKey.GetOrNull(contact.A.Body) is not { } a) continue;
            if (byKey.GetOrNull(contact.B.Body) is not { } b) continue;
            if (a.Level != b.Level || a.Merged || b.Merged) continue;
            a.Merged = true;
            b.Merged = true;
            var next = a.Level + 1;
            if (next < Kinds.Count) Spawn((a.At + b.At) * 0.5f, next);
            score += next * next;
            best = Math.Max(best, score);
            _ = Audio.Play(Sfx.Blip(400, 840, 0.12f, 0.35f), pitch: 1 + a.Level * 0.15f);
        }
        balls = balls.Where(ball => !ball.Merged);
    }

    // The game is over when a ball stays above the line for a second. A ball appears there, so its first second does not count.
    void CheckLine(float dt)
    {
        foreach (var ball in balls)
        {
            var isAbove = ball.Age > 1 && ball.At.Y + Kinds[ball.Level].Radius > LineY;
            ball.OverTime = isAbove ? ball.OverTime + dt : 0;
            if (ball.OverTime <= 1) continue;
            over = true;
            _ = Audio.Play(Sfx.Noise(0.4f, 0.5f, 0x2468ace));
        }
    }

    // dropX and dropRadius belong to the ball that waits to be dropped.
    void Draw(Fonts fonts, float dropX, float dropRadius)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.10f, 0.09f, 0.13f) });
        batch.Begin();
        DrawContainer();
        foreach (var ball in balls)
        {
            var kind = Kinds[ball.Level];
            batch.Disc(camera.Sx(ball.At.X), camera.Sy(ball.At.Y), kind.Radius * PixelsPerMeter, kind.Color);
        }
        var next = Kinds[nextLevel];
        if (!over)
        {
            batch.Disc(camera.Sx(dropX), camera.Sy(DropY), dropRadius * PixelsPerMeter,
                next.Color with { A = 0.5f + 0.2f * Math.Sin(time * 6) });
        }
        fonts.Small.Draw(batch, $"スコア {score}", 12, 26);
        fonts.Small.Draw(batch, $"ベスト {best}", 12, 50, new Color(0.8f, 0.8f, 0.8f, 0.8f));
        fonts.Small.Draw(batch, "いろはにほへと", 500, 26, new Color(0.7f, 0.7f, 0.8f, 0.9f), 0.8f);
        batch.Flush();

        foreach (var ball in balls)
        {
            var kind = Kinds[ball.Level];
            fonts.Large.Char(kind.Letter, camera.Sx(ball.At.X), camera.Sy(ball.At.Y),
                LetterSize(kind.Radius), ball.Angle, Ink, centered: true);
        }
        if (over) DrawGameOver(fonts);
        else
        {
            fonts.Large.Char(next.Letter, camera.Sx(dropX), camera.Sy(DropY),
                LetterSize(dropRadius), 0, Ink with { A = 0.6f }, centered: true);
        }
        Gfx.EndPass();
    }

    static float LetterSize(float radius) => radius * PixelsPerMeter * 1.3f;

    void DrawContainer()
    {
        var thickness = 8;
        var left = camera.Sx(-HalfWidth);
        var width = HalfWidth * 2 * PixelsPerMeter;
        var height = WallTop * PixelsPerMeter;
        batch.Rect(left - thickness, camera.Sy(WallTop), thickness, height, WallColor);
        batch.Rect(camera.Sx(HalfWidth), camera.Sy(WallTop), thickness, height, WallColor);
        batch.Rect(left - thickness, camera.Sy(0), width + thickness * 2, thickness, WallColor);

        var glow = over ? 1 : 0.25f + 0.15f * Math.Sin(time * 4);
        batch.Rect(left, camera.Sy(LineY), width, 2, new Color(0.9f, 0.3f, 0.3f, glow));
    }

    void DrawGameOver(Fonts fonts)
    {
        var message = "クリックでもういちど";
        var middle = Width / 2;
        overlay.Begin();
        overlay.Rect(0, 108, Width, 132, new Color(0.05f, 0.04f, 0.07f, 0.85f));
        fonts.Small.Draw(overlay, message, middle - fonts.Small.Width(message) * 0.5f, 222);
        overlay.Flush();
        fonts.Large.TextCentered("おしまい", middle, 190, 64, new Color(0.95f, 0.92f, 0.85f));
    }
}
