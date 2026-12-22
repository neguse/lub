namespace Lubx;

using Lub;
using TinySystem;

/// 3D の mesh を、光と影を付けて描く。
///
/// ```
/// ren.Begin(new Camera { Eye = eye, Target = target, Fov = MathUtil.Radians(38) });
/// ren.Draw(mesh, Mat4.Translate(position));
/// ren.End();
/// ```
///
/// `Draw` は覚えるだけで、`End` が影、物、仕上げの順に画面に描く。
/// `End` の後に UI や文字を重ねるときは、`GfxLoadAction.Load` で pass を始める。
/// 途中の絵は `<Key>/hdr`、`<Key>/ldr` のような key の texture で、大きさは描く範囲と同じ。
class Renderer3d
{
    /// `Draw3dOptions.Shader` に渡す shader が、vertex と fragment のソースの前に付ける宣言 (骨の無い mesh)。
    /// 値は `r3d.mvp` のように読む。
    /// Renderer3d が渡す値はこれだけで、自分の uniform は足せない。要るなら、この file を写して直す。
    public const string ShaderUniforms = """
        struct Renderer3dUniforms {
          float4x4 mvp;       // model to clip
          float4x4 model;     // model to world
          float4x4 light_mvp; // world to the clip space of the shadow map
          float4 tint;        // Draw3dOptions.Tint (sRGB)
          float4 light_dir;   // toward the light (world, length 1)
          float4 light_col;   // color of the light times its intensity
          float4 sky_col;     // light from above, w = intensity of the light from the sky and the ground
          float4 ground_col;  // light from below
          float4 cam_pos;     // position of the camera (world)
          float4 shadow_p;    // x = 1 / side of the shadow map, y = bias, z = 1 if there are shadows
        };
        ConstantBuffer<Renderer3dUniforms> r3d;

        """;

    /// `ShaderUniforms` に骨の行列 `bones` を足したもの (骨のある mesh)。
    public const string SkinnedShaderUniforms = """
        struct Renderer3dUniforms {
          float4x4 mvp;
          float4x4 model;
          float4x4 light_mvp;
          float4 tint;
          float4 light_dir;
          float4 light_col;
          float4 sky_col;
          float4 ground_col;
          float4 cam_pos;
          float4 shadow_p;
          float4x4 bones[16];
        };
        ConstantBuffer<Renderer3dUniforms> r3d;

        """;

    /// 資源の key の始まり。
    public required string Key;

    public Renderer3dLight Light = new Renderer3dLight { };
    public Renderer3dSky Sky = new Renderer3dSky { };
    public Renderer3dShadow Shadow = new Renderer3dShadow { };
    public Renderer3dSsao Ssao = new Renderer3dSsao { };
    public Renderer3dBloom Bloom = new Renderer3dBloom { };
    public Renderer3dAa Aa = new Renderer3dAa { };
    /// 遠くをかすませる。null なら、かすまない。
    public Renderer3dFog? Fog = null;
    /// 物の縁に線を引く。null なら、引かない。
    public Renderer3dOutline? Outline = null;
    /// 何も無い所の色。
    public Color Background = new Color(0.09f, 0.12f, 0.15f);
    /// 明るさ。1 増やすごとに 2 倍。
    public float Exposure = 0;
    /// 画面の隅を暗くする強さ (0 から 1)。
    public float Vignette = 0;
    /// なだらかな色に縞が出ないように、細かい粒を混ぜる。
    public bool Dither = true;

    /// 画面の中の、描く範囲 (`Gfx.Size` と同じ px)。
    /// null なら画面の全部で、`End` が始めに画面を塗る。
    /// 範囲を決めると、範囲の外は前のまま残る。
    /// `Begin` が読み、camera の縦横の比と途中の絵の大きさは、範囲の大きさになる。
    public Rect? Viewport = null;

    /// `Begin` が作った view-projection。`Camera3d.Project` に渡せば、物の映る位置がわかる。
    /// `Viewport` を決めたときは、範囲の幅と高さを渡し、結果に範囲の左上を足す。
    /// `Begin` の前は null。
    public Mat4? ViewProj = null;

