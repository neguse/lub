// Respect: four tools that lub learned from. Each shows the idea that its makers stress.
using Lub;
using Lubx;

// How one of the four shows its idea in the air over its pedestal.
interface ITool
{
    void Load();
    // Somebody came to the page
    void Enter(Stage stage);
    // Somebody points at it
    void Wake(Stage stage);
    // awake rises from 0 to 1 while somebody points at it
    void Draw(Stage stage, Mat4 at, float awake);
}

class Stand
{
    public required string Name;
    public required string Lesson;
    public required ITool Tool;
    public float Size = 1;
    public float Awake = 0;
}

class Respect : IScene
{
    // The height of the tools
    const float Height = 1.7f;

    static readonly List<Stand> Stands = [
        new Stand
        {
            Name = "PICO-8",
            Lesson = "Cut features to the bone",
            Tool = new Pico { },
            Size = 1.25f,
        },
        new Stand
        {
            Name = "Ebitengine",
            Lesson = "A simple API",
            Tool = new Ebitengine { },
        },
        new Stand
        {
            Name = "Dear ImGui",
            Lesson = "Immediate-mode API",
            Tool = new DearImGui { },
            Size = 1.25f,
        },
        new Stand
        {
            Name = "LÖVE",
            Lesson = "Everything in code",
            Tool = new Love { },
        },
    ];

    static readonly Shower Greeting = new Shower
    {
        Count = 30,
        Speed = 4,
        Gravity = 5,
        Seconds = 1,
        Size = 0.045f,
        Width = 0.8f,
    };

    float clock = 0;
    // The one that is pointed at
    int? chosen = null;

    // Where the stand is
    static Vec3 Place(int i) => new Vec3((i - 1.5f) * 4.2f, 0, 0);

    public int Steps() => 1;

    public Shot Shot(int step) => new Shot(new Vec3(0, 2.3f, -13), new Vec3(0, 1.3f, 0));

    public void Load()
    {
        foreach (var stand in Stands) stand.Tool.Load();
    }

    public void Enter(Stage stage)
    {
        clock = 0;
        foreach (var stand in Stands) stand.Tool.Enter(stage);
    }

    public void Draw(Stage stage)
    {
        clock += stage.Dt;
        Choose(stage);
        var floor = new Color(0.06f, 0.065f, 0.08f);
        stage.DrawBox(new Vec3(0, -0.06f, 2), new Vec3(16, 0.05f, 9), floor);
        for (var i = 0; i < Stands.Count; i++)
        {
            // They come down one after the other
            var here = Kit.EaseOut((clock - 0.25f - i * 0.18f) / 0.7f);
            if (here <= 0) continue;
            var stand = Stands[i];
            stand.Awake = Kit.Toward(stand.Awake, i == chosen ? 1 : 0, 8, stage.Dt);
            DrawPedestal(stage, Place(i), stand.Awake);
            var height = Height + Math.Sin(stage.Time * 1.5f + i) * 0.08f + (1 - here) * 4;
            var at = Mat4.Translate(Place(i) + new Vec3(0, height, 0))
                * Mat4.RotateY(Math.Sin(stage.Time * 0.5f + i) * 0.18f)
                * Mat4.Scale(Vec3.Splat(here * stand.Size));
            stand.Tool.Draw(stage, at, stand.Awake);
        }
    }

    void Choose(Stage stage)
    {
        int? now = null;
        for (var i = 0; i < Stands.Count && stage.IsPointing && stage.IsCurrent; i++)
        {
            var middle = Place(i) + new Vec3(0, Height, 0);
            if (stage.Ray.Hit(middle, new Vec3(1.6f, 1.5f, 1.5f)) != null) now = i;
        }
        if (now is { } woken && now != chosen)
        {
            Stands[woken].Tool.Wake(stage);
            stage.Throw(Greeting, Place(woken) + new Vec3(0, Height + 0.4f, -0.8f));
        }
        chosen = now;
    }

