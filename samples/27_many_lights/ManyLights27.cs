// A hall with hundreds of lamps that float around. Each of them shines on what is near it, and no pixel looks at all of them:
// in every frame the GPU finds out which lamps reach which part of the picture (Lamps.cs), and a pixel asks only for those of its own part.
// Everything that the GPU runs is a function of the game. Save a change in one of them, and the next frame is drawn with it.
//
// Run: lub samples/27_many_lights/ManyLights27.csproj
// Right and left: twice as many lamps, and half as many. Space: show how many lamps each pixel looks at, from blue (none) to red (32 and more).
// Words after --: lamps=1024 begins with so many, reach=2 lets their light come so far (in meters), all lets every pixel look at every lamp,
// count begins with the picture of the numbers, and still stops the camera and the lamps.

using Lub;
using Lubx;

// Where the camera stands and how it sees.
record struct Eye(Mat4 ToView, Mat4 Proj)
{
    public Mat4 ToScreen() => Proj * ToView;

    // The two numbers of the projection that make things smaller with the distance
    public Vec2 Lens() => new Vec2(Proj.M00, Proj.M11);

    // From the depth that a pass wrote to how far away that is, along the view.
    public float Away(float depth) => Proj.M23 / (depth - Proj.M22);
}

// What a pass wrote about the surface that each pixel shows.
record struct Surfaces(TextureRef Color, TextureRef Normal, TextureRef Depth);

// What a corner of the spot of a lamp passes on to its pixels. At goes from -1 to 1.
record struct Spot(Vec2 At, Vec3 Color);

class ManyLights27 : IGame
{
    const int MostLamps = 16384;

    static readonly DrawOptions Solid = new DrawOptions { };
    static readonly DrawOptions Glowing = new DrawOptions { Blend = Blends.Additive, DepthWrite = false, Cull = GfxCull.None };

    int lamps = 256;
    // How far the light of a lamp comes, in meters. Some come a third less far, and some a third farther
    float reach = 3;
    bool isAskingAll = false;
    bool isCounting = false;
    bool isStill = false;
    float time = 0;

    public void Init()
    {
        foreach (var word in App.Args())
        {
            if (word == "all") isAskingAll = true;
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
        var eye = LookAround(time, (float)width / height);
        var surfaces = new Surfaces(
            Assets.RenderTarget("lamps/color", width, height, GfxPixelFormat.Rgba8, GfxFilter.Nearest),
            Assets.RenderTarget("lamps/normal", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest),
            Assets.RenderTarget("lamps/depth", width, height, GfxPixelFormat.Depth32f, GfxFilter.Nearest));
        DrawHall(surfaces, eye);

        // Three lists that the GPU calculates: the lamps, which of them reach each block of clusters, and which of these reach each cluster.
        // Together the lamps are always about as bright
        var (count, now, far, strength) = (lamps, time, reach, 1.6f * Math.Sqrt(256f / lamps));
        var all = Gpu.Fill("lamps/lamps", count, i => Light.LampAt(i, now, eye.ToView, far, strength));
        var clusters = new Clusters(eye.Lens(), count);
        var blocks = Gpu.Fill("lamps/blocks", clusters.AllBlockWords(), i => clusters.BlockWord(all, i));
        var words = Gpu.Fill("lamps/words", clusters.AllWords(), i => clusters.Word(all, blocks, i));

        if (isCounting)
        {
            Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Counted(clusters.Count(words, clusters.Of(uv, eye.Away(Gpu.Sample(surfaces.Depth, uv).R))))));
            return;
        }

