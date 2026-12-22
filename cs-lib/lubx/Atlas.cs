namespace Lubx;

using Lub;
using TinySystem;

/// `SpriteBatch` で描く画像。1 枚の中に、いくつもの sprite や文字を並べておける。
/// PNG の file (`FromPng`) か、画素の並び (`FromPixels`) から作る。
class Atlas
{
    /// texture の key。
    public required string Key;
    /// 宣言した texture。まだ読めていなければ null。
    public TextureRef? Texture = null;
    /// 画像の大きさ (px)。まだ読めていなければ 0。
    public int W = 0;
    public int H = 0;

    // The pixels come from the file, or from the list when there is one
    string path = "";
    List<byte>? pixels = null;
    int version = 0;
    TextureOptions options = new TextureOptions { };

    // The versions that atlases number themselves. They are below zero, so they are never one that a game gave.
    static int numbered = 0;

    /// PNG の file から作る。
    /// file を書き換えると、次の `Ensure` で読み直す。
    /// options が null なら、なめらかに拡大し、端の外は端の色。
    public static Atlas FromPng(string key, string path, TextureOptions? options = null) =>
        new Atlas { Key = key, path = path, options = options ?? Smooth() };

    /// 画素の並び (Rgba8、上の行から) から作る。
    /// version は中身の番号で、変わらない画像なら 1 のような定数。
    /// null なら Atlas が番号を付け、作るたびに GPU に送る。
    /// options が null なら、なめらかに拡大し、端の外は端の色。
    public static Atlas FromPixels(
        string key, int w, int h, List<byte> pixels, int? version = null, TextureOptions? options = null) =>
        new Atlas
        {
            Key = key,
            W = w,
            H = h,
            pixels = pixels,
            version = version ?? NextNumber(),
            options = options ?? Smooth(),
        };

    /// `FromPixels` の画素を取り替える。大きさは変えられない。
    /// 次の `Ensure` で GPU に送る。
    public void UpdatePixels(List<byte> pixels)
    {
        this.pixels = pixels;
        version = NextNumber();
    }

    /// 取り替えた画素を、まだ GPU に送っていないか。
    public bool Changed() => pixels != null && !(Texture is { } texture && texture.Version == version);

    /// texture を宣言する。
    /// file をまだ読めていなければ false。
    /// `SpriteBatch` は描く前に呼ぶ。
    public bool Ensure()
    {
        if (pixels is { } made)
        {
            Texture = Gfx.UseTexture(Key, W, H, GfxPixelFormat.Rgba8, made, version, options);
            return true;
        }
        var image = Png.Load(path);
        if (image.Pixels is not { } loaded) return false;
        W = image.Width;
        H = image.Height;
        Texture = Gfx.UseTexture(Key, W, H, image.Format, loaded, image.Version, options);
        return true;
    }

    static TextureOptions Smooth() => new TextureOptions { Filter = GfxFilter.Linear, Wrap = GfxWrap.Clamp };

    static int NextNumber()
    {
        numbered -= 1;
        return numbered;
    }
}
