// What runs on the GPU: how each pass makes a picture from the ones before it.
// These are functions of the game like any other. Save this file while the game runs, and the next frame is drawn with what it says now.

using Lub;
using Lubx;

// A place that light falls on. ToEye is the direction to the camera.
record struct LitPlace(Vec3 Color, float Roughness, float Metallic, Vec3 Normal, Vec3 ToEye);

static class Effects
{
    public const int ShadowSize = 2048;
    const float ShadowBias = 0.0016f;

    const float SunStrength = 5.6f;
    const float SkylightStrength = 0.7f;
    // The light that comes from everywhere, and how much of their light the shadows and the occlusion take away
    const float Ambient = 0.05f;
    const float ShadowDarkness = 0.82f;
    const float SsaoDarkness = 0.85f;

    const float SsaoRadius = 0.34f;
    const float SsaoBias = 0.035f;
    const float SsaoStrength = 0.95f;
    const int SsaoSamples = 24;

    // ---- Small things

    static float Frac(float x) => x - Math.Floor(x);

    static Vec3 Rgb(Color color) => new Vec3(color.R, color.G, color.B);

    static Vec3 Read(TextureRef texture, Vec2 uv) => Rgb(Gpu.Sample(texture, uv));

    static Color Opaque(Vec3 color) => new Color(color.X, color.Y, color.Z, 1);

    static Vec3 Gray(float x) => Vec3.Splat(MathUtil.Saturate(x));

    static Vec3 Pow(Vec3 v, float power) => new Vec3(Math.Pow(v.X, power), Math.Pow(v.Y, power), Math.Pow(v.Z, power));

    // The textures hold colors as a screen takes them, and light adds up only in linear ones.
    static Vec3 Linear(Vec3 color) => Pow(color.Max(Vec3.Zero), 2.2f);

    // A direction in the colors of a texture, where 0.5 stands for 0
    static Vec3 Direction(TextureRef texture, Vec2 uv) => Read(texture, uv) * 2 - Vec3.Splat(1);

    // A number from 0 to 1 that looks like chance, and is the same for the same place.
    static float Chance(Vec2 at)
    {
        var p = new Vec3(Frac(at.X * 0.1031f), Frac(at.Y * 0.1031f), Frac(at.X * 0.1031f));
        p += Vec3.Splat(p.Dot(new Vec3(p.Y + 33.33f, p.Z + 33.33f, p.X + 33.33f)));
        return Frac((p.X + p.Y) * p.Z);
    }

    // From what a projection gives to the place in a texture, whose y goes down.
    static Vec2 UvOf(float x, float y) => new Vec2(x * 0.5f + 0.5f, 1 - (y * 0.5f + 0.5f));

    static bool IsInside(Vec2 uv) => uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1;

    // The shadow map is a texture of colors, which keeps 8 bits of each number. So the depth is spread over three of them.
    static float Unpacked(Color packed) => packed.R + packed.G / 255 + packed.B / 65025;

    // ---- From pictures to pictures. uv is the place in the picture that is made, (0, 0) at its top left.

