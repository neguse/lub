namespace Lub;

using TinySystem;

/// 色。どの部品も 0 から 1 で、A が 1 なら不透明。
[Initial]
record struct Color(float R, float G, float B, float A = 1)
{
    public static readonly Color White = new Color(1, 1, 1);
    public static readonly Color Black = new Color(0, 0, 0);
    /// 透明な黒。
    public static readonly Color Clear = new Color(0, 0, 0, 0);

    /// `0xRRGGBB` の色。
    public static Color Hex(int rgb, float a = 1) =>
        new Color(((rgb >> 16) & 0xFF) / 255.0f, ((rgb >> 8) & 0xFF) / 255.0f, (rgb & 0xFF) / 255.0f, a);

    /// t が 0 なら自分、1 なら b。
    public Color Lerp(Color b, float t) =>
        new Color(R + (b.R - R) * t, G + (b.G - G) * t, B + (b.B - B) * t, A + (b.A - A) * t);
}
