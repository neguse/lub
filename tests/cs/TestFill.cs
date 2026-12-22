// Lubx.Fill keeps a picture the right way up on every backend: what is drawn at the upper left of a target stays there after one copy and after two.
// It also fills a part of a target, and adds to what is there, without touching the rest.
using Lub;
using Lubx;

class TestFill : IGame
{
    const int Size = 8;

    SpriteBatch batch = new SpriteBatch { Key = "batch", LogicalW = Size, LogicalH = Size };
    Fill copy = new Fill
    {
        Key = "copy",
        Source = """
            LUB_TEXTURE2D(picture);
            [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target {
              return LUB_SAMPLE(picture, uv);
            }
            """,
    };
    Fill paint = new Fill
    {
        Key = "paint",
        Source = """
            struct Uniforms { float4 color; };
            ConstantBuffer<Uniforms> u;
            [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target {
              return u.color;
            }
            """,
    };
    Fill missing = new Fill { Key = "missing", Path = "data/no_such_file.fs.slang" };
    List<string> seen = [];
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame += 1;
        Check.That(frame < 300, "the pictures never came back");
        Check.That(copy.Ready() && !missing.Ready(), "a shader that is written here is ready, and one without a file is not");

        // Red at the upper left, on black
        var drawn = Target("drawn");
        batch.Begin();
        batch.Rect(0, 0, Size / 2, Size / 2, new Color(1, 0, 0));
        Gfx.BeginPass(new PassOptions { Target = drawn, ClearColor = Color.Black });
        batch.Flush();
        Gfx.EndPass();
        var once = Target("once");
        copy.Draw(once, [new Binding("picture", drawn)]);
        missing.Draw(once, []);
        var twice = Target("twice");
        copy.Draw(twice, [new Binding("picture", once)]);

        var blue = new Binding("color", new Color(0, 0, 1));
        var part = Target("part");
        paint.Draw(part, [blue]);
        copy.Draw(part, [new Binding("picture", drawn)], new Vec4(0.5f, 0, 0.5f, 0.5f));
        var added = Target("added");
        paint.Draw(added, [blue]);
        copy.Draw(added, [new Binding("picture", drawn)], blend: Blends.Additive);
        copy.Draw(Gfx.MainTex, [new Binding("picture", added)]);

        // The colors at the upper left, the upper right, the lower left and the lower right
        Expect("once", once, "red black black black");
        Expect("twice", twice, "red black black black");
        Expect("part", part, "blue black blue blue");
        Expect("added", added, "magenta blue blue blue");
        if (seen.Count == 4) Check.Pass();
    }

    static TextureRef Target(string key) =>
        Gfx.UseTextureEmpty(key, Size, Size, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });

    void Expect(string name, TextureRef target, string wanted)
    {
        if (seen.Contains(name)) return;
        var read = Gfx.TakeRead(name);
        if (frame == 1) Gfx.RequestRead(name, target, 1);
        if (read is not { } picture) return;
        var last = Size - 1;
        // The upper right quarter of `part` is itself a copy, so its right half is black
        var colors = $"{At(picture, 0, 0)} {At(picture, last, 0)} {At(picture, 0, last)} {At(picture, last, last)}";
        Check.That(colors == wanted, $"{name}: {colors}, and not {wanted}");
        if (name == "part") Check.That(At(picture, Size / 2, 0) == "red", $"part: {At(picture, Size / 2, 0)} at the left of its copy");
        seen.Add(name);
    }

    static string At(TextureRead picture, int x, int y)
    {
        var at = y * picture.Stride + x * 4;
        var red = picture.Pixels.At(at) > 200;
        var blue = picture.Pixels.At(at + 2) > 200;
        return red ? blue ? "magenta" : "red" : blue ? "blue" : "black";
    }
}
