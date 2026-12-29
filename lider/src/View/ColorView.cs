// The picture of a color that is picked: a square (richer to the right, brighter upwards), a band of the hues, and one that goes out if the color has an alpha.
// Above them, on the right, the color as it is, and beside it the one that it was if that is another.
using Lub;
using Lubx;

namespace LiderCore;

class ColorView
{
    public const float H = 184;
    const float Top = 32;
    const float ShadeH = 142;
    const float BandW = 18;

    static PixelRect SquareOf(PixelRect at, Shades shades) =>
        HandleView.RectOf(at.X + 10, at.Y + Top, HandleView.BoardW - 20 - (HasAlpha(shades) ? 2 : 1) * 30, ShadeH);

    // Band nth of the picture: the hues, and what goes out
    static PixelRect BandOf(PixelRect at, Shades shades, int nth)
    {
        var square = SquareOf(at, shades);
        return HandleView.RectOf(square.X + square.W + 12 + nth * 30, square.Y, BandW, ShadeH);
    }

    // Whether the color is written with an alpha, as `1, 0, 0, 0.5f`
    static bool HasAlpha(Shades shades) => shades.First.SplitBy(",").Count == 4;

    public static void Place(List<Spot> spots, PixelRect at, Shades shades)
    {
        if (shades.Text() != shades.First)
            spots.Add(new Spot(SpotKind.Before, 0, HandleView.RectOf(at.X + HandleView.BoardW - 90, at.Y + 4, 40, 24)));
        spots.Add(new Spot(SpotKind.Square, 0, SquareOf(at, shades)));
        for (var i = 0; i < (HasAlpha(shades) ? 2 : 1); i++)
        {
            var band = BandOf(at, shades, i);
            // It is narrow, so a little beside it counts too
            spots.Add(new Spot(i == 0 ? SpotKind.Hue : SpotKind.Alpha, 0, HandleView.RectOf(band.X - 4, band.Y, band.W + 8, band.H)));
        }
    }

    // Outside of the pass to the display
    public void Ensure()
    {
        if (ramps.W == 0)
            FillRamps();
        _ = ramps.Ready();
    }

    public void Draw(SpriteBatch batch, PixelRect at, Shades shades)
    {
        var square = SquareOf(at, shades);
        var pure = Shades.Mixed(shades.Hue, 1, 1);
        // What shines is shown as bright as the display can
        var shown = Dimmed(shades.Now, shades.Gain) with { A = 1 };
        Swatch(batch, at.X + HandleView.BoardW - 46, at.Y + 8, Dimmed(shades.Now, shades.Gain));
        if (shades.Text() != shades.First)
            Swatch(batch, at.X + HandleView.BoardW - 88, at.Y + 8, Dimmed(shades.FirstColor, Shades.Of(shades.First, shades.FirstColor).Gain));

        batch.Rect(square.X, square.Y, square.W, square.H, pure);
        Ramp(batch, 0, square, Color.White);
        Ramp(batch, 1, square, Color.Black);
        Mark(batch, square.X + shades.Rich * square.W, square.Y + (1 - shades.Bright) * square.H, shown);

        var hues = BandOf(at, shades, 0);
        Ramp(batch, 2, hues, Color.White);
        Mark(batch, hues.X + BandW * 0.5f, hues.Y + shades.Hue * hues.H, pure);
        if (!HasAlpha(shades))
            return;
        var alphas = BandOf(at, shades, 1);
        Checks(batch, alphas);
        Ramp(batch, 3, alphas, shown);
        Mark(batch, alphas.X + BandW * 0.5f, alphas.Y + (1 - Math.Clamp(shades.Now.A, 0, 1)) * alphas.H, shown);
    }

    static Color Dimmed(Color c, float gain) => new Color(c.R / gain, c.G / gain, c.B / gain, c.A);

    static void Swatch(SpriteBatch batch, float x, float y, Color c)
    {
        batch.Rect(x - 1, y - 1, 38, 18, new Color(1, 1, 1, 0.25f));
        batch.Rect(x, y, 36, 16, new Color(0.06f, 0.075f, 0.15f));
        if (c.A < 1)
            Checks(batch, HandleView.RectOf(x, y, 36, 16));
        batch.Rect(x, y, 36, 16, c);
    }

    // What lies behind a color that lets something through
    static void Checks(SpriteBatch batch, PixelRect at)
    {
        batch.Rect(at.X, at.Y, at.W, at.H, new Color(0.42f, 0.42f, 0.42f));
        for (var row = 0; row * 6 < at.H; row++)
            for (var column = row % 2; column * 6 < at.W; column += 2)
                batch.Rect(at.X + column * 6, at.Y + row * 6, Math.Min(6, at.W - column * 6), Math.Min(6, at.H - row * 6), new Color(0.62f, 0.62f, 0.62f));
    }

    static void Mark(SpriteBatch batch, float x, float y, Color c)
    {
        batch.Disc(x, y, 8.5f, new Color(0, 0, 0, 0.55f));
        batch.Disc(x, y, 7.5f, Color.White);
        batch.Disc(x, y, 5.5f, c);
    }

    // Four shades side by side: white that goes out to the right, what comes in downwards, the hues downwards, what goes out downwards
    Atlas ramps = new Atlas { Key = "lider_ramps" };
    const int RampPx = 64;

    void Ramp(SpriteBatch batch, int nth, PixelRect at, Color tint)
    {
        batch.Quad(ramps, new Rect(nth * (RampPx + 2) + 1, 1, RampPx, RampPx), at.X, at.Y, at.W, at.H, tint);
    }

    void FillRamps()
    {
        List<byte> pixels = [];
        for (var y = 0; y < RampPx + 2; y++)
            for (var x = 0; x < (RampPx + 2) * 4; x++)
            {
                // The px around each shade repeat its edge
                var right = Math.Clamp((x % (RampPx + 2) - 1) / (RampPx - 1.0f), 0, 1);
                var down = Math.Clamp((y - 1) / (RampPx - 1.0f), 0, 1);
                var c = (x / (RampPx + 2)) switch
                {
                    0 => new Color(1, 1, 1, 1 - right),
                    1 => new Color(1, 1, 1, down),
                    2 => Shades.Mixed(Math.Min(0.9999f, down), 1, 1),
                    _ => new Color(1, 1, 1, 1 - down),
                };
                List<float> parts = [c.R, c.G, c.B, c.A];
                foreach (var part in parts)
                    pixels.Add((byte)(int)Math.Round(part * 255));
            }
        ramps.SetPixels((RampPx + 2) * 4, RampPx + 2, pixels);
    }
}
