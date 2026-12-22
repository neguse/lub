// Dispatches after ReadTexture in the same frame (neguse/lub#66).
// A dispatch after a readback also reaches the GPU in the same order as that frame's drawing.
// Every frame: draw rtA → read back rtA → dispatch dst = src*2+1 → draw rtB with a fragment that reads dst → read back rtB.
// Checks the pixels of the 4 columns of the rtB readback once it arrives (the next frame at the earliest).
using Lub;

class TestDispatchAfterReadback : IGame
{
    const int frames = 8;
    static readonly List<float> src = [0.05f, 0.1f, 0.15f, 0.2f];
    int frame = 0;
    int verified = 0;
    int lastId = 0;

    void ExpectPx(Bytes bytes, int x)
    {
        var v = src[x] * 2.0f + 1.0f - 1.0f;
        var want = (int)Math.Floor(v * 255.0f + 0.5f);
        var r = bytes.At(x * 4);
        var g = bytes.At(x * 4 + 1);
        var b = bytes.At(x * 4 + 2);
        var a = bytes.At(x * 4 + 3);
        Check.That(
            Math.Abs(r - want) <= 2 && Math.Abs(g - want) <= 2 && Math.Abs(b - want) <= 2 && a == 255,
            $"frame {frame} px {x}: got ({r},{g},{b},{a}), want ({want},{want},{want},255)");
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (verified >= frames)
        {
            Check.Pass();
            return;
        }
        frame++;
        Check.That(frame < 300, $"verified {verified} of {frames} frames");

        var csFile = Io.LoadText("data/test_dispatch_after_readback.cs.slang");
        var csOrNull = csFile.Text;
        var vsFile = Io.LoadText("data/test_dispatch_after_readback.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_dispatch_after_readback.fs.slang");
        var fsOrNull = fsFile.Text;
        Check.That(csOrNull != null && vsOrNull != null && fsOrNull != null, "shader source missing");
        if (csOrNull is not { } cs || vsOrNull is not { } vs || fsOrNull is not { } fs) return;
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var shR = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var opts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        var rtA = Gfx.UseTextureEmpty("rt_a", 4, 1, GfxPixelFormat.Rgba8, opts);
        var rtB = Gfx.UseTextureEmpty("rt_b", 4, 1, GfxPixelFormat.Rgba8, opts);
        var srcBuf = Gfx.UseBuffer("src", src, 1);
        // dst is recreated every frame (version = frame) so that the previous frame's result does not remain
        var dst = Gfx.UseBufferEmpty("dst", 4 * 4);
        var quad = Gfx.UseBuffer("quad", [-1f, -1, 1, -1, 1, 1, -1, 1], 1);

        // 1. Draw rtA
        Gfx.BeginPass(new PassOptions { Target = rtA, ClearColor = new Color(1.0f, 0.0f, 0.0f) });
        Gfx.EndPass();
        // 2. Queue the readback (sdlgpu submits the frame's command buffer here)
        _ = Gfx.RequestRead("a", rtA, frame);
        var read = Gfx.TakeRead("a");
        // 3. Dispatch after the readback
        Gfx.Dispatch(shC, 1, 1, 1, [new Binding("src", srcBuf), new Binding("dst", dst)]);
        // 4. Draw rtB reading dst
        Gfx.BeginPass(new PassOptions { Target = rtB, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
        Gfx.Draw(shR, 6, [new Binding("verts", quad), new Binding("dst", dst)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        // Queue an rtB readback every frame and check the arrived ones in request order
        _ = Gfx.RequestRead("b", rtB, frame);
        if (Gfx.TakeRead("b") is { } taken)
        {
            Check.That(taken.Id > lastId, $"read_texture(rt_b) id {taken.Id} after {lastId}");
            lastId = taken.Id;
            Check.That(taken.Width == 4 && taken.Height == 1 && taken.Format == GfxPixelFormat.Rgba8 && taken.Stride == 16, "unexpected readback shape");
            for (var x = 0; x < 4; x++)
                ExpectPx(taken.Pixels, x);
            verified++;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
        Gfx.EndPass();
    }
}
