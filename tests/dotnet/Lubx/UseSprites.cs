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
    Atlas picture = new Atlas { Key = "use_picture", Path = "small/picture.png" };
    Atlas board = new Atlas { Key = "use_board", Options = new TextureOptions { Filter = GfxFilter.Nearest } };
    MeshText title = new MeshText { Key = "use_title", Path = FontPath, LogicalW = 640, LogicalH = 360 };
    Text text = new Text { Key = "use_text", Path = FontPath, Px = 24, AtlasSize = 512 };
    float time = 0;

    public void Init()
    {
        board.SetPixels(Side, Side, Board(255));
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
        text.Ensure();
        board.Ensure();
        Check.That(!board.Changed(), "the board is on the GPU");
        var area = new Rect(10, 20, 4, 2);
        Check.That(area.Contains(new Vec2(10, 21.5f)) && !area.Contains(new Vec2(14, 21)) && !area.Contains(new Vec2(12, 19)), "what is in a Rect");
        board.SetPixels(Side, Side, Board((byte)(int)(155 + 100 * Math.Sin(time * 4))));
        Check.That(board.Changed(), "the new board is not yet");
        return text.Ready() && title.Ready() && picture.Ready() && picture.W > 0 && picture.Texture != null;
    }

    /// 右半分に描く。pass の中で呼ぶ。
    public void Draw()
    {
        Column(batch, 330);
        batch.Flush();
        Column(plain, 490);
        plain.Flush();

        title.TextCentered("いろは", 160, 60, 56, new Color(1, 0.9f, 0.5f));
        title.Text("A V", 20, 340, 24);
        title.Glyph("い".CodeAt(0), 280, 325, 48, 0.4f, Color.White, true);
        title.Char("ろは", 200, 340, 30);
        Check.That(title.Width("いろ", 10) > title.Width("い", 10), "two characters are wider than one");
    }

    // The same on both sides, so that the two ways of a batch can be told apart by eye.
    void Column(SpriteBatch into, float x)
    {
        var whole = new Rect(0, 0, picture.W, picture.H);
        into.Begin();
        into.Rect(x, 10, 140, 340, new Color(0.15f, 0.16f, 0.22f));
        into.Disc(x + 70, 60, 40, new Color(0.9f, 0.5f, 0.2f));
        into.Quad(picture, whole, x + 10, 110, 50, 50);
        into.Sprite(picture, whole, x + 100, 135, 50, 50, 0.4f, new Color(1, 1, 1, 0.6f));
        into.Quad(board, new Rect(0, 0, Side, Side), x + 10, 180, 48, 48);
        into.SpriteFacing(board, new Rect(0, 0, 2, 2), x + 100, 205, 40, 40, new Vec2(0.8f, 0.6f), new Color(0.6f, 1, 1));
        text.Draw(into, "AVいろ", x + 10, 270);
        into.Rect(x + 10, 276, text.Width("AVいろ"), 2);
        text.Draw(into, "AVいろ", x + 10, 270 + text.LineHeight(), new Color(1, 0.8f, 0.3f), 0.5f);
        var seven = "7".CodeAt(0);
        text.DrawGlyph(into, seven, x + 90, 300);
        text.DrawGlyph(into, seven, x + 90 + text.GlyphAdvance(seven), 300, Color.Hex(0x80C0FF));
        Check.That(text.Ascent() > 0 && text.Descent() < 0 && text.Px == 24, "the sizes of the font");
        Check.Near(text.Width("AV", 2), text.Width("AV") * 2, "Width grows with the scale");
        Check.Near(text.Width("A鬱V"), text.Width("AV"), "a character that the font does not have is skipped");
    }
}
