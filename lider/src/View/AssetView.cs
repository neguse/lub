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
    // Samples looked at for one bar
    const int Probes = 8;
    const string TextureKey = "lider_asset_image";
    const string SoundKey = "lider_asset_sound";

    SpriteBatch batch = new SpriteBatch { Key = "lider_asset", LogicalW = PxW, LogicalH = PxH };
    TextureRef? board = null;
    TextureRef? image = null;
    int imageW = 0;
    int imageH = 0;
    string path = "";
    // What is drawn on which texture (lub gives an empty new one after the declaration lapsed)
    string drawn = "";
    TextureRef? drawnOn = null;
    List<float>? peaks = null;
    // The version of the file that is no sound. Decoding is slow, also when it fails, so each contents are tried once
    int unread = 0;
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
            unread = 0;
            Info = "";
            Played = false;
        }
        if (path == "")
            return;
        if (IsImage(path))
            LoadImage();
        else
            LoadSound();
        batch.Ensure();
        text.Glyphs.Ensure();
        board = Assets.RenderTarget("lider_asset", PxW * text.Density, PxH * text.Density, GfxPixelFormat.Rgba8);
        var key = $"{path}\n{Info}\n{text.Version}\n{text.Density}\n{peaks != null}";
        if (board == null || (key == drawn && board == drawnOn))
            return;
        drawn = key;
        drawnOn = board;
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
        var loaded = Png.Load(path);
        if (loaded.Status == IoStatus.Error)
        {
            Info = "読めません";
            return;
        }
        if (loaded.Pixels is not { } pixels)
            return;
        imageW = loaded.Width;
        imageH = loaded.Height;
        Info = $"{imageW} x {imageH}";
        image = Gfx.UseTexture(TextureKey, imageW, imageH, loaded.Format, pixels, loaded.Version, new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
    }

    void LoadSound()
    {
        var file = Io.LoadBytes(path);
        if (file.Status == IoStatus.Error)
            Info = "読めません";
        if (file.Data is not { } bytes || file.Version == unread)
            return;
        var kept = Audio.KeepSound(SoundKey, file.Version);
        if (kept == null || peaks == null)
        {
            if ((path.EndsWith(".ogg") ? Vorbis.Decode(bytes) : Audio.Decode(bytes)) is not { } decoded)
            {
                unread = file.Version;
                Info = "読めません";
                return;
            }
            peaks = Peaks(decoded.Samples);
            var centi = (int)Math.Round(decoded.Samples.Count * 25.0f / decoded.Channels / decoded.Rate);
            Info = $"{centi / 100}.{(centi % 100 < 10 ? "0" : "")}{centi % 100} 秒";
            kept = Audio.UseSound(SoundKey, decoded.Samples, decoded.Channels, decoded.Rate, file.Version);
        }
        if (kept is { } sound && !Played)
        {
            Played = true;
            Audio.Play(sound);
        }
    }

    // Per-segment magnitude of an f32 sequence (0 to 1)
    static List<float> Peaks(Bytes pcm)
    {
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
    public void Draw(Canvas on, float angle, float top, float scale)
    {
        if (path == "" || board is not { } b)
            return;
        var k = R / Space.R;
        var h = H * scale;
        Theme.Plate(on, Theme.Surface, angle, (top - h * 0.5f) * k, R + 0.003f, W * scale * k, h * k);
        Quad3d.Curved(on, b, new Color(1, 1, 1), angle, (top - h * 0.5f) * k, R, W * scale * k, h * k, 0, 1);
        if (image is not { } picture || imageW == 0 || imageH == 0)
            return;
        // Fit into the area below the text, keeping the aspect ratio
        var areaW = W * scale * (PxW - Pad * 2) / PxW;
        var areaH = h * (PxH - RowH - Pad * 2) / PxH;
        var fit = Math.Min(areaW / imageW, areaH / imageH);
        var center = top - h * (RowH + (PxH - RowH) * 0.5f) / PxH;
        Quad3d.Curved(on, picture, new Color(1, 1, 1), angle, center * k, R - 0.01f, imageW * fit * k, imageH * fit * k, 0, 1);
    }
}
