// What a pixel function gives besides one colour: its own depth, a colour for each of several targets, and nothing but whether it is there.
// - The pixels of the first draw say how deep they are, nearer in the left half than a plane that is drawn behind them and further in the right half.
// - The pixels of the second pass give three targets a colour each, and say how deep they are. They lie as those of the first pass do.
// - The third pass has only depth. In the upper left the first draw writes that of its triangles, and in the right half the second one that of its pixels.
//   A later draw reads that depth as a texture.
using Lub;

record struct Three(Color First, Vec4 Second, float Depth, Color Third);

// A pixel that writes nothing but the depth of its triangle, and one that has its own
record struct Unseen();
record struct Far(float Depth);

class TestGpuTargets : IGame
{
    const int Size = 8;

    static readonly List<string> names = ["deep", "first", "second", "third", "depth only"];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    int frame = 0;
    int seen = 0;

    static Corner<Vec2> Whole(int i, float depth) => new Corner<Vec2>(places[i] with { Z = depth }, parts[i]);

    // The left half of the target.
    static Corner<Vec2> Left(int i, float depth) => new Corner<Vec2>(new Vec4((places[i].X - 1) / 2, places[i].Y, depth, 1), new Vec2(parts[i].X / 2, parts[i].Y));

    // In front of a plane at 0.5 in the left half, and behind it in the right half.
    static float Bent(Vec2 part) => part.X < 0.5f ? 0.25f : 0.75f;

    // The red, green and blue that the pixel of a target has to have.
    static List<int> Wanted(int target, int x, int y)
    {
        var isLeft = x < Size / 2;
        return target switch
        {
            0 => isLeft ? [255, 0, 0] : [0, 255, 0],
            1 => isLeft ? [255, 0, 0] : [255, 255, 255],
            2 => isLeft ? [0, 255, 0] : [0, 0, 0],
            3 => isLeft ? [0, 0, 255] : [255, 255, 0],
            _ => !isLeft ? [191, 0, 0] : y < Size / 2 ? [64, 0, 0] : [255, 0, 0],
        };
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var targets = names.Select(name => BindingsTestUtil.Target(name, Size, Size));
        var depths = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        var depth = Gfx.UseTextureEmpty("depth", Size, Size, GfxPixelFormat.Depth32f, depths);
        var written = Gfx.UseTextureEmpty("written", Size, Size, GfxPixelFormat.Depth32f, depths);
        var flat = BindingsTestUtil.Flat();
        var tested = new DrawOptions { Cull = GfxCull.None };

        // The plane lies at 0.5. Without the depth of the pixels the first draw would lie there too, and the plane would cover all of it
        Gfx.BeginPass(new PassOptions { Target = targets[0], ClearColor = new Color(0, 0, 0), DepthTarget = depth, ClearDepth = 1 });
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Whole(i, 0.5f)), Gpu.Pixels<Vec2, Pixel>(part => new Pixel(new Color(1, 0, 0), Bent(part))), tested);
        Gpu.Draw(6, (i, k) => Whole(i, 0.5f), part => new Color(0, 1, 0), tested);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions
        {
            Target = targets[1],
            ClearColor = new Color(0, 0, 0),
            ExtraTargets = [new ColorTarget(targets[2], new Color(0, 0, 0)), new ColorTarget(targets[3], new Color(0, 0, 0))],
            DepthTarget = depth,
            ClearDepth = 1,
        });
        var bent = Gpu.Pixels<Vec2, Three>(part => new Three(new Color(1, 0, 0), new Vec4(0, 1, 0, 1), Bent(part), new Color(0, 0, 1)));
        var plane = Gpu.Pixels<Vec2, Three>(part => new Three(new Color(1, 1, 1), new Vec4(0, 0, 0, 1), 0.5f, new Color(1, 1, 0)));
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Whole(i, 0)), bent, tested);
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Whole(i, 0)), plane, tested);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { DepthTarget = written, ClearDepth = 1 });
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Left(i, 0.25f)), Gpu.Pixels<Vec2, Unseen>(part => part.Y < 0.5f ? new Unseen() : null), tested);
        Gpu.DrawWith(6, Gpu.Corners((i, k) => Whole(i, 0)), Gpu.Pixels<Vec2, Far>(part => part.X < 0.5f ? null : new Far(0.75f)), tested);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[4], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => Whole(i, 0), part => new Color(Gpu.Sample(written, part).R, 0, 0), flat);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("targets") is { } read && read.Id == seen)
        {
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    var want = Wanted(seen, x, y);
                    var at = y * read.Stride + x * 4;
                    Check.That(BindingsTestUtil.Is(read.Pixels, at, want[0], want[1], want[2]),
                        $"{names[seen]}: pixel ({x}, {y}) is ({read.Pixels.At(at)}, {read.Pixels.At(at + 1)}, {read.Pixels.At(at + 2)}), want ({want[0]}, {want[1]}, {want[2]})");
                }
            }
            seen++;
            if (seen == names.Count)
            {
                Check.Pass();
                return;
            }
        }
        if (seen < names.Count) Gfx.RequestRead("targets", targets[seen], seen);
    }
}
