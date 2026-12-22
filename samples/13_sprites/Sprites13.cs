// Many sprites in one draw: more of them come for as long as the screen keeps up, and each lives for a few seconds.
// Run: lub samples/13_sprites/Sprites13.csproj
// As a benchmark: lub samples/13_sprites/Sprites13.csproj -- score-frame=3600
// prints SPRITES13_SCORE at that frame and quits. The world then takes one tick for each picture, however long the picture took.
// Only scores of a Release build on a real GPU can be compared.
// More words after --: target-fps=60 (below this, fewer sprites come), burst=1 (how many come at a time),
// max=200000 (how many there can be), and instanced=0 (six vertices for each sprite, and not one instance).
// Where the time of the CPU goes: LUB_PROFILE=1 LUB_PROFILE_START_FRAME=3300 LUB_PROFILE_FRAME=3600 before the command.
using Lub;
using Lubx;

class Sprite
{
    // From 0 to 1 over the screen
    public required Vec2 Position;
    // The cosine and the sine of the angle, and of what the sprite turns by in a tick. With them a turn is four
    // multiplications, where the angle would need a sine and a cosine for each sprite and tick.
    public required Vec2 Angle;
    public required Vec2 Turn;
    // The same for the color, which goes around the hues three times as fast
    public required Vec2 Hue;
    public required Vec2 HueTurn;
    public required float Size;
    public required Rect Picture;
    // Seconds
    public required float Life;
    public required float Left;

    public static Vec2 Direction(float angle) => new Vec2(Math.Cos(angle), Math.Sin(angle));

    public void Tick(float dt)
    {
        Left -= dt;
        Angle = Turned(Angle, Turn);
        Hue = Turned(Hue, HueTurn);
    }

    static Vec2 Turned(Vec2 a, Vec2 by) => new Vec2(a.X * by.X - a.Y * by.Y, a.X * by.Y + a.Y * by.X);
}

class Sprites13 : IGame
{
    const int Width = 640;
    const int Height = 480;

    // The atlas has five pictures side by side: a disc, a diamond, a square, a star, and one white pixel to draw rectangles with
    const int Cell = 16;
    static readonly List<Rect> Pictures = [
        new Rect(0, 0, Cell, Cell),
        new Rect(Cell, 0, Cell, Cell),
        new Rect(Cell * 2, 0, Cell, Cell),
        new Rect(Cell * 3, 0, Cell, Cell),
    ];
    static readonly Rect White = new Rect(Cell * 4, 0, 1, 1);

    float targetFps = 60;
    int maxSprites = 200000;
    int burst = 1;
    // 0: this is no benchmark
    int scoreFrame = 0;

    SpriteBatch batch = new SpriteBatch { Key = "sprites13_batch", LogicalW = Width, LogicalH = Height };
    Atlas? atlas = null;
    FpsMeter meter = new FpsMeter { };
    FixedStep step = new FixedStep { };

