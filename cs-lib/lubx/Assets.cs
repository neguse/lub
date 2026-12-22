namespace Lubx;

using Lub;
using TinySystem;

/// file を読んで、GPU や音の資源として宣言する。
/// 毎 frame 呼び、null の間 (まだ読めていない) は使うのを飛ばす。
/// file を書き換えると、次の frame から新しい中身になる。
/// 読めない file は、path と理由をログに 1 度だけ出す。
static class Assets
{
    // The complaint of each file that can not be used now
    static Dictionary<string, string> told = [];

    /// vertex と fragment の Slang の file から、shader を宣言する。
    public static ShaderRef? Shader(string key, string vsPath, string fsPath)
    {
        var vs = Io.LoadText(vsPath);
        var fs = Io.LoadText(fsPath);
        Tell(vsPath, vs.Error);
        Tell(fsPath, fs.Error);
        if (vs.Text is not { } vsText || fs.Text is not { } fsText) return null;
        return Gfx.UseShader(key, vsText, fsText, vs.Version * 31 + fs.Version);
    }

    /// compute の Slang の file から、shader を宣言する。
    public static ShaderRef? ComputeShader(string key, string path)
    {
        var file = Io.LoadText(path);
        Tell(path, file.Error);
        return file.Text is { } text ? Gfx.UseComputeShader(key, text, file.Version) : null;
    }

    /// 音の file (wav など) を宣言する。
    /// file が変わるまで、戻した sample を使い続ける。
    public static SoundRef? Wav(string key, string path)
    {
        var file = Io.LoadBytes(path);
        var sound = file.Data is { } bytes
            ? Audio.KeepSound(key, file.Version) ?? Declare(key, Audio.Decode(bytes), file.Version)
            : null;
        return Checked(path, file, sound);
    }

    /// Ogg Vorbis の file を宣言する。
    /// file が変わるまで、戻した sample を使い続ける。
    public static SoundRef? Ogg(string key, string path)
    {
        var file = Io.LoadBytes(path);
        var sound = file.Data is { } bytes
            ? Audio.KeepSound(key, file.Version) ?? Declare(key, Vorbis.Decode(bytes), file.Version)
            : null;
        return Checked(path, file, sound);
    }

    static SoundRef? Declare(string key, DecodedAudio? decoded, int version) => decoded is { } audio
        ? Audio.UseSound(key, audio.Samples, audio.Channels, audio.Rate, version)
        : null;

    static SoundRef? Checked(string path, LoadedBytes file, SoundRef? sound)
    {
        Tell(path, file.Data != null && sound == null ? "it is no sound of this kind" : file.Error);
        return sound;
    }

    /// pass で描き、shader で読む texture を宣言する。
    /// 大きさや format を変えると、空に作り直す。
    public static TextureRef RenderTarget(
        string key, int w, int h, GfxPixelFormat format,
        GfxFilter filter = GfxFilter.Linear, GfxWrap wrap = GfxWrap.Clamp) =>
        Gfx.UseTextureEmpty(key, w, h, format, new TextureOptions { Target = true, Filter = filter, Wrap = wrap });

    /// file を使えない理由を、path と一緒にログに出す。
    /// error は `Io.LoadText` などの結果の Error で、null なら、file を使えることを表す。
    /// 毎 frame 呼べて、同じことは 1 度しか出さない。
    /// `Io` の関数は何も出さないので、無いと困る file を自分で読むゲームが使う。
    public static void Tell(string path, string? error)
    {
        if (error is not { } reason)
        {
            if (told.Count > 0) told.Remove(path);
            return;
        }
        if (told.GetOrNull(path) == reason) return;
        told[path] = reason;
        Console.WriteLine($"lubx: {path}: {reason}");
    }
}
