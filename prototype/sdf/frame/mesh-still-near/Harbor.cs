using Lub;
using Lubx;

/// The sea. data/water.vs.slang and data/hull.vs.slang hold the same function once more.
static class Sea
{
    public static float Height(Vec2 p, float time)
    {
        var height = 0f;
        var size = 0.35f;
        var wave = 0.55f;
        for (var i = 0; i < 4; i++)
        {
            height += size * Math.Sin(p.X * wave + time * 1.3f + i) * Math.Cos(p.Y * wave * 0.8f - time);
            size *= 0.5f;
            wave *= 1.9f;
        }
        return height;
    }
}

/// The sea monster as lubx has it today: a tree that the CPU turns into a mesh.
static class Umibozu
{
    public static SdfShape Model(float time)
    {
        var sway = Math.Sin(time * 0.8f) * 0.35f;
        var body = Sdf.Sphere(1.3f).Elongate(new Vec3(0, 1.2f, 0));
        var head = Sdf.Sphere(1.0f).Move(new Vec3(sway, 2.9f, 0));
        var left = Sdf.RoundCone(new Vec3(-1.0f, 1.0f, 0), new Vec3(-2.7f, 1.3f + sway, -0.7f), 0.45f, 0.2f);
        var right = Sdf.RoundCone(new Vec3(1.0f, 1.0f, 0), new Vec3(2.7f, 1.3f - sway, -0.7f), 0.45f, 0.2f);
        var eyes = Sdf.Sphere(0.2f).Move(new Vec3(0.36f, 0, 0)).MirrorX().Move(new Vec3(sway, 3.1f, -0.85f));
        return body.Smin(head, 0.8f).Smin(left, 0.5f).Smin(right, 0.5f).Paint(Color.Hex(0x24384A)).Union(eyes.Paint(Color.Hex(0xF5D76E))).Move(new Vec3(1, Math.Sin(time * 0.7f) * 0.2f, 5));
    }
}

class Camera
{
    public Vec3 Eye = new Vec3(1, 2.6f, 1.2f);
    public Vec3 Target = new Vec3(1, 2.2f, 5);

    public Mat4 ViewProjection()
    {
        var (width, height) = Gfx.Size();
        return Mat4.PerspectiveLh(0.9f, (float)width / height, 0.1f, 200) * Mat4.LookAtLh(Eye, Target, Vec3.Up);
    }
}

class Lamp
{
    public required Vec3 At;
    public required Color Light;
}

class Boat
{
    public required string Name;
    public required Vec2 At;
    public required Color Paint;
    public Lamp? Lantern = null;
    public float Heading = 0;
    public float Height = 0;

    public void Update(float dt, float time)
    {
        Heading += dt * 0.25f;
        At += new Vec2(Math.Cos(Heading), Math.Sin(Heading)) * (dt * 1.5f);
        Height = Sea.Height(At, time);
        if (Lantern is { } lantern) lantern.At = new Vec3(At.X, Height + 1.6f, At.Y);
    }
}

// The same as Boat in data/hull.vs.slang
record struct HullData(Vec2 At, float Heading, float Height, Color Paint);

// The same as Lamp in data/shade.fs.slang
record struct LampData(Vec3 At, float Pad, Color Light);

class Harbor : IGame
{
    const int Side = 96;

    float time = 0;
    Camera camera = new Camera { };
    Vec3 sun = new Vec3(0.5f, 0.6f, -0.4f);
    List<Boat> boats = [];
    List<Lamp> lamps = [];
    const int Cells = 64;
    Mesh3d monster = new Mesh3d { Key = "umibozu" };

    public void Init()
    {
        for (var i = 0; i < 12; i++)
        {
            var boat = new Boat { Name = $"boat {i}", At = new Vec2(i % 4 * 4 - 6, i / 4 * 4 - 3), Paint = Color.Hex(0xE07040 + i * 0x0A0F05), Heading = i * 0.7f };
            boats.Add(boat);
            if (i % 3 != 0) continue;
            var lantern = new Lamp { At = Vec3.Zero, Light = new Color(1, 0.7f, 0.3f) };
            boat.Lantern = lantern;
            lamps.Add(lantern);
        }
    }

    public void Frame(float dt)
    {
        time += dt;
        Probe.Tick();
        foreach (var boat in boats) boat.Update(dt, time);

        var view = camera.ViewProjection();
        var hulls = Gfx.FrameData(boats.Select(b => new HullData(b.At, b.Heading, b.Height, b.Paint)));
        var lights = Gfx.FrameData(lamps.Select(l => new LampData(l.At, 0, l.Light)));

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.10f, 0.14f, 0.22f) });
        if (Assets.Shader("water", "data/water.vs.slang", "data/shade.fs.slang") is { } water)
        {
            Gfx.Draw(water, Side * Side * 6, [
                new Binding("view", view), new Binding("time", time), new Binding("eye", camera.Eye), new Binding("sun", sun.Normalize()),
                new Binding("shine", 60f), new Binding("lamp_count", (float)lamps.Count), new Binding("lamps", lights)], new DrawOptions { });
        }
        if (Assets.Shader("hull", "data/hull.vs.slang", "data/shade.fs.slang") is { } hull)
        {
            Gfx.Draw(hull, 36, [
                new Binding("view", view), new Binding("time", time), new Binding("eye", camera.Eye), new Binding("sun", sun.Normalize()),
                new Binding("shine", 8f), new Binding("lamp_count", (float)lamps.Count), new Binding("lamps", lights), new Binding("boats", hulls)], new DrawOptions { }, boats.Count);
        }
        monster.SetSdf(Umibozu.Model(1), Cells);
        monster.Ensure();
        if (Assets.Shader("monster", "data/mesh.vs.slang", "data/shade.fs.slang") is { } skin && monster.Vb is { } verts && monster.Ib is { } indices)
        {
            Gfx.Draw(skin, monster.IndexCount, [
                new Binding("view", view), new Binding("eye", camera.Eye), new Binding("sun", sun.Normalize()), new Binding("verts", verts), new Binding("indices", indices),
                new Binding("shine", 30f), new Binding("lamp_count", (float)lamps.Count), new Binding("lamps", lights)], new DrawOptions { });
        }
        Gfx.EndPass();
    }
}
