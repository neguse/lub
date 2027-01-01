// The corners of a rectangle, for the functions that say where a corner is.
using Lub;

namespace LiderCore;

static class Corners
{
    // Two triangles
    public const int Count = 6;

    // Where a corner is in the rectangle, from (0, 0) at the top left to (1, 1) at the bottom right
    public static Vec2 At(int i) => new Vec2(i == 1 || i == 3 || i == 4 ? 1 : 0, i == 2 || i == 4 || i == 5 ? 1 : 0);

    // The same corner of a rectangle in a picture, from its top left (x, y) to its bottom right (z, w), all in the coordinates of the clip space. Gives the pixels their place in the rectangle
    public static Corner<Vec2> In(int i, Vec4 rect)
    {
        var c = At(i);
        return new Corner<Vec2>(new Vec4(MathUtil.Lerp(rect.X, rect.Z, c.X), MathUtil.Lerp(rect.Y, rect.W, c.Y), 0, 1), c);
    }
}
