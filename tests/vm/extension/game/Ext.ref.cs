// The C of these is in ext.c.
record struct Pair(int Id, string Name);

static partial class Ext
{
    public static partial int Add(int a, int b);
    public static partial string? Greet(string name);
    public static partial List<Pair> Pairs(int count);
    public static partial string RealPath(string path);
}
