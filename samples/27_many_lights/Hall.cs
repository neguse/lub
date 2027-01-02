// The hall that the lamps float through: a floor, four walls, rows of columns, and a vault over every four of them.
// Nothing of it is stored. Each corner of a triangle is a function of its number, and so is the pattern of the stone.

using Lub;
using Lubx;

// What a corner passes on to its pixels.
record struct Seen(Vec3 At, Vec3 Normal);

// What a pixel of the hall becomes: a color for each of the two targets of the pass. Gloss is how much the stone is polished.
// The fourth number of Normal is not used.
record struct Stone(Vec4 ColorAndGloss, Vec4 Normal);

static class Hall
{
    // The columns stand 4 m apart. Between four of them is a bay.
    public const int BaysX = 7;
    public const int BaysZ = 12;
    public const int Bays = BaysX * BaysZ;
    public const int Columns = (BaysX + 1) * (BaysZ + 1);
    const float HalfBay = 2;
    public const float HalfX = BaysX * HalfBay;
    public const float HalfZ = BaysZ * HalfBay;
    // Where the vaults begin, and the top of them
    const float Spring = 3.2f;
    public const float Top = Spring + HalfBay;

    // ---- The corners

    public const int RoomCorners = 5 * 6;
    public const int ColumnCorners = Sides * Segments * 6;
    public const int VaultCorners = Steps * Steps * 6;

    const int Sides = 20;
    const int Segments = 9;
    // How far out the stone of a column is, and how high, from the foot up
    static readonly List<Vec2> Profile =
    [
        new Vec2(0.55f, 0), new Vec2(0.55f, 0.18f), new Vec2(0.44f, 0.26f), new Vec2(0.44f, 0.32f), new Vec2(0.34f, 0.42f),
        new Vec2(0.30f, 2.70f), new Vec2(0.36f, 2.74f), new Vec2(0.36f, 2.80f), new Vec2(0.52f, 3.04f), new Vec2(0.52f, Spring),
    ];

    // A vault is cut into 12 x 12 squares
    const int Steps = 12;

    // Two triangles over a square from (0, 0) to (1, 1)
    public static Vec2 OfSquare(int corner) => new Vec2(corner == 2 || corner == 4 || corner == 5 ? 1 : 0, corner == 1 || corner == 2 || corner == 4 ? 1 : 0);

    static Corner<Seen> Shown(Mat4 toScreen, Vec3 at, Vec3 normal) => new Corner<Seen>(toScreen * Vec4.FromVec3(at, 1), new Seen(at, normal));

    // The floor and the four walls.
    public static Corner<Seen> RoomCorner(Mat4 toScreen, int corner)
    {
        var (x, y) = (OfSquare(corner % 6).X * 2 - 1, OfSquare(corner % 6).Y * 2 - 1);
        var up = (y + 1) * 0.5f * Top;
        return (corner / 6) switch
        {
            0 => Shown(toScreen, new Vec3(x * HalfX, 0, y * HalfZ), Vec3.Up),
            1 => Shown(toScreen, new Vec3(x * HalfX, up, HalfZ), -Vec3.Forward),
            2 => Shown(toScreen, new Vec3(-x * HalfX, up, -HalfZ), Vec3.Forward),
            3 => Shown(toScreen, new Vec3(HalfX, up, -x * HalfZ), -Vec3.Right),
            _ => Shown(toScreen, new Vec3(-HalfX, up, x * HalfZ), Vec3.Right),
        };
    }

    public static Corner<Seen> ColumnCorner(Mat4 toScreen, int corner, int column)
    {
        var square = OfSquare(corner % 6);
        var segment = corner / 6 / Sides;
        var (low, high) = (Profile[segment], Profile[segment + 1]);
        var ring = square.Y > 0 ? high : low;
        var angle = (corner / 6 % Sides + square.X) * Math.PI * 2 / Sides;
        var around = new Vec3(Math.Cos(angle), 0, Math.Sin(angle));
        var middle = new Vec3((column % (BaysX + 1)) * HalfBay * 2 - HalfX, 0, (column / (BaysX + 1)) * HalfBay * 2 - HalfZ);
        var normal = around * (high.Y - low.Y) + Vec3.Up * (low.X - high.X);
        return Shown(toScreen, middle + around * ring.X + Vec3.Up * ring.Y, normal.Normalize());
    }

