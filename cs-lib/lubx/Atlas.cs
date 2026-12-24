namespace Lubx;

using Lub;
using TinySystem;

/// `SpriteBatch` で描く画像。1 枚の中に、いくつもの sprite や文字を並べておける。
///
/// ```
/// Atlas sheet = new Atlas { Key = "sheet", Path = "data/sheet.png" };
/// ```
///
/// 画像は PNG の file を読むか、`SetPixels` で渡す。
/// 画像が来るまでは何も描かない。file を書き換えると、次の frame から新しい画像になる。
class Atlas
{
    /// texture の key。
    public required string Key;
    /// PNG の file。`SetPixels` で渡すなら null。
    public string? Path = null;
    /// 初めは、なめらかに拡大し、端の外は端の色。
    public TextureOptions Options = new TextureOptions { Filter = GfxFilter.Linear, Wrap = GfxWrap.Clamp };

    /// 宣言した texture。`Ensure` が決め、画像が来るまでは null。
    public TextureRef? Texture = null;
    /// 画像の大きさ (px)。`Ensure` が決め、画像が来るまでは 0。
    public int W = 0;
    public int H = 0;

    List<byte>? pixels = null;
    int version = 0;

    // Counts what was given to all atlases, so two atlases with the same key never share a number
    static int given = 0;

    /// 画像を、画素の並び (Rgba8、上の行から) で渡す。
    /// `Path` の file は読まなくなる。
    public void SetPixels(int w, int h, List<byte> pixels)
    {
        given++;
        W = w;
        H = h;
        this.pixels = pixels;
        version = given;
    }

    /// 渡した画素を、まだ GPU に送っていないか。
    public bool Changed() => pixels != null && !(Texture is { } texture && texture.Version == version);

    /// 画像が来たか。
    public bool Ready()
    {
        Ensure();
        return Texture != null;
    }

    /// texture を宣言する。
    /// `SpriteBatch` は描く前に呼ぶ。
    /// 描かない frame が続くときに呼んでおくと、次に描く frame で GPU に送り直さない。
    public void Ensure()
    {
        if (pixels is { } made)
        {
            Texture = Gfx.UseTexture(Key, W, H, GfxPixelFormat.Rgba8, made, version, Options);
            return;
        }
        if (Path is not { } path) return;
        var image = Png.Load(path);
        Assets.Tell(path, image.Error);
        if (image.Pixels is not { } loaded)
        {
            Texture = null;
            return;
        }
        W = image.Width;
        H = image.Height;
        Texture = Gfx.UseTexture(Key, W, H, image.Format, loaded, image.Version, Options);
    }
}
