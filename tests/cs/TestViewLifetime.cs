// What a call of the engine returned does not change when the same call runs again: neither a list nor Bytes, which point into memory of the engine.
// Bytes are valid until the end of the frame that returned them. Reading them in the next frame is an error, but not reading their Count, which is a field.
using Lub;

class TestViewLifetime : IGame
{
    const string fontPath = "data/fonts/MPLUS1p-subset.ttf";
    // Code points of "い" and "ほ"
    const int cpI = 0x3044;
    const int cpHo = 0x307B;

    int frame = 0;
    int step = 0;
    Bytes? held = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    // Turns ASCII contents into a string (to compare the contents of views)
    static string Text(Bytes view)
    {
        var o = "";
        for (int i = 0; i < view.Count; i++)
            o = $"{o}{Texts.CharOf(view.At(i))}";
        return o;
    }

    static List<T> Copy<T>(List<T> list) => [.. list];

    static void Same<T>(List<T> now, List<T> before, Func<T, T, bool> equal, string what)
    {
        Check.That(now.Count == before.Count, $"{what}: length changed {before.Count} -> {now.Count}");
        for (int i = 0; i < before.Count; i++)
        {
            if (!equal(now[i], before[i]))
            {
                Check.Fail($"{what}: element {i} changed");
                return;
            }
        }
    }

    static List<float> SphereGrid(int n, float r)
    {
        List<float> grid = [];
        float c = (n - 1) / 2.0f;
        for (int z = 0; z < n; z++)
        {
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float dz = z - c;
                    grid.Add(Math.Sqrt(dx * dx + dy * dy + dz * dz) - r);
                }
            }
        }
        return grid;
    }

    static WorldRef2d PhysicsWorld(string key, float x)
    {
        var world = Phys2d.World(key, new WorldOptions2d { Gravity = new Vec2(0, 0), FixedDt = 1.0f / 60.0f });
        Phys2d.Begin(world);
        var body = Phys2d.Body(world, "body", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(x, 0) });
        _ = Phys2d.Shape(body, "box", new BoxShape2d { HalfSize = new Vec2(1, 1) }, new ShapeOptions { Density = 0 });
        _ = Phys2d.Step(world, 1.0f / 60.0f);
        return world;
    }

    static List<SdfNode> SdfOne(MeshSdfOp op, List<float> ps)
    {
        var node = new SdfNode(op, -1, -1, [], "");
        foreach (var p in ps)
            node.Params.Add(p);
        List<SdfNode> nodes = [];
        nodes.Add(node);
        return nodes;
    }

    // Calls the same function twice, and checks that what the first call returned is still the same.
    bool FirstFrame()
    {
        if (Io.LoadBytes(fontPath).Data is not { } ttf)
        {
            Check.That(frame < 300, $"font did not load: {fontPath}");
            return false;
        }

        held = ttf;

        var glyph = Font.Glyph(ttf, cpI, 32) ?? throw new Exception("no glyph");
        var coverage = Copy(glyph.Coverage);
        _ = Font.Glyph(ttf, cpHo, 64);
        Same(glyph.Coverage, coverage, (a, b) => a == b, "font.glyph");

        var mesh = Font.GlyphMesh(ttf, cpHo) ?? throw new Exception("no glyph mesh");
        var positions = Copy(mesh.Mesh.Positions);
        var indices = Copy(mesh.Mesh.Indices);
        _ = Font.GlyphMesh(ttf, cpI);
        _ = Font.GlyphMesh(ttf, cpHo, 0.0005f);
        Same(mesh.Mesh.Positions, positions, (a, b) => a == b, "font.glyph_mesh positions");
        Same(mesh.Mesh.Indices, indices, (a, b) => a == b, "font.glyph_mesh indices");

        var nets = Mesh.SurfaceNets(SphereGrid(8, 2.5f), 8, 8, 8, 1, new Vec3(0, 0, 0));
        var netsPositions = Copy(nets.Positions);
        _ = Mesh.SurfaceNets(SphereGrid(12, 4.5f), 12, 12, 12, 1, new Vec3(0, 0, 0));
        Same(nets.Positions, netsPositions, (a, b) => a == b, "mesh.surface_nets positions");

        var small = Mesh.SdfMesh(SdfOne(MeshSdfOp.Sphere, [0.3f]), 0, 16, 0);
        var boundsMin = small.BoundsMin;
        var smallPositions = Copy(small.Positions);
        _ = Mesh.SdfMesh(SdfOne(MeshSdfOp.Box, [0.8f, 0.5f, 0.6f]), 0, 16, 0);
        Check.That(small.BoundsMin == boundsMin, "mesh.sdf_mesh bounds_min");
        Same(small.Positions, smallPositions, (a, b) => a == b, "mesh.sdf_mesh positions");

        var left = PhysicsWorld("view_left", -3);
        var right = PhysicsWorld("view_right", 3);
        var dbg = Phys2d.Debug(left, new DebugOptions2d { Shapes = true });
        Check.That(dbg.Polygons.Count == 1, $"phys2d debug: {dbg.Polygons.Count} polygons, want 1");
        var corners = Copy(dbg.Polygons[0].Points);
        _ = Phys2d.Debug(right, new DebugOptions2d { Shapes = true, Bounds = true });
        Check.That(dbg.Polygons.Count == 1, "phys2d debug polygons: the length changed");
        Same(dbg.Polygons[0].Points, corners, (a, b) => a == b, "phys2d debug polygons");

        var path = ".lub/view_lifetime.txt";
        Check.That(Io.SaveText(path, "first content") == null, "io.save_text failed");
        var first = Io.LoadBytes(path).Data;
        Check.That(Io.SaveText(path, "second content, longer than the first") == null, "io.save_text failed");
        var second = Io.LoadBytes(path).Data;
        Check.That((second is { } after ? Text(after) : "") == "second content, longer than the first", "io.load_bytes: reload missing");
        Check.That((first is { } before ? Text(before) : "") == "first content", "io.load_bytes: earlier bytes changed by the reload");
        return true;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        if (held is not { } bytes)
        {
            _ = FirstFrame();
            return;
        }
        if (step == 0)
        {
            step = 1;
            Check.That(bytes.Count > 0, "Count of Bytes from the last frame");
            Check.Error("bytes index", "used after the frame that gave them");
            _ = bytes.At(0);
            return;
        }
        Check.Pass();
    }
}
