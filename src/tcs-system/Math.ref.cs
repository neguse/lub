namespace TinySystem;

// The result has the kind of number that `a + b` would have. Everything from Sin down is for float only, and the VM, C and .NET agree on every
// bit of it.
static partial class Math
{
    public const float PI = 3.14159265f;

    public static partial int Abs(int x);
    public static partial long Abs(long x);
    public static partial float Abs(float x);
    public static partial double Abs(double x);

    /// -1, 0 or 1.
    public static partial int Sign(int x);
    public static partial int Sign(long x);
    public static partial int Sign(float x);
    public static partial int Sign(double x);

    public static partial int Min(int a, int b);
    public static partial long Min(long a, long b);
    public static partial float Min(float a, float b);
    public static partial double Min(double a, double b);

    public static partial int Max(int a, int b);
    public static partial long Max(long a, long b);
    public static partial float Max(float a, float b);
    public static partial double Max(double a, double b);

    /// The number between `low` and `high` that is nearest to x. `low` where the two are the wrong way round.
    public static partial int Clamp(int x, int low, int high);
    public static partial long Clamp(long x, long low, long high);
    public static partial float Clamp(float x, float low, float high);
    public static partial double Clamp(double x, double low, double high);

    public static partial float Sqrt(float x);
    public static partial double Sqrt(double x);

    /// The next whole number below, above, and the nearest one. A number in the middle goes to the even one.
    public static partial float Floor(float x);
    public static partial double Floor(double x);
    public static partial float Ceiling(float x);
    public static partial double Ceiling(double x);
    public static partial float Round(float x);
    public static partial double Round(double x);

    public static partial float Sin(float x);
    public static partial float Cos(float x);
    public static partial float Tan(float x);
    public static partial float Atan2(float y, float x);
    public static partial float Pow(float x, float y);
    public static partial float Exp(float x);
    /// The natural one.
    public static partial float Log(float x);
}
