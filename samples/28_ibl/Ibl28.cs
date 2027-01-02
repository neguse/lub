// Things that are lit by everything around them (image-based lighting): balls, avocados and a floor under a sky that is a function.
// The GPU makes every picture that this takes, each with a function of the game: the surroundings, blurred for each roughness (Lighting.cs), and the
// materials (Materials.cs). Change Sky.cs and save, and everything stands under the new sky.
//
// Run: lub samples/28_ibl/Ibl28.csproj
// Left and Right turn the sun. Drag to look around, W A S D to move, E and Q to go up and down.
// 1, 2 and 3 change how pixels read the materials far away. Space lights everything without the pictures, which takes long.
// Words after --: sun=degrees, cam=yaw,pitch,x,y,z, reading=single (or levels, along), and slow for what Space does.

using Lub;
using Lubx;

record struct Vertex(Vec3 Place, Vec3 Normal, Vec2 Uv, Vec4 Tangent);

// What a corner passes on to its pixels, all in the world. The fourth number of Tangent is 1 or -1, for the side on which the picture goes down.
// Gold is 1 for what is gold all over, whatever the color of its material is.
record struct Seen(Vec3 Place, Vec3 Normal, Vec2 Uv, Vec4 Tangent, float Gold);
record struct SeenBall(Vec3 Place, Vec3 Normal, float Roughness, float Metallic);

// What every pixel of a frame needs
record struct Look(Mat4 ToScreen, Vec3 Eye, Vec3 Sun, Surroundings Around, Reading Reading, bool IsSlow);

class Ibl28 : IGame
{
    const string AvocadoPath = "data/28_avocado.gltf";

    // The balls: a row for each metallic, a column for each roughness, and how fine a ball is
    const int Rows = 5;
    const int Columns = 9;
    const int Rings = 24;
    const int Sides = 48;

    const int Avocados = 24;

    // How many directions a pixel sums up when it does without the pictures
    const int SlowSamples = 256;

    const float Fov = 45 * (Math.PI / 180);

    static readonly Vec3 Copper = new Vec3(0.95f, 0.64f, 0.54f);
    static readonly Vec3 Gold = new Vec3(1.00f, 0.71f, 0.29f);

    Pictures pictures = new Pictures { };
    Vec3 eye = new Vec3(0, 2.7f, -10.5f);
    float yaw = 0;
    float pitch = 0;
    float sunTurn = 0.6f;
    Reading reading = Reading.Along;
    bool isSlow = false;

    public void Init()
    {
        foreach (var word in App.Args())
        {
            if (word == "slow") isSlow = true;
            else if (word.Cut("=") is { } setting) Set(setting.Before, setting.After);
            else Console.WriteLine($"unknown word: {word}");
        }
    }

    void Set(string name, string value)
    {
        switch (name)
        {
            case "sun":
                sunTurn = MathUtil.Radians(value.ToFloatOrNull() ?? 0);
                break;
            case "reading":
                reading = value == "single" ? Reading.Single : value == "levels" ? Reading.Levels : Reading.Along;
                break;
            case "cam":
                var numbers = value.SplitBy(",").Select(number => number.ToFloatOrNull() ?? 0);
                if (numbers.Count != 5) break;
                yaw = numbers[0];
                pitch = numbers[1];
                eye = new Vec3(numbers[2], numbers[3], numbers[4]);
                break;
            default:
                Console.WriteLine($"unknown word: {name}={value}");
                break;
        }
    }

