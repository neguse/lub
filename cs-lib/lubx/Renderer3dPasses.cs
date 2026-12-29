namespace Lubx;

using Lub;
using TinySystem;

// What the passes of `Renderer3d` calculate on the GPU.
static class Renderer3dPasses
{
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
