// The error from passing a ref to a swept resource includes the key and the number of unused frames.
using Lub;

class TestResourceSweptMessage : IGame
{
    const int Sweep = 2;

    int frame = 0;
    TextureRef? stale = null;

    public void Init()
    {
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = Sweep });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
        {
            stale = Gfx.UseTextureEmpty("swept_rt", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
            Check.That(stale != null, "the render target must be declared");
            return;
        }
        // Stop declaring so that it is swept
        if (frame < Sweep + 4)
            return;
        if (frame > Sweep + 4)
        {
            Check.Pass();
            return;
        }
        Check.Error("swept target", "texture 'swept_rt' was swept (not used for ");
        Gfx.BeginPass(new PassOptions { Target = stale, ClearColor = new Color(0, 0, 0) });
    }
}
