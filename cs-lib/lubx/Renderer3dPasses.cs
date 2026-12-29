namespace Lubx;

using Lub;
using TinySystem;

// A corner of a mesh with bones. `MeshLayout.PositionNormalColorSkin`: Skin is a bone and its weight, twice.
record struct SkinnedCorner(MeshCorner Corner, Vec4 Skin);

/// `Renderer3d` の mesh の角が、その pixel に渡すもの。`Draw3dOptions.Pixels` の関数が受け取る。
/// Normal と At は world の向きと位置、Local は mesh の中の位置 (骨で動かす前)、ToLight は光から見た位置で、`Renderer3dPasses.Shadow` に渡す。
/// Albedo は、頂点の色に `Draw3dOptions.Tint` を掛けて linear にした色。
record struct Renderer3dLit(Vec3 Normal, Vec3 At, Vec3 Local, Vec4 ToLight, Vec2 MetalRough, Color Albedo);

/// その frame の光。`Renderer3d.Lighting` が返す。
/// Toward は光の来るほうへの長さ 1 の向き、Color は強さを掛けた色、Sky と Ground は上と下から当たる色で、SkyIntensity を掛けて使う。
record struct Renderer3dLighting(Vec3 Toward, Vec3 Color, Vec3 Sky, float SkyIntensity, Vec3 Ground, Vec3 Eye, TextureRef? ShadowMap, float Texel, float Bias);

/// `Renderer3d` の pass が GPU で計算する関数。自分の `Draw3dOptions.Pixels` の関数からも呼べる。
static class Renderer3dPasses
{
    // ---- Meshes

    // Where the two bones of a corner put it.
    public static Vec3 SkinnedAt(SkinnedCorner corner, List<Mat4> bones)
    {
        var p = Vec4.FromVec3(corner.Corner.At, 1);
        return (bones[(int)corner.Skin.X] * p * corner.Skin.Y + bones[(int)corner.Skin.Z] * p * corner.Skin.W).Xyz();
    }

    public static Vec3 SkinnedNormal(SkinnedCorner corner, List<Mat4> bones) =>
        bones[(int)corner.Skin.X].MulDir(corner.Corner.Normal) * corner.Skin.Y + bones[(int)corner.Skin.Z].MulDir(corner.Corner.Normal) * corner.Skin.W;

    // For the shadow map, which is only depth.
    public static Corner<float> ShadowCorner(Vec3 at, Mat4 model, Mat4 toLight) => new Corner<float>(toLight * (model * Vec4.FromVec3(at, 1)), 0);

    // `at` and `normal` are those of the corner, after the bones.
    public static Corner<Renderer3dLit> LitCorner(Vec3 at, Vec3 normal, MeshCorner corner, Mat4 toScreen, Mat4 model, Mat4 toLight, Color tint)
    {
        var world = model * Vec4.FromVec3(at, 1);
        // The colors are sRGB, and light is added up in linear values
        var srgb = corner.Color * new Vec3(tint.R, tint.G, tint.B);
        var albedo = new Color(Math.Pow(srgb.X, 2.2f), Math.Pow(srgb.Y, 2.2f), Math.Pow(srgb.Z, 2.2f), tint.A);
        return new Corner<Renderer3dLit>(toScreen * Vec4.FromVec3(at, 1), new Renderer3dLit((model * Vec4.FromVec3(normal, 0)).Xyz(), world.Xyz(), corner.At, toLight * world, corner.MetalRough, albedo));
    }

    static Vec3 Ddx(Vec3 v) => new Vec3(Gpu.Ddx(v.X), Gpu.Ddx(v.Y), Gpu.Ddx(v.Z));

    static Vec3 Ddy(Vec3 v) => new Vec3(Gpu.Ddy(v.X), Gpu.Ddy(v.Y), Gpu.Ddy(v.Z));

    // How the depth that the light sees grows along the shadow map, from the pixels next to this one.
    // To be called before anything that not every pixel does, so that the pixels next to this one have calculated it too.
    static Vec2 ShadowSlope(Vec4 toLight)
    {
        var p = new Vec3(toLight.X / toLight.W * 0.5f + 0.5f, toLight.Y / toLight.W * -0.5f + 0.5f, toLight.Z / toLight.W);
        var dx = Ddx(p);
        var dy = Ddy(p);
        var det = dx.X * dy.Y - dx.Y * dy.X;
        if (Math.Abs(det) < 1e-15f) return Vec2.Zero;
        return new Vec2(dx.Z * dy.Y - dy.Z * dx.Y, dx.X * dy.Z - dy.X * dx.Z) / det;
    }

