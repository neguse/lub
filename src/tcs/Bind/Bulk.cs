namespace Bind;

// How many values one is made of, itself too, and how deep they stand in each other. .NET runs no method that has a value of 64 KB, and the VM goes
// no deeper. Types: no fewer than the types that stand in it, itself too. With too many of them nobody counts the values.
record struct Bulk(int Count, int Depth, int Types)
{
    // As many values, and as many types. What stands for the T's can make more types than anybody would wait for.
    public const int Most = 4096;
    public const int Deepest = 100;
    // The fields of an object stand side by side, and so do all statics. No value takes more than 8 bytes for each that it is made of, so what holds as
    // many as 512 of the largest has room in the VM (MOST_SIZE in vm_read.c).
    public const int MostSideBySide = 512 * Most;
    public static readonly Bulk Alone = new Bulk(1, 1, 1);
    public static readonly Bulk TooMany = new Bulk(1, 1, Most + 1);

    // What such a type would do, or null when it is not too much.
    public string? TooMuch() =>
        Types > Most ? $"hold too much: more than {Most} types stand in its values"
        : Depth > Deepest ? $"have values more than {Deepest} deep in each other"
        : Count > Most ? $"hold too much: with those inside of its values it is more than {Most}"
        : null;

    // With the values of this one inside as well. It counts no further than to one too many.
    public Bulk With(Bulk inside) => this with { Count = Math.Min(Count + inside.Count, Most + 1), Depth = Math.Max(Depth, inside.Depth + 1) };
    public Bulk Or(Bulk other) => this with { Count = Math.Max(Count, other.Count), Depth = Math.Max(Depth, other.Depth) };
}
