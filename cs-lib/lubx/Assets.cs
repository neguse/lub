namespace Lubx;

using Lub;

/// file を読んで、GPU や音の資源として宣言する。
/// 毎 frame 呼び、null の間 (まだ読めていない) は使うのを飛ばす。
/// file を書き換えると、次の frame から新しい中身になる。
static class Assets
{
    /// vertex と fragment の Slang の file から、shader を宣言する。
    public static ShaderRef? Shader(string key, string vsPath, string fsPath)
    {
        var vs = Io.LoadText(vsPath);
        var fs = Io.LoadText(fsPath);
        if (vs.Text is not { } vsText || fs.Text is not { } fsText) return null;
        return Gfx.UseShader(key, vsText, fsText, vs.Version * 31 + fs.Version);
    }

    /// 音の file (wav など) を宣言する。
    /// file が変わるまで、戻した sample を使い続ける。
    public static SoundRef? Wav(string key, string path)
    {
        var file = Io.LoadBytes(path);
        if (file.Data is not { } bytes) return null;
        return Audio.KeepSound(key, file.Version) ?? Declare(key, Audio.Decode(bytes), file.Version);
    }

    /// Ogg Vorbis の file を宣言する。
    /// file が変わるまで、戻した sample を使い続ける。
    public static SoundRef? Ogg(string key, string path)
    {
        var file = Io.LoadBytes(path);
        if (file.Data is not { } bytes) return null;
        return Audio.KeepSound(key, file.Version) ?? Declare(key, Vorbis.Decode(bytes), file.Version);
    }

    static SoundRef? Declare(string key, DecodedAudio? decoded, int version)
    {
        if (decoded is not { } audio) return null;
        return Audio.UseSound(key, audio.Samples, audio.Channels, audio.Rate, version);
    }

    /// pass で描き、shader で読む texture を宣言する。
    /// 作ったときの中身は全部 0 で、大きさや format を変えると作り直す。
    public static TextureRef RenderTarget(
        string key, int w, int h, GfxPixelFormat format,
        GfxFilter filter = GfxFilter.Linear, GfxWrap wrap = GfxWrap.Clamp) =>
        Gfx.UseTextureEmpty(key, w, h, format, new TextureOptions { Target = true, Filter = filter, Wrap = wrap });
}
