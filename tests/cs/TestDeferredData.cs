// The "data is not read if the version is the same" rule of Use* and Keep*.
// Use* with a version that matches does not read the data.
// Keep* returns null without changing anything if there is no resource with that version (not created, already swept, or a different version).
using Lub;

class TestDeferredData : IGame
{
    int step = 0;
    int waited = 0;

    static readonly List<float> data = [1.0f, 2.0f, 3.0f, 4.0f];

    static void Buffers()
    {
        var b1 = Gfx.UseBuffer("dd_buf", data, 1);
        Check.That(b1.Version == 1, "use_buffer: first declaration");
        var b3 = Gfx.KeepBuffer("dd_buf", 1);
        Check.That(b3 != null, "keep_buffer: a matching version must be there");
        Check.That(Gfx.KeepBuffer("dd_buf", 2) == null, "keep_buffer: another version must be absent");
        Check.That(Gfx.KeepBuffer("dd_buf_new", 1) == null, "keep_buffer: a new key must be absent");
        // A key that exists as a buffer could not become a texture
        List<byte> px = [0, 0, 0, 255];
        _ = Gfx.UseTexture("dd_buf_new", 1, 1, GfxPixelFormat.Rgba8, px, 1, new TextureOptions { });
        var keptOrNull = Gfx.KeepBuffer("dd_buf", 1);
        Check.That(keptOrNull is { } kept && kept.Version == 1, "keep_buffer: an absent declaration must not change the stored version");
    }

    static void BuffersAfter()
    {
        // Pass data when raising the version
        var b4 = Gfx.UseBuffer("dd_buf", data, 2);
        Check.That(b4.Version == 2, "use_buffer: version bump with data");

        var i1 = Gfx.UseIndices("dd_ints", [0, 1, 2], 1);
        Check.That(i1.Version == 1, "use_indices: first declaration");
        var i3 = Gfx.KeepBuffer("dd_ints", 1);
        Check.That(i3 != null, "keep_buffer indices: a matching version must be there");
        Check.That(Gfx.KeepBuffer("dd_ints", 2) == null, "keep_buffer indices: another version must be absent");
        Check.That(Gfx.KeepBuffer("dd_ints_new", 1) == null, "keep_buffer indices: a new key must be absent");

        var i2 = Gfx.UseIndices("dd_ints", [0, 1, 2], 1);
        Check.That(i2 == i1, "use_indices: matching version with data");
    }

    static void Textures()
    {
        List<byte> px = [255, 0, 0, 255];
        var t1 = Gfx.UseTexture("dd_tex", 1, 1, GfxPixelFormat.Rgba8, px, 1, new TextureOptions { });
        Check.That(t1.Version == 1, "use_texture: first declaration");
        var t3 = Gfx.KeepTexture("dd_tex", 1);
        Check.That(t3 != null, "keep_texture: a matching version must be there");

        var rt = Gfx.UseTextureEmpty("dd_rt", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Check.That(rt.Version == 0 && Gfx.KeepTexture("dd_rt", 1) == null, "use_texture_empty: an empty texture has no version");
        Check.That(Gfx.KeepTexture("dd_tex", 2) == null, "keep_texture: another version must be absent");
        Check.That(Gfx.KeepTexture("dd_tex_new", 1) == null, "keep_texture: a new key must be absent");
        Check.That(Gfx.KeepTexture("dd_tex", 1) == t1, "keep_texture: an absent declaration must not change the stored version");
    }

    static void Sounds()
    {
        List<float> pcm = [];
        for (int i = 1; i <= 64; i++)
            pcm.Add(Math.Sin(i * 0.1f) * 0.5f);
        var s1 = Audio.UseSound("dd_snd", pcm, 1, 48000, 1);
        Check.That(Audio.KeepSound("dd_snd", 1) == s1, "keep_sound: a matching version must be there");
        Check.That(Audio.KeepSound("dd_snd", 2) == null, "keep_sound: another version must be absent");
        Check.That(Audio.KeepSound("dd_snd_new", 1) == null, "keep_sound: a new key must be absent");
        Check.That(Audio.KeepSound("dd_snd", 1) == s1, "keep_sound: an absent declaration must not change the stored version");
    }

    // Stay at the same stage until the saved file can be read (fail if the limit is exceeded)
    void Wait(int stage)
    {
        step = stage;
        waited++;
        Check.That(waited < 300, "saved files did not become readable");
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var s = step;
        step++;
        if (s == 0)
        {
            Buffers();
        }
        else if (s == 1)
        {
            BuffersAfter();
            Textures();
            // When the key is used for a different kind, it is a kind error, with data and without
            Check.Error("keep_buffer over texture key", "is a texture");
            _ = Gfx.KeepBuffer("dd_tex", 1);
        }
        else if (s == 2)
        {
            Check.Error("use_buffer over texture key", "different kind");
            _ = Gfx.UseBuffer("dd_tex", [1.0f], 1);
        }
        else if (s == 3)
        {
            Check.Error("keep_texture over buffer key", "is a buffer");
            _ = Gfx.KeepTexture("dd_buf", 1);
        }
        else if (s == 4)
        {
            Check.Error("use_texture over buffer key", "different kind");
            List<byte> pixels = [0, 0, 0, 0];
            _ = Gfx.UseTexture("dd_buf", 1, 1, GfxPixelFormat.Rgba8, pixels, 1, new TextureOptions { });
        }
        else if (s == 5)
        {
            Sounds();
        }
        else if (s == 6)
        {
            // The samples of Audio.UseSound may be the bytes of a file.
            // aligned.bin has a length that is a multiple of 4 (f32 PCM); misaligned.bin has a length that is not a multiple of 4
            _ = Io.SaveText(".lub/dd_aligned.bin", "abcdabcdabcdabcd");
            _ = Io.SaveText(".lub/dd_misaligned.bin", "RIFFx");
        }
        else if (s == 7)
        {
            var alignedOrNull = Io.LoadBytes(".lub/dd_aligned.bin").Data;
            var misOrNull = Io.LoadBytes(".lub/dd_misaligned.bin").Data;
            if (alignedOrNull is not { } aligned || misOrNull is not { } mis)
            {
                Wait(7);
                return;
            }
            var b1 = Audio.UseSound("dd_bytes", aligned, 1, 48000, 1);
            Check.That(Audio.KeepSound("dd_bytes", 1) == b1, "keep_sound of bytes: a matching version must be there");
            // Even when the bytes of the original file (length not a multiple of 4) are passed, they are not read while the version matches
            Check.That(Audio.UseSound("dd_bytes", mis, 1, 48000, 1) == b1, "use_sound of bytes: matching version must not check the length of data");
            Check.That(Audio.KeepSound("dd_bytes", 2) == null, "keep_sound of bytes: another version must be absent");
            Check.That(Audio.KeepSound("dd_bytes_new", 1) == null, "keep_sound of bytes: a new key must be absent");
        }
        else if (s == 8)
        {
            if (Io.LoadBytes(".lub/dd_misaligned.bin").Data is not { } mis)
            {
                Wait(8);
                return;
            }
            Check.Error("misaligned bytes with another version", "not a list of f32");
            _ = Audio.UseSound("dd_bytes", mis, 1, 48000, 2);
        }
        else
        {
            if (Io.LoadBytes(".lub/dd_aligned.bin").Data is not { } aligned)
            {
                Wait(9);
                return;
            }
            _ = Audio.UseSound("dd_bytes", aligned, 1, 48000, 2);
            Check.That(Audio.KeepSound("dd_bytes", 2) != null, "use_sound of bytes: version bump with data");
            Check.Pass();
        }
    }
}
