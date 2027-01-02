// How a surface sends on the light of its surroundings. Every pixel would have to ask all directions for their light. So the sums are made before, and
// kept in pictures:
// - Shine: the mirror image of the surroundings in a surface of a certain roughness, by direction. A rougher surface blurs more and gets a smaller picture.
// - Glow: what a dull surface gets from all directions in front of it.
// - Share: how much of the light a surface mirrors, by the angle to the eye and the roughness.

using Lub;

// A place on a surface. Roughness goes from 0 (a mirror) to 1, and Metallic from 0 to 1. Color is linear.
record struct Surface(Vec3 Color, float Roughness, float Metallic, Vec3 Normal);

record struct Surroundings(TextureRef Shine, TextureRef Glow, TextureRef Share);

static class Lighting
{
    // Both the sky and the shine: 6 pictures from 512 texels down to 16. Those of the shine have the roughness 0, 0.2, 0.4 and so on to 1.
    public static readonly Levels Sizes = new Levels(512, 6);
    // The glow changes so slowly that one small picture is enough.
    public static readonly Levels GlowSize = new Levels(32, 1);
    public const int ShareSize = 64;

    const int ShineSamples = 256;
    const int ShareSamples = 256;
    // The picture of the sky that the glow is summed up from: 64 texels wide
    const int GlowFrom = 3;

    // What a surface mirrors when one looks straight at it, if it is no metal
    const float Plain = 0.04f;

    public static Vec3 Rgb(Color color) => new Vec3(color.R, color.G, color.B);

    public static Color Opaque(Vec3 color) => new Color(color.X, color.Y, color.Z);

    public static float Log2(float x) => Math.Log(x) * 1.44269504f;

    // ---- The tiny mirrors that a surface is made of. `wide` is the square of the roughness.

    // How many of them face a direction that leans away from the normal (GGX)
    static float Facing(float cosine, float wide)
    {
        var squared = wide * wide;
        var d = cosine * cosine * (squared - 1) + 1;
        return squared / (Math.PI * d * d);
    }

    // How many of them neither the light nor the eye has hidden behind others (Smith), over 4 times both cosines
    static float Unhidden(float ofEye, float ofLight, float wide)
    {
        var squared = wide * wide;
        var eye = ofLight * Math.Sqrt(ofEye * ofEye * (1 - squared) + squared);
        var light = ofEye * Math.Sqrt(ofLight * ofLight * (1 - squared) + squared);
        return 0.5f / (eye + light);
    }

    // The way that the i-th of `count` mirrors faces. Together they are spread like all of them: along a spiral, with the golden angle from one to the next.
    static Vec3 FacingOf(int i, int count, float wide, Vec3 normal)
    {
        var part = (i + 0.5f) / count;
        var up = Math.Sqrt((1 - part) / (1 + (wide * wide - 1) * part));
        return Leaned(normal, up, i * 2.39996323f);
    }

    // A direction that leans away from the normal until its cosine is `up`, and is turned around it
    static Vec3 Leaned(Vec3 normal, float up, float turn)
    {
        var across = (Math.Abs(normal.Y) < 0.9f ? Vec3.Up : Vec3.Right).Cross(normal).Normalize();
        var along = normal.Cross(across);
        var side = Math.Sqrt(Math.Max(1 - up * up, 0));
        return across * (Math.Cos(turn) * side) + along * (Math.Sin(turn) * side) + normal * up;
    }

    // ---- To paint the pictures. `at` is a place in them.

    public static Color SkyAt(Vec2 at, Vec3 sun) => Opaque(Sky.Light(Directions.Toward(at), sun));

    // The mirror image in a direction, seen from straight above: the eye and the mirror image are both where the normal goes.
    public static Color ShineAt(Vec2 at, int level, TextureRef sky)
    {
        var inside = Directions.Inside(at);
        if (level == 0) return Sizes.ReadOne(sky, inside, 0);

        var normal = Directions.Toward(inside);
        var roughness = (float)level / (Sizes.Count - 1);
        var wide = roughness * roughness;
        var sum = Vec3.Zero;
        var all = 0f;
        for (var i = 0; i < ShineSamples; i++)
        {
            var half = FacingOf(i, ShineSamples, wide, normal);
            var toLight = (-normal).Reflect(half);
            var cosine = normal.Dot(toLight);
            if (cosine <= 0) continue;
            // Each sample stands for a part of the sphere. It is read where a texel is as large as that, so that nothing between the samples is missed.
            var angle = 4 / (ShineSamples * Facing(normal.Dot(half), wide));
            var texels = angle * Sizes.Size * Sizes.Size / (4 * Math.PI);
            sum += Rgb(Sizes.Read(sky, Directions.InSquare(toLight), 0.5f * Log2(Math.Max(texels, 1)) + 0.5f)) * cosine;
            all += cosine;
        }
        return Opaque(sum / all);
    }

    // What falls on a dull surface from all directions, each counting as much as it stands above the surface. 1 from everywhere gives 1.
    public static Color GlowAt(Vec2 at, TextureRef sky)
    {
        var normal = Directions.Toward(Directions.Inside(at));
        var width = Sizes.Width(GlowFrom);
        var sum = Vec3.Zero;
        for (var i = 0; i < width * width; i++)
        {
            var from = new Vec2(i % width + 0.5f, i / width + 0.5f) / width;
            sum += Rgb(Sizes.ReadOne(sky, from, GlowFrom)) * (Math.Max(normal.Dot(Directions.Toward(from)), 0) * Directions.SolidAngle(from, width));
        }
        return Opaque(sum / Math.PI);
    }

