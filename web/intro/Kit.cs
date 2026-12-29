// What the pages share: what a page is, the stage it is drawn on, and the flat layer over it.
using Lub;
using Lubx;

// One stop of the camera. Most pages have one, and the road has seven.
record struct Stop(int Page, int Step);

// Where the camera stands and what it looks at.
// Key is the strength of the light that throws the shadows.
record struct Shot(Vec3 Eye, Vec3 Target, float Key = 1)
{
    public Shot Move(Vec3 by) => this with { Eye = Eye + by, Target = Target + by };

    public Shot Lerp(Shot to, float t) =>
        new Shot(Eye.Lerp(to.Eye, t), Target.Lerp(to.Target, t), MathUtil.Lerp(Key, to.Key, t));
}

// One page. It measures from the middle of its own floor, and the stage puts it into the world.
interface IScene
{
    // How many stops it has
    int Steps();
    // The camera at one of them
    Shot Shot(int step);
    // Makes the meshes: at the start, and again when this code has changed
    void Load();
    // The camera begins to fly here from another page
    void Enter(Stage stage);
    // The things in the world
    void Draw(Stage stage);
    // The words and the buttons over them
    void Overlay(Stage stage);
}

// ---------------------------------------------------------------- the stage

// What a page needs to draw itself in this frame.
class Stage
{
    static readonly Color Night = new Color(0.032f, 0.036f, 0.046f);
    // The world is drawn with no more pixels than this, or a flight could stutter
    const float MostPixels = 2560 * 1440;

    public Hud Hud = new Hud { };
    // Both reach 1 to each side, but the hexagon is only 1 high
    public Mesh3d Cube = new Mesh3d { Key = "cube" };
    public Mesh3d Hexagon = new Mesh3d { Key = "hexagon" };
    // Seconds since the start, and since the last frame
    public float Time = 0;
    public float Dt = 0;
    // The stop of this page
    public int Step = 0;
    // Whether we are on this page. The other one that is drawn is the page that a flight leaves.
    public bool IsCurrent = true;
    public bool HasLanded = true;
    // A page may ask for another of its stops
    public int? Asked = null;

    // Whether somebody is moving the pointer, and the ray from the camera through it
    public bool IsPointing = false;
    public Ray Ray = new Ray(Vec3.Zero, Vec3.Forward);
    // Follows the pointer slowly, from -1 to 1 to the right and up
    public Vec2 Tilt = Vec2.Zero;

    Renderer3d renderer = new Renderer3d { Key = "intro" };
    Letters letters = new Letters { };
    Sparks sparks = new Sparks { };
    Random random = new Random { Seed = 1 };
    // Where this page stands in the world
    Vec3 place = Vec3.Zero;
    Ray worldRay = new Ray(Vec3.Zero, Vec3.Forward);
    float movedAt = -99;
    float shake = 0;

    // The pages stand in a row, far enough apart that one does not see the next.
    public static Vec3 Place(int page) => new Vec3(page * 80, 0, 0);

    // ---- for the pages

    // Only the next three know where the page stands in the world.
    public void Draw(Mesh3d mesh, Mat4 model, Color tint)
    {
        var inWorld = model with { M03 = model.M03 + place.X };
        renderer.Draw(mesh, inWorld, new Draw3dOptions { Tint = tint });
    }

    public void Throw(Shower shower, Vec3 from)
    {
        sparks.Throw(shower, from + place, random);
    }

    // Where a point is seen on the Hud. null when it is behind the camera.
    public Vec2? Project(Vec3 point)
    {
        if (renderer.ViewProj is not { } viewProj) return null;
        var window = Hud.Window;
        var at = Camera3d.Project(viewProj, point + place, window.W, window.H);
        return at is { } seen ? new Vec2(window.X + seen.X, window.Y + seen.Y) : null;
    }

    // A box that stands straight. half is from its center to its faces.
    public void DrawBox(Vec3 center, Vec3 half, Color tint)
    {
        Draw(Cube, Kit.Box(center, half), tint);
    }

