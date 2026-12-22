// Board that shows image and sound files. Images are pasted as is; sounds are drawn as waveforms and played once when shown.
using Lub;
using Lubx;

namespace LiderCore;

class AssetView
{
    const int RowH = 26;
    const int Pad = 8;
    const int PxW = 640;
    const int PxH = 400;
    public const float W = PanelView.BaseW * 0.6f;
    public const float H = W * PxH / PxW;
    const float R = Space.R - 0.2f;
    const int Bars = PxW - Pad * 2;
    const string TextureKey = "lider_asset_image";
    const string SoundKey = "lider_asset_sound";

    SpriteBatch batch = new SpriteBatch { Key = "lider_asset", LogicalW = PxW, LogicalH = PxH };
    DeclareGap gap = new DeclareGap { };
    TextureRef? board = null;
    TextureRef? image = null;
    int imageW = 0;
    int imageH = 0;
    string path = "";
    string drawn = "";
    List<float>? peaks = null;
    // Size or length, or a note that it could not be read
    public string Info = "";
    public bool Played = false;

    public static bool IsAsset(string name)
    {
        return IsImage(name) || IsSound(name);
    }

    static bool IsImage(string name)
    {
        return name.EndsWith(".png") || name.EndsWith(".jpg") || name.EndsWith(".jpeg");
    }

    static bool IsSound(string name)
    {
        return name.EndsWith(".wav") || name.EndsWith(".ogg") || name.EndsWith(".mp3");
    }

    // Reads the file to show and redraws the board (call every frame outside the pass to the display, so the declaration of what was read does not lapse)
    public void Prepare(string shown, string title, MonoText text)
    {
        if (shown != path)
        {
            path = shown;
            image = null;
            peaks = null;
            Info = "";
            Played = false;
        }
        if (path == "")
            return;
        if (IsImage(path))
            LoadImage();
        else
            LoadSound();
        _ = batch.Ensure();
        text.Glyphs.Ensure();
        board = Assets.RenderTarget("lider_asset", PxW * text.Density, PxH * text.Density, GfxPixelFormat.Rgba8);
        if (gap.Lapsed())
            drawn = "";
        // TODO(tcs): a long text with values in it: is a list of its parts the best way to write it?
        // TODO(tcs): give this list a name: [ … ] needs a place with a type
        var key = [
            path,
            "\n",
            Info,
            "\n",
            $"{text.Version}",
            "\n",
            $"{text.Density}",
            "\n",
            $"{peaks != null}",
        ].Join("");
        if (board == null || key == drawn)
            return;
        drawn = key;
        Gfx.BeginPass(new PassOptions { Target = board, ClearColor = new Color(0, 0, 0, 0) });
        batch.Begin();
        // SpriteBatch draws in the order atlases are first used, so fill before the text
        batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        text.Draw(batch, $"{title}  {Info}", Pad * 2, Pad, Theme.Ink, 0, PxW - Pad);
        if (peaks is { } p)
        {
            var mid = RowH + (PxH - RowH) * 0.5f;
            var scale = (PxH - RowH - Pad * 2) * 0.5f;
            for (var i = 0; i < p.Count; i++)
            {
                var h = Math.Max(1, p[i] * scale);
                batch.Rect(Pad + i, mid - h, 1, h * 2, Theme.Accent);
            }
        }
        batch.Flush();
        Gfx.EndPass();
    }

