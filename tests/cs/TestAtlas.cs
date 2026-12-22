// Checks that reasserting a Lubx.Atlas keeps the version, and that it is recreated after a sweep.
using Lub;
using Lubx;

class TestAtlas : IGame
{
    const int sweepFrames = 2;

    int frame = 0;
    Atlas? dynamicAtlas = null;
    Atlas? fixedAtlas = null;
    int firstVersion = 0;

    static List<byte> Pixels()
    {
        List<byte> px = [];
        for (int i = 0; i < 2 * 2 * 4; i++)
            px.Add(255);
        return px;
    }

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
            ResourceSweepAfterFrames = sweepFrames,
        });
        dynamicAtlas = Atlas.FromPixels("atlas_dynamic", 2, 2, Pixels());
        fixedAtlas = Atlas.FromPixels("atlas_fixed", 2, 2, Pixels(), 7);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        if (dynamicAtlas is not { } d || fixedAtlas is not { } f) return;

        if (frame == 1)
        {
            Check.That(d.Ensure() && f.Ensure(), "first ensure must upload");
            var texture = d.Texture ?? throw new Exception("no texture");
            firstVersion = texture.Version;
        }
        else if (frame == 2)
        {
            Check.That(d.Ensure(), "reassertion must succeed");
            var texture = d.Texture ?? throw new Exception("no texture");
            Check.That(texture.Version == firstVersion, "reassertion must keep the version");
            Check.That(f.Ensure(), "constant version must succeed");
        }
        else if (frame == 3 + sweepFrames + 1)
        {
            // KeepBuffer would be an error if the texture was still there
            Check.That(Gfx.KeepBuffer("atlas_dynamic", 0) == null, "unused atlas must be swept");
            Check.That(d.Ensure(), "swept atlas must be recreated");
            Check.That(Gfx.KeepTexture("atlas_dynamic", firstVersion) != null, "swept atlas must be declared");
        }
        else if (frame == 3 + sweepFrames + 2)
        {
            d.UpdatePixels(Pixels());
            _ = d.Ensure();
            var texture = d.Texture ?? throw new Exception("no texture");
            Check.That(texture.Version != firstVersion, "update_pixels must issue a new version");
            Check.Pass();
        }
    }
}