    // A box that is a part of something larger. at is where that stands.
    public void DrawPart(Mat4 at, Vec3 center, Vec3 half, Color tint)
    {
        Draw(Cube, at * Kit.Box(center, half), tint);
    }

    public void Write(Words words, Mat4 at, Color tint)
    {
        if (letters.Find(words) is not { } solid) return;
        var start = new Vec3(-solid.Width * words.AlignX, -Letters.CapHeight * words.AlignY, 0);
        Draw(solid.Mesh, at * Mat4.Scale(Vec3.Splat(words.Size)) * Mat4.Translate(start), tint);
    }

    public float WidthOf(Words words) =>
        letters.Find(words) is { } solid ? solid.Width * words.Size : 0;

    // Four bars around a picture. They grow from their middles while part goes from 0 to 1.
    public void DrawFrame(Mat4 at, Vec2 half, float thick, Color tint, float part = 1)
    {
        var across = new Vec3(half.X * part, thick, thick);
        var upright = new Vec3(thick, half.Y * part, thick);
        DrawPart(at, new Vec3(0, half.Y, 0), across, tint);
        DrawPart(at, new Vec3(0, -half.Y, 0), across, tint);
        DrawPart(at, new Vec3(half.X, 0, 0), upright, tint);
        DrawPart(at, new Vec3(-half.X, 0, 0), upright, tint);
    }

    // The camera trembles and comes to rest again.
    public void Shake(float strength)
    {
        shake = Math.Max(shake, strength);
    }

    // A dark line around what stands out. It is for one frame.
    public void DrawOutlines()
    {
        var color = new Color(0.03f, 0.035f, 0.045f);
        renderer.Outline = new Renderer3dOutline { Color = color, Threshold = 0.4f };
    }

    // Whether a clock has come past a time in this frame.
    public bool Passed(float clock, float time) => clock >= time && clock - Dt < time;

    // ---- for the deck

    public void Load()
    {
        Cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        Hexagon.SetParts([Shapes.Cylinder(Vec3.Zero, 1, 1, Color.White, 6)]);
        letters.Clear();
    }

    public void Begin(float dt)
    {
        Time += dt;
        Dt = dt;
        Asked = null;
        Hud.Begin();
        if (Input.MouseDelta() != Vec2.Zero) movedAt = Time;
        IsPointing = Time - movedAt < 2.5f;
        var goal = IsPointing ? Hud.PointerInWindow() : Vec2.Zero;
        Tilt = new Vec2(Kit.Toward(Tilt.X, goal.X, 3, dt), Kit.Toward(Tilt.Y, goal.Y, 3, dt));
        shake = Kit.Toward(shake, 0, 7, dt);
    }

    // Sets the camera and the light for all that is drawn until Close.
    public void Open(Shot shot)
    {
        renderer.Background = Night;
        renderer.Light.Dir = new Vec3(-0.35f, 1, -0.6f);
        renderer.Light.Color = new Color(1, 0.93f, 0.84f);
        renderer.Sky.Top = new Color(0.42f, 0.48f, 0.62f);
        renderer.Sky.Bottom = new Color(0.16f, 0.12f, 0.10f);
        // What the key light loses comes from all sides instead, so only the shadows fade
        renderer.Light.Intensity = 2.1f * shot.Key;
        renderer.Sky.Intensity = 0.6f + 1.3f * (1 - shot.Key);
        renderer.Ssao.Strength = 0.85f * shot.Key;
        renderer.Bloom.Strength = 0.42f;
        renderer.Vignette = 0.32f;
        renderer.Fog = new Renderer3dFog { Color = Night, Density = 0.018f };
        renderer.Outline = null;
        renderer.Shadow.Center = shot.Target;
        renderer.Shadow.Extent = 13;
        // In a window smaller than the Hud, small letters would lose parts of themselves
        var finer = Math.Clamp(1 / Hud.Scale, 1, 2);
        var (w, h) = Gfx.Size();
        renderer.RenderScale = Math.Min(finer, Math.Sqrt(MostPixels / w / h));

        var trembling = Kit.Scatter(random, shake) with { Z = 0 };
        var camera = new Camera
        {
            Eye = shot.Eye + new Vec3(Tilt.X * 0.7f, Tilt.Y * 0.45f, 0) + trembling,
            Target = shot.Target,
            // 40 degrees over the height of the Hud, whatever the shape of the window
            Fov = 2 * Math.Atan2(Math.Tan(MathUtil.Radians(20)) * Hud.Window.H, Hud.H),
            Far = 140,
        };
        renderer.Begin(camera);
        if (renderer.ViewProj is { } viewProj)
        {
            var pointer = Input.MousePos();
            worldRay = Camera3d.ViewportRay(viewProj, pointer.X, pointer.Y, w, h);
        }
    }

