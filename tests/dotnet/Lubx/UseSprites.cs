using Lub;
using Lubx;

namespace UseLubx;

/// `Atlas`、`SpriteBatch`、`Text`、`MeshText`: 平らな絵。
class UseSprites
{
    const string FontPath = "fonts/MPLUS1p-subset.ttf";
    const int Side = 4;

    SpriteBatch batch = new SpriteBatch { Key = "use_batch", LogicalW = 640, LogicalH = 360 };
    SpriteBatch plain = new SpriteBatch { Key = "use_plain", LogicalW = 640, LogicalH = 360, Instanced = false };
    Atlas? picture = null;
    Atlas? board = null;
    MeshText title = new MeshText { Key = "use_title", TtfPath = FontPath, Version = 1, LogicalW = 640, LogicalH = 360 };
    Text? text = null;
    float time = 0;

    public void Init()
    {
        picture = Atlas.FromPng("use_picture", "small/picture.png");
        board = Atlas.FromPixels("use_board", Side, Side, Board(255), null, new TextureOptions { Filter = GfxFilter.Nearest });
    }

    static List<byte> Board(byte light)
    {
        List<byte> pixels = [];
        for (var i = 0; i < Side * Side; i++)
        {
            var value = (i + i / Side) % 2 == 0 ? light : (byte)40;
            pixels.Add(value);
            pixels.Add(value);
            pixels.Add(40);
            pixels.Add(255);
        }
        return pixels;
    }

    /// 描く前に、pass の外で呼ぶ。全部の file が読めたら true。
    public bool Prepare(float dt)
    {
        time += dt;
        batch.Ensure();
        if (text == null && Io.LoadBytes(FontPath).Data != null) text = Text.Make("use_text", FontPath, 24, 512);
        if (text is not { } letters || picture is not { } photo || board is not { } squares) return false;
        letters.Ensure();
        _ = squares.Ensure();
        Check.That(!squares.Changed(), "the board is on the GPU");
        squares.UpdatePixels(Board((byte)(int)(155 + 100 * Math.Sin(time * 4))));
        Check.That(squares.Changed(), "the new board is not yet");
        return photo.Ensure() && photo.W > 0 && photo.Texture != null;
    }

    /// 右半分に描く。pass の中で呼ぶ。
    public void Draw()
    {
        if (text is not { } letters || picture is not { } photo || board is not { } squares) return;
        Column(batch, letters, photo, squares, 330);
        batch.Flush();
        Column(plain, letters, photo, squares, 490);
        plain.Flush(Blends.Alpha);

        title.TextCentered("いろは", 160, 60, 56, new Color(1, 0.9f, 0.5f));
        title.Text("A V", 20, 340, 24);
        title.Glyph("い".CodeAt(0), 280, 325, 48, 0.4f, Color.White, true);
        title.Char("ろは", 200, 340, 30);
        Check.That(title.Width("いろ", 10) > title.Width("い", 10), "two characters are wider than one");
    }

    // The same on both sides, so that the two ways of a batch can be told apart by eye.
    static void Column(SpriteBatch into, Text letters, Atlas photo, Atlas squares, float x)
    {
        var whole = new Rect(0, 0, photo.W, photo.H);
        into.Begin();
        into.Rect(x, 10, 140, 340, new Color(0.15f, 0.16f, 0.22f));
        into.Disc(x + 70, 60, 40, new Color(0.9f, 0.5f, 0.2f));
        into.Quad(photo, whole, x + 10, 110, 50, 50);
        into.Sprite(photo, whole, x + 100, 135, 50, 50, 0.4f, new Color(1, 1, 1, 0.6f));
        into.Quad(squares, new Rect(0, 0, Side, Side), x + 10, 180, 48, 48);
        into.SpriteColor(squares, new Rect(0, 0, 2, 2), x + 100, 205, 40, 40, 0.8f, 0.6f, 0.6f, 1, 1, 1);
        letters.Draw(into, "AVいろ", x + 10, 270);
        into.Rect(x + 10, 276, letters.Width("AVいろ"), 2);
        letters.Draw(into, "AVいろ", x + 10, 270 + letters.LineHeight, new Color(1, 0.8f, 0.3f), 0.5f);
        var seven = "7".CodeAt(0);
        var pen = letters.DrawGlyph(into, seven, x + 90, 300);
        Check.Near(pen, letters.GlyphAdvance(seven), "DrawGlyph gives the advance");
        _ = letters.DrawGlyph(into, seven, x + 90 + pen, 300, Color.Hex(0x80C0FF));
        Check.That(letters.Ascent > 0 && letters.Descent < 0 && letters.Px == 24, "the sizes of the font");
        Check.Near(letters.Width("AV", 2), letters.Width("AV") * 2, "Width grows with the scale");
    }
}
