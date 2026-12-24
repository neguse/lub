// Checks that reasserting a Lubx.Atlas keeps the version, and that it is recreated after a sweep.
using Lub;
using Lubx;

class TestAtlas : IGame
{
    const int sweepFrames = 2;

    int frame = 0;
    Atlas atlas = new Atlas { Key = "atlas" };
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
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (frame == 1)
        {
            Check.That(!atlas.Ready() && atlas.Texture == null, "an atlas without an image is not ready");
            atlas.SetPixels(2, 2, Pixels());
            Check.That(atlas.Changed(), "the image is not on the GPU yet");
            firstVersion = Declared();
            Check.That(!atlas.Changed() && atlas.Ready(), "the image is on the GPU");
        }
        else if (frame == 2)
        {
            Check.That(Declared() == firstVersion, "reassertion must keep the version");
        }
        else if (frame == 3 + sweepFrames + 1)
        {
            // KeepBuffer would be an error if the texture was still there
            Check.That(Gfx.KeepBuffer("atlas", 0) == null, "unused atlas must be swept");
            Check.That(Declared() == firstVersion, "swept atlas must be recreated");
            Check.That(Gfx.KeepTexture("atlas", firstVersion) != null, "swept atlas must be declared");
        }
        else if (frame == 3 + sweepFrames + 2)
        {
            atlas.SetPixels(2, 2, Pixels());
            Check.That(Declared() != firstVersion, "new pixels must have a new version");
            Check.Pass();
        }
    }

    // The version of the texture that the atlas declares
    int Declared()
    {
        atlas.Ensure();
        return atlas.Texture is { } texture ? texture.Version : throw new Exception("no texture");
    }
}
