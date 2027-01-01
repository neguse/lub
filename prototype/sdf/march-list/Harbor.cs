using Lub;
using Lubx;

/// The sea. The boats and the picture ask the same function.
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

    public static Vec3 Normal(Vec2 p, float time)
    {
        var here = Height(p, time);
        return new Vec3(here - Height(p + new Vec2(0.05f, 0), time), 0.05f, here - Height(p + new Vec2(0, 0.05f), time)).Normalize();
    }
}

/// 海坊主。船も、海の泡も、影も、絵も、この同じ関数にたずねる。
static class Umibozu
{
    public static SdfSurface At(SdfPoint p, float time)
    {
        var sway = Math.Sin(time * 0.8f) * 0.35f;
        var here = p.Move(new Vec3(1, Math.Sin(time * 0.7f) * 0.2f, 5));
        var body = here.Elongate(new Vec3(0, 1.2f, 0)).Sphere(1.3f);
        var head = here.Move(new Vec3(sway, 2.9f, 0)).Sphere(1.0f);
        var left = here.RoundCone(new Vec3(-1.0f, 1.0f, 0), new Vec3(-2.7f, 1.3f + sway, -0.7f), 0.45f, 0.2f);
        var right = here.RoundCone(new Vec3(1.0f, 1.0f, 0), new Vec3(2.7f, 1.3f - sway, -0.7f), 0.45f, 0.2f);
        var eyes = here.Move(new Vec3(sway, 3.1f, -0.85f)).MirrorX().Move(new Vec3(0.36f, 0, 0)).Sphere(0.2f);
        return body.Smin(head, 0.8f).Smin(left, 0.5f).Smin(right, 0.5f).Paint(Color.Hex(0x24384A)).Union(eyes.Paint(Color.Hex(0xF5D76E)));
    }

    /// これで包める。
    public static readonly Vec3 Low = new Vec3(-2.6f, -1.6f, 3);
    public static readonly Vec3 High = new Vec3(4.6f, 4.6f, 7);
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
        var gap = Umibozu.At(new SdfPoint(at), time).Distance - 1.3f;
        if (gap < 0)
        {
            var away = SdfMarch.Normal(p => Umibozu.At(p, time), at, 0.01f);
            At -= new Vec2(away.X, away.Z) * gap;
        }
        Height = Sea.Height(At, time);
        if (Lantern is { } lantern) lantern.At = new Vec3(At.X, Height + 1.6f, At.Y);
    }
}

/// How a boat lies on the sea.
record struct Pose(Vec3 At, Vec3 Front, Vec3 Up, Vec3 Right)
{
    public static Pose Of(Boat boat, float time)
    {
        var up = Sea.Normal(boat.At, time);
        var ahead = new Vec3(Math.Cos(boat.Heading), 0, Math.Sin(boat.Heading));
        var right = up.Cross(ahead).Normalize();
        return new Pose(new Vec3(boat.At.X, boat.Height + 0.15f, boat.At.Y), right.Cross(up), up, right);
    }

    public Vec3 Turn(Vec3 v) => Front * v.X + Up * v.Y + Right * v.Z;
}

