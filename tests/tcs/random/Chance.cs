namespace RandomTests;

// The numbers behind a program. They follow from the seed alone (SplitMix64), so a seed names its program on every machine.
sealed class Chance(long seed)
{
    ulong state = (ulong)seed * 0x9E3779B97F4A7C15 + 1;

    ulong Bits()
    {
        state += 0x9E3779B97F4A7C15;
        var bits = state;
        bits = (bits ^ (bits >> 30)) * 0xBF58476D1CE4E5B9;
        bits = (bits ^ (bits >> 27)) * 0x94D049BB133111EB;
        return bits ^ (bits >> 31);
    }

    public int Below(int count) => (int)(Bits() % (ulong)count);

    // Both ends count.
    public int From(int low, int high) => low + Below(high - low + 1);

    public bool Is(double share) => Bits() / (double)ulong.MaxValue < share;

    public long Long() => (long)Bits();

    public T Pick<T>(IReadOnlyList<T> all) => all[Below(all.Count)];

    public List<T> Mixed<T>(IEnumerable<T> all)
    {
        List<T> mixed = [.. all];
        for (var i = mixed.Count - 1; i > 0; i--)
        {
            var other = Below(i + 1);
            (mixed[i], mixed[other]) = (mixed[other], mixed[i]);
        }
        return mixed;
    }

    // The number of one of the weights.
    public int Weighted(IReadOnlyList<double> weights)
    {
        var left = Bits() / (double)ulong.MaxValue * weights.Sum();
        for (var i = 0; i < weights.Count; i++)
        {
            left -= weights[i];
            if (left < 0) return i;
        }
        return weights.Count - 1;
    }
}
