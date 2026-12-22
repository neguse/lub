// A tour of screen effects, after the tutorial "3D Game Shaders For Beginners".
// The scene is drawn once into textures that hold the lit color, the normal and the position of what each pixel shows,
// and every pass after that fills a texture from the ones before it. Frame lists the passes: shadows, geometry, ambient occlusion (SSAO), fog,
// bloom, outlines, water with reflections, depth of field, motion blur, one effect of your choice, and color grading.
//
// Run: lub samples/12_sfb/Sfb12.csproj
// Drag to look around, W A S D to move, E and Q to go up and down.
// Words after --: mode=1 to mode=8 shows an effect (1 posterize, 2 pixelize, 3 color fringes, 4 sharpen, 5 dilate) or a texture (6 normal, 7 depth, 8 shadow map),
// gltf puts an avocado from a glTF file in the place of the sphere, cam=yaw,pitch,x,y,z begins at another place,
// spin turns the camera by itself, and nowater leaves the water out.

using Lub;
using Lubx;

enum Pass
{
    Geometry, HeroGeometry, Shadow, HeroShadow, Present, Ssao, Fog, Bright, BlurX, BlurY, Combine, Outline, Dof, Motion, Water, Screen, Grade,
}

// The shader of a pass. Vertex and Fragment are the files data/12_<Vertex>.vs.slang and data/12_<Fragment>.fs.slang.
record struct PassShader(Pass Pass, string Key, string Vertex, string Fragment);

// The same as V in data/12_quad.vs.slang
record struct ScreenVertex(Vec2 Position, Vec2 Uv);

// The same as V in data/12_mat.vs.slang, and as MeshLayout.PositionNormalUv
record struct HeroVertex(Vec3 Position, float Pad0, Vec3 Normal, float Pad1, Vec2 Uv, Vec2 Pad2);

// The one thing in the scene that has textures. Its vertices are where the model was made, and Pose brings them into the scene.
record struct Hero(List<Binding> Buffers, int Count, Mat4 Pose);

class Sfb12 : IGame
{
    const int ShadowSize = 1024;
    // The side of the textures that are made here, in pixels
    const int TextureSize = 64;
    // The table for the color grading has this many steps of red, green and blue
    const int LutSize = 16;
    const int SphereRings = 24;
    const int SphereSegments = 48;
    const float WaterY = 0.12f;

    static readonly List<PassShader> PassShaders =
    [
        new PassShader(Pass.Geometry, "sfb_gbuf", "gbuffer", "gbuffer"),
        new PassShader(Pass.HeroGeometry, "sfb_mat", "mat", "mat"),
        new PassShader(Pass.Shadow, "sfb_shflat", "shadow_flat", "shadow"),
        new PassShader(Pass.HeroShadow, "sfb_shhero", "shadow_hero", "shadow"),
        new PassShader(Pass.Present, "sfb_present", "quad", "present"),
        new PassShader(Pass.Ssao, "sfb_ssao", "quad", "ssao"),
        new PassShader(Pass.Fog, "sfb_fog", "quad", "fog"),
        new PassShader(Pass.Bright, "sfb_bright", "quad", "bright"),
        new PassShader(Pass.BlurX, "sfb_blurh", "quad", "blur_h"),
        new PassShader(Pass.BlurY, "sfb_blurv", "quad", "blur_v"),
        new PassShader(Pass.Combine, "sfb_combine", "quad", "combine"),
        new PassShader(Pass.Outline, "sfb_outline", "quad", "outline"),
        new PassShader(Pass.Dof, "sfb_dof", "quad", "dof"),
        new PassShader(Pass.Motion, "sfb_motion", "quad", "motion"),
        new PassShader(Pass.Water, "sfb_water", "water", "water"),
        new PassShader(Pass.Screen, "sfb_screen", "quad", "screen"),
        new PassShader(Pass.Grade, "sfb_grade", "quad", "grade"),
    ];

