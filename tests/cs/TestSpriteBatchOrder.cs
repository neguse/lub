// The per-atlas draws of a SpriteBatch stack in the order in which each atlas first appeared after Begin.
// The order of the atlases that appeared first in the previous frame is not carried over.
using Lub;
using Lubx;

class TestSpriteBatchOrder : IGame
{
    int frame = 0;
    Atlas? redMade = null;
    Atlas? blueMade = null;
    SpriteBatch batch = new SpriteBatch { Key = "sb_order", LogicalW = 4, LogicalH = 4 };

    static Atlas Solid(string key, int r, int g, int b)
    {
        return Atlas.FromPixels(key, 1, 1, [(byte)r, (byte)g, (byte)b, 255]);
    }

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
        });
        redMade = Solid("sb_order_red", 255, 0, 0);
        blueMade = Solid("sb_order_blue", 0, 0, 255);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (redMade is not { } red || blueMade is not { } blue) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        var rt = Gfx.UseTextureEmpty("sb_order_rt", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var one = new Rect(0, 0, 1, 1);
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        batch.Begin();
        if (frame == 1)
        {
            // Frame that draws only blue
            batch.Quad(blue, one, 0, 0, 4, 4);
        }
        else if (frame == 2)
        {
            // Red over the whole screen, and blue in the middle on top of it
            batch.Quad(red, one, 0, 0, 4, 4);
            batch.Quad(blue, one, 1, 1, 2, 2);
        }
        batch.Flush();
        Gfx.EndPass();
        if (frame == 2) Gfx.RequestRead("sb_order_rb", rt, 2);
        if (Gfx.TakeRead("sb_order_rb") is { } read)
        {
            var center = 2 * read.Stride + 2 * 4;
            var corner = 0;
            Check.That(read.Pixels.At(corner) == 255 && read.Pixels.At(corner + 2) == 0,
                $"the corner is {read.Pixels.At(corner)},{read.Pixels.At(corner + 1)},{read.Pixels.At(corner + 2)}, want red");
            Check.That(read.Pixels.At(center) == 0 && read.Pixels.At(center + 2) == 255,
                $"the center is {read.Pixels.At(center)},{read.Pixels.At(center + 1)},{read.Pixels.At(center + 2)}, want blue (drawn after red in this frame)");
            Check.Pass();
            return;
        }
        Check.That(frame < 10, "the readback did not arrive");
    }
}
