// What the calls in the game of TestArguments go to.
enum Animal { Bird, Bat }

record struct Dot(float X, float Y)
{
    public static readonly Dot Middle = new Dot(1, 1);
}

class Figure
{
    public required Dot At;
    public Animal Kind = Animal.Bat;
    public float Size = 1;
}

static class Board
{
    /// Puts something on the board.
    /// at is its middle, in meters.
    /// The size tells how wide it is.
    public static void Put(Animal kind, Dot at, float size = 1) { }
    public static void Draw(Figure figure) { }
    public static int Count(int from, int to) => to - from;
    public static void Clear() { }
}
