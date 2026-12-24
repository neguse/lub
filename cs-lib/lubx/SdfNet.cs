namespace Lubx;

using Lub;
using TinySystem;

/// 形を囲む箱を分けた格子。Low から、1 目が Cell の立方体が、各軸に Cells 個並ぶ。
record struct SdfGrid(Vec3 Low, Vec3 High, float Cell, int Cells)
{
    /// low から high までの箱を、いちばん長い辺で n 目に分ける。n は `SdfNet.Side` の 1、2、4、8… 倍。
    public static SdfGrid Of(Vec3 low, Vec3 high, int n)
    {
        var size = high - low;
        return new SdfGrid(low, high, Math.Max(size.X, Math.Max(size.Y, size.Z)) / n, n);
    }

    // From whole numbers, so that everyone who asks for a point gets the very same one
    public Vec3 At(int x, int y, int z) => Low + new Vec3(x, y, z) * Cell;
}

/// 格子の区画。何番目かを、区画の数で言う。
record struct SdfBlock(int X, int Y, int Z);

/// `SdfPoint` の関数で書いた形に、GPU が面を張るための関数。
/// CPU は面の通りそうな区画を `Blocks` で選び、GPU は区画の角ごとに `Place` を呼ぶ。mesh はどこにも置かれないので、形が毎フレーム変わってもよい。
/// outside は、面からその距離だけ外に張る。0 なら形の面そのもの。
static class SdfNet
{
    /// 区画の 1 辺の目の数。
    public const int Side = 8;

    /// 1 つの区画の角の数。目ごとに、3 本の辺に四角を 1 つずつ。
    public const int Corners = Side * Side * Side * 18;

    /// 面の通りそうな区画。
    public static List<SdfBlock> Blocks(Func<SdfPoint, SdfSurface> shape, SdfGrid grid, float outside)
    {
        List<SdfBlock> found = [];
        Into(shape, grid, outside, new SdfBlock(0, 0, 0), grid.Cells / Side, found);
        return found;
    }

    // Looks into a cube of `size` blocks, and leaves out what the surface can not reach
    static void Into(Func<SdfPoint, SdfSurface> shape, SdfGrid grid, float outside, SdfBlock from, int size, List<SdfBlock> found)
    {
        var low = grid.At(from.X * Side, from.Y * Side, from.Z * Side);
        if (low.X > grid.High.X || low.Y > grid.High.Y || low.Z > grid.High.Z) return;
        var half = size * Side * grid.Cell * 0.5f;
        if (IsFar(shape(new SdfPoint(low + Vec3.Splat(half))), outside, half * 1.7320508f)) return;
        if (size <= 1)
        {
            found.Add(from);
            return;
        }
        var by = size / 2;
        for (var i = 0; i < 8; i++) Into(shape, grid, outside, new SdfBlock(from.X + (i & 1) * by, from.Y + (i >> 1 & 1) * by, from.Z + (i >> 2) * by), by, found);
    }

    // Whether the surface is farther away than `reach`
    static bool IsFar(SdfSurface here, float outside, float reach) => Math.Min(Math.Abs(here.Distance - outside) / here.Steep, here.Wall) > reach;

    /// 区画の i 番目の角の場所。そこに四角が無ければ null。
    public static Vec3? Place(Func<SdfPoint, SdfSurface> shape, SdfGrid grid, SdfBlock block, int i, float outside)
    {
        var number = i / 18;
        var x = block.X * Side + number % Side;
        var y = block.Y * Side + number / Side % Side;
        var z = block.Z * Side + number / (Side * Side);
        // A square stands across every edge of the grid that goes through the surface
        var axis = i / 6 % 3;
        var isIn = false;
        var wasIn = false;
        for (var end = 0; end < 2; end++)
        {
            var here = shape(new SdfPoint(grid.At(axis == 0 ? x + end : x, axis == 1 ? y + end : y, axis == 2 ? z + end : z)));
            if (IsFar(here, outside, grid.Cell)) return null;
            wasIn = isIn;
            isIn = here.Distance < outside;
        }
        if (isIn == wasIn) return null;
        // Its corners lie in the four cells around the edge, one in each
        var corner = (i % 6) switch { 0 or 3 => 0, 1 => 1, 2 or 4 => 2, _ => 3 };
        if (isIn) corner = (4 - corner) % 4;
        var u = corner == 1 || corner == 2 ? -1 : 0;
        var v = corner >= 2 ? -1 : 0;
        return Near(shape, axis == 0 ? grid.At(x, y + u, z + v) : axis == 1 ? grid.At(x + v, y, z + u) : grid.At(x + u, y + v, z), grid.Cell, outside);
    }

    // The place of the surface in the cell from `low`: from the middle straight to it, and again from there
    static Vec3 Near(Func<SdfPoint, SdfSurface> shape, Vec3 low, float cell, float outside)
    {
        var at = low + Vec3.Splat(cell * 0.5f);
        for (var i = 0; i < 3; i++)
        {
            var slope = Vec3.Zero;
            var gap = 0f;
            for (var k = 0; k < 4; k++)
            {
                var way = new Vec3((k + 3 >> 1 & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k & 1) * 2 - 1);
                var there = shape(new SdfPoint(at + way * (cell * 0.05f))).Distance - outside;
                slope += way * there;
                gap += there;
            }
            // slope is 4 * size * the real one, gap 4 times the real one
            at = (at - slope * (gap * cell * 0.05f / Math.Max(slope.LengthSq(), 0.000000000001f))).Clamp(low, low + Vec3.Splat(cell));
        }
        return at;
    }

    /// 張った面の場所 at を通る光線が、形のどこに当たるか。at は面のそば (外でも中でも) にあり、形を外れれば null。
    /// 面は近いので、1 歩前からの距離の減りかたで、どこにあるかを見積もって進む。
    public static SdfHit? Hit(Func<SdfPoint, SdfSurface> shape, Vec3 eye, Vec3 at, float reach)
    {
        var to = at - eye;
        var start = to.Length();
        var way = to * (1 / start);
        var t = start;
        var step = 0f;
        var last = 0f;
        for (var i = 0; i < 32; i++)
        {
            var here = shape(new SdfPoint(eye + way * t));
            var gap = here.Distance;
            if (Math.Abs(gap) < t * 0.0004f)
            {
                var there = eye + way * t;
                return new SdfHit(there, SdfMarch.Normal(shape, there, t * 0.0005f), here);
            }
            // Safe is as far as nothing can be; along the ray it is farther, by as much as the last step came less near than it was long
            var safe = Math.Min(Math.Abs(gap) / here.Steep, here.Wall);
            var fall = (last - gap) / step;
            var far = i > 0 && fall > 0.02f ? Math.Min(Math.Max(Math.Abs(gap) / fall, safe), safe * 8) : safe;
            step = gap < 0 ? -far : far;
            last = gap;
            t += step;
            if (t > start + reach) return null;
        }
        return null;
    }
}
