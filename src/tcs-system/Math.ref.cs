namespace TinySystem;

// The result has the kind of number that `a + b` would have.
// Everything from Sin down is for float only, and the VM, C and .NET agree on every bit of it.
[Initial]
static partial class Math
{
    /// 円周率。
    public const float PI = 3.14159265f;

    public static partial float Abs(float x);
    public static partial double Abs(double x);

    /// 小さいほう。
    /// どちらかが `NaN` なら `NaN`。
    /// `-0` は `0` より小さい。
    public static partial int Min(int a, int b);
    public static partial long Min(long a, long b);
    public static partial float Min(float a, float b);
    public static partial double Min(double a, double b);

    /// 大きいほう。
    /// どちらかが `NaN` なら `NaN`。
    /// `-0` は `0` より小さい。
    public static partial int Max(int a, int b);
    public static partial long Max(long a, long b);
    public static partial float Max(float a, float b);
    public static partial double Max(double a, double b);

    /// 平方根。
    /// 負の数なら `NaN`。
    public static partial float Sqrt(float x);
    public static partial double Sqrt(double x);

    /// `x` 以下で最も大きい整数。
    public static partial float Floor(float x);
    public static partial double Floor(double x);
    /// `x` 以上で最も小さい整数。
    /// -1 と 0 の間の数は `-0` になる。
    public static partial float Ceiling(float x);
    public static partial double Ceiling(double x);
    /// `x` に最も近い整数。
    /// ちょうど真ん中なら偶数のほうになる。
    /// 負の数が 0 になるときは `-0` である。
    public static partial float Round(float x);
    public static partial double Round(double x);

    /// サイン。
    /// 角度はラジアンで渡す。
    public static partial float Sin(float x);
    /// コサイン。
    /// 角度はラジアンで渡す。
    public static partial float Cos(float x);
    /// タンジェント。
    /// 角度はラジアンで渡す。
    public static partial float Tan(float x);
    /// 点 (`x`, `y`) の向き。
    /// `-PI` から `PI` までのラジアンになる。
    public static partial float Atan2(float y, float x);
    /// `x` の `y` 乗。
    public static partial float Pow(float x, float y);
    /// 自然対数の底の `x` 乗。
    public static partial float Exp(float x);
    /// 自然対数。
    /// 0 なら `-Infinity`、負の数なら `NaN`。
    public static partial float Log(float x);
}
