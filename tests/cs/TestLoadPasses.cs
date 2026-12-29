// Passes to one target in one frame, each after the first with Load: a later pass adds to what the passes before it drew, in color and in depth.
// What stands between two of them sees the target as it is at that point:
// - read: a readback between the passes has only what was drawn before it.
// - copy: so has a picture drawn from the target.
// - resize: the target is declared with another size, so the image that the pass before it drew to is destroyed.
using Lub;
using Lubx;

class TestLoadPasses : IGame
{
    const int Side = 4;
    static readonly Fill copy = new Fill
    {
        Key = "copy",
        Source = """
            LUB_TEXTURE2D(picture);
            struct FSIn {
              float2 uv : TEXCOORD0;
            };
            [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return LUB_SAMPLE_LOD(picture, i.uv); }
            """,
    };
    // The color of the left half and that of the right half
    static readonly List<string> names = ["read", "copy", "all", "resize"];
    static readonly List<string> wants = ["green red", "green red", "green blue", "blue blue"];
    List<bool> done = Lists.Repeat(false, 4);
    int frame = 0;

    public void Init() { }

    static TextureRef Target(string key, int side) =>
        Gfx.UseTextureEmpty(key, side, side, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });

    static BufferRef Quad(string key, float left, float right) =>
        Gfx.UseBuffer(key, [left, -1, right, -1, right, 1, left, -1, right, 1, left, 1], 1);

    static void Draw(ShaderRef shader, TextureRef target, GfxLoadAction load, BufferRef quad, Vec4 depthAndColor)
    {
        Gfx.BeginPass(new PassOptions { Target = target, DepthTarget = Gfx.UseTextureEmpty("depth", Side, Side, GfxPixelFormat.Depth32f, new TextureOptions { Target = true }), Load = load, ClearColor = new Color(1, 0, 0) });
        Gfx.Draw(shader, 6, [new Binding("verts", quad), new Binding("zcol", depthAndColor)], new DrawOptions { Depth = true, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, $"no readback of {names.Join(", ")}");
        if (Io.LoadText("data/test_load_op.vs.slang").Text is not { } vs || Io.LoadText("data/test_load_op.fs.slang").Text is not { } fs) return;
        var shader = Gfx.UseShader("sh", vs, fs);
        if (!copy.Ready()) return;
        var left = Quad("left", -1, 0);
        var all = Quad("all", -1, 1);
        var target = Target("target", Side);
        var copied = Target("copied", Side);
        var near = new Vec4(0.2f, 0, 1, 0);
        var behind = new Vec4(0.6f, 0, 0, 1);

        Draw(shader, target, GfxLoadAction.Clear, left, near);
        Gfx.RequestRead("read", target, frame);
        // Only depth keeps this one out of the left half
        Draw(shader, target, GfxLoadAction.Load, all, behind);
        Draw(shader, target, GfxLoadAction.Load, all, new Vec4(0.8f, 1, 1, 1));
        Gfx.RequestRead("all", target, frame);

        // A pass with Clear right after one to the same target leaves nothing of it
        Draw(shader, target, GfxLoadAction.Clear, all, new Vec4(0, 1, 1, 1));
        Draw(shader, target, GfxLoadAction.Clear, left, near);
        copy.Draw(copied, [new Binding("picture", target)]);
        Draw(shader, target, GfxLoadAction.Load, all, behind);
        Gfx.RequestRead("copy", copied, frame);

        Gfx.BeginPass(new PassOptions { Target = Target("resize", Side), ClearColor = new Color(0, 1, 0) });
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = Target("resize", Side * 2), ClearColor = new Color(0, 0, 1) });
        Gfx.EndPass();
        var resized = Target("resize", Side * 2);
        Gfx.BeginPass(new PassOptions { Target = resized, Load = GfxLoadAction.Load });
        Gfx.EndPass();
        Gfx.RequestRead("resize", resized, frame);

        for (var i = 0; i < names.Count; i++)
        {
            if (Gfx.TakeRead(names[i]) is not { } read) continue;
            var got = $"{ColorAt(read, 0)} {ColorAt(read, read.Stride / 4 - 1)}";
            Check.That(got == wants[i], $"{names[i]}: the halves are {got}, want {wants[i]}");
            done[i] = true;
        }
        if (!done.Contains(false)) Check.Pass();
    }

    static string ColorAt(TextureRead read, int x) =>
        (read.Pixels.At(x * 4), read.Pixels.At(x * 4 + 1), read.Pixels.At(x * 4 + 2)) switch
        {
            (255, 0, 0) => "red",
            (0, 255, 0) => "green",
            (0, 0, 255) => "blue",
            _ => "another color",
        };
}
