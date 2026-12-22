// A small game that uses each part of the engine once: a triangle, a sprite, text, sound and input.
// Arrows move the sprite, Space plays the sound, Escape quits.
using Lub;

record struct Corner(Vec2 At, Vec2 Pad, Color Color);
record struct QuadCorner(Vec2 At, Vec2 Uv);
record struct Letter(int Code, GlyphBitmap Bitmap);

class Small : IGame
{
    const int FontPx = 32;

    List<Letter> letters = [];
    Vec2 at = new Vec2(480, 120);
    float angle = 0;
    int frames = 0;
    int played = 0;
    int sounds = 0;
    string words = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
        words = App.Args().Join(" ");
    }

    public void Frame(float dt)
    {
        frames += 1;
        angle += dt;
        if (Input.KeyDown(Key.Left)) at = at with { X = at.X - 120 * dt };
        if (Input.KeyDown(Key.Right)) at = at with { X = at.X + 120 * dt };
        if (Input.KeyPressed(Key.Escape)) App.Quit(3);
        foreach (var e in Input.Events()) Console.WriteLine(Name(e));

        var beep = Audio.KeepSound("beep", 1) ?? Audio.UseSound("beep", Beep(), 1, 48000, 1);
        if (frames == 1 || Input.KeyPressed(Key.Space))
        {
            played += 1;
            Audio.Play(beep, volume: 0.2f);
            if (Audio.Info().Voices > 0) sounds += 1;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.15f) });
        Triangle();
        var image = Png.Load("data/picture.png");
        if (image.Pixels is { } pixels)
        {
            var picture = Gfx.UseTexture("picture", image.Width, image.Height, image.Format, pixels, image.Version,
                new TextureOptions { Filter = GfxFilter.Nearest });
            Quad(picture, new Rect(at.X, at.Y, 96, 96), Color.White, onlyAlpha: false);
        }
        Text($"Lub on .NET, played {played}", 24, 320);
        if (words != "") Text(words, 24, 48);
        Gfx.EndPass();

        if (App.Quitting()) Console.WriteLine($"last frame {frames}, played {played}, sounds {sounds}");
    }

    static string Name(InputEvent e) => e switch
    {
        KeyDownEvent down => $"down {down.Key}, types {down.Typed}",
        KeyUpEvent up => $"up {up.Key}",
        MouseDownEvent down => $"button {down.Button} down at {down.Position.X} {down.Position.Y}",
        MouseUpEvent up => $"button {up.Button} up",
        MouseMoveEvent move => $"mouse at {move.Position.X} {move.Position.Y}",
        MouseWheelEvent wheel => $"wheel {wheel.Delta.Y}",
        WindowResizeEvent size => $"window {size.Width} {size.Height}",
    };

    void Triangle()
    {
        var loaded = Io.LoadText("data/triangle.slang");
        if (loaded.Text is not { } source) return;
        var shader = Gfx.UseShader("turning", source, source, loaded.Version);
        List<Corner> corners =
        [
            new Corner(new Vec2(-0.5f, -0.5f), Vec2.Zero, new Color(1, 0.2f, 0.2f)),
            new Corner(new Vec2(0.5f, -0.5f), Vec2.Zero, new Color(0.2f, 1, 0.2f)),
            new Corner(new Vec2(0, 0.6f), Vec2.Zero, new Color(0.2f, 0.4f, 1)),
        ];
        Gfx.Draw(shader, 3, [new Binding("corners", Gfx.UseBuffer("triangle", corners, 1)), new Binding("angle", angle)],
            new DrawOptions { Cull = GfxCull.None });
    }

    void Text(string text, float x, float y)
    {
        if (Io.LoadBytes("fonts/MPLUS1p-subset.ttf").Data is not { } font) return;
        foreach (var character in text.Chars())
        {
            var code = character.CodeAt(0);
            if (Glyph(font, code) is not { } glyph) continue;
            if (glyph.Width > 0)
            {
                var picture = Gfx.UseTexture($"glyph/{code}", glyph.Width, glyph.Height, GfxPixelFormat.R8, glyph.Coverage, 1,
                    new TextureOptions { Wrap = GfxWrap.Clamp });
                Quad(picture, new Rect(x + glyph.OffsetX, y + glyph.OffsetY, glyph.Width, glyph.Height), Color.White, onlyAlpha: true);
            }
            x += glyph.Advance;
        }
    }

    GlyphBitmap? Glyph(Bytes font, int code)
    {
        foreach (var letter in letters) if (letter.Code == code) return letter.Bitmap;
        if (Font.Glyph(font, code, FontPx) is not { } glyph) return null;
        letters.Add(new Letter(code, glyph));
        return glyph;
    }

    void Quad(TextureRef picture, Rect r, Color tint, bool onlyAlpha)
    {
        var loaded = Io.LoadText("data/quad.slang");
        if (loaded.Text is not { } source) return;
        var (w, h) = Gfx.Size();
        List<QuadCorner> corners =
        [
            new QuadCorner(new Vec2(r.X, r.Y), new Vec2(0, 0)), new QuadCorner(new Vec2(r.X + r.W, r.Y), new Vec2(1, 0)),
            new QuadCorner(new Vec2(r.X, r.Y + r.H), new Vec2(0, 1)), new QuadCorner(new Vec2(r.X + r.W, r.Y + r.H), new Vec2(1, 1)),
        ];
        Gfx.Draw(Gfx.UseShader("quad", source, source, loaded.Version), 6,
            [
                new Binding("corners", Gfx.FrameData(corners)), new Binding("indices", Gfx.FrameIndices([0, 1, 2, 2, 1, 3])),
                new Binding("screen", new Vec2(w, h)), new Binding("only_alpha", new Vec2(onlyAlpha ? 1 : 0, 0)),
                new Binding("tint", tint), new Binding("picture", picture),
            ],
            new DrawOptions { Blend = Blends.Alpha, Cull = GfxCull.None, Depth = false });
    }

    static List<float> Beep()
    {
        List<float> samples = [];
        for (var i = 0; i < 9600; i++) samples.Add(Math.Sin(i * 440f * 2 * Math.PI / 48000) * (1 - i / 9600f));
        return samples;
    }
}

record struct Rect(float X, float Y, float W, float H);
