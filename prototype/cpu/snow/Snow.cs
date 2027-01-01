// Throwaway. The snowman of prototype/sdf/snow, with the CPU doing the work of the GPU: the three lists are filled by the loops that cs-lib/lub/Gpu.cs writes
// for Gpu.Fill and Gpu.Collect, and the functions of the items are those of that game. It prints how long the three lists of a frame take.
//   lub prototype/cpu/snow/Snow.csproj --headless --control --backend vulkan:lavapipe -- <71|36|18>
using Lub;
using Lubx;

static class Cpu
{
    public static GpuList<T> Fill<T>(int count, Func<int, T> item)
    {
        List<T> items = [];
        for (var i = 0; i < count; i++) items.Add(item(i));
        return new GpuList<T>(new BufferRef(0, 0), count, false, items);
    }

    // A game can not write the `where T : struct` of Gpu.Collect, so this one is for the squares only.
    public static GpuList<SdfSquare> Collect(int count, int most, Func<int, SdfSquare?> item)
    {
        List<SdfSquare> items = [];
        for (var i = 0; i < count; i++)
            if (items.Count < most && item(i) is { } one) items.Add(one);
        return new GpuList<SdfSquare>(new BufferRef(0, 0), most, true, items);
    }
}

class Snow : IGame
{
    const int Frames = 5;
    const float Step = 1f / 60;

    // The longest side of the snowman is cut into this many cells.
    int cells = 71;
    float time = 0;
    int frame = 0;
    List<float> farMs = [];
    List<float> squareMs = [];
    List<float> cornerMs = [];

    static SdfPoint Turn(SdfPoint p, Vec3 joint, float rad) => p.Move(joint).Rotate(new Vec3(0, 0, 1), rad).Move(-joint);

    static SdfSurface Model(SdfPoint p, float swing, float nod)
    {
        var body = p.Move(new Vec3(0, -0.42f, 0)).Sphere(0.72f);
        // What was a bone is a place that turns around a joint
        var face = Turn(p, new Vec3(0, 0.10f, 0), -nod);
        var head = face.Move(new Vec3(0, 0.48f, 0)).Sphere(0.46f);
        var left = Turn(p, new Vec3(0.56f, -0.32f, 0), -swing).Capsule(new Vec3(0.56f, -0.32f, 0), new Vec3(1.04f, 0.24f, 0), 0.13f);
        var right = Turn(p, new Vec3(-0.56f, -0.32f, 0), swing).Capsule(new Vec3(-0.56f, -0.32f, 0), new Vec3(-1.04f, 0.24f, 0), 0.13f);
        // The eyes are hollows, and a hollow has the color of the shape that cuts it out
        var eyes = face.MirrorX().Move(new Vec3(0.17f, 0.56f, -0.40f)).Sphere(0.11f).Paint(Color.Hex(0x1E2130), 0, 0.15f);

        // Smin joins two shapes with a soft seam, and Ssub cuts one out with a soft edge
        return body.Smin(head, 0.22f).Smin(left, 0.10f).Smin(right, 0.10f).Paint(Color.Hex(0xE58B52)).Ssub(eyes, 0.06f);
    }

    static float Middle(List<float> all) => all.OrderBy(x => x)[all.Count / 2];

    public void Init() { }

    public void Frame(float dt)
    {
        if (frame == 0)
        {
            var args = App.Args();
            cells = (args.Count > 0 ? args[0] : "") switch { "36" => 36, "18" => 18, _ => 71 };
        }
        frame++;
        // The same steps in every run, so that every run makes the same lists
        time += Step * 0.96f;
        var swing = Math.Sin(time * 4) * 0.5f;
        var nod = Math.Sin(time * 2) * 0.10f;

        var field = SdfField.Of(new Vec3(-1.5f, -1.2f, -0.8f), new Vec3(1.5f, 1.0f, 0.8f), cells);
        var from = Sys.Seconds();
        var far = Cpu.Fill(field.Points(), i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);
        var measured = Sys.Seconds();
        var squares = Cpu.Collect(field.Edges(), 20000, i => field.Square(far, i));
        var found = Sys.Seconds();
        // The GPU fills room for the most squares that there can be. The CPU knows how many it found.
        var corners = Cpu.Fill(squares.Count() * 6, i => field.Dressed(p => Model(p, swing, nod), far, squares, i));
        var dressed = Sys.Seconds();

        farMs.Add((measured - from) * 1000);
        squareMs.Add((found - measured) * 1000);
        cornerMs.Add((dressed - found) * 1000);
        if (frame != Frames) return;
        var sum = 0f;
        foreach (var distance in far.Items) sum += distance;
        var reach = 0f;
        foreach (var corner in corners.Items) reach += corner.At.X + corner.At.Y + corner.At.Z;
        Console.WriteLine($"cpu snow {cells}: far {Middle(farMs)} ms for {far.Count()}, squares {Middle(squareMs)} ms for {field.Edges()} ({squares.Count()} found), corners {Middle(cornerMs)} ms for {corners.Count()}, sums {sum} {reach}, of {Frames} frames");
    }
}