    /// 途中の絵を、画面にそのまま出す。
    public Renderer3dDebugView DebugView = Renderer3dDebugView.Off;

    // The corners of the whole target: clip position, uv. The first row of a target is up in both.
    static readonly List<Vec4> Quad = [
        new Vec4(-1, -1, 0, 1),
        new Vec4(1, -1, 1, 1),
        new Vec4(1, 1, 1, 0),
        new Vec4(-1, -1, 0, 1),
        new Vec4(1, 1, 1, 0),
        new Vec4(-1, 1, 0, 0),
    ];

    Renderer3dView? view = null;
    List<Renderer3dDraw> draws = [];

    /// 物理の姿勢を、`Draw` に渡す行列にする。
    public static Mat4 PoseMat(BodyState3d pose) => Mat4.Translate(pose.Position) * pose.Rotation.ToMat4();

    /// camera を決めて、描くものを集め始める。
    public void Begin(Camera camera)
    {
        var (screenW, screenH) = Gfx.Size();
        var area = new Rect(0, 0, screenW, screenH);
        if (Viewport is { } viewport)
        {
            // Only what is on the screen
            var x = Math.Clamp(viewport.X, 0, screenW);
            var y = Math.Clamp(viewport.Y, 0, screenH);
            var right = Math.Min(viewport.X + viewport.W, screenW);
            var bottom = Math.Min(viewport.Y + viewport.H, screenH);
            area = new Rect(x, y, Math.Max(right - x, 0), Math.Max(bottom - y, 0));
        }
        var aspect = (float)Math.Max(area.W, 1) / Math.Max(area.H, 1);
        var proj = Mat4.PerspectiveLh(camera.Fov, aspect, camera.Near, camera.Far);
        var viewProj = proj * Mat4.LookAtLh(camera.Eye, camera.Target, camera.Up);
        view = new Renderer3dView(camera.Eye, proj, viewProj, area, screenW, screenH);
        ViewProj = viewProj;
        draws = [];
    }

    /// mesh を置く。model は、mesh の位置を world の位置にする行列。
    /// mesh がまだ `Rebuild` されていなければ、何もしない。
    public void Draw(Mesh3d mesh, Mat4 model, Draw3dOptions? options = null)
    {
        if (!mesh.Ready() || mesh.Vb is not { } vb || mesh.Ib is not { } ib) return;
        var o = options ?? new Draw3dOptions { };
        draws.Add(new Renderer3dDraw(
            vb, ib, mesh.IndexCount, mesh.Skinned, model, o.Tint, o.Blend, o.Bones, o.Shader, o.Textures));
    }

    /// 集めたものを画面に描く。
    public void End()
    {
        if (view is { } v && v.Area.W > 0 && v.Area.H > 0) Render(v);
        draws = [];
    }

