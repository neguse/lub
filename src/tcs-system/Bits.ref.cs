namespace TinySystem;

// For files that hold numbers as bytes. A number that is not one (NaN) has many forms, and which one a calculation gives differs from machine to
// machine. So all of them have the same bits here.
static partial class Bits
{
    /// 小数の 32 ビット (IEEE 754)。
    /// `NaN` はいつも `0x7FC00000` になる。
    public static partial int OfFloat(float value);
    /// 32 ビットが表す小数。
    public static partial float ToFloat(int bits);
    /// 小数の 64 ビット (IEEE 754)。
    /// `NaN` はいつも `0x7FF8000000000000L` になる。
    public static partial long OfDouble(double value);
    /// 64 ビットが表す小数。
    public static partial double ToDouble(long bits);
}
