// The cover: the name in solid letters, and a screenshot of voxels, which flies in by tiles.
using Lub;
using Lubx;

class Tile
{
    public required Mesh3d Mesh;
    public required Arrival Arrival;
    // How far the pointer pushes it out: from 0 to 1
    public float Push = 0;
}

class Cover : IScene
{
    const string Picture = "data/shot.png";
    // The picture is this many tiles, and each tile this many voxels
    const int TilesX = 12;
    const int TilesY = 9;
    const int TileW = 8;
    const int TileH = 6;
    const float Voxel = 0.1f;

    static readonly Vec2 Half = new Vec2(TilesX * TileW, TilesY * TileH) * (Voxel * 0.5f);
    static readonly Vec3 Center = new Vec3(4.6f, 0.5f, 0);
    static readonly List<Vec2> Corners = [
        new Vec2(-1, -1), new Vec2(-1, 1), new Vec2(1, -1), new Vec2(1, 1),
    ];

    List<Tile> tiles = [];
    // The picture that the tiles were made from
    int version = 0;
    // Since we came here
    float clock = 0;
    float completeAt = 0;

    public int StopCount() => 1;

    public Shot Shot(int step) => new Shot(new Vec3(0, 0.6f, -16), new Vec3(0, 0.3f, 0));

    public void Load()
    {
        version = 0;
    }

    public void Enter(Stage stage)
    {
        clock = 0;
    }

    public void Draw(Stage stage)
    {
        var picture = Png.Load(Picture);
        if (picture.Pixels is { } pixels && picture.Version != version)
        {
            version = picture.Version;
            MakeTiles(picture, pixels);
        }
        clock += stage.Dt;
        DrawPicture(stage);

        var pulse = 1 + 0.12f * Math.Sin(stage.Time * 2.2f);
        var name = Kit.At(-7.95f, 3.05f, 0)
            * Mat4.RotateY(stage.Tilt.X * 0.35f + Math.Sin(stage.Time * 0.6f) * 0.08f)
            * Mat4.RotateX(-stage.Tilt.Y * 0.2f);
        var word = new Words("lub", 1.9f, Depth: 0.3f, AlignX: 0.5f, AlignY: 0.5f);
        stage.Write(word, name, new Color(3.4f, 1.35f, 0.36f).Times(pulse));
    }

    void MakeTiles(LoadedImage picture, Bytes pixels)
    {
        tiles = [];
        completeAt = 0;
        var random = new Random { Seed = 1 };
        for (var y = 0; y < TilesY; y++)
        {
            for (var x = 0; x < TilesX; x++)
            {
                var mesh = new Mesh3d { Key = $"tile:{x}:{y}" };
                mesh.SetParts(TileParts(picture, pixels, x * TileW, y * TileH));
                var angle = random.NextSingle() * Kit.Turn;
                var away = 5 + random.NextSingle() * 9;
                var depth = 10 + random.NextSingle() * 22;
                var arrival = new Arrival
                {
                    From = new Vec3(Math.Cos(angle) * away, Math.Sin(angle) * away * 0.6f, depth),
                    To = PlaceOf((x + 0.5f) * TileW, (y + 0.5f) * TileH),
                    Turn = Kit.Scatter(random, 9),
                    Delay = x * 0.1f + random.NextSingle() * 0.45f,
                    Seconds = 1.4f,
                };
                completeAt = Math.Max(completeAt, arrival.End());
                tiles.Add(new Tile { Mesh = mesh, Arrival = arrival });
            }
        }
    }

    // Where a point of the picture is, counted in voxels from its top left
    static Vec3 PlaceOf(float x, float y) => new Vec3(x * Voxel - Half.X, Half.Y - y * Voxel, 0);