    /// 光がどれだけ届くか (影の中は 0、外は 1)。toLight は `Renderer3dLit.ToLight`。
    /// 隣の pixel との差を使うので、pixel によって通らない所 (`if` の中) より前に呼ぶ。
    public static float Shadow(Vec4 toLight, Renderer3dLighting light)
    {
        var slope = ShadowSlope(toLight);
        return light.ShadowMap is { } map ? Shine(map, toLight, slope, light.Texel, light.Bias) : 1;
    }

    // How much of the light arrives: 3 x 3 texels of the shadow map, by where between them the place is. The weights of the 4 x 4 that are read sum to 9.
    static float Shine(TextureRef map, Vec4 toLight, Vec2 slope, float texel, float bias)
    {
        var ndc = new Vec3(toLight.X / toLight.W, toLight.Y / toLight.W, toLight.Z / toLight.W);
        // The shadow map has y downward
        var uv = new Vec2(ndc.X * 0.5f + 0.5f, 1 - (ndc.Y * 0.5f + 0.5f));
        if (uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1 || ndc.Z < 0 || ndc.Z > 1) return 1;
        // The middle of a texel that is read lies where the depth of the receiving place is
        var coord = uv / texel - Vec2.Splat(0.5f);
        var first = new Vec2(Math.Floor(coord.X), Math.Floor(coord.Y));
        var part = coord - first;
        var lit = 0f;
        for (var y = -1; y <= 2; y++)
        {
            for (var x = -1; x <= 2; x++)
            {
                var at = ((first + new Vec2(x, y) + Vec2.Splat(0.5f)) * texel).Clamp(Vec2.Splat(texel * 0.5f), Vec2.Splat(1 - texel * 0.5f));
                var closest = Gpu.Sample(map, at).R;
                var receiver = ndc.Z + slope.Dot(at - uv);
                var wx = x == -1 ? 1 - part.X : x == 2 ? part.X : 1;
                var wy = y == -1 ? 1 - part.Y : y == 2 ? part.Y : 1;
                if (receiver - bias <= closest) lit += wx * wy;
            }
        }
        return lit / 9;
    }

    /// `Renderer3d` のいつもの色。影のある光 1 つと、空と地面からの光。結果は 1 で切らない。
    public static Color? LitPixel(Renderer3dLit i, Renderer3dLighting light)
    {
        var n = i.Normal.Normalize();
        var l = light.Toward;
        var (metal, rough) = (i.MetalRough.X, i.MetalRough.Y);
        var ndl = n.Dot(l);
        // The light itself reaches only the side that faces it. The back has the light from around.
        var shadow = Shadow(i.ToLight, light);
        var shine = ndl > 0 ? shadow : 0;
        var up = n.Y * 0.5f + 0.5f;
        var around = light.Ground.Lerp(light.Sky, up) * light.SkyIntensity;
        var highlight = Math.Max(n.Dot((l + (light.Eye - i.At).Normalize()).Normalize()), 0);
        var albedo = new Vec3(i.Albedo.R, i.Albedo.G, i.Albedo.B);

        // Not a metal: Lambert, the light from around, and a highlight that the roughness takes away
        var direct = light.Color * MathUtil.Saturate(ndl) * shine;
        var plain = albedo * (direct + around) + light.Color * (Math.Pow(highlight, 32) * (1 - rough) * 0.5f * shine);

        // A metal: what is around it, from the ground up to the sky, and a strong highlight
        var metallic = (light.Ground * 0.8f).Lerp(light.Sky * 1.6f, up) * albedo.Lerp(Vec3.Splat(1), 0.5f);
        metallic = metallic + light.Color * Math.Pow(highlight, 64) * (1 - rough) * 1.2f * shine;

        var c = plain.Lerp(metallic, metal);
        return new Color(c.X, c.Y, c.Z, i.Albedo.A);
    }

    // ---- From pictures to pictures

    // Two triangles over an area of the target, which is 1 x 1. They pass on the uv, which is (0, 0) at the top left of the area.
    public static Corner<Vec2> Whole(int i, Vec4 area)
    {
        var uv = new Vec2(i == 1 || i == 2 || i == 4 ? 1 : 0, i == 0 || i == 1 || i == 3 ? 1 : 0);
        return new Corner<Vec2>(new Vec4((area.X + area.Z * uv.X) * 2 - 1, 1 - (area.Y + area.W * uv.Y) * 2, 0, 1), uv);
    }

    static Vec3 Read(TextureRef texture, Vec2 uv)
    {
        var color = Gpu.Sample(texture, uv);
        return new Vec3(color.R, color.G, color.B);
    }

    static Color Opaque(Vec3 color) => new Color(color.X, color.Y, color.Z, 1);

    static Vec3 Saturate(Vec3 v) => new Vec3(MathUtil.Saturate(v.X), MathUtil.Saturate(v.Y), MathUtil.Saturate(v.Z));

    static float Log2(float x) => Math.Log(x) * 1.4426950408889634f;

    static float Frac(float x) => x - Math.Floor(x);

