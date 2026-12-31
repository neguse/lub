// A draw of functions with an order: the corner function gets the numbers that stand in the order, so four vertices make the two triangles of a rectangle.
// A vertex passes its number on. It becomes the red of the pixels, which so tell what numbers the function got: the far corner is only reached with the number 3.
// Without the order the function would get the numbers of the corners, 0 to 5, and the second triangle would have no size.
using Lub;

class TestGpuOrder : IGame
{
    const int Size = 4;

    static readonly List<string> names = ["functions", "functions as values", "many"];

    int frame = 0;
    int seen = 0;
    int refused = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, -1, 0, 1)];
        var order = new GpuList<int>(Gfx.UseIndices("order", [0, 1, 2, 2, 1, 3], 1), 6, false, []);
        var targets = names.Select(name => BindingsTestUtil.Target(name, Size, Size));

        if (seen == names.Count)
        {
            refused++;
            Refuse(places, order, targets[0]);
            return;
        }

        var flat = BindingsTestUtil.Flat();
        Gfx.BeginPass(new PassOptions { Target = targets[0], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<float>(places[i], i), number => new Color(number / 3, 0, 1), flat, order: order);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[1], ClearColor = new Color(0, 0, 0) });
        Gpu.DrawWith(6, Gpu.Corners((i, k) => new Corner<float>(places[i], i)), Gpu.Pixels<float, Color>(number => new Color(number / 3, 0, 1)), flat, order: order);
        Gfx.EndPass();
        // The second of the two lies over the first, and it is the one with green
        Gfx.BeginPass(new PassOptions { Target = targets[2], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], new Vec2(i, k)), passed => new Color(passed.X / 3, passed.Y, 1), flat, many: 2, order: order);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("order") is { } read && read.Id == seen)
        {
            var green = seen == 2 ? 255 : 0;
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    // The number of a vertex is its column and twice its row, so between the vertices it is that of the place
                    var red = (int)(((x + 0.5f) + 2 * (y + 0.5f)) / Size / 3 * 255 + 0.5f);
                    var at = y * read.Stride + x * 4;
                    Check.That(BindingsTestUtil.Is(read.Pixels, at, red, green, 255),
                        $"{names[seen]}: pixel ({x}, {y}) is ({read.Pixels.At(at)}, {read.Pixels.At(at + 1)}, {read.Pixels.At(at + 2)}), want ({red}, {green}, 255)");
                }
            }
            seen++;
        }
        if (seen < names.Count) Gfx.RequestRead("order", targets[seen], seen);
    }

    void Refuse(List<Vec4> places, GpuList<int> order, TextureRef target)
    {
        var numbers = new GpuList<int>(Gfx.UseBuffer<int>("numbers", [0, 1, 2, 2, 1, 3], 1), 6, false, []);
        Gfx.BeginPass(new PassOptions { Target = target });
        if (refused == 1)
        {
            Check.Error("more corners than the order has", "draw: count is 9, but 'indices' has 6");
            Gpu.Draw(9, (i, k) => new Corner<float>(places[i], i), number => new Color(number / 3, 0, 1), BindingsTestUtil.Flat(), order: order);
        }
        else if (refused == 2)
        {
            Check.Error("an order that is not a list of indices", "must be made by UseIndices");
            Gpu.Draw(6, (i, k) => new Corner<float>(places[i], i), number => new Color(number / 3, 0, 1), BindingsTestUtil.Flat(), order: numbers);
        }
        else
        {
            Gfx.EndPass();
            Check.Pass();
        }
    }
}
