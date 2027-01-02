// A picture with smaller ones of it, and a picture of all directions. A GPU has parts of its own for both (mip levels and cube maps).
// Here they are functions.

using Lub;

// A square picture and smaller ones of it: each has half the width of the one before. They stand side by side in one texture.
// Around each goes a border of one texel. The GPU blends the four texels around a place, and at an edge some of them are in the border.
// Places in a picture go from (0, 0) to (1, 1).
record struct Levels(int Size, int Count)
{
    public int Width(int level) => Size >> level;
    public int TextureWidth() => Left(Count);
    public int TextureHeight() => Size + 2;

    int Left(int level) => 2 * (Size - Width(level)) + 2 * level;

    // ---- To paint them, one after the other

    // Where a picture with its border is: x, y, width and height, of a texture that is 1 x 1
    public Vec4 Area(int level) => new Vec4(
        (float)Left(level) / TextureWidth(), 0, (float)(Width(level) + 2) / TextureWidth(), (float)(Width(level) + 2) / TextureHeight());

    // From a place in the area to the place in the picture. In the border that is half a texel beyond the edge.
    public Vec2 InPicture(int level, Vec2 inArea) => (inArea * (Width(level) + 2) - Vec2.One) / Width(level);

    // ---- To read them

    public Color ReadOne(TextureRef texture, Vec2 at, int level) => Gpu.Sample(texture, new Vec2(
        (Left(level) + 1 + at.X * Width(level)) / TextureWidth(),
        (1 + at.Y * Width(level)) / TextureHeight()));

    // Between two of the pictures: 1.25 is mostly the second one, and a quarter of the third
    public Color Read(TextureRef texture, Vec2 at, float level)
    {
        var sharper = Math.Clamp((int)level, 0, Count - 2);
        return ReadOne(texture, at, sharper).Lerp(ReadOne(texture, at, sharper + 1), MathUtil.Saturate(level - sharper));
    }
}

// All directions in one square: an octahedron that is cut open from below and laid flat. Up is the middle of the square, and its corners are down.
static class Directions
{
    static float Side(float x) => x < 0 ? -1 : 1;

    public static Vec2 InSquare(Vec3 toward)
    {
        var p = toward / (Math.Abs(toward.X) + Math.Abs(toward.Y) + Math.Abs(toward.Z));
        var flat = p.Y >= 0 ? new Vec2(p.X, p.Z) : Folded(p.X, p.Z);
        return flat * 0.5f + Vec2.Splat(0.5f);
    }

    // The lower half lies outside of the upper one
    static Vec2 Folded(float x, float z) => new Vec2((1 - Math.Abs(z)) * Side(x), (1 - Math.Abs(x)) * Side(z));

    static Vec3 OnOctahedron(Vec2 inSquare)
    {
        var flat = inSquare * 2 - Vec2.One;
        var up = 1 - Math.Abs(flat.X) - Math.Abs(flat.Y);
        var side = up >= 0 ? flat : Folded(flat.X, flat.Y);
        return new Vec3(side.X, up, side.Y);
    }

    public static Vec3 Toward(Vec2 inSquare) => OnOctahedron(inSquare).Normalize();

    // How much of the sphere, which has 4 pi, one of width x width texels takes. In the middle of a side of the octahedron it is the most.
    public static float SolidAngle(Vec2 inSquare, int width)
    {
        var far = OnOctahedron(inSquare).Length();
        return 4 / (far * far * far * width * width);
    }

    // Beyond an edge, the square goes on with the other half of the same edge. This is the place inside that a place a little outside stands for.
    public static Vec2 Inside(Vec2 at)
    {
        if (at.X < 0 || at.X > 1) at = new Vec2(at.X < 0 ? -at.X : 2 - at.X, 1 - at.Y);
        if (at.Y < 0 || at.Y > 1) at = new Vec2(1 - at.X, at.Y < 0 ? -at.Y : 2 - at.Y);
        return at;
    }
}
