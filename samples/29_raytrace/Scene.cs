// The scene as a function of a number and the time: the i-th triangle. The GPU makes the list of them, and draws it and traces it.
using Lub;

record struct Vertex(Vec3 At, Vec3 Normal);

// Thing is which of the things it belongs to.
record struct Triangle(Vertex A, Vertex B, Vertex C, int Thing);

static class Scene
{
    // The floor, and 7 x 7 things that stand on it
    const int Across = 7;
    public const int Things = 1 + Across * Across;
    const float Apart = 2.4f;
    const float Edge = 11;

    // Nothing is ever outside of this box.
    public static readonly Vec3 Low = new Vec3(-Edge, -0.5f, -Edge);
    public static readonly Vec3 High = new Vec3(Edge, 3.5f, Edge);

    // Each thing is a sheet of detail x detail squares that is bent into its form.
    public static int Count(int detail) => Things * detail * detail * 2;

    public static Triangle TriangleAt(int i, int detail, float time)
    {
        var each = detail * detail * 2;
        var thing = i / each;
        var square = i % each / 2;
        var (x, y) = (square % detail, square / detail);
        var isSecond = (i & 1) == 1;
        return new Triangle(
            VertexAt(thing, x, y, detail, time),
            isSecond ? VertexAt(thing, x + 1, y + 1, detail, time) : VertexAt(thing, x, y + 1, detail, time),
            isSecond ? VertexAt(thing, x + 1, y, detail, time) : VertexAt(thing, x + 1, y + 1, detail, time),
            thing);
    }

    static Vertex VertexAt(int thing, int x, int y, int detail, float time)
    {
        var (u, v) = ((float)x / detail, (float)y / detail);
        // A little away from the poles, where the sheet is drawn together into one point and has no direction
        var near = Math.Clamp(v, 0.002f, 0.998f);
        var along = PlaceOf(thing, u + 0.001f, near, time) - PlaceOf(thing, u - 0.001f, near, time);
        var up = PlaceOf(thing, u, near + 0.001f, time) - PlaceOf(thing, u, near - 0.001f, time);
        return new Vertex(PlaceOf(thing, u, v, time), up.Cross(along).Normalize());
    }

    // Where the point (u, v) of the sheet of a thing is.
    static Vec3 PlaceOf(int thing, float u, float v, float time)
    {
        if (thing == 0) return new Vec3((u * 2 - 1) * Edge, 0, (v * 2 - 1) * Edge);
        var cell = thing - 1;
        var middle = new Vec3((cell % Across - Across / 2) * Apart, 0, (cell / Across - Across / 2) * Apart);
        var turn = time * 0.6f + cell;
        var (a, b) = (u * Math.PI * 2, v * Math.PI * 2);
        switch (cell % 4)
        {
            case 0:
                // A ball that goes up and down
                var around = Math.Sin(v * Math.PI);
                return middle + new Vec3(0, 1 + Math.Sin(turn * 2) * 0.3f, 0) + new Vec3(Math.Cos(a) * around, -Math.Cos(v * Math.PI), Math.Sin(a) * around) * 0.65f;
            case 1:
                // A ring that turns
                var ring = new Vec3(Math.Cos(a) * (0.6f + Math.Cos(b) * 0.2f), Math.Sin(a) * (0.6f + Math.Cos(b) * 0.2f), Math.Sin(b) * 0.2f);
                return middle + new Vec3(0, 1, 0) + Turned(ring, turn);
            case 2:
                // A column that stands still
                var w = v * 2 - 1;
                var wide = (0.38f + Math.Cos(a * 12) * 0.02f) * (1 - Math.Pow(Math.Abs(w), 24));
                return middle + new Vec3(Math.Cos(a) * wide, v * 3, Math.Sin(a) * wide);
            default:
                // A knot that turns
                return middle + new Vec3(0, 1, 0) + Turned(Knot(a, b), turn);
        }
    }

    static Vec3 Turned(Vec3 p, float turn) =>
        new Vec3(p.X * Math.Cos(turn) + p.Z * Math.Sin(turn), p.Y, p.Z * Math.Cos(turn) - p.X * Math.Sin(turn));

    // A tube around a line that is tied into a knot.
    static Vec3 Knot(float a, float b)
    {
        var along = (KnotLine(a + 0.01f) - KnotLine(a - 0.01f)).Normalize();
        var side = along.Cross(new Vec3(0, 0, 1)).Normalize();
        return KnotLine(a) + (side * Math.Cos(b) + side.Cross(along) * Math.Sin(b)) * 0.13f;
    }

    static Vec3 KnotLine(float a) =>
        new Vec3(Math.Sin(a) + 2 * Math.Sin(a * 2), Math.Cos(a) - 2 * Math.Cos(a * 2), -Math.Sin(a * 3)) * 0.27f;

    // ---- How the things look, in linear colors

    public static Vec3 ColorOf(int thing, Vec3 at)
    {
        if (thing == 0) return ((int)Math.Floor(at.X) + (int)Math.Floor(at.Z) & 1) == 0 ? new Vec3(0.45f, 0.45f, 0.42f) : new Vec3(0.25f, 0.27f, 0.3f);
        var hue = thing * 2.4f;
        return new Vec3(0.55f + 0.4f * Math.Cos(hue), 0.5f + 0.35f * Math.Cos(hue + 2), 0.5f + 0.4f * Math.Cos(hue + 4));
    }

    // How much of the light a thing reflects like a mirror.
    public static float MirrorOf(int thing) => thing == 0 ? 0.3f : (thing - 1) % 4 == 0 ? 0.7f : 0.15f;

    public static Vec3 Sky(Vec3 way) => new Vec3(0.75f, 0.8f, 0.9f).Lerp(new Vec3(0.15f, 0.3f, 0.65f), MathUtil.Saturate(way.Y * 1.5f));
}