    // Two round tunnels cross each other over a bay, and the vault is the higher one.
    public static Corner<Seen> VaultCorner(Mat4 toScreen, int corner, int bay)
    {
        var square = OfSquare(corner % 6);
        var (column, row) = (corner / 6 % Steps, corner / 6 / Steps);
        // The edge where the tunnels meet runs along both diagonals of the bay, so in half of the squares the triangles are turned
        var (x, z) = column < Steps / 2 == row < Steps / 2 ? (column + square.Y, row + square.X) : (column + 1 - square.X, row + square.Y);
        // Steps of the same angle, and not of the same width, so that the arches are round
        var (acrossX, acrossZ) = ((x / Steps * 2 - 1) * Math.PI / 2, (z / Steps * 2 - 1) * Math.PI / 2);
        var (fromX, fromZ) = (Math.Sin(acrossX) * HalfBay, Math.Sin(acrossZ) * HalfBay);
        var height = Spring + Math.Max(Math.Cos(acrossX), Math.Cos(acrossZ)) * HalfBay;
        var middle = MiddleOf(bay);
        return Shown(toScreen, new Vec3(middle.X + fromX, height, middle.Y + fromZ), -Vec3.Up);
    }

    static Vec2 MiddleOf(int bay) => new Vec2((bay % BaysX) * 2 + 1, (bay / BaysX) * 2 + 1) * HalfBay - new Vec2(HalfX, HalfZ);

    // ---- The pixels

    static float Fraction(float x) => x - Math.Floor(x);

    // A number from 0 to 1 for a stone, which looks like chance.
    static float Chance(float x, float y) => Fraction((Fraction(x * 0.7548777f) + 1) * (Fraction(y * 0.5698403f) + 1) * 97.31f);

    // 1 on a stone and 0 on the joint at its edge. `at` counts stones.
    static float Joint(Vec2 at, Vec2 width)
    {
        var (x, y) = (Fraction(at.X), Fraction(at.Y));
        return MathUtil.Smoothstep(0, width.X, Math.Min(x, 1 - x)) * MathUtil.Smoothstep(0, width.Y, Math.Min(y, 1 - y));
    }

    static Stone Made(Vec3 color, float gloss, Mat4 toView, Vec3 normal) =>
        new Stone(Vec4.FromVec3(color, gloss), Vec4.FromVec3(toView.MulDir(normal), 0));

    // The floor is polished, in two colors. The walls are rough blocks, and every other row of them is moved by half a block.
    public static Stone? RoomPixel(Mat4 toView, Seen seen)
    {
        if (seen.Normal.Y > 0.5f)
        {
            var at = new Vec2(seen.At.X, seen.At.Z);
            var (column, row) = (Math.Floor(at.X), Math.Floor(at.Y));
            var isDark = Fraction((column + row) * 0.5f) > 0.25f;
            var shade = 0.85f + 0.3f * Chance(column, row);
            var joint = Joint(at, Vec2.Splat(0.015f));
            return Made((isDark ? new Vec3(0.16f, 0.17f, 0.20f) : new Vec3(0.62f, 0.60f, 0.56f)) * shade * (0.3f + 0.7f * joint), (0.5f + 0.4f * Chance(row, column)) * joint, toView, seen.Normal);
        }
        var along = Math.Abs(seen.Normal.X) > 0.5f ? seen.At.Z : seen.At.X;
        var course = Math.Floor(seen.At.Y / 0.4f);
        var block = new Vec2(along / 0.8f + Fraction(course * 0.5f), seen.At.Y / 0.4f);
        var tone = 0.75f + 0.35f * Chance(Math.Floor(block.X), course);
        return Made(new Vec3(0.50f, 0.46f, 0.40f) * tone * (0.35f + 0.65f * Joint(block, new Vec2(0.02f, 0.04f))), 0.08f, toView, seen.Normal);
    }

    public static Stone? ColumnPixel(Mat4 toView, Seen seen) => Made(new Vec3(0.66f, 0.63f, 0.57f), 0.35f, toView, seen.Normal.Normalize());

    // Ribs run along the edges of the vault.
    public static Stone? VaultPixel(Mat4 toView, Seen seen)
    {
        var (x, z) = (FromMiddle(seen.At.X + HalfX), FromMiddle(seen.At.Z + HalfZ));
        var up = seen.At.Y - Spring;
        var isAlongZ = Math.Abs(x) < Math.Abs(z);
        var normal = isAlongZ ? new Vec3(-x, -up, 0) : new Vec3(0, -up, -z);
        var toRib = Math.Min(Math.Abs(Math.Abs(x) - Math.Abs(z)), HalfBay - Math.Max(Math.Abs(x), Math.Abs(z)));
        var color = new Vec3(0.44f, 0.42f, 0.40f).Lerp(new Vec3(0.70f, 0.64f, 0.54f), 1 - MathUtil.Smoothstep(0.09f, 0.11f, toRib));
        return Made(color, 0.05f, toView, normal.Normalize());
    }

    // How far a place is from the middle of its bay. `at` is measured from the wall.
    static float FromMiddle(float at) => at - (Math.Floor(at / (HalfBay * 2)) + 0.5f) * HalfBay * 2;
}