    static void DrawPedestal(Stage stage, Vec3 place, float awake)
    {
        var pedestal = Kit.Box(place + new Vec3(0, 0.12f, 0), new Vec3(1.35f, 0.24f, 1.35f));
        stage.Draw(stage.Hexagon, pedestal, new Color(0.15f, 0.17f, 0.2f));
        var tint = new Color(2.6f, 1, 0.28f).Times(0.5f + awake * 3.5f);
        var bead = Mat4.Scale(new Vec3(0.04f, 0.015f, 0.12f));
        for (var i = 0; i < 24; i++)
        {
            var angle = i / 24f * Kit.Turn + stage.Time * 0.4f;
            var at = place + Kit.OnRing(angle, 1.3f, 0.26f);
            stage.Draw(stage.Cube, Mat4.Translate(at) * Mat4.RotateY(-angle) * bead, tint);
        }
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        hud.Write(hud.Mono, "Respect", 96, 120, 22, Hud.Accent);
        hud.Write(hud.Bold, "What lub learned from.", 96, 180, 44, Hud.Fg);
        for (var i = 0; i < Stands.Count; i++)
        {
            if (stage.Project(Place(i)) is not { } foot) continue;
            var name = Stands[i].Name;
            var lesson = Stands[i].Lesson;
            var left = foot.X - hud.WidthOf(hud.Bold, name, 28) * 0.5f;
            hud.Write(hud.Bold, name, left, foot.Y + 66, 28, i == chosen ? Hud.Accent : Hud.Fg);
            left = foot.X - hud.WidthOf(hud.Sans, lesson, 19) * 0.5f;
            hud.Write(hud.Sans, lesson, left, foot.Y + 98, 19, Hud.Soft);
        }
        hud.Write(hud.Sans, "Point at one to wake it up.", 96, 800, 17, Hud.Dim);
    }
}

// ---------------------------------------------------------------- the four

// A dot that takes one of the 16 places of the palette.
record struct PicoDot(Vec3 From, Color Tint, int Slot, float Delay);

// PICO-8: a cloud of all kinds of colors falls into the 16 of one cartridge.
class Pico : ITool
{
    const float Again = 7;

    static readonly List<int> Palette = [
        0x000000, 0x1D2B53, 0x7E2553, 0x008751, 0xAB5236, 0x5F574F, 0xC2C3C7, 0xFFF1E8,
        0xFF004D, 0xFFA300, 0xFFEC27, 0x00E436, 0x29ADFF, 0x83769C, 0xFF77A8, 0xFFCCAA,
    ];

    List<PicoDot> dots = [];
    float startedAt = 0;

    public void Load()
    {
        dots = [];
        var random = new Random { Seed = 1 };
        for (var i = 0; i < 48; i++)
        {
            // Somewhere on a ball, and most often near its middle
            var angle = random.NextSingle() * Kit.Turn;
            var height = (random.NextSingle() - 0.5f) * 3.1f;
            var flat = Math.Cos(height);
            var way = new Vec3(Math.Cos(angle) * flat, Math.Sin(height), Math.Sin(angle) * flat);
            var away = 0.9f + random.NextSingle() * 0.9f;
            var tint = new Color(random.NextSingle(), random.NextSingle(), random.NextSingle());
            var delay = random.NextSingle() * 0.6f;
            dots.Add(new PicoDot(way * away, tint.Square(), i % Palette.Count, delay));
        }
    }

    // Black gets a little light, so that its dot can be seen
    static Color Paint(int rgb)
    {
        var c = Color.Hex(rgb).Square();
        return new Color(c.R + 0.02f, c.G + 0.02f, c.B + 0.02f);
    }

    public void Enter(Stage stage)
    {
        startedAt = stage.Time;
    }

    public void Wake(Stage stage)
    {
        startedAt = stage.Time;
    }