    // From here on, the stage is that of the page of a stop.
    public void Set(Stop stop, bool isCurrent, bool hasLanded)
    {
        place = Place(stop.Page);
        Ray = worldRay with { Origin = worldRay.Origin - place };
        Step = stop.Step;
        IsCurrent = isCurrent;
        HasLanded = hasLanded;
    }

    public void Close()
    {
        sparks.Draw(renderer, Cube, Dt);
        renderer.End();
    }
}

// ---------------------------------------------------------------- the flat layer

// A part of the Hud.
record struct Area(float X, float Y, float W, float H)
{
    public bool Has(Vec2 point) =>
        point.X >= X && point.X <= X + W && point.Y >= Y && point.Y <= Y + H;
}

// Words, boxes and buttons over the world, in pixels from the top left of a field of 1600 x 900.
// The field is as large as fits into the window and stands in the middle of it.
// What is drawn later lies on top.
class Hud
{
    public const int W = 1600;
    public const int H = 900;

    public static readonly Color Fg = Color.Hex(0xF3F1EC);
    public static readonly Color Soft = Color.Hex(0xB9C0CB);
    public static readonly Color Dim = Color.Hex(0x8A93A0);
    public static readonly Color Line = Color.Hex(0x2A3039);
    public static readonly Color Button = new Color(0.12f, 0.14f, 0.17f);
    public static readonly Color Accent = Color.Hex(0xF08A3C);
    public static readonly Color Ink = Color.Hex(0x15181E);

    const int ShadeStrips = 24;
    // The room over a Ui window that is free
    const float UiGap = 60;
    // The size in a window of 4K. The atlas has room for all glyphs of the deck up to there.
    const float LargestScale = 2.4f;
    const int Atlas = 1024;
    public Text Bold = new Text { Key = "bold", Path = Fonts.Bold, Px = 52, AtlasSize = Atlas };
    public Text Sans = new Text { Key = "sans", Path = Fonts.Sans, Px = 30, AtlasSize = Atlas };
    public Text Mono = new Text { Key = "mono", Path = Fonts.Mono, Px = 26, AtlasSize = Atlas };

    // How many pixels of the window one of the Hud is
    public float Scale = 1;
    // The whole window, measured on the Hud
    public Area Window = new Area(0, 0, W, H);
    public Vec2 Pointer = Vec2.Zero;
    // Of all that is drawn from now on
    public float Alpha = 1;

    SpriteBatch batch = new SpriteBatch { Key = "hud", LogicalW = W, LogicalH = H };
    // What the batch holds: words or boxes
    bool hasWords = false;
    // A press of the mouse that nobody has taken yet
    bool press = false;

