using Lub;
using Lubx;

// The mesh of the field and the stands. It never moves, so it is all one mesh.
static class Stadium
{
    static readonly Color Grass = new Color(0.19f, 0.37f, 0.29f);
    static readonly Color LightGrass = new Color(0.31f, 0.55f, 0.34f);
    static readonly Color MownGrass = new Color(0.27f, 0.48f, 0.30f);
    static readonly Color Dirt = new Color(0.73f, 0.49f, 0.32f);
    static readonly Color White = new Color(0.95f, 0.95f, 0.92f);
    static readonly Color Wall = new Color(0.12f, 0.26f, 0.29f);
    static readonly Color Yellow = new Color(0.88f, 0.82f, 0.35f);
    static readonly Color Concrete = new Color(0.60f, 0.64f, 0.60f);
    static readonly Color Seat = new Color(0.16f, 0.30f, 0.36f);

    const float Quarter = Math.PI / 2;

    public static MeshData Make()
    {
        List<float> mesh = [];
        AddGround(mesh);
        AddBases(mesh);
        AddFoulLines(mesh);
        AddFences(mesh);
        List<float> sides = [-1, 1];
        foreach (var side in sides) AddStand(mesh, side);
        foreach (var side in sides) AddBattersBox(mesh, side);
        return Shapes3d.FromInterleaved(mesh);
    }

    // Everything lies a little above the one before, so that they do not flicker.
    static void AddGround(List<float> mesh)
    {
        Shapes.Quad(mesh, new Vec3(-95, 0, -20), new Vec3(-95, 0, 95), new Vec3(95, 0, 95), new Vec3(95, 0, -20), Vec3.Up, Grass);
        AddFan(mesh, new Vec3(0, 0.012f, 0), Field.FenceRadius, -Quarter / 2, Quarter / 2, 24, LightGrass);
        for (var band = 0; band < 12; band++)
        {
            var near = band * 6f;
            var far = near + 3;
            AddFlat(mesh, 0.016f, new Vec2(-HalfWidthAt(near), near), new Vec2(-HalfWidthAt(far), far),
                new Vec2(HalfWidthAt(far), far), new Vec2(HalfWidthAt(near), near), MownGrass);
        }
        AddFlat(mesh, 0.024f, new Vec2(0, -2.2f), new Vec2(24.5f, Field.BaseOffset), new Vec2(0, 43),
            new Vec2(-24.5f, Field.BaseOffset), Dirt);
        AddFlat(mesh, 0.036f, new Vec2(0, 4.2f), new Vec2(15.5f, Field.BaseOffset), new Vec2(0, 34.6f),
            new Vec2(-15.5f, Field.BaseOffset), LightGrass);
        // The mound is the top of a big ball
        AddFan(mesh, new Vec3(0, 0.048f, Field.MoundZ), 2.9f, -Math.PI, Math.PI, 16, Dirt);
        Shapes.Sphere(mesh, 0, -2.35f, Field.MoundZ, 2.6f, Dirt, 8, 16);
    }

    // How far the grass between the foul lines and the fence goes to the side.
    static float HalfWidthAt(float z) => Math.Min(z, Math.Sqrt(Field.FenceRadius * Field.FenceRadius - z * z));

    static void AddBases(List<float> mesh)
    {
        Shapes.Box(mesh, 0, 0.03f, 0, 0.55f, 0.05f, 0.55f, White);
        for (var number = 1; number <= 3; number++)
        {
            var place = Field.Base(number);
            Shapes.Box(mesh, place.X, 0.07f, place.Z, 0.55f, 0.13f, 0.55f, White);
        }
        Shapes.Box(mesh, 0, 0.30f, Field.MoundZ, 0.61f, 0.05f, 0.15f, White);
    }

    static void AddFoulLines(List<float> mesh)
    {
        var half = 0.70710678f; // cos 45 degrees
        List<float> sides = [-1, 1];
        foreach (var side in sides)
        {
            var along = new Vec2(side * half, half);
            var across = new Vec2(-side * half, half) * 0.09f;
            var start = along * 1.2f;
            var end = along * (Field.FenceRadius - 0.6f);
            AddFlat(mesh, 0.045f, start - across, end - across, end + across, start + across, White);
        }
    }