    void LoadImage()
    {
        var image2 = Png.Load(path);
        var bytes = image2.Pixels;
        if (image2.Status == IoStatus.Error)
        {
            Info = "読めません";
            return;
        }
        if (bytes == null && image == null)
            return;
        imageW = image2.Width;
        imageH = image2.Height;
        Info = $"{image2.Width} x {image2.Height}";
        // TODO(tcs): nothing shows that bytes is there
        image = Gfx.UseTexture(TextureKey, image2.Width, image2.Height, image2.Format, bytes ?? throw new Exception("no bytes"), image2.Version,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
    }

    void LoadSound()
    {
        var file = Io.LoadBytes(path);
        if (file.Status == IoStatus.Error)
            Info = "読めません";
        if (file.Data is not { } bytes)
            return;
        var snd = Audio.KeepSound(SoundKey, file.Version);
        if (snd == null || peaks == null)
        {
            Bytes? pcmOrNull = null;
            var channels = 0;
            var rate = 0;
            if (path.EndsWith(".ogg"))
                {
                    var decodedOrNull = Vorbis.Decode(bytes);
                    pcmOrNull = decodedOrNull is { } decoded ? decoded.Samples : null;
                    channels = decodedOrNull is { } d ? d.Channels : 0;
                    rate = decodedOrNull is { } decodedNow ? decodedNow.Rate : 0;
                }
            else
                {
                    var decoded2OrNull = Audio.Decode(bytes);
                    pcmOrNull = decoded2OrNull is { } decoded2 ? decoded2.Samples : null;
                    channels = decoded2OrNull is { } d ? d.Channels : 0;
                    rate = decoded2OrNull is { } decoded2Now ? decoded2Now.Rate : 0;
                }
            if (pcmOrNull is not { } pcm)
            {
                Info = "読めません";
                return;
            }
            peaks = Peaks(pcm);
            var centi = (int)Math.Round(pcm.Count * 25.0f / channels / rate);
            Info = $"{centi / 100}.{(centi % 100 < 10 ? "0" : "")}{centi % 100} 秒";
            snd = Audio.UseSound(SoundKey, pcm, channels, rate, file.Version);
        }
        if (snd is int sound && !Played)
        {
            Played = true;
            Audio.Play(sound);
        }
    }

    // Per-segment magnitude of an f32 sequence (0 to 1)
    static List<float> Peaks(Bytes pcm)
    {
        var Probes = 8;
        var result = Lists.Repeat(0.0f, Bars);
        var samples = pcm.Count / 4;
        for (var bar = 0; bar < Bars; bar++)
            for (var probe = 0; probe < Probes; probe++)
            {
                var at = (int)((bar + (float)probe / Probes) / Bars * samples) * 4;
                if (at + 3 < pcm.Count)
                    result[bar] = Math.Max(result[bar], Magnitude(pcm, at));
            }
        return result;
    }

    // Absolute value of a little endian f32
    static float Magnitude(Bytes b, int at)
    {
        var exponent = ((b.At(at + 3) & 0x7F) << 1) | (b.At(at + 2) >> 7);
        if (exponent == 0)
            return 0;
        var mantissa = 1 + (b.At(at + 2) & 0x7F) / 128.0f;
        return Math.Min(1, mantissa * Math.Pow(2, exponent - 127));
    }

    // Drawn with the middle of the top edge at cylinder (angle, top)
    public void Draw(Mat4 vp, float angle, float top, float scale)
    {
        if (path == "" || board is not { } b)
            return;
        var k = R / Space.R;
        var h = H * scale;
        Theme.Plate(vp, Theme.Surface, angle, (top - h * 0.5f) * k, R + 0.003f, W * scale * k, h * k);
        Quad3d.Curved(vp, b, new Color(1, 1, 1), angle, (top - h * 0.5f) * k, R, W * scale * k, h * k, 0, 1);
        if (image is not { } imageNow || imageW == 0 || imageH == 0)
            return;
        // Fit into the area below the text, keeping the aspect ratio
        var areaW = W * scale * (PxW - Pad * 2) / PxW;
        var areaH = h * (PxH - RowH - Pad * 2) / PxH;
        var fit = Math.Min(areaW / imageW, areaH / imageH);
        var center = top - h * (RowH + (PxH - RowH) * 0.5f) / PxH;
        Quad3d.Curved(vp, imageNow, new Color(1, 1, 1), angle, center * k, R - 0.01f, imageW * fit * k, imageH * fit * k, 0, 1);
    }
}