    public void Begin()
    {
        var (w, h) = Gfx.Size();
        Scale = Math.Min((float)w / W, (float)h / H);
        batch.LogicalW = (int)Math.Round(w / Scale);
        batch.LogicalH = (int)Math.Round(h / Scale);
        var spare = new Vec2(batch.LogicalW - W, batch.LogicalH - H) * 0.5f;
        Window = new Area(-spare.X, -spare.Y, batch.LogicalW, batch.LogicalH);
        Pointer = Input.MousePos() / Scale - spare;
        press = Input.MousePressed() && !Ui.WantCaptureMouse();
        // In a large window the glyphs are made larger too, so that they stay sharp
        var larger = Math.Clamp(Scale, 1, LargestScale);
        Bold.Px = 52 * larger;
        Sans.Px = 30 * larger;
        Mono.Px = 26 * larger;
        batch.Begin();
    }

    public void End()
    {
        batch.Flush();
    }

    // ---- the pointer

    // From -1 to 1 to the right and up
    public Vec2 PointerInWindow()
    {
        var x = (Pointer.X - Window.X) / Window.W * 2 - 1;
        var y = 1 - (Pointer.Y - Window.Y) / Window.H * 2;
        return new Vec2(x, y).Clamp(-Vec2.One, Vec2.One);
    }

    public bool Over(Area area) => area.Has(Pointer);

    // Whether the area was pressed. The press then belongs to the one that asked.
    public bool Pressed(Area area) => Over(area) && TakePress();

    public bool TakePress()
    {
        var taken = press;
        press = false;
        return taken;
    }

    // ---- drawing

    public void Fill(Area area, Color color)
    {
        Follow(false);
        batch.Rect(area.X - Window.X, area.Y - Window.Y, area.W, area.H, Fade(color));
    }

    public void Disc(float x, float y, float radius, Color color)
    {
        Follow(false);
        batch.Disc(x - Window.X, y - Window.Y, radius, Fade(color));
    }

    // Darkens the window at its top and its bottom, so that words are easy to read there.
    // It fades out, in strips, this far into the field.
    public void Shade(float top, float bottom)
    {
        for (var i = 0; i < ShadeStrips; i++)
        {
            var color = new Color(0.03f, 0.035f, 0.045f, 0.75f * (1 - (float)i / ShadeStrips));
            // The first strip begins at the edge of the window
            var from = i == 0 ? Window.Y : top * i / ShadeStrips;
            Fill(new Area(Window.X, from, Window.W, top * (i + 1) / ShadeStrips - from), color);
            var to = i == 0 ? Window.Y + Window.H : H - bottom * i / ShadeStrips;
            from = H - bottom * (i + 1) / ShadeStrips;
            Fill(new Area(Window.X, from, Window.W, to - from), color);
        }
    }

    // One line. x and y are the start of its baseline.
    public void Write(Text font, string text, float x, float y, float size, Color color)
    {
        Follow(true);
        font.Draw(batch, text, x - Window.X, y - Window.Y, Fade(color), size / font.Px);
    }

    public float WidthOf(Text font, string text, float size) => font.Width(text, size / font.Px);

    // Breaks the text into lines of at most this width. Gives the baseline after the last one.
    // leading is from one baseline to the next, in sizes.
    public float WriteLines(Text font, string text, float x, float y, float size, Color color,
        float width, float leading = 1.45f)
    {
        var line = "";
        foreach (var word in text.Replace("\n", " ").SplitBy(" "))
        {
            var longer = line == "" ? word : $"{line} {word}";
            if (line != "" && WidthOf(font, longer, size) > width)
            {
                Write(font, line, x, y, size, color);
                y += size * leading;
                line = word;
            }
            else line = longer;
        }
        Write(font, line, x, y, size, color);
        return y + size * leading;
    }

    // Finds the place of a Ui window, and gives the title to begin it with.
    // null when there is no room for it: its letters do not shrink with the Hud.
    public string? PlaceUi(string title, Area area)
    {
        // Ui has its own units. On a fine screen, one of them is several pixels.
        var (w, h) = Ui.Size();
        var units = Math.Min(w / W, h / H);
        var wanted = (area.Y - Window.Y) * units;
        // To stay inside of the window it may go up a little, but not over what is there
        var y = Math.Min(wanted, h - area.H);
        if (units < 0.6f || y < wanted - UiGap * units) return null;
        // In a small window it is narrower too, so that it leaves the arrows of the bar free
        var width = area.W * Math.Min(1, 1.2f * units);
        Ui.SetNextWindow((area.X - Window.X) * units, y, width, area.H);
        // Ui places each title only once. With the size in it, another size places it again.
        return $"{title}##{w}x{h}";
    }

