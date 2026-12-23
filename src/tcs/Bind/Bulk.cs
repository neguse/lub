namespace Bind;

// How many values one is made of, itself too, and how deep they stand in each other. .NET runs no method that has a value of 64 KB, and the VM goes
// no deeper. HasTooMany: whether more types stand in it than may be.
record struct Bulk(int Count, int Depth, bool HasTooMany)
{
    public const int Most = 4096;
    public const int Deepest = 100;
    public static readonly Bulk Alone = new Bulk(1, 1, false);

    public bool IsTooMuch() => Count > Most || Depth > Deepest || HasTooMany;

    // With this one inside as well. It counts no further than to one too many.
    public Bulk With(Bulk inside) => new Bulk(Math.Min(Count + inside.Count, Most + 1), Math.Max(Depth, inside.Depth + 1), HasTooMany || inside.HasTooMany);
    public Bulk Or(Bulk other) => new Bulk(Math.Max(Count, other.Count), Math.Max(Depth, other.Depth), HasTooMany || other.HasTooMany);
}
