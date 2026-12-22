// A glTF scene with deferred lighting: the scene is drawn once into textures that hold the color, the normal and the position of what each pixel shows,
// and every pass after that fills a texture from the ones before it. Frame lists the passes: shadows, geometry, ambient occlusion (SSAO), lighting,
// fog, bloom, outlines, depth of field and motion blur.
//
// Run: lub samples/14_sponza/Sponza14.csproj
// Drag to look around, W A S D to move, E and Q to go up and down.
// Words after --: mode=albedo (or normal, depth, roughness, metallic, ao, shadow, beauty) shows one of the textures,
// cam=yaw,pitch,x,y,z begins at another place, spin turns the camera by itself, and no-outline, no-dof and no-motion leave a pass out.

using Lub;
using Lubx;

// What the screen shows: the finished picture, or one of the textures that it is made from.
enum View { Beauty, Albedo, Normal, Depth, Roughness, Metallic, Ao, Shadow }

enum Pass { Geometry, Shadow, Ssao, Lighting, Copy, Present, Fog, Bright, BlurX, BlurY, Combine, Outline, Dof, Motion, Screen }

// The shader of a pass. Vertex and Fragment are the files data/14_sponza_<Vertex>.vs.slang and data/14_sponza_<Fragment>.fs.slang.
record struct PassShader(Pass Pass, string Key, string Vertex, string Fragment);

// A piece of the scene that has one material
record struct Part(List<Binding> Buffers, int Count, GltfMaterial Material);

// The same as V in data/14_sponza_quad.vs.slang
record struct ScreenVertex(Vec2 Position, Vec2 Uv);

class Sponza14 : IGame
{
    const string ScenePath = "data/Sponza/Sponza.gltf";
    const float SceneScale = 0.002f;
    const int ShadowSize = 2048;

