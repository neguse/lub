namespace TinySystem;

// The algorithm is SplitMix64: its state is the seed plus a fixed odd number for each number given, and the 64 bits of the result are the state
// mixed by two multiplications and three shifts. Every seed is a good one, and all whole-number arithmetic wraps, so the numbers are the same
// wherever the program runs.

/// 乱数。
/// 同じ `Seed` と `Given` からは、どの動かし方でも、同じ数が同じ順に出る。
/// 数の作り方は SplitMix64 である。
class Random
{
    /// 並びを決める数。
    public required long Seed;
    /// いままでに出した数の個数。
    /// どのメソッドも、1 回呼べば 1 増える。
    /// 書き換えれば、そこから続く。
    public long Given = 0;

    /// 64 個のビット。
    /// どのビットも半分の割合で 1 になる。
    /// `Given` を 1 増やしてから、`z = Seed + Given * 0x9E3779B97F4A7C15` を作り、`z = (z ^ (z >>> 30)) * 0xBF58476D1CE4E5B9`、`z = (z ^ (z >>> 27)) * 0x94D049BB133111EB`、`z = z ^ (z >>> 31)` の順に混ぜる。
    /// 計算は 64 ビットで折り返す。
    public long NextBits()
    {
        // The three numbers are 0x9E3779B97F4A7C15, 0xBF58476D1CE4E5B9 and 0x94D049BB133111EB.
        Given += 1;
        var bits = Seed + Given * -7046029254386353131L;
        bits = (bits ^ (bits >>> 30)) * -4658895280553007687L;
        bits = (bits ^ (bits >>> 27)) * -7723592293110705685L;
        return bits ^ (bits >>> 31);
    }

    /// 0 以上 `below` 未満の整数。
    /// `below` が 0 なら 0 になる。
    /// 負の `below` は bug である。
    /// `(NextBits() >>> 32) * below` を、2 の 32 乗で割って切り捨てる。
    public int Next(int below)
    {
        if (below < 0) throw new Exception($"there is no number from 0 up to {below}");
        // The upper 32 bits as a fraction of `below`.
        return (int)(((NextBits() >>> 32) * below) >>> 32);
    }

    /// 0 以上 1 未満の小数。
    /// `NextBits() >>> 40` を、2 の 24 乗で割る。
    public float NextSingle() => (NextBits() >>> 40) / 16777216f;

    /// 0 以上 1 未満の小数。
    /// `NextBits() >>> 11` を、2 の 53 乗で割る。
    public double NextDouble() => (NextBits() >>> 11) / 9007199254740992.0;

    /// 並びの中の 1 つ。
    /// どれも同じ割合で出る。
    /// 空の並びでは bug である。
    /// `from[Next(from.Count)]` と同じである。
    public T Pick<T>(List<T> from) => from[Next(from.Count)];
}
