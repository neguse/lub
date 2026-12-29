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
/// 途中の絵は `<Key>/hdr` (`Rgba16f`)、`<Key>/ldr` (`Rgba8`) のような key の texture で、大きさは描く範囲に `RenderScale` を掛けたもの。
/// 同じ key と大きさと format で `Assets.RenderTarget` を呼ぶと取れる。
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

    /// 途中の絵を、縦にも横にも画面の何倍の px で描くか。描いた絵は、画面の大きさに直して出す。
    /// 2 にすると、画面の 1 px より細い線や小さい文字も欠けずに残り、GPU の仕事はおよそ 4 倍になる。
    /// 1 より小さくすると、絵は粗くなり、GPU の仕事は減る。
    /// 0 以下と、2 より大きい値は error になる。
    public float RenderScale = 1;

    /// 画面の中の、描く範囲 (`Gfx.Size` と同じ px)。
    /// null なら画面の全部で、`End` が始めに画面を塗る。
    /// 範囲を決めると、範囲の外は前のまま残る。
    /// `Begin` が読み、camera の縦横の比と途中の絵の大きさは、範囲の大きさで決まる。
    public Rect? Viewport = null;

    /// `Begin` が作った view-projection。`Camera3d.Project` に渡せば、物の映る位置がわかる。
    /// `Viewport` を決めたときは、範囲の幅と高さを渡し、結果に範囲の左上を足す。
    /// `Begin` の前は null。
    public Mat4? ViewProj = null;

    /// 途中の絵を、画面にそのまま出す。
    public Renderer3dDebugView DebugView = Renderer3dDebugView.Off;

    static readonly Vec4 All = new Vec4(0, 0, 1, 1);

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
    /// mesh にまだ形が入っていなければ、何もしない。
    public void Draw(Mesh3d mesh, Mat4 model, Draw3dOptions? options = null)
    {
        mesh.Ensure();
        if (mesh.Vb is not { } vb || !mesh.Ready()) return;
        var o = options ?? new Draw3dOptions { };
        draws.Add(new Renderer3dDraw(
            vb, mesh.VertexCount, mesh.Ib, mesh.IndexCount, mesh.Skinned, model, o.Tint, o.Blend, o.Bones, o.Shader, o.Textures));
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
        // The last pass reads 2 x 2 px of the picture at a time, one time for each px of the screen, so it would skip a part of a finer picture
        if (!(RenderScale > 0 && RenderScale <= 2))
            throw new Exception($"RenderScale must be more than 0 and at most 2, but it is {RenderScale}");
        var w = Math.Max(1, (int)Math.Round(v.Area.W * RenderScale));
        var h = Math.Max(1, (int)Math.Round(v.Area.H * RenderScale));
        var hdr = Image("hdr", w, h, GfxPixelFormat.Rgba16f);
        var depth = Image("depth", w, h, GfxPixelFormat.Depth32f);
        var shadowMap = Image("sm", Shadow.Size, Shadow.Size, GfxPixelFormat.Depth32f);

        var toLight = LightViewProj();
        if (Shadow.Enabled) ShadowPass(shadowMap, toLight);
        var toward = LightDir();
        var lighting = new Renderer3dLighting(
            toward, new Vec3(Light.Color.R, Light.Color.G, Light.Color.B) * Light.Intensity,
            new Vec3(Sky.Top.R, Sky.Top.G, Sky.Top.B), Sky.Intensity, new Vec3(Sky.Bottom.R, Sky.Bottom.G, Sky.Bottom.B),
            v.Eye, Shadow.Enabled ? shadowMap : null, 1f / Shadow.Size, Shadow.Bias);

        Gfx.BeginPass(new PassOptions
        {
            Target = hdr,
            DepthTarget = depth,
            ClearColor = new Color(Linear(Background.R), Linear(Background.G), Linear(Background.B)),
        });
        // What is behind a translucent thing has to be there first
        foreach (var d in draws)
        {
            if (d.Blend == null) DrawLit(d, v, toLight, shadowMap, lighting);
        }
        foreach (var d in draws)
        {
            if (d.Blend != null) DrawLit(d, v, toLight, shadowMap, lighting);
        }
        Gfx.EndPass();

        // What turns a depth back into a position of the view
        var fromDepth = new Vec4(v.Proj.M00, v.Proj.M11, v.Proj.M22, v.Proj.M23);
        TextureRef? ao = null;
        if (Ssao.Enabled)
        {
            // Half the size, also of an area that is 1 pixel wide
            var aoW = Math.Max(1, w / 2);
            var aoH = Math.Max(1, h / 2);
            var image = Image("ao", aoW, aoH, GfxPixelFormat.R8);
            Over(image, false);
            Gpu.Draw(6, i => Renderer3dPasses.Whole(i, All), uv => Renderer3dPasses.Ssao(depth, uv, fromDepth, Ssao.Radius, Ssao.Strength), Flat());
            Gfx.EndPass();
            ao = image;
        }
        var bloom = Bloom.Enabled ? BloomPass(hdr, w, h) : null;

        var post = Image("post", w, h, GfxPixelFormat.Rgba16f);
        var pixel = new Vec2(1f / w, 1f / h);
        Vec4? fog = Fog is { } mist ? LinearWith(mist.Color, mist.Density) : null;
        Vec4? outline = Outline is { } line ? LinearWith(line.Color, line.Threshold) : null;
        Over(post, false);
        Gpu.Draw(6, i => Renderer3dPasses.Whole(i, All), uv => Renderer3dPasses.Composite(uv, hdr, ao, bloom, Bloom.Strength, depth, fromDepth, fog, outline, pixel), Flat());
        Gfx.EndPass();

        var ldr = Image("ldr", w, h, GfxPixelFormat.Rgba8);
        Over(ldr, false);
        Gpu.Draw(6, i => Renderer3dPasses.Whole(i, All), uv => Renderer3dPasses.Tonemap(post, uv, Exposure, Vignette, Dither ? 1 : 0, h), Flat());
        Gfx.EndPass();

        var debug = DebugView switch
        {
            Renderer3dDebugView.Off => null,
            Renderer3dDebugView.Ao => ao,
            Renderer3dDebugView.Bloom => bloom,
            Renderer3dDebugView.Hdr => hdr,
        };
        // Without a viewport, the screen is cleared first
        var area = Viewport == null ? All : AreaOf(v);
        var shown = debug ?? ldr;
        Over(Gfx.MainTex, Viewport != null);
        if (debug == null && Aa.Enabled) Gpu.Draw(6, i => Renderer3dPasses.Whole(i, area), uv => Renderer3dPasses.Fxaa(ldr, uv, pixel), Flat());
        else Gpu.Draw(6, i => Renderer3dPasses.Whole(i, area), uv => Renderer3dPasses.Present(shown, uv), Flat());
        Gfx.EndPass();
    }

    // Begins a pass that paints a target. What was there stays when only an area is painted, or when the paint is laid over it.
    static void Over(TextureRef target, bool isKept) =>
        Gfx.BeginPass(new PassOptions { Target = target, Load = isKept ? GfxLoadAction.Load : GfxLoadAction.Clear });

    static DrawOptions Flat(Blend? blend = null) => new DrawOptions { Cull = GfxCull.None, Depth = false, Blend = blend };

    TextureRef Image(string name, int w, int h, GfxPixelFormat format) =>
        Assets.RenderTarget($"{Key}/{name}", w, h, format);

    void ShadowPass(TextureRef shadowMap, Mat4 toLight)
    {
        Gfx.BeginPass(new PassOptions { DepthTarget = shadowMap });
        var options = new DrawOptions { Cull = GfxCull.None };
        foreach (var d in draws)
        {
            if (d.Blend != null) continue;
            var model = d.Model;
            if (d.Skinned && d.Ib is { } skinnedIndices)
            {
                var corners = new GpuList<SkinnedCorner>(d.Vb, d.Vertices, false, []);
                var which = new GpuList<int>(skinnedIndices, d.Count, false, []);
                var bones = MatricesOf(d.Bones);
                Gpu.Draw(d.Count, i => Renderer3dPasses.ShadowCorner(Renderer3dPasses.SkinnedAt(corners.At(which.At(i)), bones), model, toLight), passed => Renderer3dPasses.Nothing(passed), options);
            }
            else if (d.Ib is { } indices)
            {
                var corners = new GpuList<MeshCorner>(d.Vb, d.Vertices, false, []);
                var which = new GpuList<int>(indices, d.Count, false, []);
                Gpu.Draw(d.Count, i => Renderer3dPasses.ShadowCorner(corners.At(which.At(i)).At, model, toLight), passed => Renderer3dPasses.Nothing(passed), options);
            }
            else
            {
                var corners = new GpuList<MeshCorner>(d.Vb, d.Vertices, false, []);
                Gpu.Draw(d.Count, i => Renderer3dPasses.ShadowCorner(corners.At(i).At, model, toLight), passed => Renderer3dPasses.Nothing(passed), options);
            }
        }
        Gfx.EndPass();
    }

    void DrawLit(Renderer3dDraw d, Renderer3dView v, Mat4 toLight, TextureRef shadowMap, Renderer3dLighting lighting)
    {
        if (d.Shader is { } own) DrawOwn(d, v, toLight, shadowMap, own);
        else
        {
            var (model, toScreen, tint) = (d.Model, v.ViewProj * d.Model, d.Tint);
            var options = new DrawOptions { Cull = GfxCull.None, Blend = d.Blend, DepthWrite = d.Blend == null };
            if (d.Skinned && d.Ib is { } skinnedIndices)
            {
                var corners = new GpuList<SkinnedCorner>(d.Vb, d.Vertices, false, []);
                var which = new GpuList<int>(skinnedIndices, d.Count, false, []);
                var bones = MatricesOf(d.Bones);
                Gpu.Draw(d.Count, i => SkinnedLit(corners.At(which.At(i)), bones, toScreen, model, toLight, tint), passed => Renderer3dPasses.LitPixel(passed, lighting), options);
            }
            else if (d.Ib is { } indices)
            {
                var corners = new GpuList<MeshCorner>(d.Vb, d.Vertices, false, []);
                var which = new GpuList<int>(indices, d.Count, false, []);
                Gpu.Draw(d.Count, i => StaticLit(corners.At(which.At(i)), toScreen, model, toLight, tint), passed => Renderer3dPasses.LitPixel(passed, lighting), options);
            }
            else
            {
                var corners = new GpuList<MeshCorner>(d.Vb, d.Vertices, false, []);
                Gpu.Draw(d.Count, i => StaticLit(corners.At(i), toScreen, model, toLight, tint), passed => Renderer3dPasses.LitPixel(passed, lighting), options);
            }
        }
    }

    static Corner<Renderer3dLit> StaticLit(MeshCorner corner, Mat4 toScreen, Mat4 model, Mat4 toLight, Color tint) =>
        Renderer3dPasses.LitCorner(corner.At, corner.Normal, corner, toScreen, model, toLight, tint);

    static Corner<Renderer3dLit> SkinnedLit(SkinnedCorner corner, List<Mat4> bones, Mat4 toScreen, Mat4 model, Mat4 toLight, Color tint) =>
        Renderer3dPasses.LitCorner(Renderer3dPasses.SkinnedAt(corner, bones), Renderer3dPasses.SkinnedNormal(corner, bones), corner.Corner, toScreen, model, toLight, tint);

    // The matrices of the bones, as `Bones.Pack` laid them out. Without them nothing moves.
    static List<Mat4> MatricesOf(List<float>? packed)
    {
        List<Mat4> bones = [];
        for (var i = 0; i < Bones.Max; i++) bones.Add(packed is { } there ? Mat4.FromList(there, i * 16) : Mat4.Identity);
        return bones;
    }

    // With a shader of the game.
    void DrawOwn(Renderer3dDraw d, Renderer3dView v, Mat4 toLight, TextureRef shadowMap, ShaderRef own)
    {
        var dir = LightDir();
        List<Binding> bindings = [
            new Binding("verts", d.Vb),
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
        if (d.Ib is { } indices) bindings.Add(new Binding("indices", indices));
        if (d.Skinned) bindings.Add(new Binding("bones", d.Bones ?? RestingBones()));
        foreach (var (name, texture) in d.Textures.Pairs()) bindings.Add(new Binding(name, texture));
        Gfx.Draw(own, d.Count, bindings,
            new DrawOptions { Cull = GfxCull.None, Blend = d.Blend, DepthWrite = d.Blend == null });
    }

    // Makes what is bright smaller step by step, and adds the steps up again on the way back. null when the screen is too small for it.
    TextureRef? BloomPass(TextureRef hdr, int w, int h)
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
        Over(steps[0], false);
        Gpu.Draw(6, i => Renderer3dPasses.Whole(i, All), uv => Renderer3dPasses.Bright(hdr, uv, Bloom.Threshold, 0.5f), Flat());
        Gfx.EndPass();
        for (var i = 1; i < steps.Count; i++)
        {
            var (from, size) = (steps[i - 1], pixels[i - 1]);
            Over(steps[i], false);
            Gpu.Draw(6, k => Renderer3dPasses.Whole(k, All), uv => Renderer3dPasses.Tent(from, uv, size, 1), Flat());
            Gfx.EndPass();
        }
        for (var i = steps.Count - 1; i > 0; i--)
        {
            var (from, size) = (steps[i], pixels[i]);
            Over(steps[i - 1], true);
            Gpu.Draw(6, k => Renderer3dPasses.Whole(k, All), uv => Renderer3dPasses.Tent(from, uv, size, 0.7f), Flat(Blends.Additive));
            Gfx.EndPass();
        }
        return steps[0];
    }

    // The area on the screen, which is 1 x 1.
    static Vec4 AreaOf(Renderer3dView v) => new Vec4(
        (float)v.Area.X / v.ScreenW, (float)v.Area.Y / v.ScreenH, (float)v.Area.W / v.ScreenW, (float)v.Area.H / v.ScreenH);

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

    static List<float> RestingBones() => Bones.Pack(null, bone => null);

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
    BufferRef Vb, int Vertices, BufferRef? Ib, int Count, bool Skinned, Mat4 Model, Color Tint, Blend? Blend,
    List<float>? Bones, ShaderRef? Shader, Dictionary<string, TextureRef> Textures);
