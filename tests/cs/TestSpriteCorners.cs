// Where SpriteBatch and MeshText put a picture and a character, which part of the picture shows, and how they turn and tint it.
// Both ways in which SpriteBatch sends its sprites have to draw the same.
using Lub;
using Lubx;
using TinySystem;

class TestSpriteCorners : IGame
{
    const int Size = 8;
    // The color of the target before anything is drawn
    static readonly Color Ground = new Color(1, 0, 1);

    SpriteBatch instanced = new SpriteBatch { Key = "corners_instanced", LogicalW = Size, LogicalH = Size, Blend = null };
    SpriteBatch vertices = new SpriteBatch { Key = "corners_vertices", LogicalW = Size, LogicalH = Size, Blend = null, Instanced = false };
    Atlas atlas = new Atlas { Key = "corners_atlas", Options = new TextureOptions { Filter = GfxFilter.Nearest } };
    // A screen of 64 x 32, so that x and y have a scale of their own
    MeshText letters = new MeshText { Key = "corners_letters", Path = "data/fonts/MPLUS1p-subset.ttf", LogicalW = 64, LogicalH = 32 };
    int frame = 0;
    int seen = 0;

    public void Init()
    {
        // Red and green above blue and white
        atlas.SetPixels(2, 2, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255]);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (!letters.Ready()) return;
        frame++;
        Check.That(frame < 60, "a readback did not arrive");
        var first = BindingsTestUtil.Target("corners_first", Size, Size);
        var second = BindingsTestUtil.Target("corners_second", Size, Size);
        var text = BindingsTestUtil.Target("corners_text", 128, 64);
        Draw(instanced, first);
        Draw(vertices, second);
        Gfx.BeginPass(new PassOptions { Target = text, ClearColor = new Color(0, 0, 0) });
        letters.Char("L", 16, 16, 32, 0, new Color(0, 1, 0), true);
        letters.Char("L", 48, 16, 32, Math.PI / 2, new Color(0, 0, 1), true);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();
        if (frame == 1)
        {
            Gfx.RequestRead("first", first, 1);
            Gfx.RequestRead("second", second, 1);
            Gfx.RequestRead("text", text, 1);
        }
        if (Gfx.TakeRead("first") is { } one) Look("instanced", one);
        if (Gfx.TakeRead("second") is { } other) Look("vertices", other);
        if (Gfx.TakeRead("text") is { } written)
        {
            LookAtLetter("the letter", written, 0, 1, 1);
            LookAtLetter("the letter that is turned to the right", written, 64, 2, 3);
            seen++;
        }
        if (seen == 3) Check.Pass();
    }

    void Draw(SpriteBatch batch, TextureRef target)
    {
        var whole = new Rect(0, 0, 2, 2);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = Ground });
        batch.Begin();
        batch.Quad(atlas, whole, 0, 0, 2, 2);
        batch.Sprite(atlas, whole, 5, 1, 2, 2, Math.PI / 2);
        // Only the green pixel, in half of its light
        batch.Quad(atlas, new Rect(1, 0, 1, 1), 0, 4, 4, 1, new Color(0.5f, 0.5f, 0.5f));
        // So faint that it is not drawn
        batch.Quad(atlas, whole, 4, 4, 2, 2, new Color(1, 1, 1, 0.003f));
        batch.Flush();
        Gfx.EndPass();
    }

    void Look(string way, TextureRead read)
    {
        Is(way, read, 0, 0, 255, 0, 0);
        Is(way, read, 1, 0, 0, 255, 0);
        Is(way, read, 0, 1, 0, 0, 255);
        Is(way, read, 1, 1, 255, 255, 255);
        // A quarter to the right, the left side is the upper one
        Is(way, read, 4, 0, 0, 0, 255);
        Is(way, read, 5, 0, 255, 0, 0);
        Is(way, read, 4, 1, 255, 255, 255);
        Is(way, read, 5, 1, 0, 255, 0);
        for (var x = 0; x < 4; x++) Is(way, read, x, 4, 0, 128, 0);
        Is(way, read, 4, 4, 255, 0, 255);
        Is(way, read, 0, 5, 255, 0, 255);
        Is(way, read, 2, 0, 255, 0, 255);
        seen++;
    }

    static void Is(string way, TextureRead read, int x, int y, int r, int g, int b)
    {
        var at = y * read.Stride + x * 4;
        Check.That(BindingsTestUtil.Is(read.Pixels, at, r, g, b),
            $"{way}: pixel ({x}, {y}) is ({read.Pixels.At(at)}, {read.Pixels.At(at + 1)}, {read.Pixels.At(at + 2)}), want ({r}, {g}, {b})");
    }

    // An L has nothing in one of its quarters: above left is 0, above right 1, below left 2, below right 3.
    static void LookAtLetter(string what, TextureRead read, int left, int channel, int empty)
    {
        List<int> inked = [0, 0, 0, 0];
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var at = y * read.Stride + (left + x) * 4;
                if (read.Pixels.At(at + channel) < 128) continue;
                Check.That(read.Pixels.At(at) + read.Pixels.At(at + 1) + read.Pixels.At(at + 2) == read.Pixels.At(at + channel), $"{what} has another color in it");
                inked[(y < 32 ? 0 : 2) + (x < 32 ? 0 : 1)]++;
            }
        }
        for (var i = 0; i < inked.Count; i++)
            Check.That(inked[i] == 0 == (i == empty), $"{what} has {inked[i]} pixels in quarter {i}, and quarter {empty} is the empty one");
    }
}