    public void Draw(Stage stage, Mat4 at, float awake)
    {
        if (stage.Time - startedAt > Again) startedAt = stage.Time;
        var clock = stage.Time - startedAt;
        // At the end all fly apart again
        var gone = MathUtil.Saturate((clock - 6.3f) / 0.7f);
        DrawCartridge(stage, at, Kit.EaseOut((clock - 1) / 0.6f) * (1 - gone));
        foreach (var dot in dots)
        {
            var part = Kit.EaseOut((clock - dot.Delay) / 0.9f) * (1 - gone);
            var column = dot.Slot % 4;
            var row = dot.Slot / 4;
            var place = new Vec3((column - 1.5f) * 0.36f, 0.12f + (1.5f - row) * 0.36f, -0.06f);
            var tint = dot.Tint.Lerp(Paint(Palette[dot.Slot]), part);
            var half = Vec3.Splat(0.07f).Lerp(new Vec3(0.165f, 0.165f, 0.05f), part);
            var turned = Mat4.RotateY((1 - part) * 4) * Mat4.RotateX((1 - part) * 3);
            stage.Draw(stage.Cube,
                at * Mat4.Translate(dot.From.Lerp(place, part)) * turned * Mat4.Scale(half),
                tint.Times(1.5f));
        }
    }

    static void DrawCartridge(Stage stage, Mat4 at, float size)
    {
        if (size <= 0) return;
        var shell = new Vec3(0.82f * size, 0.95f * size, 0.08f);
        stage.DrawPart(at, new Vec3(0, 0, 0.1f), shell, new Color(0.2f, 0.21f, 0.24f));
        var groove = new Vec3(0.6f * size, 0.06f * size, 0.02f);
        stage.DrawPart(at, new Vec3(0, -0.72f * size, 0.02f), groove,
            new Color(0.12f, 0.13f, 0.15f));
    }
}

// Ebitengine: the image of an ebiten (a fried shrimp) goes to DrawImage, and lands on the screen.
class Ebitengine : ITool
{
    // o outline, b batter, d dark batter, l light, t tail, T dark tail
    static readonly List<string> Shrimp = [
        "................",
        "..........TT....",
        ".........TttT...",
        "........TtttT...",
        ".......ooTtTo...",
        "......olllbbo...",
        ".....olbbbdbbo..",
        "....olbdbbbdbo..",
        "...olbbbdbbbo...",
        "..olbdbbbdbo....",
        "..obbbdbbbo.....",
        ".obdbbbdbo......",
        ".obbbdbbo.......",
        ".obdbbbo........",
        "..obbbo.........",
        "...ooo..........",
    ];
    const float Pixel = 0.06f;
    const int MostStamps = 14;

    static readonly Color Chalk = new Color(1.2f, 1.18f, 1.15f);

    Mesh3d shrimp = new Mesh3d { Key = "shrimp" };
    Random random = new Random { Seed = 1 };
    // Where the image was drawn on the screen
    List<Vec2> stamps = [];
    float nextStamp = 0;

    public void Load()
    {
        List<MeshPart> parts = [];
        for (var y = 0; y < Shrimp.Count; y++)
        {
            for (var x = 0; x < Shrimp[y].ByteCount(); x++)
            {
                var ink = Shrimp[y].Slice(x, 1);
                if (ink == ".") continue;
                var depth = ink == "o" ? 0.015f : 0.025f;
                var place = new Vec3((x - 7.5f) * Pixel, (7.5f - y) * Pixel, -depth);
                var half = new Vec3(Pixel * 0.5f, Pixel * 0.5f, depth);
                parts.AddVoxel(place, half, Color.Hex(InkOf(ink)).Square());
            }
        }
        shrimp.SetParts(parts);
    }

    static int InkOf(string ink) => ink switch
    {
        "o" => 0x5A3A1A,
        "b" => 0xE8B04A,
        "d" => 0xC98A2E,
        "l" => 0xF6D88A,
        "t" => 0xE2463A,
        _ => 0xA82A22,
    };

    public void Enter(Stage stage)
    {
        stamps = [];
    }

    public void Wake(Stage stage) { }

