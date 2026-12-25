// Width / Height of App.Config become the rendering size (Gfx.Size).
// Specifies a portrait size and checks the aspect ratio (on high-DPI backends the pixel count is an integer multiple of the specified size).
using Lub;

class TestWindowSize : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 360,
            Height = 640,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var (w, h) = Gfx.Size();
        Check.That(w >= 360 && w * 640 == h * 360,
            $"test_window_size: Gfx.Size {w}x{h}, want the 360x640 aspect");
        Check.Pass();
    }
}
