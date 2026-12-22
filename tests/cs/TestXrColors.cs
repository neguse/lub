// A color that is written to an XR eye is the color that is seen, the same as on the display.
// The same picture is drawn in one frame for both eyes and, by an opened app that has no XR, to Gfx.MainTex, and every byte of the three is the same.
// The eyes are read from the picture of --capture, and the main image from a readback.
// Run inside an XR session, with --capture <path> and the word out=<the path of the same file in the game>.
// The app exits after the capture, so the pictures are compared in the last frame.
using Lub;

// A middle grey, a saturated color on the left half, and a half transparent one over the lower half of both
static class XrColorsPicture
{
    const string Vs = """
        struct Uniforms { float4 rect; float4 color; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float4 color : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          VSOut o;
          o.pos = float4(lerp(u.rect.xy, u.rect.zw, float2(float(vid & 1), float(vid >> 1))), 0.0, 1.0);
          o.color = u.color;
          return o;
        }

        """;
    const string Fs = """
        struct FSIn { float4 color : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return i.color; }

        """;

    // The colors of the four quarters, from the top left to the bottom right
    public static readonly List<List<int>> Quarters = [[255, 51, 0, 255], [128, 128, 128, 255], [128, 77, 128, 255], [64, 115, 191, 255]];

    static void Rect(Vec4 rect, Color color)
    {
        Gfx.Draw(Gfx.UseShader("xr_colors", Vs, Fs, 1), 4, [new Binding("rect", rect), new Binding("color", new Vec4(color.R, color.G, color.B, color.A))],
            new DrawOptions { Blend = Blends.Alpha, Cull = GfxCull.None, Primitive = GfxPrimitive.TriangleStrip, Depth = false });
    }

    public static void Draw(TextureRef target)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0.5f, 0.5f, 0.5f) });
        Rect(new Vec4(-1, -1, 0, 1), new Color(1, 0.2f, 0));
        Rect(new Vec4(-1, -1, 1, 0), new Color(0, 0.4f, 1, 0.5f));
        Gfx.EndPass();
    }
}

class TestXrColorsFlat : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        XrColorsPicture.Draw(Gfx.MainTex);
    }
}

class TestXrColors : IGame
{
    int frame = 0;
    int eyeWidth = 0;
    int eyeHeight = 0;
    // The picture of the opened app, row by row, 4 bytes a pixel
    List<int> flat = [];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (App.Quitting())
        {
            Captured();
            return;
        }
        frame++;
        Check.That(frame < 1000, "capture never happened");
        Check.That(Xr.Active(), "XR is not active");
        foreach (var eye in Enum.GetValues<XrEye>())
        {
            if (Xr.View(eye, 0.05f, 100) is not { } view)
                return;
            eyeWidth = view.Width;
            eyeHeight = view.Height;
            XrColorsPicture.Draw(view.Target);
        }
        var main = Gfx.UseTextureEmpty("main", eyeWidth, eyeHeight, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        Check.That(App.Step(App.Use("flat", "all.tcsb", "TestXrColorsFlat"), main, dt, new StepInput { Xr = false }), $"frame {frame}: Step failed");
        Gfx.RequestRead("main", main, frame);
        if (Gfx.TakeRead("main") is not { } read || flat.Count > 0)
            return;
        for (var y = 0; y < read.Height; y++)
            for (var i = 0; i < read.Width * 4; i++)
                flat.Add(read.Pixels.At(y * read.Stride + i));
    }

    void Captured()
    {
        var path = Words.Value("out") ?? "";
        var image = Png.Load(path);
        if (image.Status != IoStatus.Ready || image.Pixels is not { } eyes)
        {
            Check.Fail($"capture {path} not loaded: {image.Status} {image.Error ?? "no error"}");
            return;
        }
        Check.That(image.Width == eyeWidth * 2 && image.Height == eyeHeight, $"capture is {image.Width}x{image.Height}, eye is {eyeWidth}x{eyeHeight}");
        Check.That(flat.Count == eyeWidth * eyeHeight * 4, $"the main image has {flat.Count} bytes, eye is {eyeWidth}x{eyeHeight}");
        if (Check.Over()) return;
        for (var y = 0; y < eyeHeight; y++)
        {
            for (var i = 0; i < eyeWidth * 4; i++)
            {
                var main = flat[y * eyeWidth * 4 + i];
                var quarter = (y < eyeHeight / 2 ? 0 : 2) + (i / 4 < eyeWidth / 2 ? 0 : 1);
                Check.That(Math.Abs(main - XrColorsPicture.Quarters[quarter][i % 4]) <= 1, $"the main image at ({i / 4}, {y}) channel {i % 4 + 1}: got {main}, want {XrColorsPicture.Quarters[quarter][i % 4]}");
                for (var eye = 0; eye < 2; eye++)
                {
                    var seen = eyes.At(y * image.Stride + eye * eyeWidth * 4 + i);
                    Check.That(seen == main, $"eye {eye} at ({i / 4}, {y}) channel {i % 4 + 1}: got {seen}, the main image has {main}");
                }
                if (Check.Over()) return;
            }
        }
        Check.Pass();
    }
}