    // Two triangles that cover the target
    static readonly List<ScreenVertex> Screen =
    [
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 1)),
        new ScreenVertex(new Vec2(1, -1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 0)),
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 1)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 0)),
        new ScreenVertex(new Vec2(-1, 1), new Vec2(0, 0)),
    ];
    // The same, but it shows the texture upside down
    static readonly List<ScreenVertex> ScreenFlipped =
    [
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, -1), new Vec2(1, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, 1), new Vec2(0, 1)),
    ];

    static readonly DrawOptions Solid = new DrawOptions { Depth = true, DepthWrite = true, Cull = GfxCull.None };
    static readonly DrawOptions Flat = new DrawOptions { Depth = false, Cull = GfxCull.None };

    // The direction toward the light
    static readonly Vec3 Sun = new Vec3(-0.48f, 1, -0.32f).Normalize();

    int mode = 0;
    bool avocado = false;
    bool spin = false;
    bool water = true;

    // The camera. Angles are in radians.
    Vec3 eye = new Vec3(2, 1.35f, -2.85f);
    float yaw = -0.581f;
    float pitch = -0.277f;
    float time = 0;
    // From the world to the screen, in the frame before. The motion blur needs it.
    Mat4? lastViewProj = null;

    Dictionary<Pass, ShaderRef> shaders = [];
    List<HeroVertex> sphere = [];
    // Pixels: the colors and the bumps of the hero, the direction in which the water flows, its ripples, and the colors after the grading
    List<byte> checker = [];
    List<byte> bumps = [];
    List<byte> flow = [];
    List<byte> ripples = [];
    List<byte> lut = [];

    public void Init()
    {
        foreach (var word in App.Args())
        {
            switch (word)
            {
                case "gltf":
                    avocado = true;
                    break;
                case "spin":
                    spin = true;
                    break;
                case "nowater":
                    water = false;
                    break;
                default:
                    if (word.Cut("=") is { } setting) Set(setting.Before, setting.After);
                    else Console.WriteLine($"unknown word: {word}");
                    break;
            }
        }

        sphere = Sphere(new Vec3(0.1f, 0.5f, -0.95f), 0.45f);
        checker = Paint(TextureSize, TextureSize, (x, y) => CheckerPixel(x, y));
        bumps = Paint(TextureSize, TextureSize, (x, y) => NormalPixel(Wave(x, 8, 0) * 0.6f, Wave(y, 8, 0) * 0.6f));
        flow = Paint(TextureSize, TextureSize, (x, y) => FlowPixel(y));
        ripples = Paint(TextureSize, TextureSize, (x, y) => NormalPixel(Wave(x, 12, 0) * 0.4f, Wave(y, 12, 1.7f) * 0.4f));
        // Red goes from left to right in each of the squares, green from top to bottom, and each square has another blue
        lut = Paint(LutSize * LutSize, LutSize, (x, y) => GradedPixel(x % LutSize, y, x / LutSize));
    }

    void Set(string name, string value)
    {
        switch (name)
        {
            case "mode":
                mode = value.ToIntOrNull() ?? mode;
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
        time += dt;
        if (!LoadShaders()) return;

        var (width, height) = Gfx.Size();
        var color = Assets.RenderTarget("sfb_gColor", width, height, GfxPixelFormat.Rgba8);
        var normal = Assets.RenderTarget("sfb_gNormal", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        var position = Assets.RenderTarget("sfb_gPosition", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        var depth = Assets.RenderTarget("sfb_gDepth", width, height, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
        var shadow = Assets.RenderTarget("sfb_shadow", ShadowSize, ShadowSize, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var shadowDepth = Assets.RenderTarget("sfb_shadowD", ShadowSize, ShadowSize, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
        // A pass cannot read the texture that it fills, so the picture goes back and forth between a and b
        var a = Assets.RenderTarget("sfb_texA", width, height, GfxPixelFormat.Rgba8);
        var b = Assets.RenderTarget("sfb_texB", width, height, GfxPixelFormat.Rgba8);
        var blurred = Assets.RenderTarget("sfb_bloomA", width, height, GfxPixelFormat.Rgba8);
        var halfBlurred = Assets.RenderTarget("sfb_bloomB", width, height, GfxPixelFormat.Rgba8);

        var things = Mesh.PartsMesh(Things());
        List<Binding> thingsBuffers = [
            new Binding("verts", Gfx.FrameData(Mesh.Interleave(things, MeshLayout.PositionNormalColor))),
            new Binding("indices", Gfx.FrameIndices(things.Indices)),
        ];
        var screenFlipped = Gfx.UseBuffer("sfb_quad", ScreenFlipped, 1);
        var screen = Gfx.UseBuffer("sfb_quadF", Screen, 1);
        var hero = DeclareHero();
        var checkerTexture = DeclareTexture("sfb_albedo", TextureSize, checker, GfxWrap.Repeat);
        var bumpsTexture = DeclareTexture("sfb_normalmap", TextureSize, bumps, GfxWrap.Repeat);
        var flowTexture = DeclareTexture("sfb_flow", TextureSize, flow, GfxWrap.Repeat);
        var ripplesTexture = DeclareTexture("sfb_waternrm", TextureSize, ripples, GfxWrap.Repeat);
        var lutTexture = DeclareTexture("sfb_lut", LutSize, lut, GfxWrap.Clamp);

        MoveCamera(dt);
        var toView = Mat4.LookAtLh(eye, eye + Forward(), Vec3.Up);
        var toWorld = toView.RigidInverse(eye);
        // It turns the picture upside down, and the last pass turns it back
        var proj = Mat4.PerspectiveLh(MathUtil.Radians(52), (float)width / height, 0.1f, 40);
        proj = proj with { M11 = -proj.M11 };
        var viewProj = proj * toView;
        var middle = new Vec3(0.1f, 0.3f, 0);
        var toSun = new Binding("light_mvp", Mat4.OrthoLh(5.5f, 5.5f, 0.1f, 12) * Mat4.LookAtLh(middle + Sun * 6, middle, Vec3.Up));

        // The shadow map: how far from the sun the nearest surface is
        Gfx.BeginPass(new PassOptions { Target = shadow, DepthTarget = shadowDepth, ClearColor = Color.White, ClearDepth = 1 });
        Gfx.Draw(shaders[Pass.Shadow], things.Indices.Count, [.. thingsBuffers, toSun], Solid);
        Gfx.Draw(shaders[Pass.HeroShadow], hero.Count, [.. hero.Buffers, toSun, new Binding("model", hero.Pose)], Solid);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions
        {
            Target = color,
            ClearColor = new Color(0.09f, 0.12f, 0.15f),
            ExtraTargets =
            [
                new ColorTarget(normal, new Color(0.5f, 0.5f, 1, 0)),
                new ColorTarget(position, new Color(0, 0, 0, 0)),
            ],
            DepthTarget = depth,
            ClearDepth = 1,
        });
        List<Binding> seen =
        [
            new Binding("shadow_map", shadow),
            new Binding("proj", proj),
            new Binding("view", toView),
            toSun,
            new Binding("light_dir_view", Vec4.FromVec3(toView.MulDir(Sun).Normalize(), 0)),
        ];
        Gfx.Draw(shaders[Pass.Geometry], things.Indices.Count, [.. thingsBuffers, .. seen], Solid);
        List<Binding> material =
        [
            new Binding("albedo", checkerTexture),
            new Binding("normalmap", bumpsTexture),
            new Binding("model", hero.Pose),
        ];
        Gfx.Draw(shaders[Pass.HeroGeometry], hero.Count, [.. hero.Buffers, .. material, .. seen], Solid);
        Gfx.EndPass();

        var scenePosition = new Binding("gpos", position);
        Fill(a, Pass.Ssao, screen,
        [
            new Binding("scene", color),
            new Binding("gnormal", normal),
            scenePosition,
            new Binding("params", new Vec4(proj.M00, proj.M11, 0, 0)),
        ]);
        Fill(b, Pass.Fog, screen, [new Binding("scene", a), scenePosition]);

        // Bloom: what is bright is blurred and added again
        Fill(blurred, Pass.Bright, screen, [new Binding("scene", b)]);
        Fill(halfBlurred, Pass.BlurX, screen, [new Binding("scene", blurred)]);
        Fill(blurred, Pass.BlurY, screen, [new Binding("scene", halfBlurred)]);
        Fill(a, Pass.Combine, screen, [new Binding("scene", b), new Binding("bloom", blurred)]);
        Fill(b, Pass.Outline, screen, [new Binding("scene", a), new Binding("gnormal", normal), scenePosition]);

        if (water)
        {
            Fill(a, Pass.Water, screen,
            [
                new Binding("scene", b),
                scenePosition,
                new Binding("flowmap", flowTexture),
                new Binding("waternormal", ripplesTexture),
                .. RowBindings("ir", toWorld).Take(3),
                new Binding("params", new Vec4(time, WaterY, proj.M00, proj.M11)),
            ]);
        }
        else Fill(a, Pass.Present, screen, [new Binding("scene", b)]);

        // Depth of field: the farther something is from the distance in focus, the more of the blurred picture it gets
        Fill(halfBlurred, Pass.BlurX, screen, [new Binding("scene", a)]);
        Fill(blurred, Pass.BlurY, screen, [new Binding("scene", halfBlurred)]);
        Fill(b, Pass.Dof, screen, [new Binding("scene", a), new Binding("blurred", blurred), scenePosition]);

        var picture = b;
        var free = a;
        if (lastViewProj is { } last && last != viewProj)
        {
            Fill(a, Pass.Motion, screen, [new Binding("scene", b), scenePosition, .. RowBindings("r", last * toWorld)]);
            picture = a;
            free = b;
        }
        lastViewProj = viewProj;

        var shown = mode switch
        {
            6 => normal,
            7 => position,
            8 => shadow,
            _ => picture,
        };
        // The second number is how wide the color fringes are
        Fill(free, Pass.Screen, screen, [new Binding("scene", shown), new Binding("params", new Vec4(mode, 0.004f, 0, 0))]);
        // How much grain there is, how much the table changes the colors, and the gamma
        Fill(picture, Pass.Grade, screen,
            [new Binding("scene", free), new Binding("lut", lutTexture), new Binding("params", new Vec4(time, 0.025f, 0.65f, 2.2f))]);
        Fill(Gfx.MainTex, Pass.Present, screenFlipped, [new Binding("scene", picture)]);
    }

    // --- Camera ---

    void MoveCamera(float dt)
    {
        if (spin) yaw += 1.2f * dt;
        if (Input.MouseDown())
        {
            var delta = Input.MouseDelta();
            yaw += delta.X * 0.003f;
            pitch = Math.Clamp(pitch - delta.Y * 0.003f, -1.5f, 1.5f);
        }
        var forward = Forward();
        var right = Vec3.Up.Cross(forward).Normalize();
        var distance = 2 * dt;
        if (Input.KeyDown(Key.W)) eye += forward * distance;
        if (Input.KeyDown(Key.S)) eye -= forward * distance;
        if (Input.KeyDown(Key.D)) eye += right * distance;
        if (Input.KeyDown(Key.A)) eye -= right * distance;
        if (Input.KeyDown(Key.E)) eye += Vec3.Up * distance;
        if (Input.KeyDown(Key.Q)) eye -= Vec3.Up * distance;
    }

    Vec3 Forward() => new Vec3(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));

    // --- Scene ---

    // Everything but the hero. It moves, so it is made in every frame.
    List<MeshPart> Things()
    {
        var ball = new Vec3(
            0.62f + Math.Cos(time * 1.1f) * 0.20f, 0.58f + Math.Sin(time * 1.7f) * 0.08f, -0.18f + Math.Sin(time * 0.8f) * 0.22f);
        return [
            .. Floor(),
            Shapes.Box(new Vec3(-0.05f, 0.12f, 0.48f), new Vec3(0.44f, 0.12f, 0.17f), new Color(0.95f, 0.76f, 0.38f)),
            Shapes.Box(new Vec3(-0.58f, 0.52f + Math.Sin(time * 1.4f) * 0.07f, -0.12f), Vec3.Splat(0.21f), new Color(0.18f, 0.72f, 0.78f)),
            Shapes.Sphere(ball, 0.22f, new Color(0.95f, 0.28f, 0.34f), 14, 28),
            Shapes.Box(new Vec3(0.92f, 0.34f, 0.36f), new Vec3(0.09f, 0.34f, 0.09f), new Color(0.48f, 0.39f, 0.86f)),
        ];
    }

    static List<MeshPart> Floor()
    {
        List<MeshPart> parts = [Rug(-2.3f, 2.3f, -1.55f, 1.75f, 0, new Color(0.50f, 0.55f, 0.50f))];
        var line = new Color(0.36f, 0.40f, 0.37f);
        for (var i = -4; i <= 4; i++) parts.Add(Rug(i * 0.48f - 0.005f, i * 0.48f + 0.005f, -1.55f, 1.75f, 0.003f, line));
        for (var i = -3; i <= 3; i++) parts.Add(Rug(-2.3f, 2.3f, i * 0.48f - 0.005f, i * 0.48f + 0.005f, 0.003f, line));
        return parts;
    }

    static MeshPart Rug(float left, float right, float front, float back, float y, Color color) =>
        Shapes.Quad(
            new Vec3(left, y, front), new Vec3(right, y, front), new Vec3(right, y, back), new Vec3(left, y, back), Vec3.Up, color);

    // The sphere, or the avocado when it is asked for.
    Hero DeclareHero()
    {
        if (avocado)
        {
            var file = Io.LoadGltf("data/12_avocado.gltf");
            if (file.Primitives.Count > 0)
            {
                var mesh = file.Primitives[0].Mesh;
                var vertices = Gfx.UseBuffer("sfb_hero", Mesh.Interleave(mesh, MeshLayout.PositionNormalUv), file.Version);
                var indices = Gfx.UseIndices("sfb_heroIdx", mesh.Indices, file.Version);
                return new Hero([new Binding("verts", vertices), new Binding("indices", indices)], mesh.Indices.Count,
                    Mat4.ScaleTrans(8.5f, new Vec3(0.1f, 0, -0.7f)));
            }
        }
        return new Hero([new Binding("verts", Gfx.UseBuffer("sfb_hero", sphere, 1))], sphere.Count, Mat4.Identity);
    }

    static List<HeroVertex> Sphere(Vec3 center, float radius)
    {
        List<HeroVertex> triangles = [];
        for (var ring = 0; ring < SphereRings; ring++)
        {
            for (var segment = 0; segment < SphereSegments; segment++)
            {
                var a = SphereVertex(center, radius, (float)segment / SphereSegments, (float)ring / SphereRings);
                var b = SphereVertex(center, radius, (float)(segment + 1) / SphereSegments, (float)ring / SphereRings);
                var c = SphereVertex(center, radius, (float)(segment + 1) / SphereSegments, (float)(ring + 1) / SphereRings);
                var d = SphereVertex(center, radius, (float)segment / SphereSegments, (float)(ring + 1) / SphereRings);
                List<HeroVertex> square = [a, b, c, a, c, d];
                foreach (var vertex in square) triangles.Add(vertex);
            }
        }
        return triangles;
    }

    // around and up go from 0 to 1, and the texture is repeated three times on each way.
    static HeroVertex SphereVertex(Vec3 center, float radius, float around, float up)
    {
        var longitude = around * Math.PI * 2;
        var latitude = -Math.PI * 0.5f + up * Math.PI;
        var normal = new Vec3(Math.Cos(longitude) * Math.Cos(latitude), Math.Sin(latitude), Math.Sin(longitude) * Math.Cos(latitude));
        return new HeroVertex(center + normal * radius, 0, normal, 0, new Vec2(around * 3, up * 3), Vec2.Zero);
    }

    // --- Textures ---

    // pixel gives the four bytes of the pixel at (x, y): red, green, blue and alpha.
    static List<byte> Paint(int width, int height, Func<int, int, List<byte>> pixel)
    {
        List<byte> pixels = [];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                foreach (var value in pixel(x, y)) pixels.Add(value);
            }
        }
        return pixels;
    }

    static List<byte> CheckerPixel(int x, int y)
    {
        if ((x / 8 + y / 8) % 2 == 0) return [210, 175, 95, 255];
        return [70, 120, 160, 255];
    }

    // From -1 to 1, with halfWaves of half a wave over the texture.
    static float Wave(int at, float halfWaves, float phase) => Math.Sin((float)at / TextureSize * Math.PI * halfWaves + phase);

    // A normal map holds a direction in its colors, and 0.5 stands for 0. slopeX and slopeY say how far it leans to the side.
    static List<byte> NormalPixel(float slopeX, float slopeY)
    {
        var normal = new Vec3(slopeX, slopeY, 1).Normalize();
        return [ToByte(normal.X * 0.5f + 0.5f), ToByte(normal.Y * 0.5f + 0.5f), ToByte(normal.Z * 0.5f + 0.5f), 255];
    }

    static List<byte> FlowPixel(int y)
    {
        var direction = new Vec2(0.7f, 0.35f * Wave(y, 2, 0)).Normalize();
        return [ToByte(direction.X * 0.5f + 0.5f), ToByte(direction.Y * 0.5f + 0.5f), 128, 255];
    }

    // What becomes of a color: dark colors get a little more blue and green, and bright ones a little more red.
    static List<byte> GradedPixel(int redStep, int greenStep, int blueStep)
    {
        var red = (float)redStep / (LutSize - 1);
        var green = (float)greenStep / (LutSize - 1);
        var blue = (float)blueStep / (LutSize - 1);
        var bright = red * 0.2126f + green * 0.7152f + blue * 0.0722f;
        var dark = 1 - bright;
        return
        [
            ToByte(red * 1.03f + bright * 0.035f - dark * 0.025f),
            ToByte(green * 1.01f + dark * 0.025f + bright * 0.010f),
            ToByte(blue * 0.98f + dark * 0.060f - bright * 0.020f),
            255,
        ];
    }

    static byte ToByte(float value) => (byte)(Math.Clamp(value, 0, 1) * 255);

    // --- Passes ---

    // False until all of them are read.
    bool LoadShaders()
    {
        shaders = [];
        foreach (var pass in PassShaders)
        {
            if (Assets.Shader(pass.Key, $"data/12_{pass.Vertex}.vs.slang", $"data/12_{pass.Fragment}.fs.slang") is { } shader)
            {
                shaders[pass.Pass] = shader;
            }
        }
        return shaders.Count == PassShaders.Count;
    }

    static TextureRef DeclareTexture(string key, int height, List<byte> pixels, GfxWrap wrap) =>
        Gfx.UseTexture(key, pixels.Count / 4 / height, height, GfxPixelFormat.Rgba8, pixels, 1,
            new TextureOptions { Filter = GfxFilter.Linear, Wrap = wrap });

    // Runs the shader of a pass for every pixel of target.
    void Fill(TextureRef target, Pass pass, BufferRef screen, List<Binding> bindings)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = Color.Black });
        Gfx.Draw(shaders[pass], 6, [new Binding("verts", screen), .. bindings], Flat);
        Gfx.EndPass();
    }

    // The rows of m as four values, name0 to name3.
    static List<Binding> RowBindings(string name, Mat4 m) =>
    [
        new Binding($"{name}0", new Vec4(m.M00, m.M01, m.M02, m.M03)),
        new Binding($"{name}1", new Vec4(m.M10, m.M11, m.M12, m.M13)),
        new Binding($"{name}2", new Vec4(m.M20, m.M21, m.M22, m.M23)),
        new Binding($"{name}3", new Vec4(m.M30, m.M31, m.M32, m.M33)),
    ];
}