    // Forward and not deferred: with one light there is little to save, and a mobile GPU is slow to write and read the extra images.
    void Render(Renderer3dView v)
    {
        var w = v.Area.W;
        var h = v.Area.H;
        var litStatic = Gfx.UseShader($"{Key}/lit_s", Renderer3dShaders.LitStaticVs, Renderer3dShaders.LitFs, 1);
        var litSkinned = Gfx.UseShader($"{Key}/lit_k", Renderer3dShaders.LitSkinnedVs, Renderer3dShaders.LitFs, 1);
        var shadowStatic =
            Gfx.UseShader($"{Key}/sh_s", Renderer3dShaders.ShadowStaticVs, Renderer3dShaders.ShadowFs, 1);
        var shadowSkinned =
            Gfx.UseShader($"{Key}/sh_k", Renderer3dShaders.ShadowSkinnedVs, Renderer3dShaders.ShadowFs, 1);
        var tonemap = Gfx.UseShader($"{Key}/tm", Renderer3dShaders.QuadVs, Renderer3dShaders.TonemapFs, 1);
        var ssao = Gfx.UseShader($"{Key}/ssao", Renderer3dShaders.QuadVs, Renderer3dShaders.SsaoFs, 1);
        var bright = Gfx.UseShader($"{Key}/br", Renderer3dShaders.QuadVs, Renderer3dShaders.BrightFs, 1);
        var tent = Gfx.UseShader($"{Key}/tent", Renderer3dShaders.QuadVs, Renderer3dShaders.TentFs, 1);
        var composite = Gfx.UseShader($"{Key}/comp", Renderer3dShaders.QuadVs, Renderer3dShaders.CompositeFs, 1);
        var fxaa = Gfx.UseShader($"{Key}/fxaa", Renderer3dShaders.PresentVs, Renderer3dShaders.FxaaFs, 2);
        var plain = Gfx.UseShader($"{Key}/pr", Renderer3dShaders.PresentVs, Renderer3dShaders.PresentFs, 2);

        var hdr = Image("hdr", w, h, GfxPixelFormat.Rgba16f);
        var depth = Image("depth", w, h, GfxPixelFormat.Depth32f);
        var shadowMap = Image("sm", Shadow.Size, Shadow.Size, GfxPixelFormat.Depth32f);
        var corners = Gfx.UseBuffer($"{Key}/quad", Quad, 2);

        var toLight = LightViewProj();
        if (Shadow.Enabled) ShadowPass(shadowMap, toLight, shadowStatic, shadowSkinned);

        Gfx.BeginPass(new PassOptions
        {
            Target = hdr,
            DepthTarget = depth,
            ClearColor = new Color(Linear(Background.R), Linear(Background.G), Linear(Background.B)),
        });
        // What is behind a translucent thing has to be there first
        foreach (var d in draws)
        {
            if (d.Blend == null) DrawLit(d, v, toLight, shadowMap, d.Skinned ? litSkinned : litStatic);
        }
        foreach (var d in draws)
        {
            if (d.Blend != null) DrawLit(d, v, toLight, shadowMap, d.Skinned ? litSkinned : litStatic);
        }
        Gfx.EndPass();

        // What turns a depth back into a position of the view
        var fromDepth = new Vec4(v.Proj.M00, v.Proj.M11, v.Proj.M22, v.Proj.M23);
        TextureRef? ao = null;
        if (Ssao.Enabled)
        {
            var image = Image("ao", w / 2, h / 2, GfxPixelFormat.R8);
            Blit(image, corners, ssao,
                [
                    new Binding("depth_tex", depth),
                    new Binding("pp", fromDepth),
                    new Binding("ao_p", new Vec4(Ssao.Radius, Ssao.Strength, 1f / (w / 2), 1f / (h / 2))),
                ]);
            ao = image;
        }
        var bloom = Bloom.Enabled ? BloomPass(hdr, w, h, corners, bright, tent) : null;

        var post = Image("post", w, h, GfxPixelFormat.Rgba16f);
        var pixel = new Vec4(1f / w, 1f / h, 0, 0);
        Blit(post, corners, composite,
            [
                new Binding("scene", hdr),
                // An image has to be there even when the shader does not read it
                new Binding("ao_tex", ao ?? hdr),
                new Binding("bloom_tex", bloom ?? hdr),
                new Binding("depth_tex", depth),
                new Binding("pp", fromDepth),
                new Binding("en", new Vec4(
                    ao != null ? 1 : 0, bloom != null ? Bloom.Strength : 0, Fog != null ? 1 : 0, Outline != null ? 1 : 0)),
                new Binding("fog_col", Fog is { } fog ? LinearWith(fog.Color, fog.Density) : Vec4.Zero),
                new Binding("ol", Outline is { } line ? LinearWith(line.Color, line.Threshold) : new Vec4(0, 0, 0, 1)),
                new Binding("px", pixel),
            ]);

        var ldr = Image("ldr", w, h, GfxPixelFormat.Rgba8);
        Blit(ldr, corners, tonemap,
            [
                new Binding("scene", post),
                new Binding("grade", new Vec4(Exposure, Vignette, Dither ? 1 : 0, h)),
            ]);

        var debug = DebugView switch
        {
            Renderer3dDebugView.Off => null,
            Renderer3dDebugView.Ao => ao,
            Renderer3dDebugView.Bloom => bloom,
            Renderer3dDebugView.Hdr => hdr,
        };
        var finish = debug == null && Aa.Enabled;
        Gfx.BeginPass(new PassOptions
        {
            Target = Gfx.MainTex,
            Load = Viewport == null ? GfxLoadAction.Clear : GfxLoadAction.Load,
        });
        List<Binding> bindings = [
            new Binding("verts", corners),
            new Binding("dst", ClipArea(v)),
            new Binding("scene", debug ?? ldr),
        ];
        if (finish) bindings.Add(new Binding("px", pixel));
        Gfx.Draw(finish ? fxaa : plain, Quad.Count, bindings, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    TextureRef Image(string name, int w, int h, GfxPixelFormat format) =>
        Assets.RenderTarget($"{Key}/{name}", w, h, format);

    void ShadowPass(TextureRef shadowMap, Mat4 toLight, ShaderRef forStatic, ShaderRef forSkinned)
    {
        Gfx.BeginPass(new PassOptions { DepthTarget = shadowMap });
        foreach (var d in draws)
        {
            if (d.Blend != null) continue;
            List<Binding> bindings = [
                new Binding("verts", d.Vb),
                new Binding("indices", d.Ib),
                new Binding("light_mvp", toLight),
                new Binding("model", d.Model),
            ];
            if (d.Skinned) bindings.Add(new Binding("bones", d.Bones ?? RestingBones()));
            Gfx.Draw(d.Skinned ? forSkinned : forStatic, d.Count, bindings, new DrawOptions { Cull = GfxCull.None });
        }
        Gfx.EndPass();
    }

    void DrawLit(Renderer3dDraw d, Renderer3dView v, Mat4 toLight, TextureRef shadowMap, ShaderRef lit)
    {
        var dir = LightDir();
        List<Binding> bindings = [
            new Binding("verts", d.Vb),
            new Binding("indices", d.Ib),
            new Binding("shadow_map", shadowMap),
            new Binding("mvp", v.ViewProj * d.Model),
            new Binding("model", d.Model),
            new Binding("light_mvp", toLight),
            new Binding("tint", d.Tint),
            new Binding("light_dir", new Vec4(dir.X, dir.Y, dir.Z, 0)),
            new Binding("light_col", new Vec4(
                Light.Color.R * Light.Intensity, Light.Color.G * Light.Intensity, Light.Color.B * Light.Intensity, 0)),
            new Binding("sky_col", new Vec4(Sky.Top.R, Sky.Top.G, Sky.Top.B, Sky.Intensity)),
            new Binding("ground_col", new Vec4(Sky.Bottom.R, Sky.Bottom.G, Sky.Bottom.B, 0)),
            new Binding("cam_pos", new Vec4(v.Eye.X, v.Eye.Y, v.Eye.Z, 0)),
            new Binding("shadow_p", new Vec4(1f / Shadow.Size, Shadow.Bias, Shadow.Enabled ? 1 : 0, 0)),
        ];
        if (d.Skinned) bindings.Add(new Binding("bones", d.Bones ?? RestingBones()));
        foreach (var (name, texture) in d.Textures.Pairs()) bindings.Add(new Binding(name, texture));
        Gfx.Draw(d.Shader ?? lit, d.Count, bindings,
            new DrawOptions { Cull = GfxCull.None, Blend = d.Blend, DepthWrite = d.Blend == null });
    }

    // Makes what is bright smaller step by step, and adds the steps up again on the way back. null when the screen is too small for it.
    TextureRef? BloomPass(TextureRef hdr, int w, int h, BufferRef corners, ShaderRef bright, ShaderRef tent)
    {
        List<TextureRef> steps = [];
        // The size of a pixel of each step
        List<Vec2> pixels = [];
        var stepW = w / 2;
        var stepH = h / 2;
        while (steps.Count < 4 && stepW >= 8 && stepH >= 8)
        {
            steps.Add(Image($"bl{steps.Count}", stepW, stepH, GfxPixelFormat.Rgba16f));
            pixels.Add(new Vec2(1f / stepW, 1f / stepH));
            stepW = stepW / 2;
            stepH = stepH / 2;
        }
        if (steps.Count == 0) return null;
        Blit(steps[0], corners, bright,
            [new Binding("scene", hdr), new Binding("bl", new Vec4(Bloom.Threshold, 0.5f, 0, 0))]);
        for (var i = 1; i < steps.Count; i++)
        {
            Blit(steps[i], corners, tent,
                [new Binding("scene", steps[i - 1]), new Binding("st", new Vec4(pixels[i - 1].X, pixels[i - 1].Y, 1, 0))]);
        }
        for (var i = steps.Count - 1; i > 0; i--)
        {
            Blit(steps[i - 1], corners, tent,
                [new Binding("scene", steps[i]), new Binding("st", new Vec4(pixels[i].X, pixels[i].Y, 0.7f, 0))],
                add: true);
        }
        return steps[0];
    }

    // One pass over the whole of target. add puts the result on top of what is there.
    static void Blit(TextureRef target, BufferRef corners, ShaderRef shader, List<Binding> bindings, bool add = false)
    {
        Gfx.BeginPass(new PassOptions { Target = target, Load = add ? GfxLoadAction.Load : GfxLoadAction.Clear });
        bindings.Add(new Binding("verts", corners));
        Gfx.Draw(shader, Quad.Count, bindings,
            new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = add ? Blends.Additive : null });
        Gfx.EndPass();
    }

    // The area on the screen as left, bottom, right and top in clip space.
    static Vec4 ClipArea(Renderer3dView v) => new Vec4(
        (float)v.Area.X / v.ScreenW * 2 - 1,
        1 - (float)(v.Area.Y + v.Area.H) / v.ScreenH * 2,
        (float)(v.Area.X + v.Area.W) / v.ScreenW * 2 - 1,
        1 - (float)v.Area.Y / v.ScreenH * 2);

    Vec3 LightDir()
    {
        var length = Light.Dir.Length();
        return length > 1e-6f ? Light.Dir * (1 / length) : Light.Dir;
    }

    // From the world to the shadow map: the light looks at Shadow.Center from afar, and sees Shadow.Extent to each side.
    Mat4 LightViewProj()
    {
        var dir = LightDir();
        var distance = Shadow.Extent * 1.6f;
        // Straight from above, y is no way up
        var up = Math.Abs(dir.Y) > 0.99f ? new Vec3(0, 0, 1) : new Vec3(0, 1, 0);
        return Mat4.OrthoLh(Shadow.Extent * 2, Shadow.Extent * 2, 0.1f, distance * 2)
            * Mat4.LookAtLh(Shadow.Center + dir * distance, Shadow.Center, up);
    }

    static List<float> RestingBones() => Bones.Pack(null, (name, x, y, z) => null);

    // Colors are given in sRGB, and light is added up in linear values.
    static float Linear(float srgb) => Math.Pow(srgb, 2.2f);

    static Vec4 LinearWith(Color color, float w) => new Vec4(Linear(color.R), Linear(color.G), Linear(color.B), w);
}

/// `Renderer3d.Begin` に渡す camera。
class Camera
{
    /// camera の位置。
    public required Vec3 Eye;
    /// camera が見る位置。
    public required Vec3 Target;
    /// 画面の上になる向き。
    public Vec3 Up = new Vec3(0, 1, 0);
    /// 縦に見える角度 (ラジアン)。初めは 60 度。
    public float Fov = MathUtil.Radians(60);
    /// 映る一番近い距離。
    public float Near = 0.1f;
    /// 映る一番遠い距離。遠くに背景を置くなら大きくする。
    public float Far = 100;
}

/// `Renderer3d.Draw` のオプション。
class Draw3dOptions
{
    /// 頂点の色に掛ける色。
    /// A を小さくしても、Blend を決めなければ透けない。
    public Color Tint = new Color(1, 1, 1);
    /// 混ぜ方。透けるものは `Blends.Alpha`。
    /// 決めると、混ぜないものの後に描き、影を落とさない。
    public Blend? Blend = null;
    /// 骨の行列。`Bones.Pack` の結果を渡す。
    /// null なら動かさない。
    public List<float>? Bones = null;
    /// いつもの shader の代わりに使う shader。
    /// ソースの前に `Renderer3d.ShaderUniforms` (骨のある mesh なら `SkinnedShaderUniforms`) を付け、頂点は `MeshLayout` の並びで読む。
    public ShaderRef? Shader = null;
    /// Shader が読む texture。名前は shader の中の名前。
    public Dictionary<string, TextureRef> Textures = [];
}

/// 太陽のような、どこにも同じ向きから当たる光。
class Renderer3dLight
{
    /// 光の来るほうへの向き。長さは何でもよい。
    public Vec3 Dir = new Vec3(-0.4f, 1, -0.55f);
    public Color Color = new Color(1, 0.96f, 0.9f);
    public float Intensity = 1.25f;
}

/// まわりから当たる弱い光。上を向いた面には Top、下を向いた面には Bottom の色が当たる。
class Renderer3dSky
{
    public Color Top = new Color(0.42f, 0.48f, 0.58f);
    public Color Bottom = new Color(0.20f, 0.18f, 0.16f);
    public float Intensity = 0.55f;
}

/// `Renderer3dLight` の影。
class Renderer3dShadow
{
    public bool Enabled = true;
    /// 影の絵の一辺の px。大きいほど縁が細かい。
    public int Size = 2048;
    /// 影が出る範囲の真ん中 (world)。
    public Vec3 Center = new Vec3(0, 0, 0);
    /// 影が出る範囲の、真ん中から端まで。小さいほど縁が細かい。
    public float Extent = 12;
    /// 面が自分に影を落として縞になるのを防ぐ、深度のずらし。
    public float Bias = 0.004f;
}

/// 物と物の近くを暗くする。
class Renderer3dSsao
{
    public bool Enabled = true;
    /// 近いとみなす距離。
    public float Radius = 0.6f;
    public float Strength = 0.85f;
}

/// 明るい所をにじませる。
class Renderer3dBloom
{
    public bool Enabled = true;
    /// これより明るい所がにじむ。白い面の明るさがおよそ 1。
    public float Threshold = 1;
    public float Strength = 0.35f;
}

/// 物の縁のぎざぎざをなめらかにする (FXAA)。
class Renderer3dAa
{
    public bool Enabled = true;
}

/// 遠くをかすませる色。
class Renderer3dFog
{
    public required Color Color;
    /// 距離が 1 / Density で、半分がこの色になる。
    public required float Density;
}

/// 物の縁に引く線。
class Renderer3dOutline
{
    public required Color Color;
    /// 奥行きがこれより違う所に引く。
    public required float Threshold;
}

/// `Renderer3d.DebugView` に出す絵。
/// Ao は暗くする割合、Bloom はにじむ光、Hdr は仕上げの前の絵。出す絵を作っていなければ、Off と同じ。
enum Renderer3dDebugView { Off, Ao, Bloom, Hdr }

/// `Renderer3d.Begin` が決めた、この frame の見方。
record struct Renderer3dView(Vec3 Eye, Mat4 Proj, Mat4 ViewProj, Rect Area, int ScreenW, int ScreenH);

/// `Renderer3d.Draw` が覚えた 1 つ。
record struct Renderer3dDraw(
    BufferRef Vb, BufferRef Ib, int Count, bool Skinned, Mat4 Model, Color Tint, Blend? Blend,
    List<float>? Bones, ShaderRef? Shader, Dictionary<string, TextureRef> Textures);
