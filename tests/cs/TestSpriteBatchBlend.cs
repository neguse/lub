// How a SpriteBatch puts a sprite over what the target already has.
// As it starts it mixes by the alpha of the sprite. With Additive both add up, and with null the sprite replaces what was there.
using Lub;
using Lubx;
using TinySystem;

class TestSpriteBatchBlend : IGame
{
    int frame = 0;
    SpriteBatch mixed = new SpriteBatch { Key = "sb_blend_mixed", LogicalW = 3, LogicalH = 1 };
    SpriteBatch added = new SpriteBatch { Key = "sb_blend_added", LogicalW = 3, LogicalH = 1, Blend = Blends.Additive };
    SpriteBatch replaced = new SpriteBatch { Key = "sb_blend_replaced", LogicalW = 3, LogicalH = 1, Blend = null };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        var rt = Gfx.UseTextureEmpty("sb_blend_rt", 3, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        // Half transparent blue on red, one pixel for each batch
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(1, 0, 0) });
        Put(mixed, 0);
        Put(added, 1);
        Put(replaced, 2);
        Gfx.EndPass();
        if (frame == 1) Gfx.RequestRead("sb_blend_rb", rt, 1);
        if (Gfx.TakeRead("sb_blend_rb") is { } read)
        {
            Look(read, 0, 128, 128);
            Look(read, 1, 255, 255);
            Look(read, 2, 0, 255);
            Check.Pass();
            return;
        }
        Check.That(frame < 10, "the readback did not arrive");
    }

    static void Put(SpriteBatch batch, int x)
    {
        batch.Begin();
        batch.Rect(x, 0, 1, 1, new Color(0, 0, 1, 0.5f));
        batch.Flush();
    }

    static void Look(TextureRead read, int x, int red, int blue)
    {
        var r = (int)read.Pixels.At(x * 4);
        var b = (int)read.Pixels.At(x * 4 + 2);
        Check.That(Math.Abs(r - red) <= 1 && Math.Abs(b - blue) <= 1, $"pixel {x} is red {r}, blue {b}, want {red}, {blue}");
    }
}