    // Within a batch, boxes and words do not keep their order. So each change begins a new one.
    void Follow(bool words)
    {
        if (words == hasWords) return;
        hasWords = words;
        batch.Flush();
        batch.Begin();
    }

    Color Fade(Color color) => color with { A = color.A * Alpha };
}

// ---------------------------------------------------------------- letters in the world

static class Fonts
{
    public const string Bold = "data/fonts/IBMPlexSans-Bold.ttf";
    public const string Sans = "data/fonts/IBMPlexSans-Regular.ttf";
    public const string Mono = "data/fonts/JetBrainsMono-Regular.ttf";
    public const string MonoBold = "data/fonts/JetBrainsMono-Bold.ttf";
}

// Words of solid letters. Size is that of 1 em, and Depth is in em.
// AlignX and AlignY say which point of them comes to the place where they are written:
// 0 is the start of the baseline, and 1 the end of the words and the top of their capitals.
record struct Words(
    string Text, float Size, string Font = Fonts.Bold, float Depth = 0.02f,
    float AlignX = 0, float AlignY = 0);

// What the mesh of some words depends on, and that mesh. Width is in em.
record struct LettersKey(string Text, string Font, float Depth);
record struct SolidWords(Mesh3d Mesh, float Width);

// Makes solid letters from the outlines of a font. Each mesh is made when it is first needed.
class Letters
{
    // In em
    public const float CapHeight = 0.7f;

    static readonly Color Side = new Color(0.62f, 0.62f, 0.62f);
    static readonly Color Back = new Color(0.5f, 0.5f, 0.5f);

    Dictionary<LettersKey, SolidWords> made = [];

    public void Clear()
    {
        made = [];
    }

    // null until the font is there.
    public SolidWords? Find(Words words)
    {
        var key = new LettersKey(words.Text, words.Font, words.Depth);
        if (made.GetOrNull(key) is { } known) return known;
        if (Io.LoadBytes(words.Font).Data is not { } font) return null;

        List<MeshPart> parts = [];
        var width = 0f;
        int? before = null;
        foreach (var letter in words.Text.Chars())
        {
            var code = letter.CodeAt(0);
            if (before is { } left) width += Font.Kern(font, left, code);
            before = code;
            if (Font.GlyphMesh(font, code) is not { } glyph) continue;
            AddSolid(parts, glyph.Mesh, width, words.Depth * 0.5f);
            width += glyph.Advance;
        }
        var mesh = new Mesh3d { Key = $"words:{words.Font}:{words.Depth}:{words.Text}" };
        mesh.SetParts(parts);
        var solid = new SolidWords(mesh, width);
        made[key] = solid;
        return solid;
    }

    // Adds the front, the back and the sides of one flat glyph.
    static void AddSolid(List<MeshPart> parts, MeshData flat, float x, float halfDepth)
    {
        var front = new Vec3(x, 0, -halfDepth);
        var back = new Vec3(x, 0, halfDepth);
        HashSet<Edge> edges = [];
        for (var i = 0; i < flat.Indices.Count; i += 3)
        {
            var a = flat.Indices[i];
            var b = flat.Indices[i + 1];
            var c = flat.Indices[i + 2];
            edges.Add(new Edge(a, b));
            edges.Add(new Edge(b, c));
            edges.Add(new Edge(c, a));
            var (p, q, r) = (flat.Positions[a], flat.Positions[b], flat.Positions[c]);
            parts.Add(Shapes.Tri(p + front, q + front, r + front, -Vec3.Forward, Color.White));
            parts.Add(Shapes.Tri(p + back, q + back, r + back, Vec3.Forward, Back));
        }
        foreach (var edge in edges.Items())
        {
            // Two triangles run along an edge inside the glyph, in opposite directions.
            // An edge with only one is part of the outline.
            if (edges.Contains(new Edge(edge.To, edge.From))) continue;
            var from = flat.Positions[edge.From];
            var to = flat.Positions[edge.To];
            var outward = new Vec3(to.Y - from.Y, from.X - to.X, 0).Normalize();
            parts.Add(Shapes.Quad(
                from + front, to + front, to + back, from + back, outward, Side));
        }
    }
}