    // How much is mirrored when light comes from everywhere: X times what the surface mirrors when one looks straight at it, and Y more.
    // `uv` is the cosine of the angle to the eye, and the roughness.
    public static Color ShareAt(Vec2 uv)
    {
        var toEye = new Vec3(Math.Sqrt(1 - uv.X * uv.X), uv.X, 0);
        var wide = uv.Y * uv.Y;
        var sum = Vec2.Zero;
        for (var i = 0; i < ShareSamples; i++)
        {
            var half = FacingOf(i, ShareSamples, wide, Vec3.Up);
            var toLight = (-toEye).Reflect(half);
            if (toLight.Y <= 0) continue;
            var ofEye = Math.Max(toEye.Dot(half), 0);
            var weight = Unhidden(uv.X, toLight.Y, wide) * 4 * toLight.Y * ofEye / half.Y;
            var edge = Edge(ofEye);
            sum += new Vec2((1 - edge) * weight, edge * weight);
        }
        return new Color(sum.X / ShareSamples, sum.Y / ShareSamples, 0);
    }

    // Seen from the side, everything mirrors more (Fresnel)
    static float Edge(float cosine)
    {
        var x = 1 - cosine;
        return x * x * x * x * x;
    }

    // ---- For each pixel

    // A pixel that covers much of a bent or bumpy surface sees many normals at once. They blur the mirror image like a rougher surface does.
    // `normal` is that of the shape, and `length` that of the normal from a picture, which is shorter where the picture has the mean of many.
    // Every pixel asks its neighbors how much the normal turns from one to the next, so this is called before some go another way.
    public static float Widened(float roughness, Vec3 normal, float length)
    {
        var (right, down) = (Ddx(normal), Ddy(normal));
        var bent = Math.Min(0.5f * (right.LengthSq() + down.LengthSq()), 0.18f);
        var bumpy = 2 * (1 - length) / Math.Max(length, 0.01f);
        var wide = roughness * roughness;
        return Math.Sqrt(Math.Sqrt(MathUtil.Saturate(wide * wide + bent + Math.Max(bumpy, 0))));
    }

    static Vec3 Ddx(Vec3 v) => new Vec3(Gpu.Ddx(v.X), Gpu.Ddx(v.Y), Gpu.Ddx(v.Z));

    static Vec3 Ddy(Vec3 v) => new Vec3(Gpu.Ddy(v.X), Gpu.Ddy(v.Y), Gpu.Ddy(v.Z));

    static Vec3 Mirrors(Surface surface) => Vec3.Splat(Plain).Lerp(surface.Color, surface.Metallic);

    // What the surface sends to the eye, from the pictures
    public static Vec3 Lit(Surface surface, Vec3 toEye, Surroundings around)
    {
        var (normal, roughness) = (surface.Normal, MathUtil.Saturate(surface.Roughness));
        var ofEye = MathUtil.Saturate(normal.Dot(toEye));
        var share = Gpu.Sample(around.Share, new Vec2(ofEye, roughness));
        var shine = Rgb(Sizes.Read(around.Shine, Directions.InSquare((-toEye).Reflect(normal)), roughness * (Sizes.Count - 1)));
        var glow = Rgb(GlowSize.ReadOne(around.Glow, Directions.InSquare(normal), 0));
        return Together(surface, new Vec2(share.R, share.G), shine, glow);
    }

    static Vec3 Together(Surface surface, Vec2 share, Vec3 shine, Vec3 glow)
    {
        var mirrors = Mirrors(surface);
        var mirrored = mirrors * share.X + Vec3.Splat(share.Y);
        // Light that hits a second tiny mirror on its way out is missing in `share`. It is the more the rougher the surface is, and it takes the color of a metal.
        var again = Vec3.One + mirrors * (1 / (share.X + share.Y) - 1);
        return shine * mirrored * again + glow * surface.Color * ((1 - surface.Metallic) * (Vec3.One - mirrored));
    }

    // The same without the pictures: the sum over many directions, for this pixel alone. It is what the pictures have to come close to.
    public static Vec3 LitSlowly(Surface surface, Vec3 toEye, Vec3 sun, int samples)
    {
        var normal = surface.Normal;
        var wide = Math.Max(surface.Roughness * surface.Roughness, 0.0001f);
        var ofEye = Math.Max(normal.Dot(toEye), 0.001f);
        var mirrors = Mirrors(surface);
        var mirrored = Vec3.Zero;
        var scattered = Vec3.Zero;
        var share = Vec2.Zero;
        for (var i = 0; i < samples; i++)
        {
            var half = FacingOf(i, samples, wide, normal);
            var toLight = (-toEye).Reflect(half);
            var ofLight = normal.Dot(toLight);
            if (ofLight > 0)
            {
                var (ofHalf, edge) = (Math.Max(toEye.Dot(half), 0), Edge(Math.Max(toEye.Dot(half), 0)));
                var weight = Unhidden(ofEye, ofLight, wide) * 4 * ofLight * ofHalf / normal.Dot(half);
                mirrored += Sky.Light(toLight, sun) * (mirrors + (Vec3.One - mirrors) * edge) * weight;
                share += new Vec2((1 - edge) * weight, edge * weight);
            }
            // For what is scattered, directions are taken as often as they stand above the surface
            scattered += Sky.Light(Leaned(normal, Math.Sqrt((i + 0.5f) / samples), i * 2.39996323f), sun);
        }
        share /= samples;
        var again = Vec3.One + mirrors * (1 / (share.X + share.Y) - 1);
        var left = Vec3.One - (mirrors * share.X + Vec3.Splat(share.Y));
        return mirrored / samples * again + scattered / samples * surface.Color * ((1 - surface.Metallic) * left);
    }
}
