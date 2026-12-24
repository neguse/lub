namespace Lubx;

using Lub;
using TinySystem;

/// 形を囲む箱を分けた格子。Low から、1 目が Cell の立方体が、X × Y × Z 個並ぶ。
record struct SdfField(Vec3 Low, float Cell, int X, int Y, int Z)
{
    /// low から high までの箱を、いちばん長い辺で n 目に分ける。
    public static SdfField Of(Vec3 low, Vec3 high, int n)
    {
        var size = high - low;
        var cell = Math.Max(size.X, Math.Max(size.Y, size.Z)) / n;
        return new SdfField(low, cell, Cells(size.X, cell), Cells(size.Y, cell), Cells(size.Z, cell));
    }

    static int Cells(float size, float cell) => (int)Math.Ceiling(size / cell - 0.001f);

    /// 格子の点の数。箱の外に 1 目ずつ余分に取る。
    public int Points() => (X + 3) * (Y + 3) * (Z + 3);

    /// i 番目の点の場所。
    public Vec3 Point(int i) => At(i % (X + 3) - 1, i / (X + 3) % (Y + 3) - 1, i / ((X + 3) * (Y + 3)) - 1);

    /// 面の通りうる辺の数。
    public int Edges() => X * Y * Z * 3;

    public Vec3 At(int x, int y, int z) => Low + new Vec3(x, y, z) * Cell;
    public int Number(int x, int y, int z) => x + 1 + (X + 3) * (y + 1 + (Y + 3) * (z + 1));

    /// i 番目の辺を面が通っていれば、そこに立つ四角。far は点ごとの面までの距離。
    public SdfSquare? Square(GpuList<float> far, int i)
    {
        var cell = i / 3;
        var from = Number(cell % X, cell / X % Y, cell / (X * Y));
        var isIn = far.At(from) < 0;
        var to = far.At(from + (i % 3) switch { 0 => 1, 1 => X + 3, _ => (X + 3) * (Y + 3) }) < 0;
        return isIn == to ? null : new SdfSquare(i, to);
    }

    /// 四角の角の場所。corner は 0 から 5 で、三角 2 つ。
    public Vec3 Corner(GpuList<float> far, SdfSquare square, int corner)
    {
        var axis = square.Edge % 3;
        var cell = square.Edge / 3;
        // The corners lie in the four cells around the edge, one in each
        var turn = corner switch { 0 or 3 => 0, 1 => 1, 2 or 4 => 2, _ => 3 };
        if (square.IsTurned) turn = (4 - turn) % 4;
        var u = turn == 1 || turn == 2 ? -1 : 0;
        var v = turn >= 2 ? -1 : 0;
        return Middle(far, cell % X + (axis == 1 ? v : axis == 2 ? u : 0), cell / X % Y + (axis == 0 ? u : axis == 2 ? v : 0), cell / (X * Y) + (axis == 0 ? v : axis == 1 ? u : 0));
    }

    /// 張った面の i 番目の頂点。面の向きと色は、形の関数に聞く。四角の無い所は、つぶれた三角になる。
    public MeshCorner Dressed(Func<SdfPoint, SdfSurface> shape, GpuList<float> far, GpuList<SdfSquare> squares, int i)
    {
        if (i / 6 >= squares.Count()) return MeshCorner.Of(Vec3.Zero, Vec3.Zero, Vec3.Zero, 0, 0);
        var at = Corner(far, squares.At(i / 6), i % 6);
        var here = shape(new SdfPoint(at)).Paint(new Color(0.8f, 0.8f, 0.8f));
        return MeshCorner.Of(at, SdfMarch.Normal(shape, at, Cell * 0.05f), here.Rgb, here.Metallic, here.Roughness);
    }

    // Where the surface is in a cell: the middle of the places at which it goes through the edges
    Vec3 Middle(GpuList<float> far, int x, int y, int z)
    {
        var sum = Vec3.Zero;
        var count = 0;
        for (var i = 0; i < 12; i++)
        {
            // The edges run along one axis from four corners of the cell
            var u = i & 1;
            var v = i >> 1 & 1;
            var axis = i >> 2;
            var from = new Vec3(axis == 0 ? 0 : u, axis == 1 ? 0 : axis == 0 ? u : v, axis == 2 ? 0 : v);
            var number = Number(x + (axis == 0 ? 0 : u), y + (axis == 1 ? 0 : axis == 0 ? u : v), z + (axis == 2 ? 0 : v));
            var a = far.At(number);
            var b = far.At(number + (axis == 0 ? 1 : axis == 1 ? X + 3 : (X + 3) * (Y + 3)));
            if (a < 0 == b < 0) continue;
            var along = a / (a - b);
            sum += from + new Vec3(axis == 0 ? along : 0, axis == 1 ? along : 0, axis == 2 ? along : 0);
            count++;
        }
        return At(x, y, z) + sum * (Cell / Math.Max(count, 1));
    }
}

/// 格子の辺に立つ四角。Edge は辺の番号で、IsTurned は面の表が逆を向くこと。
record struct SdfSquare(int Edge, bool IsTurned);
