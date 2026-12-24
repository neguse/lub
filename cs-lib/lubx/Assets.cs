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
    // The version of each file that Wav or Ogg could not read. It is tried again when the file has changed
    static Dictionary<string, int> notWav = [];
    static Dictionary<string, int> notOgg = [];

    /// vertex と fragment の Slang の file から、shader を宣言する。
    public static ShaderRef? Shader(string key, string vsPath, string fsPath)
    {
        var vs = Io.LoadText(vsPath);
        var fs = Io.LoadText(fsPath);
        Tell(vsPath, vs.Error);
        Tell(fsPath, fs.Error);
        if (vs.Text is not { } vsText || fs.Text is not { } fsText) return null;
        return Gfx.UseShader(key, vsText, fsText);
    }

    /// compute の Slang の file から、shader を宣言する。
    public static ShaderRef? ComputeShader(string key, string path)
    {
        var file = Io.LoadText(path);
        Tell(path, file.Error);
        return file.Text is { } text ? Gfx.UseComputeShader(key, text) : null;
    }

    /// 音の file (wav など) を宣言する。
    /// file が変わるまで、戻した sample を使い続ける。
    public static SoundRef? Wav(string key, string path)
    {
        var file = Io.LoadBytes(path);
        SoundRef? sound = null;
        if (file.Data is { } bytes)
        {
            sound = Audio.KeepSound(key, file.Version);
            if (sound == null && notWav.GetOrNull(path) != file.Version)
                sound = Declare(key, Audio.Decode(bytes), file.Version);
        }
        return Checked(path, file, sound, notWav);
    }

    /// Ogg Vorbis の file を、`Vorbis.UseSound` で宣言する。
    /// 長い曲でも、ゲームを止めずに、宣言した frame から鳴らせる。
    /// file が変わるまで、作った sample を使い続ける。
    public static SoundRef? Ogg(string key, string path)
    {
        var file = Io.LoadBytes(path);
        SoundRef? sound = null;
        if (file.Data is { } bytes)
        {
            sound = Audio.KeepSound(key, file.Version);
            if (sound == null && notOgg.GetOrNull(path) != file.Version)
                sound = Vorbis.UseSound(key, bytes, file.Version);
        }
        return Checked(path, file, sound, notOgg);
    }

    static SoundRef? Declare(string key, DecodedAudio? decoded, int version) => decoded is { } audio
        ? Audio.UseSound(key, audio.Samples, audio.Channels, audio.Rate, version)
        : null;

    static SoundRef? Checked(string path, LoadedBytes file, SoundRef? sound, Dictionary<string, int> unread)
    {
        var isUnread = file.Data != null && sound == null;
        if (isUnread) unread[path] = file.Version;
        Tell(path, isUnread ? "it is no sound of this kind" : file.Error);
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