// From one position of a mesh to another. Both are indices.
record struct Edge(int From, int To);

// ---------------------------------------------------------------- sparks

// How a handful of sparks is thrown.
class Shower
{
    public required int Count;
    // To the sides, and up
    public float Speed = 5;
    public float Up = 3;
    public float Gravity = 6;
    public float Seconds = 1.1f;
    public float Size = 0.05f;
    // They start from a line of this width
    public float Width = 0;
    public Color Tint = new Color(4, 1.6f, 0.45f);
}

class Spark
{
    public required Shower Shower;
    public required Vec3 Position;
    public required Vec3 Velocity;
    public required float Size;
    // Seconds until it is gone
    public required float Left;
}

class Sparks
{
    const int Most = 320;

    List<Spark> alive = [];

    public void Throw(Shower shower, Vec3 from, Random random)
    {
        for (var i = 0; i < shower.Count && alive.Count < Most; i++)
        {
            var angle = random.NextSingle() * Kit.Turn;
            var speed = shower.Speed * (0.3f + random.NextSingle() * 0.7f);
            var aside = (random.NextSingle() - 0.5f) * shower.Width;
            var up = shower.Up * (0.4f + random.NextSingle());
            alive.Add(new Spark
            {
                Shower = shower,
                Position = from + new Vec3(aside, 0, (random.NextSingle() - 0.5f) * 0.2f),
                Velocity = new Vec3(Math.Cos(angle) * speed, up, Math.Sin(angle) * speed),
                Size = shower.Size * (0.6f + random.NextSingle() * 0.8f),
                Left = shower.Seconds * (0.5f + random.NextSingle() * 0.7f),
            });
        }
    }

    public void Draw(Renderer3d renderer, Mesh3d cube, float dt)
    {
        foreach (var spark in alive)
        {
            spark.Left -= dt;
            var falling = spark.Velocity - Vec3.Up * (spark.Shower.Gravity * dt);
            spark.Velocity = falling * (1 - 1.8f * dt);
            spark.Position += spark.Velocity * dt;
        }
        alive = alive.Where(spark => spark.Left > 0);
        foreach (var spark in alive)
        {
            var part = spark.Left / spark.Shower.Seconds;
            var model = Mat4.Translate(spark.Position) * Mat4.RotateY(spark.Left * 7)
                * Mat4.Scale(Vec3.Splat(spark.Size * part));
            var tint = spark.Shower.Tint.Times(0.4f + part);
            renderer.Draw(cube, model, new Draw3dOptions { Tint = tint });
        }
    }
}

// ---------------------------------------------------------------- small helpers

// A thing that flies in from somewhere, turning, and comes to rest at its place.
class Arrival
{
    public required Vec3 From;
    public required Vec3 To;
    // In radians around each axis
    public required Vec3 Turn;
    public required float Delay;
    public required float Seconds;

    public float End() => Delay + Seconds;

    // How much of the way is left: from 1 to 0
    public float Left(float clock) => 1 - Kit.EaseOut((clock - Delay) / Seconds);

    public Mat4 At(float left)
    {
        if (left <= 0) return Mat4.Translate(To);
        var turn = Turn * left;
        return Mat4.Translate(To.Lerp(From, left))
            * Mat4.RotateX(turn.X) * Mat4.RotateY(turn.Y) * Mat4.RotateZ(turn.Z);
    }
}