    // Corners and folds get darker: of 24 places around the surface, how many lie behind something that the picture shows.
    // `lens` has the two numbers of the projection that make things smaller with the distance.
    public static Color? Ssao(TextureRef normals, TextureRef places, Vec2 lens, Vec2 uv)
    {
        var at = Read(places, uv);
        if (at.Z <= 0.0001f) return Color.White;

        var n = Direction(normals, uv).Normalize();
        var across = (Math.Abs(n.Z) < 0.99f ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0)).Cross(n).Normalize();
        var along = n.Cross(across);
        var turn = Chance(uv * new Vec2(1920, 1080)) * 6.2831853f;
        var hidden = 0f;
        for (var i = 0; i < SsaoSamples; i++)
        {
            var angle = turn + i * 2.39996323f;
            var far = SsaoRadius * Math.Sqrt((i + 0.5f) / SsaoSamples);
            var disc = new Vec2(Math.Cos(angle), Math.Sin(angle)) * far;
            var near = at + (across * disc.X + along * disc.Y) + n * (far * 0.55f);
            var nearUv = UvOf(lens.X * near.X / near.Z, lens.Y * near.Y / near.Z);
            if (!IsInside(nearUv)) continue;
            var depth = Gpu.Sample(places, nearUv).B;
            if (depth <= 0.0001f) continue;
            // What is far in front of the place does not darken it
            var counts = MathUtil.Smoothstep(0, 1, SsaoRadius / Math.Max(Math.Abs(at.Z - depth), 1e-4f));
            if (depth <= near.Z - SsaoBias) hidden += counts;
        }
        return Opaque(Gray(1 - hidden / SsaoSamples * SsaoStrength));
    }

    // How much of the sun arrives, from 0 to 1: the place in the shadow map and the eight around it, each of them in the light or not.
    static float Sunlit(TextureRef shadow, Vec4 toSun)
    {
        var at = toSun.Xyz() / toSun.W;
        var uv = UvOf(at.X, at.Y);
        if (!IsInside(uv) || at.Z < 0 || at.Z > 1) return 1;
        var lit = 0f;
        for (var y = -1; y <= 1; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                if (at.Z - ShadowBias <= Unpacked(Gpu.Sample(shadow, uv + new Vec2(x, y) / ShadowSize))) lit += 1;
            }
        }
        return lit / 9;
    }

    // A surface is made of tiny mirrors, and the rougher it is, the more ways they face. How many of them face halfway between the light and the eye (GGX).
    static float Facing(float ofHalf, float roughness)
    {
        var squared = roughness * roughness * roughness * roughness;
        var d = ofHalf * ofHalf * (squared - 1) + 1;
        return squared / Math.Max(Math.PI * d * d, 1e-5f);
    }

    // How many of them are not behind others, seen from the light or from the eye (Schlick).
    static float Unhidden(float cosine, float roughness)
    {
        var k = (roughness + 1) * (roughness + 1) / 8;
        return cosine / Math.Max(cosine * (1 - k) + k, 1e-5f);
    }

    // What a place sends to the eye of the light from one direction.
    static Vec3 Sent(LitPlace place, Vec3 toLight, float strength)
    {
        var half = (place.ToEye + toLight).Normalize();
        var ofLight = MathUtil.Saturate(place.Normal.Dot(toLight));
        var ofEye = Math.Max(MathUtil.Saturate(place.Normal.Dot(place.ToEye)), 0.001f);

        // Seen from the side, everything mirrors more (Fresnel)
        var least = Vec3.Splat(0.04f).Lerp(place.Color, place.Metallic);
        var mirrored = least + (Vec3.Splat(1) - least) * Math.Pow(1 - MathUtil.Saturate(half.Dot(place.ToEye)), 5);
        var unhidden = Unhidden(ofEye, place.Roughness) * Unhidden(ofLight, place.Roughness);
        var highlight = mirrored * (Facing(MathUtil.Saturate(place.Normal.Dot(half)), place.Roughness) * unhidden / Math.Max(4 * ofEye * ofLight, 0.001f));
        var scattered = (Vec3.Splat(1) - mirrored) * (1 - place.Metallic) * place.Color / Math.PI;
        return (scattered + highlight) * (strength * ofLight);
    }

    // The light that each pixel of the scene sends. `sun` and `skylight` are the directions toward the lights in the view, and `viewToSun` brings a
    // place of the view to where the sun sees it.
    public static Color? Lighted(TextureRef colors, TextureRef normals, TextureRef places, TextureRef shadow, TextureRef ao, Vec3 sun, Vec3 skylight, Mat4 viewToSun, Vec2 uv)
    {
        var at = Read(places, uv);
        if (at.Z <= 0.0001f) return Opaque(new Vec3(0.010f, 0.012f, 0.016f).Lerp(new Vec3(0.045f, 0.055f, 0.070f), uv.Y));

        var color = Gpu.Sample(colors, uv);
        var normal = Gpu.Sample(normals, uv);
        var place = new LitPlace(
            Linear(Rgb(color)), Math.Max(color.A, 0.045f), MathUtil.Saturate(normal.A),
            (Rgb(normal) * 2 - Vec3.Splat(1)).Normalize(), (-at).Normalize());

        var sunlit = MathUtil.Lerp(1, Sunlit(shadow, viewToSun * Vec4.FromVec3(at, 1)), ShadowDarkness);
        var open = MathUtil.Lerp(1, Gpu.Sample(ao, uv).R, SsaoDarkness);
        return Opaque(place.Color * (Ambient * open) + Sent(place, sun, SunStrength) * sunlit + Sent(place, skylight, SkylightStrength));
    }
}