        var lit = Assets.RenderTarget("lamps/lit", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        if (isAskingAll) Fill.Paint(lit, Gpu.Pixels<Vec2, Color>(uv => Lit(PlaceAt(uv, surfaces, eye), place => Light.OfAll(place, all, count))));
        else Fill.Paint(lit, Gpu.Pixels<Vec2, Color>(uv => Lit(PlaceAt(uv, surfaces, eye), place => Light.OfCluster(place, all, clusters, words, clusters.Of(uv, place.At.Z)))));

        // A lamp itself is a round spot that faces the camera
        Gfx.BeginPass(new PassOptions { Target = lit, DepthTarget = surfaces.Depth, Load = GfxLoadAction.Load });
        Gpu.Draw(6, (i, k) => SpotCorner(eye.Proj, all.At(k), i), spot => SpotPixel(spot), Glowing, many: count);
        Gfx.EndPass();

        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Presented(Gpu.Sample(lit, uv))));
    }

    // The camera goes up and down the hall and looks to the sides.
    static Eye LookAround(float time, float aspect)
    {
        var at = new Vec3(Math.Sin(time * 0.11f) * 1.2f, 1.7f, -Math.Cos(time * 0.05f) * (Hall.HalfZ - 4));
        var ahead = new Vec3(Math.Sin(time * 0.13f) * 0.5f, 0.05f, 1);
        return new Eye(Mat4.LookAtLh(at, at + ahead, Vec3.Up), Mat4.PerspectiveLh(MathUtil.Radians(60), aspect, 0.1f, 80));
    }

    static void DrawHall(Surfaces surfaces, Eye eye)
    {
        var (toView, toScreen) = (eye.ToView, eye.ToScreen());
        Gfx.BeginPass(new PassOptions { Target = surfaces.Color, ExtraTargets = [new ColorTarget(surfaces.Normal, Color.Clear)], DepthTarget = surfaces.Depth });
        Gpu.DrawWith(Hall.ColumnCorners, Gpu.Corners((i, k) => Hall.ColumnCorner(toScreen, i, k)), Gpu.Pixels<Seen, Stone>(seen => Hall.ColumnPixel(toView, seen)), Solid, many: Hall.Columns);
        Gpu.DrawWith(Hall.VaultCorners, Gpu.Corners((i, k) => Hall.VaultCorner(toScreen, i, k)), Gpu.Pixels<Seen, Stone>(seen => Hall.VaultPixel(toView, seen)), Solid, many: Hall.Bays);
        Gpu.DrawWith(Hall.RoomCorners, Gpu.Corners((i, k) => Hall.RoomCorner(toScreen, i)), Gpu.Pixels<Seen, Stone>(seen => Hall.RoomPixel(toView, seen)), Solid);
        Gfx.EndPass();
    }

    // ---- The functions that the GPU runs for a pixel of the picture

    static Vec3 Rgb(Color color) => new Vec3(color.R, color.G, color.B);

    static Color Opaque(Vec3 color) => new Color(color.X, color.Y, color.Z);

    static Place PlaceAt(Vec2 uv, Surfaces surfaces, Eye eye)
    {
        var (stone, normal) = (Gpu.Sample(surfaces.Color, uv), Gpu.Sample(surfaces.Normal, uv));
        var at = new Vec3((uv.X * 2 - 1) / eye.Lens().X, (1 - uv.Y * 2) / eye.Lens().Y, 1) * eye.Away(Gpu.Sample(surfaces.Depth, uv).R);
        return new Place(at, Rgb(normal).Normalize(), Rgb(stone), stone.A);
    }

    // What the lamps give, and very little that comes from everywhere.
    static Color? Lit(Place place, Func<Place, Vec3> light) => Opaque(light(place) + place.Color * 0.01f);

    // Blue, green, yellow, red.
    static Color? Counted(int lamps)
    {
        var part = lamps / 32f;
        return new Color(MathUtil.Saturate(part * 3 - 1), MathUtil.Saturate(Math.Min(part * 3, 3 - part * 3)), MathUtil.Saturate(1 - part * 3));
    }

    static Corner<Spot> SpotCorner(Mat4 proj, Lamp lamp, int corner)
    {
        var at = Hall.OfSquare(corner) * 2 - Vec2.One;
        return new Corner<Spot>(proj * Vec4.FromVec3(lamp.At + new Vec3(at.X, at.Y, 0) * 0.25f, 1), new Spot(at, lamp.Color));
    }

    // White in the middle, and a haze in the color of the lamp around it.
    static Color? SpotPixel(Spot spot)
    {
        var far = spot.At.Length();
        if (far >= 1) return null;
        var core = MathUtil.Smoothstep(0.24f, 0.16f, far) * 2;
        return Opaque(spot.Color * ((1 - far) * (1 - far) * 0.6f + core) + Vec3.Splat(core));
    }

    // Light has no end, so the picture is brought below 1, and then to what a screen takes.
    static Color? Presented(Color light) => new Color(Shown(light.R), Shown(light.G), Shown(light.B));

    static float Shown(float light) => Math.Pow(light / (light + 1), 1 / 2.2f);
}
