// How lub came to be: a road past every attempt, with a pedestal and a token for each.
using Lub;
using Lubx;

// What floats over a pedestal: a shape, or letters.
union Token(Mesh3d, Words);

class Attempt
{
    public required string When;
    public required string Name;
    public required string Language;
    public required string Lesson;
    public required Token Token;
    // How much its ring glows: 1 while we stand before it
    public float Glow = 0;
}

class PathScene : IScene
{
    const int SlabsPerStretch = 18;

    static readonly Color Ember = new Color(4, 1.6f, 0.45f);
    static readonly Color Grid = new Color(0.13f, 0.15f, 0.18f);

    List<Attempt> attempts = [];
    Mesh3d ring = new Mesh3d { Key = "road:ring" };
    // The slabs from its beginning, each as the matrix that makes the cube into it
    List<Mat4> road = [];
    // How many of them are lit
    float lit = 0;
    // The step of the last frame. -1 when we have just come from another page
    int step = -1;

    static List<Attempt> Attempts() => [
        new Attempt
        {
            When = "2020",
            Name = "ng",
            Language = "C++",
            Lesson = "Tetris in an hour",
            Token = Solid("tetromino", Tetromino()),
        },
        new Attempt
        {
            When = "2025-03",
            Name = "C from main()",
            Language = "C",
            Lesson = "All in code",
            Token = Letters("{}", 1.5f),
        },
        new Attempt
        {
            When = "2025-11",
            Name = "Fennel + LÖVE",
            Language = "Lisp → Lua",
            Lesson = "Hot reload, state kept",
            Token = Letters("()", 1.5f),
        },
        new Attempt
        {
            When = "2026-01",
            Name = "lub3d",
            Language = "Lua",
            Lesson = "Raw bindings scatter lifetimes",
            Token = Solid("holes", BallWithHoles()),
        },
        new Attempt
        {
            When = "2026-02",
            Name = "lubs",
            Language = "Lua + annotations",
            Lesson = "Bolted-on types fall short",
            Token = Solid("lens", Lens()),
        },
        new Attempt
        {
            When = "2026-03",
            Name = "lub2",
            Language = "Own typed language",
            Lesson = "Spec bloat, slow builds",
            Token = Letters("fn", 1.4f),
        },
        new Attempt
        {
            When = "2026-05",
            Name = "lub",
            Language = "Haxe → C#, own VM",
            Lesson = "Thin runtime, C-side boundary",
            Token = Solid("cube", CubeOnItsCorner()),
        },
    ];

    static Token Letters(string text, float size) =>
        new Words(text, size, Fonts.MonoBold, 0.35f, 0.5f, 0.5f);

    static Token Solid(string name, SdfShape shape)
    {
        var mesh = new Mesh3d { Key = $"road:{name}" };
        mesh.SetSdf(shape.Paint(Color.White), 56);
        return mesh;
    }

    static SdfShape Tetromino()
    {
        var block = Sdf.Box(Vec3.Splat(0.26f));
        return block.Move(new Vec3(-0.56f, 0.28f, 0))
            .Union(block.Move(new Vec3(0, 0.28f, 0)))
            .Union(block.Move(new Vec3(0.56f, 0.28f, 0)))
            .Union(block.Move(new Vec3(0, -0.28f, 0)));
    }

    static SdfShape BallWithHoles() => Sdf.Sphere(0.62f)
        .Subtract(Sdf.Capsule(-Vec3.Right, Vec3.Right, 0.22f))
        .Subtract(Sdf.Capsule(-Vec3.Up, Vec3.Up, 0.22f))
        .Subtract(Sdf.Capsule(-Vec3.Forward, Vec3.Forward, 0.22f));

    static SdfShape Lens()
    {
        var rim = Sdf.Torus(0.4f, 0.08f).Rotate(Vec3.Right, Math.PI / 2);
        var grip = Sdf.Capsule(new Vec3(-0.12f, -0.12f, 0), new Vec3(-0.5f, -0.55f, 0), 0.09f);
        return rim.Move(new Vec3(0.12f, 0.18f, 0)).Union(grip);
    }

    static SdfShape CubeOnItsCorner() => Sdf.Box(Vec3.Splat(0.5f))
        .Rotate(Vec3.Forward, Math.PI / 4).Rotate(Vec3.Right, 0.6155f);

    static Vec3 Place(int k) => new Vec3(Math.Sin(k * 0.95f) * 2.6f, 0, k * 6);