    List<Sprite> sprites = [];
    int ticks = 0;
    // The longest life of a new sprite, less 2 seconds. It grows while the screen keeps up.
    float lifetime = 4;
    int random = 0x12345678;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
        foreach (var word in App.Args())
        {
            if (word.Cut("=") is { } setting) Set(setting.Before, setting.After);
            else Console.WriteLine($"unknown word: {word}");
        }
        meter.Fps = targetFps;
        atlas = Atlas.FromPixels("sprites13_atlas", Cell * 5, Cell, Pixels(), 1);
    }

    void Set(string name, string value)
    {
        switch (name)
        {
            case "target-fps":
                targetFps = value.ToFloatOrNull() ?? targetFps;
                break;
            case "max":
                maxSprites = value.ToIntOrNull() ?? maxSprites;
                break;
            case "burst":
                burst = Math.Max(value.ToIntOrNull() ?? burst, 1);
                break;
            case "score-frame":
                scoreFrame = value.ToIntOrNull() ?? scoreFrame;
                break;
            case "instanced":
                batch.Instanced = value != "0";
                break;
            default:
                Console.WriteLine($"unknown word: {name}={value}");
                break;
        }
    }

    public void Frame(float dt)
    {
        if (atlas is not { } pictures) return;
        meter.Tick();
        var fps = meter.Fps;

        Profiler.BeginScope("sprites.update");
        if (scoreFrame > 0)
        {
            Tick(fps);
        }
        else
        {
            step.Add(dt);
            while (step.Next()) Tick(fps);
        }
        Profiler.EndScope("sprites.update");

        Profiler.BeginScope("gfx.begin_pass");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.03f, 0.035f, 0.045f) });
        Profiler.EndScope("gfx.begin_pass");

        batch.Begin();
        Profiler.BeginScope("sprites.draw");
        foreach (var sprite in sprites) DrawSprite(pictures, sprite);
        Profiler.EndScope("sprites.draw");
        Profiler.BeginScope("sprites.hud");
        batch.Quad(pictures, White, 8, 8, 248, 46, new Color(0, 0, 0, 0.56f));
        DrawText(pictures, 16, 16, $"SPRITES:{sprites.Count}", 3, new Color(0.90f, 0.96f, 1));
        DrawText(pictures, 16, 36, $"FPS:{Rounded(fps)} TARGET:{Rounded(targetFps)}", 2, new Color(0.78f, 1, 0.70f));
        Profiler.EndScope("sprites.hud");
        Profiler.BeginScope("batch.flush");
        batch.Flush();
        Profiler.EndScope("batch.flush");
        Profiler.BeginScope("gfx.end_pass");
        Gfx.EndPass();
        Profiler.EndScope("gfx.end_pass");

        // One tick is one frame here, so this happens once
        if (scoreFrame > 0 && ticks == scoreFrame)
        {
            var result = $"frame={ticks} sprites={sprites.Count} fps={Hundredths(fps)}";
            var instanced = batch.Instanced ? "true" : "false";
            var settings = $"target={Hundredths(targetFps)} time_multiply={Hundredths(lifetime)} burst={burst} instanced={instanced}";
            Console.WriteLine($"SPRITES13_SCORE {result} {settings}");
            App.Quit();
        }
    }

    void Tick(float fps)
    {
        ticks++;

        // Those that live on move to the front of the list, in their order, and the rest is cut off
        var alive = 0;
        for (var i = 0; i < sprites.Count; i++)
        {
            var sprite = sprites[i];
            sprite.Tick(step.TickDt());
            if (sprite.Left < 0) continue;
            sprites[alive] = sprite;
            alive++;
        }
        while (sprites.Count > alive) sprites.RemoveAt(sprites.Count - 1);

        // The slower the screen, the fewer new ones, so the number settles where the screen just keeps up
        if (sprites.Count >= maxSprites) return;
        if (fps > targetFps) Spawn(0.7f);
        else if (fps > targetFps * 0.5f && ticks % 2 == 0) Spawn(0.2f);
        else if (fps > targetFps * 0.25f && ticks % 4 == 0) Spawn(-0.3f);
    }

    // `growth` is what the lifetime changes by in a second
    void Spawn(float growth)
    {
        lifetime = Math.Max(lifetime + growth * step.TickDt(), 1);
        for (var i = 0; i < burst && sprites.Count < maxSprites; i++) sprites.Add(NewSprite());
    }

    Sprite NewSprite()
    {
        var life = Random() * lifetime + 2;
        var x = Random();
        var y = Random();
        var angle = Random() * Math.PI * 2;
        var turn = Random() * Math.PI * 2 / 60;
        var size = Random() * 120 + 80;
        var picture = Pictures[(int)(Random() * Pictures.Count)];
        return new Sprite
        {
            Position = new Vec2(x, y),
            Angle = Sprite.Direction(angle),
            Turn = Sprite.Direction(turn),
            Hue = Sprite.Direction(angle * 3),
            HueTurn = Sprite.Direction(turn * 3),
            Size = size,
            Picture = picture,
            Life = life,
            Left = life,
        };
    }

    // From 0 to 1, always in the same order, so that every run has the same work.
    // The lower bits of such a random number are not very random: only the upper 24 are used, as many as a float can hold.
    float Random()
    {
        random = random * 1664525 + 1013904223;
        return (random >>> 8) / 16777216f;
    }

    // A sprite grows and shrinks again over its life
    void DrawSprite(Atlas pictures, Sprite sprite)
    {
        var age = (sprite.Life - sprite.Left) / sprite.Life;
        var pulse = Math.Sin(Math.PI * age);
        if (pulse <= 0) return;
        var size = pulse * sprite.Size;
        var alpha = pulse < 0.18f ? pulse / 0.18f : 1;
        // The sines of three angles that are a third of a circle apart
        var sin = sprite.Hue.Y;
        var cos = sprite.Hue.X;
        var red = 0.58f + 0.42f * sin;
        var green = 0.58f + 0.42f * (-0.5f * sin + 0.8660254f * cos);
        var blue = 0.58f + 0.42f * (-0.5f * sin - 0.8660254f * cos);
        batch.SpriteColor(pictures, sprite.Picture, sprite.Position.X * Width, sprite.Position.Y * Height, size, size,
            sprite.Angle.X, sprite.Angle.Y, red, green, blue, alpha);
    }

    void DrawText(Atlas pictures, int x, int y, string text, int scale, Color color)
    {
        var left = x;
        foreach (var letter in text.Chars())
        {
            var rows = Glyph(letter);
            for (var row = 0; row < rows.Count; row++)
            {
                for (var column = 0; column < 3; column++)
                {
                    if ((rows[row] & (4 >> column)) == 0) continue;
                    batch.Quad(pictures, White, left + column * scale, y + row * scale, scale, scale, color);
                }
            }
            left += 4 * scale;
        }
    }

    // Five rows of three pixels. In the number of a row, 4 is the left pixel, 2 the middle one and 1 the right one.
    static List<int> Glyph(string letter) => letter switch
    {
        "0" => [7, 5, 5, 5, 7],
        "1" => [2, 6, 2, 2, 7],
        "2" => [7, 1, 7, 4, 7],
        "3" => [7, 1, 7, 1, 7],
        "4" => [5, 5, 7, 1, 1],
        "5" => [7, 4, 7, 1, 7],
        "6" => [7, 4, 7, 5, 7],
        "7" => [7, 1, 2, 2, 2],
        "8" => [7, 5, 7, 5, 7],
        "9" => [7, 5, 7, 1, 7],
        "A" => [2, 5, 7, 5, 5],
        "E" => [7, 4, 6, 4, 7],
        "F" => [7, 4, 6, 4, 4],
        "G" => [7, 4, 5, 5, 7],
        "I" => [7, 2, 2, 2, 7],
        "P" => [6, 5, 6, 4, 4],
        "R" => [6, 5, 6, 5, 5],
        "S" => [7, 4, 7, 1, 7],
        "T" => [7, 2, 2, 2, 2],
        ":" => [0, 2, 0, 2, 0],
        _ => [],
    };

    // The pixels of the atlas, row by row: white where a picture is, and clear elsewhere
    static List<byte> Pixels()
    {
        List<byte> pixels = [];
        for (var y = 0; y < Cell; y++)
        {
            for (var x = 0; x < Cell * 5; x++)
            {
                var value = (byte)(IsWhite(x / Cell, x % Cell, y) ? 255 : 0);
                for (var channel = 0; channel < 4; channel++) pixels.Add(value);
            }
        }
        return pixels;
    }

    static bool IsWhite(int picture, int column, int row)
    {
        // From the middle of the cell, which goes from -1 to 1
        var x = (column + 0.5f - Cell * 0.5f) / (Cell * 0.5f);
        var y = (row + 0.5f - Cell * 0.5f) / (Cell * 0.5f);
        return picture switch
        {
            0 => new Vec2(x, y).Length() < 0.92f,
            1 => Math.Abs(x) + Math.Abs(y) < 1.1f,
            2 => Math.Max(Math.Abs(x), Math.Abs(y)) < 0.78f,
            3 => Math.Abs(x) < 0.24f || Math.Abs(y) < 0.24f || Math.Abs(x - y) < 0.16f || Math.Abs(x + y) < 0.16f,
            _ => column == 0 && row == 0,
        };
    }

    static int Rounded(float value) => (int)Math.Floor(value + 0.5f);

    static float Hundredths(float value) => Math.Floor(value * 100 + 0.5f) / 100;
}