    public void Draw(Stage stage, Mat4 at, float awake)
    {
        var time = stage.Time;
        if (time > nextStamp)
        {
            nextStamp = time + MathUtil.Lerp(0.8f, 0.18f, awake);
            if (stamps.Count >= MostStamps) stamps = [];
            var place = Kit.Scatter(random, 1);
            stamps.Add(new Vec2(place.X * 2.4f, place.Y * 1.4f));
        }
        var screen = at * Kit.At(0, 0.05f, 0.45f);
        var glass = new Color(0.07f, 0.08f, 0.1f);
        stage.DrawPart(screen, Vec3.Zero, new Vec3(1.45f, 0.95f, 0.03f), glass);
        stage.Write(new Words("screen", 0.12f, Fonts.Mono),
            screen * Kit.At(-1.35f, 0.78f, -0.04f), new Color(0.5f, 0.55f, 0.62f));
        foreach (var stamp in stamps)
        {
            var place = Kit.Box(new Vec3(stamp.X, stamp.Y, -0.05f), Vec3.Splat(0.45f));
            stage.Draw(shrimp, screen * place, Color.White);
        }

        // The call floats in front, with the image itself as its argument
        var call = at * Kit.At(0, 0, -0.25f);
        stage.Write(new Words("screen.DrawImage(", 0.2f, Fonts.MonoBold, 0.04f),
            call * Kit.At(-1.35f, 0.42f, 0), Chalk);
        // It swells just before it is drawn
        var soon = MathUtil.Saturate(1 - (nextStamp - time) / 0.18f);
        stage.Draw(shrimp,
            call * Kit.At(-0.75f, -0.18f, -0.02f) * Mat4.RotateY(Math.Sin(time * 1.4f) * 0.3f)
                * Mat4.Scale(Vec3.Splat(1 + 0.12f * Math.Pow(soon, 4))),
            new Color(1.3f, 1.25f, 1.2f));
        stage.Write(new Words(", op)", 0.2f, Fonts.MonoBold, 0.04f),
            call * Kit.At(-0.25f, -0.3f, 0), Chalk);
    }
}

// Dear ImGui: a slider is wired straight to a value that the app owns.
class DearImGui : ITool
{
    const float TrackLeft = -1.14f;
    const float TrackW = 0.7f;

    static readonly Color Blue = new Color(0.6f, 1.1f, 2.4f);
    // Where the value is: a cube that turns at this speed
    static readonly Vec3 Value = new Vec3(0.78f, 0.05f, 0);

    float phase = 0;
    float angle = 0;

    public void Load() { }

    public void Enter(Stage stage) { }

    public void Wake(Stage stage) { }

    public void Draw(Stage stage, Mat4 at, float awake)
    {
        phase += stage.Dt * MathUtil.Lerp(0.8f, 2.6f, awake);
        var speed = 0.5f + 0.45f * Math.Sin(phase);
        angle += stage.Dt * (0.4f + speed * 6);

        var handle = new Vec3(TrackLeft + 0.05f + speed * (TrackW - 0.1f), 0, -0.04f);
        DrawWindow(stage, at, handle, 1 + awake * 0.4f);

        stage.Draw(stage.Cube,
            at * Mat4.Translate(Value) * Mat4.RotateY(angle) * Mat4.RotateX(angle * 0.6f)
                * Mat4.Scale(Vec3.Splat(0.26f)),
            new Color(1.2f + speed * 2.4f, 0.55f + speed * 0.9f, 0.2f + speed * 0.2f));
        stage.Write(new Words("float speed", 0.11f, Fonts.MonoBold, AlignX: 0.5f),
            at * Kit.At(0.78f, 0.52f, 0), new Color(1.1f, 1.08f, 1.05f));
        stage.Write(new Words($"{speed:F2}", 0.11f, Fonts.Mono, AlignX: 0.5f),
            at * Kit.At(0.78f, -0.48f, 0), new Color(2.2f, 0.85f, 0.25f));
        DrawWire(stage, at, handle + new Vec3(0, 0.08f, 0), Value - new Vec3(0.3f, 0, 0));
    }

    static void DrawWindow(Stage stage, Mat4 at, Vec3 handle, float bright)
    {
        stage.DrawPart(at, new Vec3(-0.62f, 0.05f, 0.05f), new Vec3(0.62f, 0.4f, 0.03f),
            new Color(0.08f, 0.09f, 0.12f).Times(bright));
        stage.DrawPart(at, new Vec3(-0.62f, 0.4f, 0), new Vec3(0.62f, 0.06f, 0.04f),
            new Color(0.16f, 0.32f, 0.6f).Times(bright));
        var middle = new Vec3(TrackLeft + TrackW * 0.5f, 0, 0);
        stage.DrawPart(at, middle, new Vec3(TrackW * 0.5f, 0.07f, 0.02f),
            new Color(0.13f, 0.2f, 0.32f).Times(bright));
        stage.DrawPart(at, handle, new Vec3(0.05f, 0.075f, 0.03f), Blue);
        stage.Write(new Words("speed", 0.1f, Fonts.Mono),
            at * Kit.At(-0.38f, -0.04f, -0.03f), new Color(0.8f, 0.82f, 0.86f));
    }