/// What the pixels get.
record struct Spot(Vec3 At, Vec3 Normal, Color Paint);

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

        var field = SdfField.Of(Umibozu.Low, Umibozu.High, 64);
        var far = Gpu.Fill("far", field.Points(), i => Umibozu.At(new SdfPoint(field.Point(i)), time).Distance);
        var squares = Gpu.Collect("squares", field.Edges(), 32768, i => field.Square(far, i));

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.10f, 0.14f, 0.22f) });
        Gpu.Draw(Side * Side * 6, (i, k) => Water(i, camera.ViewProjection()), spot => Wet(spot), new DrawOptions { });
        Gpu.Draw(squares.Most * 6, (i, k) => Placed(i / 6 < squares.Count() ? field.Corner(far, squares.At(i / 6), i % 6) : null, camera.ViewProjection()), at => Skin(at), new DrawOptions { });
        Gpu.Draw(36, (i, k) => Hull(i, boats[k], camera.ViewProjection()), spot => Shade(spot, 8), new DrawOptions { }, many: boats.Count);
        Gfx.EndPass();
    }

    Corner<Spot> Water(int i, Mat4 view)
    {
        var square = i / 6;
        var (x, y) = Turn(i % 6);
        var p = new Vec2((square % Side + x) * 0.3f - 14.4f, (square / Side + y) * 0.3f - 6);
        var at = new Vec3(p.X, Sea.Height(p, time), p.Y);
        return new Corner<Spot>(view * Vec4.FromVec3(at, 1), new Spot(at, Sea.Normal(p, time), new Color(0.05f, 0.25f, 0.33f)));
    }

    /// 海の画素。海坊主のまわりに泡が立ち、影が落ちる。
    Color? Wet(Spot spot)
    {
        var gap = Umibozu.At(new SdfPoint(spot.At), time).Distance;
        var foam = Math.Max(0, 1 - gap * 2.5f) * 0.8f;
        var light = 0.45f + 0.55f * SdfMarch.Light(p => Umibozu.At(p, time), spot.At, sun.Normalize(), 0.05f, 8, 0.12f);
        var paint = new Color((spot.Paint.R + foam) * light, (spot.Paint.G + foam) * light, (spot.Paint.B + foam) * light);
        return Shade(spot with { Paint = paint }, 60);
    }

    static Corner<Vec3> Placed(Vec3? at, Mat4 view) => at is { } there ? new Corner<Vec3>(view * Vec4.FromVec3(there, 1), there) : new Corner<Vec3>(new Vec4(0, 0, 2, 1), Vec3.Zero);

    Color? Skin(Vec3 at)
    {
        var rgb = Umibozu.At(new SdfPoint(at), time).Rgb;
        return Shade(new Spot(at, SdfMarch.Normal(p => Umibozu.At(p, time), at, 0.005f), new Color(rgb.X, rgb.Y, rgb.Z)), 30);
    }

    /// 海坊主の画素。back は、包む箱の奥の面の点。
    Pixel? Monster(Vec3 back, Mat4 view)
    {
        if (SdfMarch.Hit(p => Umibozu.At(p, time), Umibozu.Low, Umibozu.High, camera.Eye, back) is not { } hit) return null;
        var rgb = hit.Surface.Rgb;
        if (Shade(new Spot(hit.At, hit.Normal, new Color(rgb.X, rgb.Y, rgb.Z)), 30) is not { } color) return null;
        return new Pixel(color, SdfMarch.Depth(hit.At, view));
    }

    static (int X, int Y) Turn(int i) => i switch { 0 => (0, 0), 1 or 3 => (0, 1), 2 or 5 => (1, 0), _ => (1, 1) };

    static readonly List<Vec3> Sides = [new Vec3(1, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, -1, 0), new Vec3(0, 0, 1), new Vec3(0, 0, -1)];

    Corner<Spot> Hull(int i, Boat boat, Mat4 view)
    {
        var normal = Sides[i / 6];
        var (x, y) = Turn(i % 6);
        var across = new Vec3(normal.Y, normal.Z, normal.X);
        var box = normal + across * (x * 2 - 1) + normal.Cross(across) * (y * 2 - 1);
        var scale = new Vec3(0.9f, 0.35f, box.Y > 0 ? 0.45f : 0.3f);
        var pose = Pose.Of(boat, time);
        var at = pose.At + pose.Turn(box * scale);
        return new Corner<Spot>(view * Vec4.FromVec3(at, 1), new Spot(at, pose.Turn(normal), boat.Paint));
    }

    /// Sun, lamps and a shine.
    Color? Shade(Spot spot, float shine)
    {
        var normal = spot.Normal.Normalize();
        var eye = (camera.Eye - spot.At).Normalize();
        var half = (eye + sun.Normalize()).Normalize();
        var light = Math.Max(normal.Dot(sun.Normalize()), 0) * 0.8f + 0.2f;
        var red = light;
        var green = light;
        var blue = light;
        foreach (var lamp in lamps)
        {
            var to = lamp.At - spot.At;
            var strength = Math.Max(normal.Dot(to.Normalize()), 0) * 6 / (1 + to.LengthSq());
            red += lamp.Light.R * strength;
            green += lamp.Light.G * strength;
            blue += lamp.Light.B * strength;
        }
        var glint = Math.Pow(Math.Max(normal.Dot(half), 0), shine) * 0.6f;
        return new Color(spot.Paint.R * red + glint, spot.Paint.G * green + glint, spot.Paint.B * blue + glint);
    }
}
