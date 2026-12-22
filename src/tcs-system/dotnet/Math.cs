// Not TinyC#: on .NET this file stands for the numbers that the tcs runtime has in C.
namespace TinySystem;

using TinyInside;

static partial class Math
{
    public static partial float Abs(float x) => System.MathF.Abs(x);
    public static partial double Abs(double x) => System.Math.Abs(x);
    public static partial int Min(int a, int b) => System.Math.Min(a, b);
    public static partial long Min(long a, long b) => System.Math.Min(a, b);
    public static partial float Min(float a, float b) => System.MathF.Min(a, b);
    public static partial double Min(double a, double b) => System.Math.Min(a, b);
    public static partial int Max(int a, int b) => System.Math.Max(a, b);
    public static partial long Max(long a, long b) => System.Math.Max(a, b);
    public static partial float Max(float a, float b) => System.MathF.Max(a, b);
    public static partial double Max(double a, double b) => System.Math.Max(a, b);
    public static partial float Sqrt(float x) => System.MathF.Sqrt(x);
    public static partial double Sqrt(double x) => System.Math.Sqrt(x);
    public static partial float Floor(float x) => System.MathF.Floor(x);
    public static partial double Floor(double x) => System.Math.Floor(x);
    public static partial float Ceiling(float x) => System.MathF.Ceiling(x);
    public static partial double Ceiling(double x) => System.Math.Ceiling(x);
    public static partial float Round(float x) => System.MathF.Round(x);
    public static partial double Round(double x) => System.Math.Round(x);

    // What .NET takes from the system differs from machine to machine, so these are the same algorithms as in C.
    public static partial float Sin(float x) => TcsMath.Sin(x);
    public static partial float Cos(float x) => TcsMath.Cos(x);
    public static partial float Tan(float x) => TcsMath.Tan(x);
    public static partial float Atan2(float y, float x) => TcsMath.Atan2(y, x);
    public static partial float Pow(float x, float y) => y == 2.0f ? x * x : TcsMath.Pow(x, y);
    public static partial float Exp(float x) => TcsMath.Exp(x);
    public static partial float Log(float x) => TcsMath.Log(x);
}
