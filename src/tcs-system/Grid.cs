namespace TinySystem;

// A board of fixed size, x to the right and y down, kept row by row.
partial class Grid<T>
{
    public int Width = 0;
    public int Height = 0;
    List<T> cells = [];

    public static Grid<T> Make(int width, int height, T fill) =>
        new Grid<T> { Width = width, Height = height, cells = Lists.Repeat(fill, width * height) };

    public bool Has(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

    // grid[x, y] and grid[x, y] = value
    T Get(int x, int y) => cells[Place(x, y)];

    void Set(int x, int y, T value)
    {
        cells[Place(x, y)] = value;
    }

    // Without the test a wrong x would silently land in the next row.
    int Place(int x, int y) => Has(x, y) ? y * Width + x : throw new Exception($"({x}, {y}) is outside a grid of {Width} x {Height}");
}