    static void AddFences(List<float> mesh)
    {
        for (var i = 0; i < 26; i++)
        {
            var from = -Quarter / 2 + Quarter * i / 26;
            var to = -Quarter / 2 + Quarter * (i + 1) / 26;
            AddWall(mesh, Field.FenceRadius, from, to, 0, Field.FenceHeight, Wall);
            AddWall(mesh, Field.FenceRadius, from, to, Field.FenceHeight, Field.FenceHeight + 0.18f, Yellow);
        }
        // The low one behind home plate
        for (var i = 0; i < 10; i++)
        {
            var from = Math.PI * 0.75f + Quarter * i / 10;
            var to = Math.PI * 0.75f + Quarter * (i + 1) / 10;
            AddWall(mesh, 11.5f, from, to, 0, 1.6f, new Color(0.48f, 0.51f, 0.55f));
        }
    }

    // The stand behind home plate on one side, with the people, the roof and a tower with lamps.
    static void AddStand(List<float> mesh, float side)
    {
        for (var row = 0; row < 7; row++)
        {
            var z = -14 - row * 1.5f;
            var y = 1.6f + row * 0.8f;
            Shapes.Box(mesh, side * 11, y - 0.5f, z, 19, 0.6f, 1.5f, Concrete);
            for (var i = 0; i < 22; i++) AddPerson(mesh, side * 11 - 8.8f + i * 0.84f, y, z, (i * 7 + row * 3) % 5);
        }
        Shapes.Box(mesh, side * 11, 9.5f, -23, 20, 0.22f, 8, Wall);
        for (var i = 0; i < 3; i++) Shapes.Box(mesh, side * 11 - 9 + i * 9, 4.75f, -25, 0.22f, 9.5f, 0.22f, Seat);
        Shapes.Box(mesh, side * 34, 10, -8, 0.36f, 20, 0.36f, Concrete);
        Shapes.Box(mesh, side * 34, 20, -8, 6, 2, 0.6f, Seat);
        for (var i = 0; i < 6; i++) Shapes.Box(mesh, side * 34 - 2.5f + i, 20, -7.66f, 0.65f, 1.4f, 0.05f, White);
    }

    static readonly List<Color> Shirts = [new Color(0.84f, 0.40f, 0.28f), White, Yellow, Seat, Seat];

    static void AddPerson(List<float> mesh, float x, float y, float z, int shirt)
    {
        Shapes.Box(mesh, x, y, z, 0.64f, 0.7f, 0.25f, Seat);
        Shapes.Box(mesh, x, y + 0.16f, z + 0.36f, 0.43f, 0.58f, 0.30f, Shirts[shirt]);
        Shapes.Sphere(mesh, x, y + 0.64f, z + 0.36f, 0.19f, new Color(0.80f, 0.62f, 0.46f), 4, 6);
    }

    static void AddBattersBox(List<float> mesh, float side)
    {
        Shapes.Box(mesh, side * 1.20f, 0.055f, 0, 0.045f, 0.02f, 2.2f, White);
        Shapes.Box(mesh, side * 2.45f, 0.055f, 0, 0.045f, 0.02f, 2.2f, White);
        Shapes.Box(mesh, side * 1.82f, 0.055f, -1.1f, 1.3f, 0.02f, 0.045f, White);
        Shapes.Box(mesh, side * 1.82f, 0.055f, 1.1f, 1.3f, 0.02f, 0.045f, White);
    }

    // A flat piece at that height. X of a corner goes to the side, and Y to second base.
    static void AddFlat(List<float> mesh, float height, Vec2 a, Vec2 b, Vec2 c, Vec2 d, Color color)
    {
        Shapes.Quad(mesh, new Vec3(a.X, height, a.Y), new Vec3(b.X, height, b.Y), new Vec3(c.X, height, c.Y),
            new Vec3(d.X, height, d.Y), Vec3.Up, color);
    }

    // The angles are around y, and 0 is the way to second base.
    static void AddFan(List<float> mesh, Vec3 center, float radius, float from, float to, int parts, Color color)
    {
        for (var i = 0; i < parts; i++)
        {
            var a = from + (to - from) * i / parts;
            var b = from + (to - from) * (i + 1) / parts;
            Shapes.Tri(mesh, center, center + At(a, radius), center + At(b, radius), Vec3.Up, color);
        }
    }

    // One piece of a round wall around home plate, seen from the inside.
    static void AddWall(List<float> mesh, float radius, float from, float to, float bottom, float top, Color color)
    {
        var a = At(from, radius);
        var b = At(to, radius);
        Shapes.Quad(mesh, a with { Y = bottom }, a with { Y = top }, b with { Y = top }, b with { Y = bottom },
            -At((from + to) * 0.5f, 1), color);
    }

    static Vec3 At(float angle, float radius) => new Vec3(Math.Sin(angle) * radius, 0, Math.Cos(angle) * radius);
}