    public void Frame(float dt)
    {
        Move(dt);
        var sun = new Vec3(Math.Sin(sunTurn), 0.38f, Math.Cos(sunTurn)).Normalize();

        // None of these is painted again as long as it would come out the same.
        var sizes = Lighting.Sizes;
        var sky = pictures.PaintShrunk("ibl/sky", sizes, true, Gpu.Pixels<Vec2, Color>(at => Lighting.SkyAt(at, sun)));
        var around = new Surroundings(
            pictures.PaintEach("ibl/shine", sizes, level => Gpu.Pixels<Vec2, Color>(at => Lighting.ShineAt(sizes.InPicture(level, at), level, sky))),
            pictures.PaintEach("ibl/glow", Lighting.GlowSize, level => Gpu.Pixels<Vec2, Color>(at => Lighting.GlowAt(Lighting.GlowSize.InPicture(0, at), sky))),
            pictures.Paint("ibl/share", Lighting.ShareSize, Gpu.Pixels<Vec2, Color>(at => Lighting.ShareAt(at))));
        var floor = new Material(
            pictures.PaintShrunk("ibl/floor color", Materials.Sizes, false, Gpu.Pixels<Vec2, Color>(at => Materials.ColorOf(Materials.Floor(at)))),
            pictures.PaintShrunk("ibl/floor normal", Materials.Sizes, false, Gpu.Pixels<Vec2, Color>(at => Materials.NormalOf(Materials.Floor(at)))));
        var avocado = new Material(
            pictures.PaintShrunk("ibl/avocado color", Materials.Sizes, false, Gpu.Pixels<Vec2, Color>(at => Materials.ColorOf(Materials.Avocado(at)))),
            pictures.PaintShrunk("ibl/avocado normal", Materials.Sizes, false, Gpu.Pixels<Vec2, Color>(at => Materials.NormalOf(Materials.Avocado(at)))));

        var (width, height) = Gfx.Size();
        var aspect = (float)width / height;
        var toScreen = Mat4.PerspectiveLh(Fov, aspect, 0.1f, 1000) * Mat4.LookAtLh(eye, eye + Forward(), Vec3.Up);
        var look = new Look(toScreen, eye, sun, around, reading, isSlow);

        // Light has no end at 1, so the scene is drawn into a texture that has none, and brought to what a screen shows in the end
        var scene = Assets.RenderTarget("ibl/scene", width, height, GfxPixelFormat.Rgba16f);
        var depth = Assets.RenderTarget("ibl/depth", width, height, GfxPixelFormat.Depth32f);
        Gfx.BeginPass(new PassOptions { Target = scene, DepthTarget = depth });
        DrawBalls(look);
        DrawAvocados(look, avocado);
        DrawFloor(look, floor);
        DrawSky(look, aspect);
        Gfx.EndPass();

        var toned = Assets.RenderTarget("ibl/toned", width, height, GfxPixelFormat.Rgba8);
        var pixel = new Vec2(1f / width, 1f / height);
        Fill.Paint(toned, Gpu.Pixels<Vec2, Color>(uv => Renderer3dPasses.Tonemap(scene, uv, 0.3f, 0.25f, 1, height)));
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Renderer3dPasses.Fxaa(toned, uv, pixel)));
    }

    // ---- The camera

    void Move(float dt)
    {
        if (Input.KeyDown(Key.Left)) sunTurn -= dt;
        if (Input.KeyDown(Key.Right)) sunTurn += dt;
        if (Input.KeyPressed(Key.Digit1)) reading = Reading.Single;
        if (Input.KeyPressed(Key.Digit2)) reading = Reading.Levels;
        if (Input.KeyPressed(Key.Digit3)) reading = Reading.Along;
        if (Input.KeyPressed(Key.Space)) isSlow = !isSlow;
        if (Input.MouseDown())
        {
            var delta = Input.MouseDelta();
            yaw += delta.X * 0.003f;
            pitch = Math.Clamp(pitch - delta.Y * 0.003f, -1.45f, 1.45f);
        }
        var forward = Forward();
        var right = Right();
        var distance = 4 * dt;
        if (Input.KeyDown(Key.W)) eye += forward * distance;
        if (Input.KeyDown(Key.S)) eye -= forward * distance;
        if (Input.KeyDown(Key.D)) eye += right * distance;
        if (Input.KeyDown(Key.A)) eye -= right * distance;
        if (Input.KeyDown(Key.E)) eye += Vec3.Up * distance;
        if (Input.KeyDown(Key.Q)) eye -= Vec3.Up * distance;
        // Above the floor
        eye = new Vec3(eye.X, Math.Max(eye.Y, 0.2f), eye.Z);
    }

    Vec3 Forward() => new Vec3(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));

    Vec3 Right() => new Vec3(Math.Cos(yaw), 0, -Math.Sin(yaw));

    // ---- What a pixel of a thing sends to the eye

    static Color Shaded(Surface surface, Vec3 place, Look look)
    {
        var toEye = (look.Eye - place).Normalize();
        return Lighting.Opaque(look.IsSlow ? Lighting.LitSlowly(surface, toEye, look.Sun, SlowSamples) : Lighting.Lit(surface, toEye, look.Around));
    }

    // ---- The balls

    static void DrawBalls(Look look)
    {
        // The place of a vertex follows from its number, so a ball needs no list of them
        Gpu.Draw(Rings * Sides * 6, (i, k) => BallCorner(BallVertex(i), k, look.ToScreen), seen => BallPixel(seen, look), new DrawOptions { }, many: Rows * Columns);
    }

    // The i-th corner of the squares between the rings. A square has two triangles.
    static int BallVertex(int i)
    {
        var (square, corner) = (i / 6, i % 6);
        var right = corner == 1 || corner == 2 || corner == 4 ? 1 : 0;
        var down = corner == 2 || corner == 4 || corner == 5 ? 1 : 0;
        return (square / Sides + down) * (Sides + 1) + square % Sides + right;
    }

    static Corner<SeenBall> BallCorner(int vertex, int k, Mat4 toScreen)
    {
        var turn = vertex % (Sides + 1) * (2 * Math.PI / Sides);
        var down = vertex / (Sides + 1) * (Math.PI / Rings);
        var normal = new Vec3(Math.Cos(turn) * Math.Sin(down), Math.Cos(down), Math.Sin(turn) * Math.Sin(down));
        var (column, row) = (k % Columns, k / Columns);
        var place = new Vec3((column - (Columns - 1) * 0.5f) * 1.05f, 0.65f + row * 1.05f, 0) + normal * 0.48f;
        return new Corner<SeenBall>(toScreen * Vec4.FromVec3(place, 1), new SeenBall(place, normal, (float)column / (Columns - 1), (float)row / (Rows - 1)));
    }

    static Color BallPixel(SeenBall seen, Look look)
    {
        var normal = seen.Normal.Normalize();
        return Shaded(new Surface(Copper, Lighting.Widened(seen.Roughness, normal, 1), seen.Metallic, normal), seen.Place, look);
    }

    // ---- The avocados: two rows that go far away, the right one of gold

    static void DrawAvocados(Look look, Material skin)
    {
        var file = Io.LoadGltf(AvocadoPath);
        Assets.Tell(AvocadoPath, file.Error);
        if (file.Primitives.Count == 0) return;
        var mesh = file.Primitives[0].Mesh;
        var vertices = new GpuList<Vertex>(Gfx.KeepBuffer("ibl/avocado", file.Version) ?? Gfx.UseBuffer("ibl/avocado", VerticesOf(mesh), file.Version), mesh.Positions.Count, false, []);
        var order = new GpuList<int>(Gfx.UseIndices("ibl/avocado order", mesh.Indices, file.Version), mesh.Indices.Count, false, []);
        Gpu.Draw(order.Most, (i, k) => AvocadoCorner(vertices.At(i), k, look.ToScreen), seen => MaterialPixel(seen, skin, look), new DrawOptions { }, many: Avocados, order: order);
    }

    static List<Vertex> VerticesOf(MeshData mesh)
    {
        List<Vertex> vertices = [];
        for (var i = 0; i < mesh.Positions.Count; i++) vertices.Add(new Vertex(mesh.Positions[i], mesh.Normals[i], mesh.Uvs[i], mesh.Tangents[i]));
        return vertices;
    }

    static Corner<Seen> AvocadoCorner(Vertex vertex, int k, Mat4 toScreen)
    {
        var side = k % 2 == 0 ? -1 : 1;
        var turn = Mat4.RotateY(side * 0.5f + k * 0.7f);
        var place = turn.MulDir(vertex.Place) * 32 + new Vec3(side * 6.1f, 0, k / 2 * 4);
        return new Corner<Seen>(toScreen * Vec4.FromVec3(place, 1),
            new Seen(place, turn.MulDir(vertex.Normal), vertex.Uv, Vec4.FromVec3(turn.MulDir(vertex.Tangent.Xyz()), vertex.Tangent.W), k % 2));
    }

    // ---- The floor

    static void DrawFloor(Look look, Material floor) =>
        Gpu.Draw(6, (i, k) => FloorCorner(i, look), seen => FloorPixel(seen, floor, look), new DrawOptions { });

    // A square under the camera
    static Corner<Seen> FloorCorner(int i, Look look)
    {
        var x = i == 1 || i == 2 || i == 4 ? 1 : -1;
        var z = i == 2 || i == 4 || i == 5 ? -1 : 1;
        var place = new Vec3(look.Eye.X + x * FloorEnd, 0, look.Eye.Z + z * FloorEnd);
        return new Corner<Seen>(look.ToScreen * Vec4.FromVec3(place, 1), new Seen(place, Vec3.Up, new Vec2(place.X, place.Z) / 6, new Vec4(1, 0, 0, 1), 0));
    }

    const float FloorEnd = 300;

    static Color FloorPixel(Seen seen, Material floor, Look look)
    {
        var far = seen.Place - look.Eye;
        var near = MaterialPixel(seen, floor, look);
        // Far away it becomes the ground of the sky
        return near.Lerp(Lighting.Opaque(Sky.Light(far.Normalize(), look.Sun)), MathUtil.Smoothstep(0.3f * FloorEnd, 0.95f * FloorEnd, far.Length()));
    }

    static Color MaterialPixel(Seen seen, Material material, Look look)
    {
        var matter = Materials.Read(material, seen.Uv, look.Reading);
        var flat = seen.Normal.Normalize();
        var right = (seen.Tangent.Xyz() - flat * flat.Dot(seen.Tangent.Xyz())).Normalize();
        var down = flat.Cross(right) * -seen.Tangent.W;
        var normal = (right * matter.Normal.X + down * matter.Normal.Y + flat * matter.Normal.Z).Normalize();
        var roughness = Lighting.Widened(matter.Roughness, flat, matter.Normal.Length());
        return Shaded(new Surface(matter.Color.Lerp(Gold, seen.Gold), roughness, Math.Max(matter.Metallic, seen.Gold), normal), seen.Place, look);
    }

    // ---- The sky behind everything

    // One triangle that is larger than the screen. Each corner passes on the direction that it is in.
    void DrawSky(Look look, float aspect)
    {
        var tall = Math.Tan(Fov / 2);
        var (forward, right) = (Forward(), Right() * (tall * aspect));
        var up = forward.Cross(Right()) * tall;
        Gpu.Draw(3, (i, k) => SkyCorner(i, forward, right, up), toward => Lighting.Opaque(Sky.Light(toward.Normalize(), look.Sun)), new DrawOptions { Cull = GfxCull.None });
    }

    static Corner<Vec3> SkyCorner(int i, Vec3 forward, Vec3 right, Vec3 up)
    {
        var (x, y) = (i == 1 ? 3 : -1, i == 2 ? 3 : -1);
        // As far away as the depth can tell, behind everything
        return new Corner<Vec3>(new Vec4(x, y, 0.999999f, 1), forward + right * x + up * y);
    }
}