    // Light runs over a row of dots from the handle to the value
    static void DrawWire(Stage stage, Mat4 at, Vec3 from, Vec3 to)
    {
        for (var i = 0; i <= 16; i++)
        {
            var part = i / 16f;
            var place = from.Lerp(to, part) + new Vec3(0, Math.Sin(part * Math.PI) * 0.32f, 0);
            var wave = Kit.Fraction(part - stage.Time * 1.4f);
            var pulse = Math.Pow(1 - Math.Abs(wave - 0.5f) * 2, 6);
            stage.DrawPart(at, place, Vec3.Splat(0.022f), Blue.Times(0.5f + pulse * 3));
        }
    }
}

// LÖVE: main.lua with the Hello World of its wiki, and the window that it opens.
class Love : ITool
{
    static readonly List<string> Hellos = ["Hello World", "Hello lub", "Hello again"];
    static readonly Color Paper = new Color(0.82f, 0.81f, 0.78f);
    static readonly Color Ink = new Color(0.07f, 0.08f, 0.1f);
    // Of the letters in the file, and where its lines begin
    const float Size = 0.095f;
    const float Left = -1.4f;

    int hello = 0;
    // How many letters of it are typed
    float typed = 0;
    float nextHello = 6;

    public void Load() { }

    public void Enter(Stage stage) { }

    public void Wake(Stage stage)
    {
        hello = (hello + 1) % Hellos.Count;
        typed = 0;
        nextHello = stage.Time + 6;
    }

    public void Draw(Stage stage, Mat4 at, float awake)
    {
        if (stage.Time > nextHello) Wake(stage);
        typed += stage.Dt * 16;
        var text = Hellos[hello].Chars().Take((int)typed).Join("");
        DrawFile(stage, at * Kit.At(0, 0.55f, 0), text);

        var window = at * Kit.At(0, -0.48f, 0);
        var glass = new Color(0.04f, 0.045f, 0.06f);
        stage.DrawPart(window, Vec3.Zero, new Vec3(0.85f, 0.45f, 0.04f), glass);
        var bar = new Color(0.25f, 0.27f, 0.31f);
        stage.DrawPart(window, new Vec3(0, 0.49f, 0), new Vec3(0.85f, 0.06f, 0.045f), bar);
        stage.Write(new Words(text, 0.2f, Fonts.Sans, 0.03f, 0.5f),
            window * Kit.At(0, -0.06f, -0.06f),
            new Color(1.3f, 1.28f, 1.25f).Times(1 + awake * 0.6f));
    }

    static void DrawFile(Stage stage, Mat4 at, string text)
    {
        stage.DrawPart(at, Vec3.Zero, new Vec3(1.5f, 0.42f, 0.04f), Paper);
        stage.DrawPart(at, new Vec3(-1.12f, 0.49f, 0), new Vec3(0.38f, 0.07f, 0.04f), Paper);
        var name = new Words("main.lua", 0.1f, Fonts.MonoBold);
        stage.Write(name, at * Kit.At(-1.42f, 0.45f, -0.05f), Ink);

        _ = Type(stage, at, "function love.draw()", Left, 0.2f, Ink);
        var x = Type(stage, at, "  love.graphics.print(\"", Left, -0.02f, Ink);
        x = Type(stage, at, text, x, -0.02f, new Color(0.75f, 0.2f, 0.12f));
        _ = Type(stage, at, "\", 400, 300)", x, -0.02f, Ink);
        _ = Type(stage, at, "end", Left, -0.24f, Ink);
    }

    // Puts letters onto the paper, and gives where they end.
    static float Type(Stage stage, Mat4 at, string text, float x, float y, Color color)
    {
        var words = new Words(text, Size, Fonts.MonoBold);
        stage.Write(words, at * Kit.At(x, y, -0.05f), color);
        return x + stage.WidthOf(words);
    }
}
