// The numbers that a game counts go back with its variables: App.Restart begins them anew, and App.Load sets them to those of the saved state.
// The same number comes again for other contents then, and what the game draws has to be what it declares, not what the GPU got under that number before.
// What stays is what the number stood for when the state was saved, if it is still there, and what has a number of Io, which is made from the contents.
// TestAppVersionsChild is asked for a picture by the mouse. It draws what its resources hold and which of them were still there (Keep*), and the opener reads that back.
// The physics compares only the Version of a form that is made of a list, so the child also looks where its floors are, whose height is the number of the picture.
using Lub;

record struct TestAppVersionsHeld(TextureRef Picture, BufferRef Values, Vec4 Kept);

class TestAppVersionsChild : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;

    // One thing for each column
    const string Fs = """
        LUB_TEXTURE2D(picture);
        LUB_TEXTURE2D(drawn);
        StructuredBuffer<float4> values;
        StructuredBuffer<float4> written;
        struct FsUniforms { float4 counted; float4 steady; float4 file; };
        ConstantBuffer<FsUniforms> fu;
        [shader("fragment")] float4 fs_main(float4 at : SV_Position) : SV_Target {
          int x = int(at.x);
          float2 middle = float2(0.5, 0.5);
          if (x == 0) return LUB_SAMPLE_LOD(picture, middle);
          if (x == 1) return values[0];
          if (x == 2) return LUB_SAMPLE_LOD(drawn, middle);
          if (x == 3) return written[0];
          if (x == 4) return fu.counted;
          return x == 5 ? fu.steady : fu.file;
        }
        """;

    const string Fill = """
        RWStructuredBuffer<float4> written;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main(uint3 id : SV_DispatchThreadID) {
          written[id.x] = float4(1.0, 1.0, 1.0, 1.0);
        }
        """;

    static readonly List<string> forms = ["heights", "mesh", "hull", "compound"];

    // Counts the pictures of all, as Atlas and Mesh3d do
    static int made = 0;
    int picture = 0;
    int version = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var mouse = Input.MousePos();
        var asked = (int)mouse.X;
        var fills = (int)mouse.Y % 2 == 1;
        if (asked != picture)
        {
            made++;
            version = made;
            picture = asked;
        }
        var counted = Hold("counted", version, picture);
        var steady = Hold("steady", 1, 1);
        var file = Hold("file", Io.LoadText("data/test_buffer_ints.fs.slang").Version, 1);
        Floor2d(version, picture);
        Floors3d(version, picture);

        var place = (int)mouse.Y / 2;
        var drawn = Gfx.UseTextureEmpty($"drawn{place}", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var written = Gfx.UseBufferEmpty($"written{place}", 16);
        if (fills)
        {
            Gfx.BeginPass(new PassOptions { Target = drawn, ClearColor = new Color(1, 1, 1) });
            Gfx.EndPass();
            Gfx.Dispatch(Gfx.UseComputeShader("fill", Fill), 1, 1, 1, [new Binding("written", written)]);
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(Gfx.UseShader("columns", Vs, Fs), 3,
            [
                new Binding("picture", counted.Picture),
                new Binding("values", counted.Values),
                new Binding("drawn", drawn),
                new Binding("written", written),
                new Binding("counted", counted.Kept),
                new Binding("steady", steady.Kept),
                new Binding("file", file.Kept),
            ],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static void Floor2d(int version, int picture)
    {
        var world = Phys2d.World("main", new WorldOptions2d { });
        Phys2d.Begin(world);
        var floor = Phys2d.Body(world, "floor", new BodyOptions2d { Type = Phys2dBodyType.Static });
        Phys2d.Chain(floor, "chain", [new Vec2(4, picture), new Vec2(2, picture), new Vec2(-2, picture), new Vec2(-4, picture)],
            new ChainOptions2d { Version = version });
        var hit = Phys2d.Raycast(world, new Vec2(0, 50), new Vec2(0, -100), new CollisionFilter(CollisionFilter.All, CollisionFilter.All));
        Stands("chain", hit is { } at ? at.Point.Y : -1, picture);
    }

    // The floors stand in a row, 10 apart
    static void Floors3d(int version, int picture)
    {
        var world = Phys3d.World("main", new WorldOptions3d { });
        Phys3d.Begin(world);
        var floor = Phys3d.Body(world, "floor", new BodyOptions3d { Type = Phys3dBodyType.Static });
        var options = new ShapeOptions { Version = version };
        Phys3d.Shape(floor, "heights", new HeightFieldShape3d { Heights = [picture, picture, picture, picture], XCount = 2, ZCount = 2 }, options);
        Phys3d.Shape(floor, "mesh", new MeshShape3d { Positions = Square(10, picture), Indices = [0, 2, 1, 0, 3, 2] }, options);
        Phys3d.Shape(floor, "hull", new HullShape3d { Points = [.. Square(20, picture), .. Square(20, picture - 1)] }, options);
        var part = new CompoundPart3d(new BoxShape3d { HalfSize = new Vec3(1, 1, 1), Center = new Vec3(30.5f, picture - 1, 0.5f) }, new SurfaceMaterial(1, 0, 0));
        Phys3d.Shape(floor, "compound", new CompoundShape3d([part]), options);
        for (var i = 0; i < forms.Count; i++)
        {
            var hit = Phys3d.Raycast(world, new Vec3(i * 10 + 0.5f, 50, 0.4f), new Vec3(0, -100, 0), new CollisionFilter(CollisionFilter.All, CollisionFilter.All));
            Stands(forms[i], hit is { } at ? at.Point.Y : -1, picture);
        }
    }

    static List<Vec3> Square(float x, float y) => [new Vec3(x, y, 0), new Vec3(x + 1, y, 0), new Vec3(x + 1, y, 1), new Vec3(x, y, 1)];

    static void Stands(string form, float y, int want)
    {
        if (Math.Abs(y - want) > 0.1f) throw new Exception($"the {form} is at {y}, want {want}");
    }

    // Declares a texture, a buffer and a sound of the picture, and tells which of the three were still there.
    static TestAppVersionsHeld Hold(string key, int version, int picture)
    {
        var shade = picture * 16;
        var texture = Gfx.KeepTexture($"{key}_texture", version);
        var buffer = Gfx.KeepBuffer($"{key}_buffer", version);
        var sound = Audio.KeepSound($"{key}_sound", version);
        List<byte> pixels = [(byte)shade, 0, 0, 255];
        List<Vec4> values = [new Vec4(shade / 255.0f, 0, 0, 1)];
        List<float> samples = [shade / 255.0f, 0, 0, 0];
        if (sound == null) _ = Audio.UseSound($"{key}_sound", samples, 1, 8000, version);
        return new TestAppVersionsHeld(
            texture ?? Gfx.UseTexture($"{key}_texture", 1, 1, GfxPixelFormat.Rgba8, pixels, version, new TextureOptions { }),
            buffer ?? Gfx.UseBuffer($"{key}_buffer", values, version),
            new Vec4(texture == null ? 0 : 1, buffer == null ? 0 : 1, sound == null ? 0 : 1, 1));
    }
}

// Before is what the opener does with the app before the Step, Ask says whether to fill the empty resources and which pair of them ("late" is the one that
// comes into use after the state is saved), and Held names what has to be there: "filled", and the numbers under which it kept all three.
record struct TestAppVersionsStep(string App, string Before, int Picture, string Ask, string Held);

class TestAppVersions : IGame
{
    static readonly List<TestAppVersionsStep> steps =
    [
        new TestAppVersionsStep("a", "", 1, "fill", "filled"),
        new TestAppVersionsStep("a", "", 1, "", "filled counted steady file"),
        // The last frame of the old game
        new TestAppVersionsStep("a", "restart", 1, "", "filled counted steady file"),
        // The new game counts from 1 again, and has never filled anything
        new TestAppVersionsStep("a", "", 2, "", "file"),
        new TestAppVersionsStep("a", "", 2, "", "counted steady file"),
        new TestAppVersionsStep("a", "save", 3, "", "steady file"),
        // Number 2 comes again, for another picture
        new TestAppVersionsStep("a", "load", 4, "", "steady file"),
        new TestAppVersionsStep("a", "", 4, "fill", "filled counted steady file"),
        new TestAppVersionsStep("a", "", 4, "fill late", "filled counted steady file"),
        // What the game draws and writes itself is no part of a state
        new TestAppVersionsStep("a", "load", 2, "", "filled steady file"),
        // The same state again and again, as a game that is stopped has it: nothing has to be given a second time
        new TestAppVersionsStep("a", "load", 2, "", "filled counted steady file"),
        // The game of the state has never had these
        new TestAppVersionsStep("a", "load", 2, "late", "counted steady file"),
        new TestAppVersionsStep("b", "", 5, "", ""),
        new TestAppVersionsStep("b", "", 5, "", "counted steady file"),
        // Both have a picture 1, and only the state of a counts now
        new TestAppVersionsStep("b", "load", 2, "", "file"),
        new TestAppVersionsStep("b", "load", 2, "", "counted steady file"),
        // A state of the game before the restart
        new TestAppVersionsStep("b", "save", 3, "", "steady file"),
        new TestAppVersionsStep("b", "restart", 3, "", "counted steady file"),
        new TestAppVersionsStep("b", "", 6, "", "file"),
        new TestAppVersionsStep("b", "load", 2, "", "file"),
        new TestAppVersionsStep("b", "load", 2, "", "counted steady file"),
    ];

    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var target = Gfx.UseTextureEmpty("target", 8, 8, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var a = App.Use("a", "all.tcsb", "TestAppVersionsChild");
        var b = App.Use("b", "all.tcsb", "TestAppVersionsChild");
        if (frame < steps.Count)
        {
            var step = steps[frame];
            var app = step.App == "a" ? a : b;
            if (step.Before == "restart") App.Restart(app);
            var error = step.Before == "save" ? App.Save(app, 0) : step.Before == "load" ? App.Load(app, 0) : null;
            Check.That(error == null, $"step {frame}: {step.Before}: {error ?? ""}");
            var mouse = new Vec2(step.Picture, (step.Ask.Contains("late") ? 2 : 0) + (step.Ask.Contains("fill") ? 1 : 0));
            Check.That(App.Step(app, target, dt, new StepInput { MouseAt = mouse }), $"step {frame}: the frame did not run to its end");
            Gfx.RequestRead("app_versions", target, frame);
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        if (Gfx.TakeRead("app_versions") is { } read) Compare(read);
        frame++;
        if (frame == steps.Count + 2) Check.Pass();
    }

    static void Compare(TextureRead read)
    {
        var step = steps[read.Id];
        var what = $"step {read.Id} ({step.App} {step.Before} {step.Picture})";
        Near(read, 0, 0, step.Picture * 16, $"{what}: the texture");
        Near(read, 1, 0, step.Picture * 16, $"{what}: the buffer");
        var filled = step.Held.Contains("filled") ? 255 : 0;
        Near(read, 2, 0, filled, $"{what}: the texture that the game draws");
        Near(read, 3, 0, filled, $"{what}: the buffer that the game writes");
        Kept(read, 4, step.Held.Contains("counted"), $"{what}: under the number of the picture, ");
        Kept(read, 5, step.Held.Contains("steady"), $"{what}: under the number 1, ");
        Kept(read, 6, step.Held.Contains("file"), $"{what}: under the number of a file, ");
    }

    static void Kept(TextureRead read, int x, bool want, string what)
    {
        Near(read, x, 0, want ? 255 : 0, $"{what}the texture kept");
        Near(read, x, 1, want ? 255 : 0, $"{what}the buffer kept");
        Near(read, x, 2, want ? 255 : 0, $"{what}the sound kept");
    }

    static void Near(TextureRead read, int x, int channel, int want, string what)
    {
        var got = read.Pixels.At(x * 4 + channel);
        Check.That(Math.Abs(got - want) <= 1, $"{what}: got {got}, want {want}");
    }
}
