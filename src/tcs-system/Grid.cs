namespace TinySystem;

/// 大きさの決まった盤。
/// `x` は右へ、`y` は下へ数える。
partial class Grid<T>
{
    int width = 0;
    int height = 0;
    // Row by row.
    List<T> cells = [];

    /// 全部のマスが `fill` の盤を作る。
    /// オブジェクトなら、どのマスも同じ 1 つを指す。
    /// 負の大きさと、マスの数が `int` に入らない大きさは bug である。
    [Initial]
    public static Grid<T> Make(int width, int height, T fill)
    {
        if (width < 0 || height < 0 || (long)width * height > int.MaxValue) throw new Exception($"a grid of {width} x {height}");
        return new Grid<T> { width = width, height = height, cells = Lists.Repeat(fill, width * height) };
    }

    /// 横のマスの数。
    public int Width() => width;
    /// 縦のマスの数。
    public int Height() => height;

    /// 盤の中か。
    public bool Has(int x, int y) => x >= 0 && x < width && y >= 0 && y < height;

    // grid[x, y] and grid[x, y] = value
    T Get(int x, int y) => cells[Place(x, y)];

    void Set(int x, int y, T value)
    {
        cells[Place(x, y)] = value;
    }

    // Without the test a wrong x would silently land in the next row.
    int Place(int x, int y) => Has(x, y) ? y * width + x : throw new Exception($"({x}, {y}) is outside a grid of {width} x {height}");
}
