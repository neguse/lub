namespace TinySystem;

// Numbers by chance, with nothing hidden: the seed it began with and how many numbers it has given are fields. A snapshot holds both,
// and a copy with the same two fields gives the same numbers from there on.
// The algorithm is SplitMix64: its state is the seed plus a fixed odd number for each number given, and the 64 bits of the result are
// the state mixed by two multiplications and three shifts. Every seed is a good one, and all whole-number arithmetic wraps, so the
// numbers are the same wherever the program runs.
class Random
{
    public required long Seed;
    public long Given = 0;

    // 64 bits, each as likely set as not. The three numbers are 0x9E3779B97F4A7C15, 0xBF58476D1CE4E5B9 and 0x94D049BB133111EB.
    public long NextBits()
    {
        Given += 1;
        var bits = Seed + Given * -7046029254386353131L;
        bits = (bits ^ (bits >>> 30)) * -4658895280553007687L;
        bits = (bits ^ (bits >>> 27)) * -7723592293110705685L;
        return bits ^ (bits >>> 31);
    }

    // A whole number from 0 up to, but not reaching, `below`.
    public int Next(int below)
    {
        if (below <= 0) throw new Exception($"there is no number from 0 up to {below}");
        // The upper 32 bits as a fraction of `below`.
        return (int)(((NextBits() >>> 32) * below) >>> 32);
    }

    // From 0 up to, but not reaching, 1. Every result is a multiple of 1 / 16777216, which a float holds exactly.
    public float NextSingle() => (NextBits() >>> 40) / 16777216f;

    // The same in steps of 1 / 9007199254740992.
    public double NextDouble() => (NextBits() >>> 11) / 9007199254740992.0;

    // One of the items, each as likely as the others.
    public T Pick<T>(List<T> from) => from[Next(from.Count)];
}
