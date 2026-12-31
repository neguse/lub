// Throwaway. The sea and the boats of prototype/hot/melted, with the CPU doing the work of the GPU. The functions of the corners and of the pixels are those of
// that game, and Paint does what cs-lib/lub/Gpu.cs says that a draw means. It prints how long the corners and the pixels of a frame take.
//   lub prototype/cpu/harbor/Harbor.csproj --headless --control --backend vulkan:lavapipe -- <1280x720|640x360|400x240>
using Lub;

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

class Camera
{
    public Vec3 Eye = new Vec3(0, 5.5f, -11);
    public Vec3 Target = new Vec3(0, 0, 3);

    public Mat4 ViewProjection(int width, int height)
    {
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


/// The picture that the CPU paints. Triangle is Picture.Triangle of cs-lib/lub/Gpu.cs, with the mixing of a Spot written out.
class Paint
{
    public int Width = 0;
    public int Height = 0;
    public int Calls = 0; // of the function of the pixels
    List<Color> colors = [];
    List<float> depths = [];
    int version = 0;

    public void Clear(Color color)
    {
        colors.Clear();
        depths.Clear();
        for (var i = 0; i < Width * Height; i++)
        {
            colors.Add(color);
            depths.Add(1);
        }
    }

    static float Snap(float x) => Math.Floor(x * 256 + 0.5f) / 256;

    static Vec3 MixThree(Vec3 a, Vec3 b, Vec3 c, float ofA, float ofB, float ofC) => a * ofA + b * ofB + c * ofC;

    static Spot Mix(Spot a, Spot b, Spot c, float ofA, float ofB, float ofC) => new Spot(
        MixThree(a.At, b.At, c.At, ofA, ofB, ofC),
        MixThree(a.Normal, b.Normal, c.Normal, ofA, ofB, ofC),
        new Color(a.Paint.R * ofA + b.Paint.R * ofB + c.Paint.R * ofC, a.Paint.G * ofA + b.Paint.G * ofB + c.Paint.G * ofC, a.Paint.B * ofA + b.Paint.B * ofB + c.Paint.B * ofC));

    public void Triangle(Corner<Spot> a, Corner<Spot> b, Corner<Spot> c, Func<Spot, Color?> pixel)
    {
        if (a.At.W <= 0 || b.At.W <= 0 || c.At.W <= 0) return;
        var (ax, ay) = (Snap((a.At.X / a.At.W + 1) * 0.5f * Width), Snap((1 - a.At.Y / a.At.W) * 0.5f * Height));
        var (bx, by) = (Snap((b.At.X / b.At.W + 1) * 0.5f * Width), Snap((1 - b.At.Y / b.At.W) * 0.5f * Height));
        var (cx, cy) = (Snap((c.At.X / c.At.W + 1) * 0.5f * Width), Snap((1 - c.At.Y / c.At.W) * 0.5f * Height));
        var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (area <= 0) return;
        var left = Math.Max((int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))), 0);
        var right = Math.Min((int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))), Width);
        var top = Math.Max((int)Math.Floor(Math.Min(ay, Math.Min(by, cy))), 0);
        var bottom = Math.Min((int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))), Height);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var (px, py) = (x + 0.5f, y + 0.5f);
                var toA = ((bx - px) * (cy - py) - (by - py) * (cx - px)) / area;
                var toB = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) / area;
                var toC = ((ax - px) * (by - py) - (ay - py) * (bx - px)) / area;
                if (toA < 0 || toB < 0 || toC < 0) continue;
                var depth = toA * a.At.Z / a.At.W + toB * b.At.Z / b.At.W + toC * c.At.Z / c.At.W;
                if (depth < 0 || depth > 1) continue;
                var (wa, wb, wc) = (toA / a.At.W, toB / b.At.W, toC / c.At.W);
                var all = wa + wb + wc;
                Calls++;
                if (pixel(Mix(a.Passed, b.Passed, c.Passed, wa / all, wb / all, wc / all)) is not { } color) continue;
                if (depth >= depths[y * Width + x]) continue;
                depths[y * Width + x] = depth;
                colors[y * Width + x] = color;
            }
        }
    }

    static byte Byte(float x) => (byte)(int)(Math.Clamp(x, 0f, 1f) * 255 + 0.5f);

    const string Whole = """
        struct Out { float2 uv : TEXCOORD0; float4 at : SV_Position; };
        [shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) { Out o; o.uv = float2(i == 1 ? 2.0 : 0.0, i == 2 ? 2.0 : 0.0); o.at = float4(o.uv.x * 2.0 - 1.0, 1.0 - o.uv.y * 2.0, 0.0, 1.0); return o; }
        """;

    const string Copy = """
        LUB_TEXTURE2D(picture);
        [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target { return LUB_SAMPLE(picture, uv); }
        """;

    /// Gives the picture to the GPU, which only shows it.
    public void Show()
    {
        List<byte> bytes = [];
        foreach (var color in colors)
        {
            bytes.Add(Byte(color.R));
            bytes.Add(Byte(color.G));
            bytes.Add(Byte(color.B));
            bytes.Add(255);
        }
        version++;
        var texture = Gfx.UseTexture("cpu picture pixels", Width, Height, GfxPixelFormat.Rgba8, bytes, version, new TextureOptions { Filter = GfxFilter.Nearest });
        Gfx.Draw(Gfx.UseShader("cpu picture", Whole, Copy), 3, [new Binding("picture", texture)], new DrawOptions { Cull = GfxCull.None, Depth = false });
    }
}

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

    const int Frames = 12;
    const float Step = 1f / 60;

    Paint paint = new Paint { };
    List<float> cornerMs = [];
    List<float> pixelMs = [];
    List<float> showMs = [];
    int frame = 0;

    static float Middle(List<float> all) => all.OrderBy(x => x)[all.Count / 2];

    public void Frame(float dt)
    {
        if (frame == 0)
        {
            var args = App.Args();
            var (width, height) = (args.Count > 0 ? args[0] : "") switch { "640x360" => (640, 360), "400x240" => (400, 240), _ => (1280, 720) };
            paint.Width = width;
            paint.Height = height;
        }
        frame++;
        // The same steps in every run, so that every run paints the same pictures
        time += Step;
        foreach (var boat in boats) boat.Update(Step, time);

        var view = camera.ViewProjection(paint.Width, paint.Height);
        var from = Sys.Seconds();
        List<Corner<Spot>> water = [];
        for (var i = 0; i < Side * Side * 6; i++) water.Add(Water(i, view));
        List<Corner<Spot>> hulls = [];
        for (var k = 0; k < boats.Count; k++)
        {
            for (var i = 0; i < 36; i++) hulls.Add(Hull(i, boats[k], view));
        }
        var cornered = Sys.Seconds();
        paint.Calls = 0;
        paint.Clear(new Color(0.10f, 0.14f, 0.22f));
        for (var i = 0; i + 2 < water.Count; i += 3) paint.Triangle(water[i], water[i + 1], water[i + 2], spot => Shade(spot, 60));
        for (var i = 0; i + 2 < hulls.Count; i += 3) paint.Triangle(hulls[i], hulls[i + 1], hulls[i + 2], spot => Shade(spot, 8));
        var painted = Sys.Seconds();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.10f, 0.14f, 0.22f) });
        paint.Show();
        Gfx.EndPass();
        var shown = Sys.Seconds();

        cornerMs.Add((cornered - from) * 1000);
        pixelMs.Add((painted - cornered) * 1000);
        showMs.Add((shown - painted) * 1000);
        if (frame != Frames) return;
        Console.WriteLine($"cpu harbor {paint.Width}x{paint.Height}: corners {Middle(cornerMs)} ms for {water.Count + hulls.Count}, pixels {Middle(pixelMs)} ms for {paint.Calls} calls, show {Middle(showMs)} ms, of {Frames} frames");
    }

    Corner<Spot> Water(int i, Mat4 view)
    {
        var square = i / 6;
        var (x, y) = Turn(i % 6);
        var p = new Vec2((square % Side + x) * 0.3f - 14.4f, (square / Side + y) * 0.3f - 6);
        var at = new Vec3(p.X, Sea.Height(p, time), p.Y);
        return new Corner<Spot>(view * Vec4.FromVec3(at, 1), new Spot(at, Sea.Normal(p, time), new Color(0.05f, 0.25f, 0.33f)));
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