    static readonly List<PassShader> PassShaders =
    [
        new PassShader(Pass.Geometry, "sponza_gbuffer", "gbuffer", "gbuffer"),
        new PassShader(Pass.Shadow, "sponza_shadow", "shadow", "shadow"),
        new PassShader(Pass.Ssao, "sponza_ssao", "quad", "ssao"),
        new PassShader(Pass.Lighting, "sponza_lighting", "quad", "light"),
        new PassShader(Pass.Copy, "sponza_copy", "quad", "copy"),
        new PassShader(Pass.Present, "sponza_present", "quad", "present"),
        new PassShader(Pass.Fog, "sponza_fog", "quad", "fog"),
        new PassShader(Pass.Bright, "sponza_bright", "quad", "bright"),
        new PassShader(Pass.BlurX, "sponza_blurh", "quad", "blur_h"),
        new PassShader(Pass.BlurY, "sponza_blurv", "quad", "blur_v"),
        new PassShader(Pass.Combine, "sponza_combine", "quad", "combine"),
        new PassShader(Pass.Outline, "sponza_outline", "quad", "outline"),
        new PassShader(Pass.Dof, "sponza_dof", "quad", "dof"),
        new PassShader(Pass.Motion, "sponza_motion", "quad", "motion"),
        new PassShader(Pass.Screen, "sponza_screen", "quad", "screen"),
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

    // The directions toward the two lights. Only the sun throws shadows.
    static readonly Vec3 Sun = new Vec3(-0.42f, 0.92f, -0.32f).Normalize();
    static readonly Vec3 Skylight = new Vec3(0.58f, 0.35f, 0.22f).Normalize();

    // One pixel each, for materials without a texture: white, and a normal that points straight out of the surface
    static readonly List<byte> White = [255, 255, 255, 255];
    static readonly List<byte> Straight = [128, 128, 255, 255];

    View view = View.Beauty;
    bool spin = false;
    bool outline = true;
    bool dof = true;
    bool motion = true;

    // The camera. Angles are in radians.
    Vec3 eye = new Vec3(-1.5f, 0.25f, 0);
    float yaw = 1.5708f;
    float pitch = 0;
    float time = 0;
    // From the world to the screen, in the frame before. The motion blur needs it.
    Mat4? lastViewProj = null;

    Dictionary<Pass, ShaderRef> shaders = [];
    List<GltfPrimitive> scene = [];
    // The version of the file that scene was read from
    int sceneVersion = 0;

    public void Init()
    {
        foreach (var word in App.Args())
        {
            switch (word)
            {
                case "spin":
                    spin = true;
                    break;
                case "no-outline":
                    outline = false;
                    break;
                case "no-dof":
                    dof = false;
                    break;
                case "no-motion":
                    motion = false;
                    break;
                default:
                    if (word.Cut("=") is { } setting) Set(setting.Before, setting.After);
                    else Console.WriteLine($"unknown word: {word}");
                    break;
            }
        }
    }

    void Set(string name, string value)
    {
        switch (name)
        {
            case "mode":
                view = ViewOf(value) ?? view;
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

    static View? ViewOf(string name) => name switch
    {
        "beauty" => View.Beauty,
        "albedo" => View.Albedo,
        "normal" => View.Normal,
        "depth" => View.Depth,
        "roughness" => View.Roughness,
        "metallic" => View.Metallic,
        "ao" => View.Ao,
        "shadow" => View.Shadow,
        _ => null,
    };

    public void Frame(float dt)
    {
        time += dt;
        if (!LoadShaders()) return;
        LoadScene();
        var parts = DeclareParts();

        var (width, height) = Gfx.Size();
        var albedo = Assets.RenderTarget("sponza_g_albedo", width, height, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var normal = Assets.RenderTarget("sponza_g_normal", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        var position = Assets.RenderTarget("sponza_g_position", width, height, GfxPixelFormat.Rgba16f, GfxFilter.Nearest);
        var depth = Assets.RenderTarget("sponza_g_depth", width, height, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
        var ao = Assets.RenderTarget("sponza_ao", width, height, GfxPixelFormat.Rgba8);
        var shadow = Assets.RenderTarget("sponza_shadow_map", ShadowSize, ShadowSize, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var shadowDepth = Assets.RenderTarget("sponza_shadow_depth", ShadowSize, ShadowSize, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
        // A pass cannot read the texture that it fills, so the picture goes back and forth between a and b.
        // They hold numbers above 1, and so do the ones for the blur.
        var a = Assets.RenderTarget("sponza_texA", width, height, GfxPixelFormat.Rgba16f);
        var b = Assets.RenderTarget("sponza_texB", width, height, GfxPixelFormat.Rgba16f);
        var blurred = Assets.RenderTarget("sponza_bloomA", width, height, GfxPixelFormat.Rgba16f);
        var halfBlurred = Assets.RenderTarget("sponza_bloomB", width, height, GfxPixelFormat.Rgba16f);
        var screenFlipped = Gfx.UseBuffer("sponza_quad", ScreenFlipped, 1);
        var screen = Gfx.UseBuffer("sponza_quadF", Screen, 1);

        MoveCamera(dt);
        var toView = Mat4.LookAtLh(eye, eye + Forward(), Vec3.Up);
        var toWorld = toView.RigidInverse(eye);
        // It turns the picture upside down, and the last pass turns it back
        var proj = Mat4.PerspectiveLh(MathUtil.Radians(55), (float)width / height, 0.05f, 80);
        proj = proj with { M11 = -proj.M11 };
        var viewProj = proj * toView;
        var model = Mat4.ScaleTrans(SceneScale, Vec3.Zero);
        var sunTarget = new Vec3(0, 1.1f, 0);
        var toSun = Mat4.OrthoLh(8, 8, 0.1f, 15) * Mat4.LookAtLh(sunTarget + Sun * 7, sunTarget, Vec3.Up);

        DrawShadows(parts, shadow, shadowDepth, model, toSun);
        DrawGeometry(parts, new PassOptions
        {
            Target = albedo,
            ClearColor = Color.Black,
            ExtraTargets =
            [
                new ColorTarget(normal, new Color(0.5f, 0.5f, 1, 0)),
                new ColorTarget(position, new Color(0, 0, 0, 0)),
            ],
            DepthTarget = depth,
            ClearDepth = 1,
        }, proj, toView, model, toSun);
        var scenePosition = new Binding("gpos", position);
        Fill(ao, Pass.Ssao, screen,
            [new Binding("gnormal", normal), scenePosition, new Binding("params", new Vec4(proj.M00, proj.M11, 0, 0))]);

        Fill(a, Pass.Lighting, screen,
        [
            new Binding("g_albedo", albedo),
            new Binding("g_normal", normal),
            new Binding("g_position", position),
            new Binding("shadow_map", shadow),
            new Binding("ao_map", ao),
            LightBinding("light0", toView, Sun, 5.6f),
            LightBinding("light1", toView, Skylight, 0.7f),
            // The brightness of all lights, the light that comes from everywhere, and how dark the shadows and the occlusion are
            new Binding("params", new Vec4(1, 0.05f, 0.82f, 0.85f)),
            .. RowBindings("vl", toSun * toWorld),
        ]);
        Fill(b, Pass.Fog, screen, [new Binding("scene", a), scenePosition]);

        // Bloom: what is bright is blurred and added again
        Fill(blurred, Pass.Bright, screen, [new Binding("scene", b)]);
        Fill(halfBlurred, Pass.BlurX, screen, [new Binding("scene", blurred)]);
        Fill(blurred, Pass.BlurY, screen, [new Binding("scene", halfBlurred)]);
        Fill(a, Pass.Combine, screen, [new Binding("scene", b), new Binding("bloom", blurred)]);

        if (outline) Fill(b, Pass.Outline, screen, [new Binding("scene", a), new Binding("gnormal", normal), scenePosition]);
        else Fill(b, Pass.Copy, screen, [new Binding("scene", a)]);

        // Depth of field: the farther something is from the distance in focus, the more of the blurred picture it gets
        if (dof)
        {
            Fill(halfBlurred, Pass.BlurX, screen, [new Binding("scene", b)]);
            Fill(blurred, Pass.BlurY, screen, [new Binding("scene", halfBlurred)]);
            Fill(a, Pass.Dof, screen, [new Binding("scene", b), new Binding("blurred", blurred), scenePosition]);
        }
        else Fill(a, Pass.Copy, screen, [new Binding("scene", b)]);

        var picture = a;
        var free = b;
        if (motion && lastViewProj is { } last && last != viewProj)
        {
            Fill(b, Pass.Motion, screen, [new Binding("scene", a), scenePosition, .. RowBindings("r", last * toWorld)]);
            picture = b;
            free = a;
        }
        lastViewProj = viewProj;

        // The number says which channels hold it (data/14_sponza_screen.fs.slang)
        var (shown, number) = view switch
        {
            View.Beauty => (picture, 0),
            View.Albedo => (albedo, 1),
            View.Normal => (normal, 2),
            View.Depth => (position, 3),
            View.Roughness => (albedo, 4),
            View.Metallic => (normal, 5),
            View.Ao => (ao, 6),
            View.Shadow => (shadow, 7),
        };
        Fill(free, Pass.Screen, screen, [new Binding("scene", shown), new Binding("params", new Vec4(number, 0, 0, 0))]);
        Fill(Gfx.MainTex, Pass.Present, screenFlipped, [new Binding("scene", free)]);
    }

    // --- Camera ---

    void MoveCamera(float dt)
    {
        if (spin) yaw = Math.Sin(time * 0.25f) * 0.32f;
        if (Input.MouseDown())
        {
            var delta = Input.MouseDelta();
            yaw += delta.X * 0.003f;
            pitch = Math.Clamp(pitch - delta.Y * 0.003f, -1.45f, 1.45f);
        }
        var forward = Forward();
        var right = Vec3.Up.Cross(forward).Normalize();
        var distance = 2.6f * dt;
        if (Input.KeyDown(Key.W)) eye += forward * distance;
        if (Input.KeyDown(Key.S)) eye -= forward * distance;
        if (Input.KeyDown(Key.D)) eye += right * distance;
        if (Input.KeyDown(Key.A)) eye -= right * distance;
        if (Input.KeyDown(Key.E)) eye += Vec3.Up * distance;
        if (Input.KeyDown(Key.Q)) eye -= Vec3.Up * distance;
    }

    Vec3 Forward() => new Vec3(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));

    // --- Resources ---

    // False until all of them are read.
    bool LoadShaders()
    {
        shaders = [];
        foreach (var pass in PassShaders)
        {
            var vertex = $"data/14_sponza_{pass.Vertex}.vs.slang";
            var fragment = $"data/14_sponza_{pass.Fragment}.fs.slang";
            if (Assets.Shader(pass.Key, vertex, fragment) is { } shader) shaders[pass.Pass] = shader;
        }
        return shaders.Count == PassShaders.Count;
    }

    // Io.LoadGltf copies the whole scene, so it is called only when the file has changed.
    void LoadScene()
    {
        var version = Io.Stat(ScenePath).Version;
        if (version == sceneVersion) return;
        var file = Io.LoadGltf(ScenePath);
        if (file.Status != IoStatus.Ready) return;
        scene = file.Primitives;
        sceneVersion = version;
    }

    List<Part> DeclareParts()
    {
        List<Part> parts = [];
        for (var i = 0; i < scene.Count; i++)
        {
            var mesh = scene[i].Mesh;
            // KeepBuffer is null when the buffer is not there: only then the vertices are put together
            var vertices = Gfx.KeepBuffer($"sponza_vb_{i}", sceneVersion)
                ?? Gfx.UseBuffer($"sponza_vb_{i}", Mesh.Interleave(mesh, MeshLayout.PositionNormalUvTangent), sceneVersion);
            var indices = Gfx.KeepBuffer($"sponza_ib_{i}", sceneVersion)
                ?? Gfx.UseIndices($"sponza_ib_{i}", mesh.Indices, sceneVersion);
            // In this scene every primitive has one
            if (scene[i].Material is not { } material) continue;
            parts.Add(new Part([new Binding("verts", vertices), new Binding("indices", indices)], mesh.Indices.Count, material));
        }
        return parts;
    }

    // Without a path, or while the file is not read yet, it has one pixel: fallback.
    static TextureRef MaterialTexture(string suffix, string? path, List<byte> fallback)
    {
        var options = new TextureOptions { Filter = GfxFilter.Linear, Wrap = GfxWrap.Repeat };
        if (path is { } file)
        {
            var image = Png.Load(file);
            if (image.Pixels is { } pixels)
            {
                return Gfx.UseTexture($"sponza_tex_{suffix}_{file}", image.Width, image.Height, image.Format, pixels, image.Version, options);
            }
        }
        return Gfx.UseTexture($"sponza_default_{suffix}", 1, 1, GfxPixelFormat.Rgba8, fallback, 1, options);
    }

    // --- Passes ---

    // The shadow map: how far from the sun the nearest surface is.
    void DrawShadows(List<Part> parts, TextureRef target, TextureRef depth, Mat4 model, Mat4 toSun)
    {
        Gfx.BeginPass(new PassOptions { Target = target, DepthTarget = depth, ClearColor = Color.White, ClearDepth = 1 });
        foreach (var part in parts)
        {
            List<Binding> bindings =
            [
                .. part.Buffers,
                // Where the texture is transparent, no shadow falls
                new Binding("base_color", MaterialTexture("bc", part.Material.BaseColorPath, White)),
                new Binding("light_mvp", toSun),
                new Binding("model", model),
                .. MaterialBindings(part.Material),
            ];
            Gfx.Draw(shaders[Pass.Shadow], part.Count, bindings, Solid);
        }
        Gfx.EndPass();
    }

    void DrawGeometry(List<Part> parts, PassOptions targets, Mat4 proj, Mat4 toView, Mat4 model, Mat4 toSun)
    {
        Gfx.BeginPass(targets);
        foreach (var part in parts)
        {
            List<Binding> bindings =
            [
                .. part.Buffers,
                new Binding("base_color", MaterialTexture("bc", part.Material.BaseColorPath, White)),
                new Binding("metallic_roughness", MaterialTexture("mr", part.Material.MetallicRoughnessPath, White)),
                new Binding("normal_map", MaterialTexture("n", part.Material.NormalPath, Straight)),
                new Binding("proj", proj),
                new Binding("view", toView),
                new Binding("model", model),
                new Binding("light_mvp", toSun),
                .. MaterialBindings(part.Material),
                new Binding("normal_params", new Vec4(part.Material.NormalScale, 0, 0, 0)),
            ];
            Gfx.Draw(shaders[Pass.Geometry], part.Count, bindings, Solid);
        }
        Gfx.EndPass();
    }

    static List<Binding> MaterialBindings(GltfMaterial material)
    {
        // Leaves are pictures with holes: where the alpha is below the cutoff, there is nothing
        var hasHoles = material.AlphaMode == GltfAlphaMode.Opaque ? 0 : 1;
        return
        [
            new Binding("base_color_factor", material.BaseColor),
            new Binding("material", new Vec4(material.Metallic, material.Roughness, material.AlphaCutoff, hasHoles)),
        ];
    }

    // Runs the shader of a pass for every pixel of target.
    void Fill(TextureRef target, Pass pass, BufferRef screen, List<Binding> bindings)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = Color.Black });
        Gfx.Draw(shaders[pass], 6, [new Binding("verts", screen), .. bindings], Flat);
        Gfx.EndPass();
    }

    // The shader wants the direction as the camera sees it, and the strength in w.
    static Binding LightBinding(string name, Mat4 toView, Vec3 direction, float strength)
    {
        var seen = toView.MulDir(direction).Normalize();
        return new Binding(name, Vec4.FromVec3(seen, strength));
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
