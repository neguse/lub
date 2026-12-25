// What things cost. With the word `table` (after the --) it measures them and prints the lines that `lub-test costs` makes the table of docs/manual/13-performance.md of.
// Without it all of it runs once, as a test that it runs in every mode.
using Lub;
using Lubx;

class CostSpark
{
    public float X = 0;
    public float Y = 0;
    public float VelocityX = 0;
    public float VelocityY = 0;
}

class CostSample
{
    // The row of the table
    public required string What;
    // How often a batch does it all: the clock has to see it
    public int Times = 1;
    // Of each batch, for one
    public List<float> Seconds = [];
}

class TestCosts : IGame
{
    // Long enough for a clock that steps by 1 ms, as that of a browser may
    const float LeastBatch = 0.01f;
    const int Batches = 9;
    const float Tick = 1.0f / 60;
    const int Many = 1000;
    const int Few = 100;

    const string Vs = """
        struct Uniforms {
          float4x4 mvp;
        };
        ConstantBuffer<Uniforms> u;
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          // Nothing is filled: that would be the time of the CPU, too, where the CPU draws
          return mul(u.mvp, float4(0, 0, 0, 1));
        }
        """;
    const string Fs = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(1, 1, 1, 1); }
        """;

    static readonly DrawOptions Flat = new DrawOptions { Depth = false, Cull = GfxCull.None };
    static readonly List<float> Triangle = [0, 0, 1, 0, 0, 1];
    static readonly Rect White = new Rect(0, 0, 1, 1);

    bool measures = false;
    List<CostSample> samples = [];
    // Of samples: the next one of this frame
    int next = 0;
    // What the batches worked out. Without it the C compiler could leave them out
    float worked = 0;

    List<CostSpark> sparks = [];
    List<string> names = [];
    Dictionary<string, int> numbers = [];
    Atlas atlas = new Atlas { Key = "costs/atlas" };
    SpriteBatch sprites = new SpriteBatch { Key = "costs/sprites", LogicalW = 64, LogicalH = 64 };
    Renderer3d renderer = new Renderer3d { Key = "costs/renderer", Viewport = new Rect(0, 0, 64, 64) };
    Mesh3d box = new Mesh3d { Key = "costs/box" };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        measures = App.Args().Contains("table");
        for (int i = 0; i < Many; i++)
        {
            sparks.Add(new CostSpark { X = i % 32, Y = i / 32, VelocityX = 1, VelocityY = 2 });
            names.Add($"thing{i}");
            numbers[names[i]] = i;
        }
        atlas.SetPixels(1, 1, [255, 255, 255, 255]);
        box.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
    }

    // One batch in each frame, so that what it leaves behind is cleared away as in a game. each: how many it does at a time
    void Measure(string what, int each, Func<int, float> batch)
    {
        if (next == samples.Count) samples.Add(new CostSample { What = what });
        var sample = samples[next];
        next++;
        float start = Sys.Seconds();
        worked += batch(sample.Times);
        float took = Sys.Seconds() - start;
        if (took >= LeastBatch || !measures)
        {
            sample.Seconds.Add(took / (sample.Times * each));
            return;
        }
        // Something else on the machine had made the batches before this one long
        sample.Seconds.Clear();
        sample.Times *= 2;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        next = 0;
        Measure("`List` の中の物を 1 つ動かす (`s.X += s.VelocityX * dt` を、X と Y で)", Many, times => Move(times));
        Measure("2 つの物が当たっているかを、距離で調べる", Few * Few, times => Hit(times));
        Measure("メソッドを呼ぶ (`x = Next(x)`)", Many, times => Call(times));
        Measure("`Dictionary<string, int>` から 1 つ引く", Many, times => LookUp(times));

        Measure("`record struct` を作る (`new Vec2(x, y)`)", Many, times => MakeValues(times));
        Measure("`class` のオブジェクトを作る (フィールドは `float` が 4 つ)", Many, times => MakeObjects(times));
        Measure("`List` を作って 1 つ入れる", Many, times => MakeLists(times));
        Measure("文字列を作る (`$\"thing{i}\"`)", Many, times => MakeStrings(times));

        var target = Gfx.UseTextureEmpty("costs/target", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = Color.Black });
        Measure("`SpriteBatch` で絵を 1 枚描く", Many, times => DrawSprites(times));
        Measure("`Gfx.Draw` を 1 回呼ぶ", Few, times => DrawTriangles(times));
        Gfx.EndPass();
        Measure("`Renderer3d` で物を 1 つ描く", Few, times => DrawBoxes(times));

        Measure("前と同じ `Gfx.UseBuffer` を 1 つ宣言する", Few, times => DeclareBuffers(times));
        Measure("前からある `Phys2d.Body` と `Shape` を 1 組宣言する", Few, times => DeclareBodies(times));
        Phys2d.Step(World(), Tick);

        if (measures && samples.Any(sample => sample.Seconds.Count < Batches)) return;
        if (measures) foreach (var sample in samples) Print(sample);
        Check.That(worked != 0, "nothing was worked out");
        Check.Pass();
    }

    static void Print(CostSample sample)
    {
        float middle = sample.Seconds.OrderBy(seconds => seconds)[sample.Seconds.Count / 2];
        Console.WriteLine($"cost {middle * 1e9f:F1} ns: {sample.What}");
    }

    float Move(int times)
    {
        for (int t = 0; t < times; t++)
        {
            foreach (var spark in sparks)
            {
                spark.X += spark.VelocityX * Tick;
                spark.Y += spark.VelocityY * Tick;
            }
        }
        return sparks[0].X;
    }

    float Hit(int times)
    {
        float hits = 0;
        for (int t = 0; t < times; t++)
        {
            for (int i = 0; i < Few; i++)
            {
                var a = sparks[i];
                for (int j = 0; j < Few; j++)
                {
                    var b = sparks[j];
                    float x = a.X - b.X;
                    float y = a.Y - b.Y;
                    if (x * x + y * y < 4) hits++;
                }
            }
        }
        return hits;
    }

    static float Next(float x) => x * 0.5f + 1;

    static float Call(int times)
    {
        float x = 0;
        for (int i = 0; i < times * Many; i++) x = Next(x);
        return x;
    }

    float LookUp(int times)
    {
        int sum = 0;
        for (int t = 0; t < times; t++)
            foreach (var name in names) sum += numbers[name];
        return sum;
    }

    static float MakeValues(int times)
    {
        var sum = new Vec2(0, 0);
        for (int i = 0; i < times * Many; i++) sum += new Vec2(i, 1);
        return sum.X;
    }

    static float MakeObjects(int times)
    {
        float sum = 0;
        for (int i = 0; i < times * Many; i++)
        {
            var spark = new CostSpark { X = i };
            sum += spark.X;
        }
        return sum;
    }

    static float MakeLists(int times)
    {
        int sum = 0;
        for (int i = 0; i < times * Many; i++)
        {
            List<int> list = [i];
            sum += list.Count;
        }
        return sum;
    }

    static float MakeStrings(int times)
    {
        int sum = 0;
        for (int i = 0; i < times * Many; i++)
        {
            var name = $"thing{i}";
            if (name == "thing") sum++;
        }
        return sum;
    }

    float DrawSprites(int times)
    {
        sprites.Begin();
        for (int i = 0; i < times * Many; i++) sprites.Quad(atlas, White, i % 64, 0, 1, 1);
        sprites.Flush();
        return 0;
    }

    static float DrawTriangles(int times)
    {
        var shader = Gfx.UseShader("costs/shader", Vs, Fs);
        for (int i = 0; i < times * Few; i++) Gfx.Draw(shader, 3, [new Binding("mvp", Mat4.Identity)], Flat);
        return 0;
    }

    float DrawBoxes(int times)
    {
        renderer.Begin(new Camera { Eye = new Vec3(0, 4, -8), Target = Vec3.Zero });
        for (int i = 0; i < times * Few; i++) renderer.Draw(box, Mat4.Translate(new Vec3(i % 8, 0, 0)));
        renderer.End();
        return 0;
    }

    float DeclareBuffers(int times)
    {
        for (int t = 0; t < times; t++)
            for (int i = 0; i < Few; i++) _ = Gfx.UseBuffer(names[i], Triangle, 1);
        return 0;
    }

    static WorldRef2d World() => Phys2d.World("costs", new WorldOptions2d { Gravity = new Vec2(0, 0) });

    float DeclareBodies(int times)
    {
        var world = World();
        for (int t = 0; t < times; t++)
        {
            Phys2d.Begin(world);
            for (int i = 0; i < Few; i++)
            {
                var body = Phys2d.Body(world, names[i], new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(i * 2, 0) });
                Phys2d.Shape(body, "box", new BoxShape2d { HalfSize = new Vec2(0.5f, 0.5f) }, new ShapeOptions { });
            }
        }
        return 0;
    }
}
