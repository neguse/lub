// Draws 20,000 times in one frame, and each draw uses its own texture, sampler, and uniforms.
// Draw k fills one pixel, pixel k:
// - R, G are the values sampled from 2 textures (number k % 256 and number (k + 2) % 256), and
//   are determined by the (filter, wrap) of each texture. Mixing up samplers changes the values.
// - A is the number of the first texture, B is the fragment uniform (k % 251), and the position
//   is determined by the vertex uniform.
// If descriptors run out and the table of the previous draw is used, the color or position shifts; if a draw is skipped, the pixel stays black.
// In the first heavy frame, it closes the pass after half of the draws, dispatches compute 2,500 times (each dispatch has one buffer it reads and one it writes), and draws the counted result into the pixels of the last row.
// D3D12 switches heaps inside a dispatch when the descriptor heap of the frame slot fills for the first time, and the later draws draw the same set of textures as the earlier half in the new heap.
// The 2nd heavy frame has draws only (Vulkan in sdlgpu binds uniforms with dynamic offsets, and lavapipe creates a descriptor set at run time for each such bind. Dispatching in both frames makes that allocation fail on the CI lavapipe, and it crashes).
// A light frame is placed after the heavy frame, then another heavy frame is checked (Vulkan returns surplus descriptor pools in the light frame).
using Lub;

class TestManyDraws : IGame
{
    const int w = 200;
    const int h = 100;
    const int n = w * h;
    const int ntex = 256;
    const int ntint = 251;
    const int ndispatch = 2500;
    const int nlight = 16;
    const int lightFrames = 4;
    const int heavyFrames = 2;

    int frames = 0;
    List<List<float>> cells = [];
    List<List<float>> tints = [];
    List<float> codes = [];
    List<float> counterCell = [0, h, w, h + 1];

    int heavyDone = 0;
    int pending = 0;
    int lightLeft = 0;

    // The (filter, wrap) of texture t, and the value returned by PROBE in fs (0..255).
    static bool Nearest(int t)
    {
        return t % 2 == 0;
    }

    static bool Clamp(int t)
    {
        return (t / 2) % 2 == 0;
    }

    static float Probe(int t)
    {
        var nearest = Nearest(t);
        var clamp = Clamp(t);
        var between = nearest ? 255.0f : 0.75f * 255.0f;
        var outside = clamp ? 255.0f : (nearest ? 0.0f : 0.25f * 255.0f);
        return 0.25f * between + 0.75f * outside;
    }

    public void Init()
    {
        for (var k = 0; k < n; k++)
        {
            cells.Add([k % w, k / w, w, h + 1]);
            tints.Add([(k % ntint) / 255.0f, 0, 0, 0]);
        }
        for (var t = 0; t < ntex; t++)
            codes.Add(Probe(t));
    }

    static bool Near(int v, float want)
    {
        return Math.Abs(v - want) <= 3;
    }

    void Verify(Bytes bytes, int stride, bool dispatched)
    {
        for (var k = 0; k < n; k++)
        {
            var off = (k / w) * stride + (k % w) * 4;
            var t = k % ntex;
            var t2 = (k + 2) % ntex;
            var r = bytes.At(off);
            var g = bytes.At(off + 1);
            var b = bytes.At(off + 2);
            var a = bytes.At(off + 3);
            if (!Near(r, codes[t]) || !Near(g, codes[t2]) || b != k % ntint || a != t)
            {
                Check.Fail($"test_many_draws: draw {k} of {n} wrote ({r}, {g}, {b}, {a}), want ({codes[t]:F0}, {codes[t2]:F0}, {k % ntint}, {t})");
                return;
            }
        }
        if (!dispatched)
            return;
        var o = h * stride;
        var count = bytes.At(o) + bytes.At(o + 1) * 256;
        var last = bytes.At(o + 2) + bytes.At(o + 3) * 256;
        Check.That(count == ndispatch && last == ndispatch - 1,
            $"test_many_draws: {ndispatch} dispatches counted {count} (last step {last}), want {ndispatch} (last step {ndispatch - 1})");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 600, "test_many_draws: readback never became ready");

        var vsFile = Io.LoadText("data/test_many_draws.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_many_draws.fs.slang");
        var csFile = Io.LoadText("data/test_many_draws.cs.slang");
        var counterFsFile = Io.LoadText("data/test_many_draws_counter.fs.slang");
        if (vsOrNull is not { } vs || fsFile.Text is not { } fs || csFile.Text is not { } cs || counterFsFile.Text is not { } counterFs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var shCounter = Gfx.UseShader("counter", vs, counterFs, vsFile.Version ^ counterFsFile.Version);
        var shCs = Gfx.UseComputeShader("cs", cs, csFile.Version);
        List<TextureRef> texs = [];
        for (var t = 0; t < ntex; t++)
        {
            List<byte> pixels = [0, (byte)t, 0, 255, 255, (byte)t, 0, 255];
            texs.Add(Gfx.UseTexture($"tex{t}", 2, 1, GfxPixelFormat.Rgba8, pixels, 1, new TextureOptions {
                    Filter = Nearest(t) ? GfxFilter.Nearest : GfxFilter.Linear,
                    Wrap = Clamp(t) ? GfxWrap.Clamp : GfxWrap.Repeat,
                }));
        }
        List<BufferRef> counts = [];
        counts.Add(Gfx.UseBuffer("count0", [0f, 0, 0, 0], 1));
        counts.Add(Gfx.UseBuffer("count1", [0f, 0, 0, 0], 1));
        var rt = Gfx.UseTextureEmpty("rt", w, h + 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var opts = new DrawOptions { Depth = false, Cull = GfxCull.None };

        var heavy = pending == 0 && lightLeft == 0;
        var dispatching = heavy && heavyDone == 0;
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0, 0) });
        var draws = heavy ? n : nlight;
        for (var k = 0; k < draws; k++)
        {
            if (dispatching && k == draws / 2)
            {
                Gfx.EndPass();
                for (var i = 0; i < ndispatch; i++)
                {
                    Gfx.Dispatch(shCs, 1, 1, 1,
                        [
                            new Binding("src", counts[i % 2]),
                            new Binding("dst", counts[(i + 1) % 2]),
                            new Binding("step", new Vec4(i, 0, 0, 0)),
                        ]);
                }
                Gfx.BeginPass(new PassOptions { Target = rt, Load = GfxLoadAction.Load });
            }
            Gfx.Draw(sh, 6,
                [
                    new Binding("tex", texs[k % ntex]),
                    new Binding("tex2", texs[(k + 2) % ntex]),
                    new Binding("cell", cells[k]),
                    new Binding("tint", tints[k]),
                ],
                opts);
        }
        if (dispatching)
        {
            Gfx.Draw(shCounter, 6,
                [
                    new Binding("counter", counts[ndispatch % 2]),
                    new Binding("cell", counterCell),
                ],
                new DrawOptions { Depth = false, Cull = GfxCull.None });
        }
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        var readOrNull = Gfx.TakeRead("many_draws");
        if (heavy)
        {
            pending = heavyDone + 1;
            _ = Gfx.RequestRead("many_draws", rt, pending);
        }
        else
        {
            lightLeft = Math.Max(lightLeft - 1, 0);
        }
        if (readOrNull is not { } read)
            return;
        Check.That(read.Id == pending && read.Width == w && read.Height == h + 1, "unexpected readback result");
        Verify(read.Pixels, read.Stride, pending == 1);
        heavyDone = pending;
        pending = 0;
        if (heavyDone == heavyFrames)
        {
            Check.Pass();
            return;
        }
        lightLeft = lightFrames;
    }
}
