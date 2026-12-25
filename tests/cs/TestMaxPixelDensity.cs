// ConfigOptions.MaxPixelDensity: with 1, the picture has as many px as the window has units of its coordinates, from the call of App.Config on.
// Without it the picture has the px of the display. With the word dense, those have to be more: the runner knows that the display is so (the iOS simulator).
using Lub;

class TestMaxPixelDensity : IGame
{
    int width = 0;
    int height = 0;

    public void Init()
    {
        var (allW, allH) = Gfx.Size();
        App.Config(new ConfigOptions { MaxPixelDensity = 1 });
        var (w, h) = Gfx.Size();
        width = w;
        height = h;
        // Each side is rounded to whole px, and with a notch the picture begins and ends at a rounded place
        var density = (float)allW / w;
        Check.That(density >= 1 && Math.Abs(allH - h * density) <= 2 * density, $"{allW}x{allH} px became {w}x{h}");
        Check.That(density > 1 || !Words.Has("dense"), $"the display has {allW}x{allH} px, and no more with MaxPixelDensity = 1");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var (w, h) = Gfx.Size();
        Check.That(w == width && h == height, $"Gfx.Size {w}x{h} in Frame, {width}x{height} behind App.Config");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Check.Pass();
    }
}
