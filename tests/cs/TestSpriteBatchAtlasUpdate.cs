// If the pixels of an atlas change between Begin and Flush of a SpriteBatch, every Quad of that atlas draws with the changed pixels.
// (Text adds glyphs to the atlas while drawing, so the added glyphs can be drawn even if glyphs were drawn earlier in the same batch)
using Lub;
using Lubx;

class TestSpriteBatchAtlasUpdate : IGame
{
    int frame = 0;
    // A 2 x 1 transparent atlas
    List<byte> pixels = Lists.Repeat((byte)0, 2 * 4);
    Atlas? atlasMade = null;
    SpriteBatch batch = new SpriteBatch { Key = "sb_update", LogicalW = 4, LogicalH = 2 };

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
        });
        atlasMade = Atlas.FromPixels("sb_update_atlas", 2, 1, pixels);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (atlasMade is not { } atlas) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        var rt = Gfx.UseTextureEmpty("sb_update_rt", 4, 2, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        if (frame == 1)
        {
            // After drawing the left pixel of the atlas (transparent) on the left, make the right pixel white and draw on the right
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
            batch.Begin();
            batch.Quad(atlas, new Rect(0, 0, 1, 1), 0, 0, 2, 2);
            for (int i = 4; i < 8; i++)
                pixels[i] = 255;
            atlas.UpdatePixels(pixels);
            batch.Quad(atlas, new Rect(1, 0, 1, 1), 2, 0, 2, 2);
            batch.Flush();
            Gfx.EndPass();
            Gfx.RequestRead("sb_update_rb", rt, 1);
        }
        if (Gfx.TakeRead("sb_update_rb") is { } read)
        {
            var at = 1 * read.Stride + 3 * 4;
            Check.That(read.Pixels.At(at) == 255 && read.Pixels.At(at + 1) == 255 && read.Pixels.At(at + 2) == 255,
                $"the quad drawn after UpdatePixels is {read.Pixels.At(at)},{read.Pixels.At(at + 1)},{read.Pixels.At(at + 2)}, want white");
            Check.Pass();
            return;
        }
        Check.That(frame < 10, "the readback did not arrive");
    }
}
