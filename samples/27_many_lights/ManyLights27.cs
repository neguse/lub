// A hall with hundreds of lamps that float around. Each of them shines on what is near it, and no pixel looks at all of them:
// in every frame the GPU finds out which lamps reach which part of the picture (Lamps.cs), and a pixel asks only for those of its own part.
//
// Run: lub samples/27_many_lights/ManyLights27.csproj
// Right and left: twice as many lamps, and half as many. Space: show how many lamps each pixel looks at, from blue (none) to red (32).
// Words after --: lamps=1024 begins with so many, reach=2 lets their light come so far (in meters), all lets every pixel look at every lamp, count begins with the picture of the numbers,
// and still stops the camera and the lamps.

using Lub;
using Lubx;

// What a corner of the spot of a lamp passes on to its pixels. At goes from -1 to 1.
record struct Spot(Vec2 At, Vec3 Color);

class ManyLights27 : IGame
{
    const int MostLamps = 16384;

    // What every pass that draws the hall has in common
    static readonly DrawOptions Solid = new DrawOptions { };
    static readonly DrawOptions Glowing = new DrawOptions { Blend = Blends.Additive, DepthWrite = false, Cull = GfxCull.None };

    int lamps = 256;
    // How far the light of a lamp comes, in meters. Some come a third less far, and some a third farther
    float reach = 3;
    bool isAsking = false;
    bool isCounting = false;
    bool isStill = false;
    float time = 0;

    public void Init()
    {
        foreach (var word in App.Args())
        {
            if (word == "all") isAsking = true;
            else if (word == "count") isCounting = true;
            else if (word == "still") isStill = true;
            else if (word.Cut("=") is { } one && one.Before == "lamps" && one.After.ToIntOrNull() is { } number) lamps = Math.Clamp(number, 1, MostLamps);
            else if (word.Cut("=") is { } other && other.Before == "reach" && other.After.ToFloatOrNull() is { } meters) reach = Math.Max(meters, 0.1f);
            else Console.WriteLine($"unknown word: {word}");
        }
    }

