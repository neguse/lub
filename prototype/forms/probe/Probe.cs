// Throwaway. One of everything that a stage can hold, so that forms/stages.py finds it in one place: what C# means for ints and floats at the edges, loops
// that are left in every way, textures, lists of the GPU, and each kind of pixel. It is there to be compiled. What it draws has no meaning.
using Lub;

record struct Passed(float X, float Y, int Which, bool IsOdd);
record struct Item(float Size, int Which);
record struct Both(Color Light, Vec4 Place);
record struct Unseen();
record struct Far(float Depth);
record struct Many(Color Light, Vec4 Place, float Depth, Color Glow);

class Probe : IGame
{
    int frame = 0;

    public void Init() { }

    // 0 where C# stops, and what C# gives everywhere else
    static int Ints(int a, int b) => a / b + a % b + a / 7 - a % 7 + a / -1 + (a << b) + (a >> b) + (a >>> b) + (a << 35) + (a >>> 33) + (a & b | a ^ 255) - -a;

    static int Whole(float x) => (int)x + (int)(x * 1e20f) + (int)Math.Round(x);

    static float Edges(int i)
    {
        var most = i == 1 ? int.MinValue : int.MaxValue;
        var far = i == 2 ? float.PositiveInfinity : i == 3 ? float.NegativeInfinity : i == 4 ? float.NaN : 0.1f;
        return far + most + Bits.ToFloat(i + 8388607) + 1e-40f - 16777217f;
    }

    // A step, a `continue`, and ways out of two loops at once
    static int Search(int from, int to)
    {
        var found = 0;
        for (var i = from; i < to; i++)
        {
            if (i % 3 == 0) continue;
            for (var k = 0; k < i; k += 2)
            {
                if (k == 5) continue;
                if (k * i == 48) return found;
                if (k * i > 100) break;
                found += k;
            }
            found++;
        }
        return found;
    }

    static int Early(int n)
    {
        while (true)
        {
            n = n * 3 + 1;
            if (n > 1000) return n;
            if (n % 5 == 0) break;
        }
        return -n;
    }

    public void Frame(float dt)
    {
        frame++;
        var shift = frame;
        var options = new DrawOptions { Cull = GfxCull.None };
        var picture = Gfx.UseTextureEmpty("picture", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var items = Gpu.Fill("items", 128, i => new Item(i * 0.5f + Edges(i), Ints(i, shift)));
        var some = Gpu.Collect<Item>("some", 128, 64, i => items.At(i).Which % 2 == 0 ? new Item(items.At(i).Size, Search(i, shift)) : null);

        // The words, a list, ints that go to the pixels as they are, and one that is null
        Gpu.Draw(3, (i, k) => new Corner<Passed>(new Vec4(i - shift, items.At(i + k).Size, some.Count(), 1), new Passed(i, k, i * k, i % 2 == 1)),
            passed => passed.IsOdd ? Gpu.Sample(picture, new Vec2(passed.X, passed.Y)) : passed.Which > shift ? new Color(Whole(passed.X), Early(passed.Which), 1) : null, options, many: 2);

        // How much a number grows, under a condition too
        Gpu.Draw(3, (i, k) => new Corner<Vec2>(new Vec4(i, 0, 0, 1), new Vec2(i, -i)),
            uv => new Color(Gpu.Ddx(uv.X * 2), uv.Y > 0 ? Gpu.Ddy(uv.Y) : 0, Math.Sin(uv.X) % 0.3f), options);

        // A depth of its own
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)), Gpu.Pixels<float, Pixel>(x => new Pixel(new Color(x, x, x), Math.Clamp(x, 0, 1))), options);

        // Only the depth, and nothing where there is no pixel
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)), Gpu.Pixels<float, Unseen>(x => x > 0.5f ? new Unseen() : null), options);
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)), Gpu.Pixels<float, Unseen>(x => new Unseen()), options);

        // Two targets
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)), Gpu.Pixels<float, Both>(x => new Both(new Color(x, 0, 0), new Vec4(x, x, shift, 1))), options);

        // Only a depth of its own, and three targets with a depth between their colors
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)), Gpu.Pixels<float, Far>(x => new Far(Math.Clamp(x, 0, 1))), options);
        Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i)),
            Gpu.Pixels<float, Many>(x => x > 0.5f ? new Many(new Color(x, 0, 0), new Vec4(x, x, shift, 1), Math.Clamp(x, 0, 1), new Color(0, x, 0)) : null), options);
    }
}