    public static Color? Present(TextureRef scene, Vec2 uv) => Opaque(Read(scene, uv));

    // What is brighter than the threshold, with a soft beginning.
    public static Color? Bright(TextureRef scene, Vec2 uv, float threshold, float knee)
    {
        var c = Read(scene, uv);
        var lum = Math.Max(c.X, Math.Max(c.Y, c.Z));
        var soft = MathUtil.Saturate(lum - threshold + knee);
        soft = soft * soft / (4 * Math.Max(knee, 1e-4f));
        var w = Math.Max(soft, lum - threshold) / Math.Max(lum, 1e-4f);
        return Opaque(c * MathUtil.Saturate(w));
    }

    // To the next smaller or larger size, from four points around each pixel. `pixel` is the size of a pixel of the scene.
    public static Color? Tent(TextureRef scene, Vec2 uv, Vec2 pixel, float gain)
    {
        var c = Read(scene, uv + new Vec2(-pixel.X, -pixel.Y));
        c = c + Read(scene, uv + new Vec2(pixel.X, -pixel.Y));
        c = c + Read(scene, uv + new Vec2(-pixel.X, pixel.Y));
        c = c + Read(scene, uv + new Vec2(pixel.X, pixel.Y));
        return Opaque(c * 0.25f * gain);
    }

    // How far along the view the thing at uv is. `fromDepth` is M00, M11, M22 and M23 of the projection.
    // The inverse of the LH projection: z = M23 / (depth - M22), and depth - M22 is always negative.
    static float ViewZ(TextureRef depth, Vec2 uv, Vec4 fromDepth) => fromDepth.W / Math.Min(Gpu.Sample(depth, uv).R - fromDepth.Z, -1e-6f);

    // Where the thing at uv is, as the camera sees it: x to the right, y up, z into the screen.
    static Vec3 ViewAt(TextureRef depth, Vec2 uv, Vec4 fromDepth)
    {
        var z = ViewZ(depth, uv, fromDepth);
        return new Vec3((uv.X * 2 - 1) * z / fromDepth.X, (1 - uv.Y * 2) * z / fromDepth.Y, z);
    }

    // How much the things close by hide the light from around. The place and the normal come from the depth.
    public static Color? Ssao(TextureRef depth, Vec2 uv, Vec4 fromDepth, float radius, float strength)
    {
        var p = ViewAt(depth, uv, fromDepth);
        // Down the screen is toward -y, so this normal faces the camera, and what stands in front of the surface counts
        var n = Ddx(p).Cross(Ddy(p)).Normalize();
        // 12 points on a spiral, as far out as the radius is on the screen
        var reach = radius / p.Z * fromDepth.Y * 0.5f;
        var hidden = 0f;
        for (var k = 0; k < 12; k++)
        {
            var r = Math.Sqrt((k + 0.5f) / 12) * reach;
            // The golden angle
            var a = k * 2.399963f;
            var to = ViewAt(depth, uv + new Vec2(Math.Cos(a) * r, Math.Sin(a) * r), fromDepth) - p;
            var far = to.Length();
            // Only what stands out in front, within the radius
            hidden += MathUtil.Saturate(n.Dot(to / Math.Max(far, 1e-6f)) - 0.02f) * MathUtil.Saturate(1 - far / radius);
        }
        var ao = 1 - MathUtil.Saturate(hidden / 12 * 2.2f) * strength;
        return new Color(ao, ao, ao, 1);
    }

    // The scene with ao, bloom, outline and fog. `fog` is its color and its density, `outline` its color and the difference of depth that it needs.
    // ao darkens all of the light, also the direct one: ao for the ambient light alone needs a pass of depth before the scene is lit.
    public static Color? Composite(Vec2 uv, TextureRef scene, TextureRef? ao, TextureRef? bloom, float bloomStrength, TextureRef depth, Vec4 fromDepth, Vec4? fog, Vec4? outline, Vec2 pixel)
    {
        var c = Read(scene, uv);
        if (ao is { } shade) c = c * Gpu.Sample(shade, uv).R;
        if (bloom is { } glow) c = c + Read(glow, uv) * bloomStrength;
        var z = ViewZ(depth, uv, fromDepth);
        if (outline is { } line)
        {
            // An edge is where one of the four neighbors is much nearer or farther
            var north = ViewZ(depth, uv + new Vec2(0, -pixel.Y), fromDepth);
            var south = ViewZ(depth, uv + new Vec2(0, pixel.Y), fromDepth);
            var east = ViewZ(depth, uv + new Vec2(pixel.X, 0), fromDepth);
            var west = ViewZ(depth, uv + new Vec2(-pixel.X, 0), fromDepth);
            var edge = Math.Max(Math.Max(Math.Abs(north - z), Math.Abs(south - z)), Math.Max(Math.Abs(east - z), Math.Abs(west - z)));
            c = c.Lerp(new Vec3(line.X, line.Y, line.Z), MathUtil.Saturate((edge - line.W) / line.W) * 0.85f);
        }
        if (fog is { } mist) c = c.Lerp(new Vec3(mist.X, mist.Y, mist.Z), MathUtil.Saturate(1 - Math.Pow(2, -z * mist.W)));
        return Opaque(c);
    }

