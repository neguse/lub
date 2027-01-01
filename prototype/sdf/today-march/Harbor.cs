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

/// The same shape as data/umibozu.slang, for the boats. Who changes one has to change the other.
static class Umibozu
{
    static float Smooth(float a, float b, float k)
    {
        var h = Math.Max(0, Math.Min(1, 0.5f + 0.5f * (b - a) / k));
        return b + (a - b) * h - k * h * (1 - h);
    }

    static float Sign(float x) => x > 0 ? 1 : x < 0 ? -1 : 0;

    static float RoundCone(Vec3 p, Vec3 a, Vec3 b, float ra, float rb)
    {
        var along = b - a;
        var from = p - a;
        var l2 = along.LengthSq();
        var rr = ra - rb;
        var a2 = l2 - rr * rr;
        var t = from.Dot(along);
        var u = t - l2;
        var x2 = (from * l2 - along * t).LengthSq();
        var t2 = t * t * l2;
        var u2 = u * u * l2;
        var k = Sign(rr) * rr * rr * x2;
        if (Sign(u) * a2 * u2 > k) return Math.Sqrt(x2 + u2) / l2 - rb;
        if (Sign(t) * a2 * t2 < k) return Math.Sqrt(x2 + t2) / l2 - ra;
        return (Math.Sqrt(x2 * a2 / l2) + t * rr) / l2 - ra;
    }

    public static float At(Vec3 p, float time)
    {
        var sway = Math.Sin(time * 0.8f) * 0.35f;
        var here = p - new Vec3(1, Math.Sin(time * 0.7f) * 0.2f, 5);
        var body = (here - here.Clamp(new Vec3(0, -1.2f, 0), new Vec3(0, 1.2f, 0))).Length() - 1.3f;
        var head = (here - new Vec3(sway, 2.9f, 0)).Length() - 1.0f;
        var left = RoundCone(here, new Vec3(-1.0f, 1.0f, 0), new Vec3(-2.7f, 1.3f + sway, -0.7f), 0.45f, 0.2f);
        var right = RoundCone(here, new Vec3(1.0f, 1.0f, 0), new Vec3(2.7f, 1.3f - sway, -0.7f), 0.45f, 0.2f);
        var face = here - new Vec3(sway, 3.1f, -0.85f);
        var eyes = new Vec3(Math.Abs(face.X) - 0.36f, face.Y, face.Z).Length() - 0.2f;
        return Math.Min(Smooth(Smooth(Smooth(body, head, 0.8f), left, 0.5f), right, 0.5f), eyes);
    }

    public static Vec3 Normal(Vec3 at, float time, float size)
    {
        var sum = Vec3.Zero;
        for (var i = 0; i < 4; i++)
        {
            var corner = new Vec3((i + 3 >> 1 & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i & 1) * 2 - 1);
            sum += corner * At(at + corner * size, time);
        }
        return sum.Normalize();
    }
}

class Camera
{
    public Vec3 Eye = new Vec3(0, 5.5f, -11);
    public Vec3 Target = new Vec3(0, 0, 3);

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
        var at = new Vec3(At.X, 0, At.Y);
        var gap = Umibozu.At(at, time) - 1.3f;
        if (gap < 0)
        {
            var away = Umibozu.Normal(at, time, 0.01f);
            At -= new Vec2(away.X, away.Z) * gap;
        }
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
        foreach (var boat in boats) boat.Update(dt, time);

        var view = camera.ViewProjection();
        var hulls = Gfx.FrameData(boats.Select(b => new HullData(b.At, b.Heading, b.Height, b.Paint)));
        var lights = Gfx.FrameData(lamps.Select(l => new LampData(l.At, 0, l.Light)));

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.10f, 0.14f, 0.22f) });
        if (Io.LoadText("data/umibozu.slang").Text is { } shape && Io.LoadText("data/shade.slang").Text is { } shade)
        {
            if (Pixels("water", "data/water.vs.slang", shape, shade, "data/wet.slang") is { } water) Gfx.Draw(water, Side * Side * 6, Around(view, lights, 60), new DrawOptions { });
            if (Pixels("monster", "data/box.vs.slang", shape, shade, "data/monster.slang") is { } monster) Gfx.Draw(monster, 36, Around(view, lights, 30), new DrawOptions { });
            if (Pixels("hull", "data/hull.vs.slang", "", shade, "data/dry.slang") is { } hull) Gfx.Draw(hull, 36, [.. Around(view, lights, 8), new Binding("boats", hulls)], new DrawOptions { }, boats.Count);
        }
        Gfx.EndPass();
    }

    List<Binding> Around(Mat4 view, FrameRange lights, float shine) => [
        new Binding("view", view), new Binding("time", time), new Binding("eye", camera.Eye), new Binding("sun", sun.Normalize()),
        new Binding("shine", shine), new Binding("lamp_count", (float)lamps.Count), new Binding("lamps", lights)];

    // Slang has no way to share a file here, so the texts are put one behind the other
    static ShaderRef? Pixels(string key, string corners, string shape, string shade, string path)
    {
        if (Io.LoadText(corners).Text is not { } vertex || Io.LoadText(path).Text is not { } pixels) return null;
        return Gfx.UseShader(key, vertex, $"{shape}{shade}{pixels}");
    }
}
