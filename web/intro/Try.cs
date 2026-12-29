// Try it: the QR code of lub.neguse.net, made of boxes, and the address in solid letters.
using Lub;

class Try : IScene
{
    // https://lub.neguse.net/, made by qrencode -l M
    static readonly List<string> Code = [
        "#######.###.###...#######",
        "#.....#.######..#.#.....#",
        "#.###.#.##.#.##.#.#.###.#",
        "#.###.#..##.###...#.###.#",
        "#.###.#.##...##.#.#.###.#",
        "#.....#...#..##...#.....#",
        "#######.#.#.#.#.#.#######",
        "...........#.##.#........",
        "#..########...##.#..#.###",
        "##..#..###..####.#.#####.",
        "####..##....##.##.#.##..#",
        "....#..#..#.#..#..#######",
        "..##..#.#...#..##.##....#",
        "##......###..####...#..#.",
        "##.#.##..#######..#.#####",
        "#.##.#.....#.......#.##.#",
        "#.#..##...#..#.######.##.",
        "........#..##.#.#...#.##.",
        "#######.#..#.#..#.#.#...#",
        "#.....#.###.#####...#..#.",
        "#.###.#.#.#.#..######..##",
        "#.###.#.#.#..##...#....##",
        "#.###.#.....##..##..#####",
        "#.....#...#...#....##.###",
        "#######.#.#.###.##...#..#",
    ];
    // The side of a dot
    const float Dot = 0.27f;
    // Half of the plate, with a margin of 2 dots around the code
    const float Plate = 29 * Dot * 0.5f + 0.06f;

    static readonly Vec3 Center = new Vec3(3.7f, 0, 0);

    List<Arrival> dots = [];
    // Since we came here, and when the last dot is in its place
    float clock = 0;
    float complete = 0;
    // How dark the shadows are. Some cameras find it hard to read the code among them.
    float shadow = 0.5f;

    public int Steps() => 1;

    public Shot Shot(int step) => new Shot(new Vec3(0, 0, -14), Vec3.Zero, shadow);

    public void Load()
    {
        dots = [];
        complete = 0;
        var random = new Random { Seed = 1 };
        for (var row = 0; row < Code.Count; row++)
        {
            for (var column = 0; column < Code[row].ByteCount(); column++)
            {
                if (Code[row].ByteAt(column) == '#') AddDot(column - 12, 12 - row, random);
            }
        }
    }

    // x and y count dots from the middle of the code
    void AddDot(int x, int y, Random random)
    {
        var place = new Vec3(x, y, -0.32f) * Dot;
        var angle = random.NextSingle() * Kit.Turn;
        var away = 7 + random.NextSingle() * 9;
        var depth = -3 - random.NextSingle() * 9;
        var dot = new Arrival
        {
            From = new Vec3(Math.Cos(angle) * away, Math.Sin(angle) * away, depth),
            To = place,
            Turn = Kit.Scatter(random, 12) with { Z = 0 },
            // Those in the middle come first
            Delay = new Vec2(place.X, place.Y).Length() * 0.12f + random.NextSingle() * 0.25f,
            Seconds = 1,
        };
        complete = Math.Max(complete, dot.End());
        dots.Add(dot);
    }

    public void Enter(Stage stage)
    {
        clock = 0;
    }

    public void Draw(Stage stage)
    {
        clock += stage.Dt;
        var at = Mat4.Translate(Center)
            * Mat4.RotateY(stage.Tilt.X * 0.12f) * Mat4.RotateX(-stage.Tilt.Y * 0.08f);
        // With less of the key light the plate would be too dim to read the code on
        var paper = new Color(0.86f, 0.85f, 0.82f).Times(1 + (1 - shadow) * 0.25f);
        stage.DrawPart(at, new Vec3(0, 0, 0.1f), new Vec3(Plate, Plate, 0.1f), paper);
        DrawDots(stage, at);
        if (stage.Passed(clock, complete)) Celebrate(stage, at);
        if (clock >= complete)
        {
            stage.DrawFrame(at, Vec2.Splat(Plate + 0.22f), 0.03f, new Color(3.4f, 1.3f, 0.36f));
        }
        DrawFireflies(stage, at);

        var pulse = 1 + 0.1f * Math.Sin(stage.Time * 2.4f);
        stage.Write(new Words("lub.neguse.net", 0.76f, Fonts.MonoBold, Depth: 0.25f),
            Kit.At(-8.55f, 0.15f, 0) * Mat4.RotateY(stage.Tilt.X * 0.18f - 0.06f),
            new Color(3.2f, 1.25f, 0.34f).Times(pulse));
    }

    void DrawDots(Stage stage, Mat4 at)
    {
        // A little wider than a dot, so that no light shows between two of them
        var size = Mat4.Scale(new Vec3(0.505f, 0.505f, 0.32f) * Dot);
        foreach (var dot in dots)
        {
            var left = dot.Left(clock);
            var glow = new Color(3.5f, 1.3f, 0.35f).Times(left);
            var tint = left > 0.02f ? glow : new Color(0.02f, 0.022f, 0.028f);
            stage.Draw(stage.Cube, at * dot.At(left) * size, tint);
        }
    }

    static void Celebrate(Stage stage, Mat4 at)
    {
        stage.Shake(0.1f);
        var shower = new Shower
        {
            Count = 10,
            Speed = 4,
            Up = 1,
            Gravity = 3,
            Seconds = 1,
            Size = 0.045f,
        };
        var away = Plate * 1.05f;
        for (var i = 0; i < 16; i++)
        {
            var angle = i / 16f * Kit.Turn;
            var from = new Vec3(Math.Cos(angle) * away, Math.Sin(angle) * away, -0.2f);
            stage.Throw(shower, at.MulPoint(from));
        }
    }

    static void DrawFireflies(Stage stage, Mat4 at)
    {
        for (var i = 0; i < 40; i++)
        {
            var angle = i / 40f * Kit.Turn + stage.Time * (0.25f + i % 3 * 0.08f);
            var away = Plate + 1.1f + i % 5 * 0.28f;
            var depth = Math.Sin(angle * 3 + stage.Time) * 0.4f;
            var place = new Vec3(Math.Cos(angle) * away, Math.Sin(angle) * away, depth);
            stage.Draw(stage.Cube,
                at * Mat4.Translate(place) * Mat4.RotateZ(angle) * Mat4.Scale(Vec3.Splat(0.035f)),
                new Color(3, 1.2f, 0.32f));
        }
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        hud.Write(hud.Mono, "Try it in your browser", 96, 330, 26, Hud.Soft);
        hud.Write(hud.Mono, "no install · edit C# · see it live", 96, 540, 24, Hud.Soft);
        _ = hud.WriteLines(hud.Sans,
            """
            This page is itself a lub game: C# on Renderer3d, exported to one HTML file
            with lub export web. The editor needs a browser with WebGPU.
            """,
            96, 610, 18, Hud.Dim, width: 560);
        if (!stage.HasLanded) return;
        if (hud.PlaceUi("QR", new Area(96, 700, 330, 70)) is not { } title) return;
        if (Ui.BeginWindow(title)) shadow = Ui.SliderFloat("shadow", shadow, 0, 1);
        Ui.EndWindow();
    }
}