    const float MinEv = -12.47393f;
    const float MaxEv = 4.026069f;

    // The curve of AgX, a fit in a few terms.
    static float Contrast(float x)
    {
        var x2 = x * x;
        var x4 = x2 * x2;
        return 15.5f * x4 * x2 - 40.14f * x4 * x + 31.96f * x4 - 6.868f * x2 * x + 0.4298f * x2 + 0.1191f * x - 0.00232f;
    }

    static float Encode(float x) => Contrast((Math.Clamp(Log2(Math.Max(x, 1e-10f)), MinEv, MaxEv) - MinEv) / (MaxEv - MinEv));

    static float Punch(float x) => Math.Pow(x, 1.08f);

    // AgX: from light of any strength to the colors of the screen. `exposure` is in stops, `height` that of the target in pixels.
    public static Color? Tonemap(TextureRef scene, Vec2 uv, float exposure, float vignette, float dither, float height)
    {
        var c = Read(scene, uv) * Math.Pow(2, exposure);
        var v = new Vec3(
            Encode(0.842479f * c.X + 0.0784336f * c.Y + 0.0792237f * c.Z),
            Encode(0.0423282f * c.X + 0.878468f * c.Y + 0.0791661f * c.Z),
            Encode(0.0423756f * c.X + 0.0784336f * c.Y + 0.879142f * c.Z));
        var o = Saturate(new Vec3(
            1.19688f * v.X - 0.0980209f * v.Y - 0.0990297f * v.Z,
            -0.0528968f * v.X + 1.15190f * v.Y - 0.0989612f * v.Z,
            -0.0529716f * v.X - 0.0980434f * v.Y + 1.15107f * v.Z));
        // AgX is dull on its own: a little more contrast, and the colors get their strength back
        o = new Vec3(Punch(o.X), Punch(o.Y), Punch(o.Z));
        var lum = Vec3.Splat(o.Dot(new Vec3(0.2126f, 0.7152f, 0.0722f)));
        o = lum + (o - lum) * 1.28f;
        var fromMiddle = uv - Vec2.Splat(0.5f);
        o = o * (1 - fromMiddle.Dot(fromMiddle) * 2 * vignette);
        // A hash of the place, so the same picture comes out every time
        var grain = Frac(Math.Sin((uv * height).Dot(new Vec2(12.9898f, 78.233f))) * 43758.5453f);
        return Opaque(Saturate(o + Vec3.Splat((grain - 0.5f) * (2f / 255f) * dither)));
    }

    static float Luma(Vec3 c) => c.Dot(new Vec3(0.299f, 0.587f, 0.114f));

    // FXAA: smooths the edges in the finished picture. `pixel` is the size of a pixel of the scene.
    public static Color? Fxaa(TextureRef scene, Vec2 uv, Vec2 pixel)
    {
        var middle = Read(scene, uv);
        var m = Luma(middle);
        var nw = Luma(Read(scene, uv + new Vec2(-pixel.X, -pixel.Y)));
        var ne = Luma(Read(scene, uv + new Vec2(pixel.X, -pixel.Y)));
        var sw = Luma(Read(scene, uv + new Vec2(-pixel.X, pixel.Y)));
        var se = Luma(Read(scene, uv + new Vec2(pixel.X, pixel.Y)));
        var least = Math.Min(m, Math.Min(Math.Min(nw, ne), Math.Min(sw, se)));
        var most = Math.Max(m, Math.Max(Math.Max(nw, ne), Math.Max(sw, se)));
        if (most - least < Math.Max(0.0312f, most * 0.125f)) return Opaque(middle);
        var along = new Vec2(-((nw + ne) - (sw + se)), (nw + sw) - (ne + se));
        var reduce = Math.Max((nw + ne + sw + se) * 0.03125f, 0.0078125f);
        var scale = 1 / (Math.Min(Math.Abs(along.X), Math.Abs(along.Y)) + reduce);
        along = (along * scale).Clamp(Vec2.Splat(-8), Vec2.Splat(8)) * pixel;
        var near = 0.5f * (Read(scene, uv + along * (1f / 3f - 0.5f)) + Read(scene, uv + along * (2f / 3f - 0.5f)));
        var far = near * 0.5f + 0.25f * (Read(scene, uv + along * -0.5f) + Read(scene, uv + along * 0.5f));
        var lumaFar = Luma(far);
        return Opaque(lumaFar < least || lumaFar > most ? near : far);
    }
}