    public void Frame(float dt)
    {
        if (!isStill) time += dt;
        if (Input.KeyPressed(Key.Right)) lamps = Math.Min(lamps * 2, MostLamps);
        if (Input.KeyPressed(Key.Left)) lamps = Math.Max(lamps / 2, 1);
        if (Input.KeyPressed(Key.Space)) isCounting = !isCounting;

        var (width, height) = Gfx.Size();
        var color = Assets.RenderTarget("lamps/color", width, height, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var normal = Assets.RenderTarget("lamps/normal", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        var depth = Assets.RenderTarget("lamps/depth", width, height, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
        var lit = Assets.RenderTarget("lamps/lit", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);

        // The camera goes up and down the hall and looks around
        var eye = new Vec3(Math.Sin(time * 0.11f) * 1.2f, 1.7f, -Math.Cos(time * 0.05f) * (Hall.HalfZ - 4));
        var ahead = new Vec3(Math.Sin(time * 0.13f) * 0.5f, 0.05f, 1);
        var toView = Mat4.LookAtLh(eye, eye + ahead, Vec3.Up);
        var proj = Mat4.PerspectiveLh(MathUtil.Radians(60), (float)width / height, 0.1f, 80);

        DrawHall(color, normal, depth, toView, proj * toView);

        // Together the lamps are always about as bright
        var (count, now, far, strength) = (lamps, time, reach, 1.6f * Math.Sqrt(256f / lamps));
        var all = Gpu.Fill("lamps/lamps", count, i => Light.LampAt(i, now, toView, far, strength));
        var clusters = new Clusters(new Vec2(proj.M00, proj.M11), count);
        var blocks = Gpu.Fill("lamps/blocks", clusters.AllBlockWords(), i => clusters.BlockWord(all, i));
        var words = Gpu.Fill("lamps/words", clusters.AllWords(), i => clusters.Word(all, blocks, i));

        // From the depth of a pixel to where it is
        var fromDepth = new Vec2(proj.M22, proj.M23);
        if (isCounting) Fill.Paint(lit, Gpu.Pixels<Vec2, Color>(uv => Counted(uv, depth, fromDepth, clusters, words)));
        else if (isAsking) Fill.Paint(lit, Gpu.Pixels<Vec2, Color>(uv => Shone(uv, color, normal, depth, fromDepth, clusters.Lens, place => OfAll(place, all, count))));
        else Fill.Paint(lit, Gpu.Pixels<Vec2, Color>(uv => Shone(uv, color, normal, depth, fromDepth, clusters.Lens, place => OfCluster(place, all, clusters, words, clusters.Of(uv, place.At.Z)))));

        if (!isCounting)
        {
            // A lamp itself is a round spot that faces the camera
            Gfx.BeginPass(new PassOptions { Target = lit, DepthTarget = depth, Load = GfxLoadAction.Load });
            Gpu.Draw(6, (i, k) => SpotCorner(proj, all.At(k), i), spot => SpotPixel(spot), Glowing, many: count);
            Gfx.EndPass();
        }
        var isLight = !isCounting;
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Presented(Gpu.Sample(lit, uv), isLight)));
    }

    static void DrawHall(TextureRef color, TextureRef normal, TextureRef depth, Mat4 toView, Mat4 toScreen)
    {
        Gfx.BeginPass(new PassOptions { Target = color, ExtraTargets = [new ColorTarget(normal, Color.Clear)], DepthTarget = depth });
        Gpu.DrawWith(Hall.ColumnCorners, Gpu.Corners((i, k) => Hall.ColumnCorner(toScreen, i, k)), Gpu.Pixels<Seen, Stone>(seen => Hall.ColumnPixel(toView, seen)), Solid, many: Hall.Columns);
        Gpu.DrawWith(Hall.VaultCorners, Gpu.Corners((i, k) => Hall.VaultCorner(toScreen, i, k)), Gpu.Pixels<Seen, Stone>(seen => Hall.VaultPixel(toView, seen)), Solid, many: Hall.Bays);
        Gpu.DrawWith(Hall.RoomCorners, Gpu.Corners((i, k) => Hall.RoomCorner(toScreen, i)), Gpu.Pixels<Seen, Stone>(seen => Hall.RoomPixel(toView, seen)), Solid);
        Gfx.EndPass();
    }

    // ---- The functions that the GPU runs for a pixel of the picture

    static float DepthAt(Vec2 uv, TextureRef depth, Vec2 fromDepth) => fromDepth.Y / (Gpu.Sample(depth, uv).R - fromDepth.X);

    static Color? Shone(Vec2 uv, TextureRef color, TextureRef normal, TextureRef depth, Vec2 fromDepth, Vec2 lens, Func<Place, Vec3> lightOn)
    {
        var z = DepthAt(uv, depth, fromDepth);
        var at = new Vec3((uv.X * 2 - 1) / lens.X, (1 - uv.Y * 2) / lens.Y, 1) * z;
        var stone = Gpu.Sample(color, uv);
        var facing = Gpu.Sample(normal, uv);
        var place = new Place(at, new Vec3(facing.R, facing.G, facing.B).Normalize(), new Vec3(stone.R, stone.G, stone.B), stone.A);
        var light = lightOn(place) + place.Color * 0.01f;
        return new Color(light.X, light.Y, light.Z);
    }

    // The light of all lamps, one after the other.
    static Vec3 OfAll(Place place, GpuList<Lamp> lamps, int count)
    {
        var light = Vec3.Zero;
        for (var i = 0; i < count; i++) light += Light.Sent(place, lamps.At(i));
        return light;
    }

    // The same light, from the lamps of one cluster alone.
    static Vec3 OfCluster(Place place, GpuList<Lamp> lamps, Clusters clusters, GpuList<int> words, int cluster) =>
        clusters.Each(words, cluster, Vec3.Zero, (light, lamp) => light + Light.Sent(place, lamps.At(lamp)));

    static Color? Counted(Vec2 uv, TextureRef depth, Vec2 fromDepth, Clusters clusters, GpuList<int> words)
    {
        var part = clusters.Each(words, clusters.Of(uv, DepthAt(uv, depth, fromDepth)), 0, (count, lamp) => count + 1) / 32f;
        // Blue, green, yellow, red
        return new Color(MathUtil.Saturate(part * 3 - 1), MathUtil.Saturate(Math.Min(part * 3, 3 - part * 3)), MathUtil.Saturate(1 - part * 3));
    }

    static Corner<Spot> SpotCorner(Mat4 proj, Lamp lamp, int corner)
    {
        var at = Hall.OfSquare(corner) * 2 - Vec2.One;
        return new Corner<Spot>(proj * Vec4.FromVec3(lamp.At + new Vec3(at.X, at.Y, 0) * 0.25f, 1), new Spot(at, lamp.Color));
    }

    // White in the middle, and a haze in the color of the lamp around it
    static Color? SpotPixel(Spot spot)
    {
        var far = spot.At.Length();
        if (far >= 1) return null;
        var haze = (1 - far) * (1 - far) * 0.6f;
        var core = MathUtil.Smoothstep(0.24f, 0.16f, far) * 2;
        var light = spot.Color * (haze + core) + Vec3.Splat(core);
        return new Color(light.X, light.Y, light.Z);
    }

    // Light has no end, so the picture is brought below 1, and then to what a screen takes.
    static Color? Presented(Color light, bool isLight) => isLight ? new Color(Shown(light.R), Shown(light.G), Shown(light.B)) : light;

    static float Shown(float light) => Math.Pow(light / (light + 1), 1 / 2.2f);
}