    public int StopCount() => attempts.Count;

    public Shot Shot(int step)
    {
        var foot = Place(step);
        return new Shot(foot + new Vec3(-1.2f, 3.3f, -7.8f), foot + new Vec3(-2.3f, 1.9f, 0));
    }

    public void Load()
    {
        attempts = Attempts();
        ring.SetSdf(Sdf.Torus(1.3f, 0.045f).Paint(Color.White), 64);
        LayRoad();
    }

    // A smooth line (Catmull-Rom) through all attempts.
    // It begins some way before the first, and ends some way after the last.
    void LayRoad()
    {
        List<Vec3> marks = [Place(0) - new Vec3(0, 0, 8)];
        for (var k = 0; k < attempts.Count; k++) marks.Add(Place(k));
        marks.Add(Place(attempts.Count - 1) + new Vec3(0, 0, 9));

        road = [];
        var from = marks[0];
        for (var i = 0; i < marks.Count - 1; i++)
        {
            var before = marks[Math.Max(0, i - 1)];
            var after = marks[Math.Min(marks.Count - 1, i + 2)];
            for (var slab = 1; slab <= SlabsPerStretch; slab++)
            {
                var part = (float)slab / SlabsPerStretch;
                var to = Between(before, marks[i], marks[i + 1], after, part);
                var along = to - from;
                var middle = (from + to) * 0.5f + new Vec3(0, 0.05f, 0);
                road.Add(Mat4.Translate(middle) * Mat4.RotateY(Math.Atan2(along.X, along.Z))
                    * Mat4.Scale(new Vec3(0.07f, 0.05f, along.Length() * 0.5f + 0.01f)));
                from = to;
            }
        }
    }

    // The point at t, from 0 to 1, on the way from b to c
    static Vec3 Between(Vec3 a, Vec3 b, Vec3 c, Vec3 d, float t)
    {
        var straight = b * 2 + (c - a) * t;
        var square = (a * 2 - b * 5 + c * 4 - d) * (t * t);
        var cube = (b * 3 - a - c * 3 + d) * (t * t * t);
        return (straight + square + cube) * 0.5f;
    }

    public void Enter(Stage stage)
    {
        lit = 0;
        step = -1;
    }

    public void Draw(Stage stage)
    {
        if (stage.Step != step)
        {
            step = stage.Step;
            Greet(stage);
        }
        DrawFloor(stage);
        DrawRoad(stage);
        // Those that we have passed are left out: the last one would cover a part of the picture
        for (var k = step; k < attempts.Count; k++) DrawAttempt(stage, k);
    }

    void Greet(Stage stage)
    {
        var shower = new Shower { Count = 60 };
        if (step == attempts.Count - 1)
        {
            shower = new Shower
            {
                Count = 160,
                SideSpeed = 8,
                UpSpeed = 4,
                Seconds = 1.6f,
                Size = 0.06f,
            };
        }
        stage.Throw(shower, Place(step) + new Vec3(0, 1.9f, 0));
    }

    static void DrawFloor(Stage stage)
    {
        var floor = new Color(0.06f, 0.065f, 0.08f);
        stage.DrawBox(new Vec3(0, -0.06f, 18), new Vec3(16, 0.05f, 30), floor);
        for (var x = -7; x <= 7; x++)
        {
            stage.DrawBox(new Vec3(x * 2, -0.005f, 18), new Vec3(0.012f, 0.005f, 30), Grid);
        }
        for (var z = -4; z <= 24; z++)
        {
            stage.DrawBox(new Vec3(0, -0.005f, z * 2), new Vec3(16, 0.005f, 0.012f), Grid);
        }
    }

    void DrawRoad(Stage stage)
    {
        // The road begins one stretch before the first attempt
        lit = Kit.Toward(lit, (step + 1) * SlabsPerStretch, 3, stage.Dt);
        for (var i = 0; i < road.Count; i++)
        {
            var tint = new Color(0.16f, 0.18f, 0.22f);
            if (i < lit)
            {
                // Light runs along the part that lies behind us
                var wave = Kit.Fraction(i * 0.06f - stage.Time * 0.9f);
                var pulse = Math.Pow(1 - Math.Abs(wave - 0.5f) * 2, 10);
                tint = new Color(1.2f + pulse * 4, 0.42f + pulse * 1.6f, 0.1f + pulse * 0.4f);
            }
            stage.Draw(stage.Cube, road[i], tint);
        }
    }

