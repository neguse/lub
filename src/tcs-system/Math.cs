namespace TinySystem;

// These can be used wrongly, so they are written here and stop here.
static partial class Math
{
    /// 絶対値。
    /// 最も小さい整数には絶対値がなく、bug である。
    public static int Abs(int x) => x >= 0 ? x : x == int.MinValue ? throw new Exception($"{x} has no absolute value in an int") : -x;
    public static long Abs(long x) => x >= 0 ? x : x == long.MinValue ? throw new Exception($"{x} has no absolute value in a long") : -x;

    /// 負なら -1、0 なら 0、正なら 1。
    /// `NaN` は bug である。
    public static int Sign(int x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static int Sign(long x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static int Sign(float x) => x < 0 ? -1 : x > 0 ? 1 : x == 0 ? 0 : throw new Exception("NaN has no sign");
    public static int Sign(double x) => x < 0 ? -1 : x > 0 ? 1 : x == 0 ? 0 : throw new Exception("NaN has no sign");

    /// `low` から `high` までの数のうち、`x` に最も近いもの。
    /// `x` がその中か端なら、`x` そのもの (`-0` も) になる。
    /// `low` が `high` より大きければ bug である。
    /// `x` が `NaN` なら `NaN`。
    /// `low` か `high` が `NaN` なら、その側では抑えない。
    public static int Clamp(int x, int low, int high) => low > high ? throw new Exception($"there is no number from {low} to {high}") : x < low ? low : x > high ? high : x;
    public static long Clamp(long x, long low, long high) => low > high ? throw new Exception($"there is no number from {low} to {high}") : x < low ? low : x > high ? high : x;
    public static float Clamp(float x, float low, float high) => low > high ? throw new Exception($"there is no number from {low} to {high}") : x < low ? low : x > high ? high : x;
    public static double Clamp(double x, double low, double high) => low > high ? throw new Exception($"there is no number from {low} to {high}") : x < low ? low : x > high ? high : x;
}