    // The voxels of the tile with this top left. A bright one stands out further.
    static List<MeshPart> TileParts(LoadedImage picture, Bytes pixels, int left, int top)
    {
        List<MeshPart> parts = [];
        var center = PlaceOf(left + TileW * 0.5f, top + TileH * 0.5f);
        for (var y = top; y < top + TileH; y++)
        {
            for (var x = left; x < left + TileW; x++)
            {
                var pixelX = x * picture.Width / (TilesX * TileW);
                var pixelY = y * picture.Height / (TilesY * TileH);
                // Each pixel is 4 bytes: red, green, blue and alpha
                var at = pixelY * picture.Stride + pixelX * 4;
                var red = Deepen(pixels.At(at));
                var green = Deepen(pixels.At(at + 1));
                var blue = Deepen(pixels.At(at + 2));
                var light = 0.3f * red + 0.6f * green + 0.1f * blue;
                var depth = 0.02f + Math.Sqrt(light) * 0.08f;
                var middle = PlaceOf(x + 0.5f, y + 0.5f) - center - Vec3.Forward * depth;
                var half = new Vec3(Voxel * 0.47f, Voxel * 0.47f, depth);
                parts.AddVoxel(middle, half, new Color(red, green, blue));
            }
        }
        return parts;
    }

    // The dark gets darker here, and the tint in DrawPicture makes all of it brighter.
    // So the picture is clear, although the light falls on these faces at an angle.
    static float Deepen(byte value) => Math.Pow(value / 255f, 1.6f);

    void DrawPicture(Stage stage)
    {
        var yaw = -0.28f + stage.Tilt.X * 0.07f;
        var at = Mat4.Translate(Center) * Mat4.RotateY(yaw) * Mat4.RotateX(-stage.Tilt.Y * 0.05f);
        var pointer = PointerOnPicture(stage, yaw);
        foreach (var tile in tiles)
        {
            var push = 0f;
            if (pointer is { } p)
            {
                var place = new Vec2(tile.Arrival.To.X, tile.Arrival.To.Y);
                push = Math.Max(0, 1 - place.Distance(p) / 1.5f);
            }
            tile.Push = Kit.Toward(tile.Push, push * push, 10, stage.Dt);
            var left = tile.Arrival.Left(clock);
            var glow = left * 3.5f + tile.Push * 2.2f;
            stage.Draw(tile.Mesh,
                at * Kit.At(0, 0, -tile.Push * 0.9f) * tile.Arrival.At(left),
                new Color(2.1f + glow, 2.05f + glow * 0.4f, 2 + glow * 0.1f));
        }

        var frame = Half + Vec2.Splat(0.18f);
        var front = at * Kit.At(0, 0, -0.05f);
        if (stage.Passed(clock, completeAt))
        {
            stage.Shake(0.12f);
            foreach (var corner in Corners)
            {
                var from = new Vec3(corner.X * frame.X, corner.Y * frame.Y, -0.1f);
                stage.Throw(new Shower { Count = 30 }, at.MulPoint(from));
            }
        }
        var part = Kit.EaseOut((clock - 2.4f) / 0.6f);
        if (part > 0) stage.DrawFrame(front, frame, 0.025f, new Color(4, 1.6f, 0.45f), part);
    }

    // Where the pointer is on the picture, from its center
    static Vec2? PointerOnPicture(Stage stage, float yaw)
    {
        if (!stage.IsPointing) return null;
        var right = new Vec3(Math.Cos(yaw), 0, -Math.Sin(yaw));
        var away = new Vec3(Math.Sin(yaw), 0, Math.Cos(yaw));
        if (stage.Ray.IntersectPlane(Center, away) is not { } far) return null;
        var from = stage.Ray.At(far) - Center;
        return new Vec2(from.Dot(right), from.Y);
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        var y = hud.WriteLines(hud.Bold, "A code-centric game engine for hand-tuned games.",
            96, 392, 58, Hud.Fg, width: 620, leading: 1.14f);
        hud.Write(hud.Mono, "change it while it runs", 96, y + 34, 24, Hud.Soft);
        hud.Write(hud.Mono, "C# · desktop + mobile + web", 96, y + 68, 24, Hud.Soft);
        _ = hud.WriteLines(hud.Sans,
            """
            The picture is lub.neguse.net, a game open in lub's own editor, rebuilt from voxels.
            Point at it.
            """,
            96, y + 136, 18, Hud.Dim, width: 560);
    }
}