    void DrawAttempt(Stage stage, int k)
    {
        var attempt = attempts[k];
        var foot = Place(k);
        var time = stage.Time;
        var isHere = k == step;
        attempt.Glow = Kit.Toward(attempt.Glow, isHere ? 1 : 0, 5, stage.Dt);
        var glow = attempt.Glow;

        var pedestal = Kit.Box(foot + new Vec3(0, 0.15f, 0), new Vec3(1.15f, 0.3f, 1.15f));
        stage.Draw(stage.Hexagon, pedestal, new Color(0.16f, 0.18f, 0.21f));
        if (glow > 0.02f)
        {
            var wide = 1 + 0.04f * Math.Sin(time * 4);
            var around = Kit.Box(foot + new Vec3(0, 0.34f, 0), new Vec3(wide, 1, wide));
            stage.Draw(ring, around, Ember.Times(glow));
        }

        var height = 1.95f + Math.Sin(time * 1.6f + k) * 0.12f + glow * 0.3f;
        var place = Mat4.Translate(foot + new Vec3(0, height, 0))
            * Mat4.RotateY(Math.Sin(time * 0.7f + k) * 0.5f + glow * time * 0.6f)
            * Mat4.Scale(Vec3.Splat(1 + glow * 0.15f));
        var tint = TintOf(k == attempts.Count - 1, isHere);
        switch (attempt.Token)
        {
            case Mesh3d mesh:
                stage.Draw(mesh, place, tint);
                break;
            case Words words:
                stage.Write(words, place, tint);
                break;
        }
        if (!isHere) return;

        var name = foot + new Vec3(0, 3.15f, 0);
        stage.Write(new Words(attempt.When, 0.34f, Fonts.MonoBold, AlignX: 0.5f),
            Mat4.Translate(name + new Vec3(0, 0.62f, 0)), new Color(2.2f, 0.85f, 0.25f));
        stage.Write(new Words(attempt.Name, 0.56f, Depth: 0.06f, AlignX: 0.5f),
            Mat4.Translate(name), new Color(1.2f, 1.18f, 1.15f));
    }

    static Color TintOf(bool isLast, bool isHere)
    {
        if (isLast) return isHere ? new Color(3.4f, 1.3f, 0.35f) : new Color(0.9f, 0.45f, 0.18f);
        return isHere ? new Color(1.6f, 1.15f, 0.85f) : new Color(0.32f, 0.36f, 0.42f);
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        var attempt = attempts[step];
        hud.Write(hud.Mono, "How we got here", 96, 150, 22, Hud.Accent);
        hud.Fill(new Area(96, 190, 540, 270), new Color(0.07f, 0.08f, 0.1f, 0.82f));
        hud.Fill(new Area(96, 190, 540, 3), Hud.Accent);
        hud.Write(hud.Mono, attempt.When, 124, 244, 22, Hud.Accent);
        hud.Write(hud.Bold, attempt.Name, 124, 316, 52, Hud.Fg);
        hud.Write(hud.Mono, attempt.Language, 124, 360, 19, Hud.Soft);
        hud.Write(hud.Bold, attempt.Lesson, 124, 418, 28, Hud.Fg);

        var x = 96f;
        for (var k = 0; k < attempts.Count; k++)
        {
            var label = ShortDate(attempts[k].When);
            var tag = new Area(x, 492, hud.WidthOf(hud.Mono, label, 15) + 20, 30);
            var paper = Hud.Button with { A = hud.Over(tag) ? 1 : 0.85f };
            hud.Fill(tag, k == step ? Hud.Accent : paper);
            var ink = k == step ? Hud.Ink : k < step ? Hud.Soft : Hud.Dim;
            hud.Write(hud.Mono, label, x + 10, 512, 15, ink);
            if (hud.Pressed(tag)) stage.AskedStep = k;
            x += tag.W + 6;
        }
        var types = "types: bolted on → home-made → borrowed → C# + tcs";
        hud.Write(hud.Mono, types, 96, 580, 17, Hud.Dim);
        var hint = $"{step + 1} of {attempts.Count} · → for the next one";
        hud.Write(hud.Sans, hint, 96, 790, 17, Hud.Dim);
    }

    // The year. In 2026 so much happened that it takes the month too.
    static string ShortDate(string date) =>
        date.StartsWith("2026") ? date.Slice(2) : date.Slice(0, 4);
}