static class Kit
{
    // All the way around, in radians
    public const float Turn = Math.PI * 2;

    public static Mat4 At(float x, float y, float z) => Mat4.Translate(new Vec3(x, y, z));

    // Turns the cube of the stage into a box.
    public static Mat4 Box(Vec3 center, Vec3 half) => Mat4.Translate(center) * Mat4.Scale(half);

    // A point somewhere in a cube around zero. width is from one side to the other.
    public static Vec3 Scatter(Random random, float width)
    {
        var point = new Vec3(random.NextSingle(), random.NextSingle(), random.NextSingle());
        return (point - Vec3.Splat(0.5f)) * width;
    }

    // A point of a ring that lies flat.
    public static Vec3 OnRing(float angle, float radius, float height) =>
        new Vec3(Math.Cos(angle) * radius, height, Math.Sin(angle) * radius);

    // Brings value closer to goal, at the same pace for any frame rate.
    public static float Toward(float value, float goal, float rate, float dt) =>
        goal + (value - goal) * Math.Exp(-rate * dt);

    // The part after the decimal point
    public static float Fraction(float x) => x - Math.Floor(x);

    // Darker, and the more so the darker it is
    public static Color Square(this Color c) =>
        c with { R = c.R * c.R, G = c.G * c.G, B = c.B * c.B };

    public static float EaseInOut(float part)
    {
        var p = MathUtil.Saturate(part);
        return p < 0.5f ? 4 * p * p * p : 1 - Math.Pow(2 - 2 * p, 3) / 2;
    }

    public static float EaseOut(float part) => 1 - Math.Pow(1 - MathUtil.Saturate(part), 3);

    // Falls from 0 to 1, and bounces off three times.
    public static float Bounce(float part)
    {
        var p = MathUtil.Saturate(part) * 2.75f;
        if (p < 1) return p * p;
        if (p < 2) return (p - 1.5f) * (p - 1.5f) + 0.75f;
        if (p < 2.5f) return (p - 2.25f) * (p - 2.25f) + 0.9375f;
        return (p - 2.625f) * (p - 2.625f) + 0.984375f;
    }

    // Brighter or darker, and as opaque as before
    public static Color Times(this Color color, float by) =>
        color with { R = color.R * by, G = color.G * by, B = color.B * by };

    // How far along the ray a box begins. null when the ray misses it.
    public static float? Hit(this Ray ray, Vec3 center, Vec3 half)
    {
        var one = (center - half - ray.Origin) / ray.Dir;
        var other = (center + half - ray.Origin) / ray.Dir;
        var near = one.Min(other);
        var far = one.Max(other);
        var enter = Math.Max(near.X, Math.Max(near.Y, near.Z));
        var leave = Math.Min(far.X, Math.Min(far.Y, far.Z));
        return enter <= leave && leave >= 0 ? enter : null;
    }

    // A box without its back, for a picture of voxels that is seen from the front.
    // Its sides are darker.
    public static void AddVoxel(this List<MeshPart> parts, Vec3 center, Vec3 half, Color color)
    {
        var right = new Vec3(half.X, 0, 0);
        var up = new Vec3(0, half.Y, 0);
        var back = new Vec3(0, 0, half.Z);
        var side = color.Times(0.62f);
        parts.Add(Face(center - back, right, up, -Vec3.Forward, color));
        parts.Add(Face(center + right, up, back, Vec3.Right, side));
        parts.Add(Face(center - right, up, back, -Vec3.Right, side));
        parts.Add(Face(center + up, right, back, Vec3.Up, side));
        parts.Add(Face(center - up, right, back, -Vec3.Up, side));
    }

    // u and v are from its center to the middle of two edges.
    static MeshPart Face(Vec3 center, Vec3 u, Vec3 v, Vec3 normal, Color color)
    {
        var low = center - v;
        var high = center + v;
        return Shapes.Quad(low - u, low + u, high + u, high - u, normal, color);
    }
}
