// What runs on the GPU: where the corners of the scene are, what its pixels become, and how each effect makes a picture from the ones before it.
// These are functions of the game like any other. Save this file while the game runs, and the next frame is drawn with what it says now.

using Lub;
using Lubx;

// What a corner passes on to its pixels. At and Normal are those of the view: the camera is at 0 and looks along +Z. ToSun is where the sun sees the place.
record struct SeenThing(Vec3 At, Vec3 Normal, Vec4 ToSun, Color Color);
record struct SeenHero(Vec3 At, Vec3 Normal, Vec4 ToSun, Vec2 Uv);

// What a pixel of the scene becomes: a color for each of the three targets of the pass.
// Normal has 0 to 1 for -1 to 1. At is the place in the view, and its fourth number is how far away that is: 0 where nothing was drawn.
record struct Surface(Color Lit, Vec4 Normal, Vec4 At);

static class Effects
{
    const float ShadowBias = 0.004f;

    const float SsaoRadius = 0.3f;
    const float SsaoBias = 0.03f;
    const float SsaoStrength = 0.7f;
    const int SsaoSamples = 24;

    const float FogStart = 4;
    const float FogEnd = 15;
    static readonly Vec3 FogColor = new Vec3(0.09f, 0.12f, 0.15f);

    const float BloomThreshold = 0.72f;
    const float BloomStrength = 0.9f;

    const float OutlineOfDepth = 6;
    const float OutlineOfNormal = 0.45f;
    static readonly Vec3 Ink = new Vec3(0.02f, 0.02f, 0.04f);

    static readonly Vec3 WaterTint = new Vec3(0.10f, 0.28f, 0.34f);
    static readonly Vec3 SkyTint = new Vec3(0.45f, 0.62f, 0.80f);
    const float WaterTile = 0.35f;
    // The mirror image in the water: how many steps a ray takes, how long one is, and how far behind a surface it may be to count as a hit
    const int MirrorSteps = 18;
    const float MirrorStep = 0.18f;
    const float MirrorThickness = 0.4f;

    // The distance that is sharp, the distance over which things get blurred, and how much of the blurred picture there is at most
    const float Focus = 3.2f;
    const float FocusRange = 3.5f;
    const float MostBlur = 0.85f;

    // How much of the way of one frame is smeared, and the longest smear in uv
    const int MotionSamples = 9;
    const float MotionStrength = 0.6f;
    const float MotionMost = 0.05f;

    // ---- Small things

    static float Frac(float x) => x - Math.Floor(x);

    static Vec3 Rgb(Color color) => new Vec3(color.R, color.G, color.B);

    static Vec3 Read(TextureRef texture, Vec2 uv) => Rgb(Gpu.Sample(texture, uv));

    static Color Opaque(Vec3 color) => new Color(color.X, color.Y, color.Z, 1);

    // A direction in the colors of a texture, where 0.5 stands for 0
    static Vec3 Direction(TextureRef texture, Vec2 uv) => Read(texture, uv) * 2 - Vec3.Splat(1);

    static Vec3 Ddx(Vec3 v) => new Vec3(Gpu.Ddx(v.X), Gpu.Ddx(v.Y), Gpu.Ddx(v.Z));

    static Vec3 Ddy(Vec3 v) => new Vec3(Gpu.Ddy(v.X), Gpu.Ddy(v.Y), Gpu.Ddy(v.Z));

    // A number from 0 to 1 that looks like chance, and is the same for the same place.
    static float Chance(Vec2 at)
    {
        var p = new Vec3(Frac(at.X * 0.1031f), Frac(at.Y * 0.1031f), Frac(at.X * 0.1031f));
        p = p + Vec3.Splat(p.Dot(new Vec3(p.Y + 33.33f, p.Z + 33.33f, p.X + 33.33f)));
        return Frac((p.X + p.Y) * p.Z);
    }

    // Where a place of the view is in a picture of the scene. `lens` has the two numbers of the projection that make things smaller with the distance.
    static Vec2 UvOf(Vec3 at, float depth, Vec2 lens) => new Vec2(lens.X * at.X / depth * 0.5f + 0.5f, 1 - (lens.Y * at.Y / depth * 0.5f + 0.5f));

    static bool IsInside(Vec2 uv) => uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1;

    // ---- Shadows

    // Where the sun sees a place of the world, and how far away that is for it.
    public static Corner<float> Cast(Vec4 world, Mat4 toSun)
    {
        var at = toSun * world;
        return new Corner<float>(at, at.Z / at.W);
    }

    // The shadow map is a texture of colors, which keeps 8 bits of each number. So the depth is spread over three of them.
    public static Color? Packed(float depth)
    {
        var v = MathUtil.Saturate(depth);
        var parts = new Vec3(Frac(v), Frac(v * 255), Frac(v * 65025));
        return new Color(parts.X - parts.Y * (1f / 255), parts.Y - parts.Z * (1f / 255), parts.Z, 1);
    }

    static float Unpacked(Color packed) => packed.R + packed.G * (1f / 255) + packed.B * (1f / 65025);

    // How much of the sun arrives, from 0 to 1: the place in the shadow map and the eight around it, each of them in the light or not.
    static float Sunlit(TextureRef shadow, Vec4 toSun, float texel)
    {
        var ndc = toSun.Xyz() / toSun.W;
        // The shadow map has y downward
        var uv = new Vec2(ndc.X * 0.5f + 0.5f, 1 - (ndc.Y * 0.5f + 0.5f));
        if (!IsInside(uv) || ndc.Z < 0 || ndc.Z > 1) return 1;
        var lit = 0f;
        for (var y = -1; y <= 1; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                if (ndc.Z - ShadowBias <= Unpacked(Gpu.Sample(shadow, uv + new Vec2(x, y) * texel))) lit += 1;
            }
        }
        return lit / 9;
    }

    // A shadow is not black: some light comes from around.
    static float Shade(TextureRef shadow, Vec4 toSun, float texel) => 0.35f + 0.65f * Sunlit(shadow, toSun, texel);

    // ---- The scene

    static Surface SurfaceOf(Vec3 lit, float alpha, Vec3 normal, Vec3 at) =>
        new Surface(new Color(lit.X, lit.Y, lit.Z, alpha), Vec4.FromVec3(normal * 0.5f + Vec3.Splat(0.5f), 1), Vec4.FromVec3(at, at.Z));

    // A corner of the things, which stand where they are in the world.
    public static Corner<SeenThing> ThingCorner(Vec3 place, Vec3 normal, Vec3 color, Mat4 toView, Mat4 proj, Mat4 toSun)
    {
        var world = Vec4.FromVec3(place, 1);
        var at = toView * world;
        return new Corner<SeenThing>(proj * at, new SeenThing(at.Xyz(), toView.MulDir(normal), toSun * world, new Color(color.X, color.Y, color.Z)));
    }

    // `sun` is the direction toward the sun in the view, of length 1.
    public static Surface? ThingSurface(SeenThing seen, Vec3 sun, TextureRef shadow, float texel)
    {
        var n = seen.Normal.Normalize();
        var toEye = (-seen.At).Normalize();
        var half = (sun + toEye).Normalize();
        var shade = Shade(shadow, seen.ToSun, texel);
        var facing = MathUtil.Saturate(n.Dot(sun)) * shade;
        var highlight = Math.Pow(MathUtil.Saturate(n.Dot(half)), 48) * 0.45f * shade;
        var lit = Rgb(seen.Color) * (0.22f + facing * 0.9f) + Vec3.Splat(highlight);
        return SurfaceOf(lit, seen.Color.A, n, seen.At);
    }

    // A corner of the hero, which Pose brings into the world.
    public static Corner<SeenHero> HeroCorner(HeroVertex vertex, Mat4 pose, Mat4 toView, Mat4 proj, Mat4 toSun)
    {
        var world = pose * Vec4.FromVec3(vertex.Position, 1);
        var at = toView * world;
        // The pose moves and scales all directions alike, so the normal only gets longer. The pixel makes it 1 long.
        return new Corner<SeenHero>(proj * at, new SeenHero(at.Xyz(), toView.MulDir(pose.MulDir(vertex.Normal)), toSun * world, vertex.Uv));
    }

    // The normal, leaned as the bumps of the texture say. The directions along the texture come from the pixels next to this one, so the corners
    // do not have to bring them.
    static Vec3 Bumped(Vec3 n, Vec3 at, Vec2 uv, TextureRef bumps)
    {
        var (right, up) = (Ddx(at), -Ddy(at));
        var (uvRight, uvUp) = (new Vec2(Gpu.Ddx(uv.X), Gpu.Ddx(uv.Y)), new Vec2(-Gpu.Ddy(uv.X), -Gpu.Ddy(uv.Y)));
        var (acrossUp, acrossRight) = (up.Cross(n), n.Cross(right));
        var alongU = acrossUp * uvRight.X + acrossRight * uvUp.X;
        var alongV = acrossUp * uvRight.Y + acrossRight * uvUp.Y;
        var scale = 1 / Math.Sqrt(Math.Max(alongU.Dot(alongU), alongV.Dot(alongV)));
        var bump = Direction(bumps, uv);
        return (alongU * (bump.X * scale) + alongV * (bump.Y * scale) + n * bump.Z).Normalize();
    }

    // The hero has a texture with bumps, light in a few steps as in a drawing, and a glow at its edge.
    public static Surface? HeroSurface(SeenHero seen, Vec3 sun, TextureRef shadow, float texel, TextureRef colors, TextureRef bumps)
    {
        var color = Read(colors, seen.Uv);
        var n = Bumped(seen.Normal.Normalize(), seen.At, seen.Uv, bumps);
        var toEye = (-seen.At).Normalize();
        var half = (sun + toEye).Normalize();
        var shade = Shade(shadow, seen.ToSun, texel);
        var facing = MathUtil.Saturate(n.Dot(sun)) * shade;
        var steps = Math.Floor(facing * 3 + 0.5f) / 3;
        var highlight = MathUtil.Step(0.6f, Math.Pow(MathUtil.Saturate(n.Dot(half)), 48)) * shade;
        var rim = Math.Pow(1 - MathUtil.Saturate(n.Dot(toEye)), 3);
        var lit = color * (0.22f + steps * 0.85f) + Vec3.Splat(highlight * 0.6f) + new Vec3(0.35f, 0.5f, 0.85f) * rim;
        return SurfaceOf(lit, 1, n, seen.At);
    }

    // ---- From pictures to pictures. uv is the place in the picture that is made, (0, 0) at its top left.

    // Corners and folds get darker: of 24 places around the surface, how many lie behind something that the picture shows.
    public static Color? Ssao(TextureRef scene, TextureRef normals, TextureRef places, Vec2 lens, Vec2 uv)
    {
        var color = Read(scene, uv);
        var at = Read(places, uv);
        if (at.Z <= 0.0001f) return Opaque(color);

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
            var near = at + (across * disc.X + along * disc.Y) + n * (far * 0.6f);
            var nearUv = UvOf(near, near.Z, lens);
            if (!IsInside(nearUv)) continue;
            var depth = Gpu.Sample(places, nearUv).B;
            if (depth <= 0.0001f) continue;
            // What is far in front of the place does not darken it
            var counts = MathUtil.Smoothstep(0, 1, SsaoRadius / Math.Max(Math.Abs(at.Z - depth), 1e-4f));
            if (depth <= near.Z - SsaoBias) hidden += counts;
        }
        return Opaque(color * MathUtil.Saturate(1 - hidden / SsaoSamples * SsaoStrength));
    }

    // What is far away fades into the color of the air.
    public static Color? Fog(TextureRef scene, TextureRef places, Vec2 uv)
    {
        var color = Read(scene, uv);
        var depth = Gpu.Sample(places, uv).B;
        if (depth <= 0.0001f) return Opaque(color);
        return Opaque(color.Lerp(FogColor, MathUtil.Saturate((depth - FogStart) / (FogEnd - FogStart))));
    }

    // Only what is bright stays, for the bloom.
    public static Color? Bright(TextureRef scene, Vec2 uv)
    {
        var color = Read(scene, uv);
        var light = color.Dot(new Vec3(0.2126f, 0.7152f, 0.0722f));
        return Opaque(color * (Math.Max(light - BloomThreshold, 0) / Math.Max(light, 1e-4f)));
    }

    // Nine pixels in a row, the middle ones counting most. `step` goes from one of them to the next.
    public static Color? Blur(TextureRef scene, Vec2 step, Vec2 uv)
    {
        var sum = Read(scene, uv) * 0.227027f;
        sum = sum + Read(scene, uv + step * 1) * 0.1945946f;
        sum = sum + Read(scene, uv - step * 1) * 0.1945946f;
        sum = sum + Read(scene, uv + step * 2) * 0.1216216f;
        sum = sum + Read(scene, uv - step * 2) * 0.1216216f;
        sum = sum + Read(scene, uv + step * 3) * 0.054054f;
        sum = sum + Read(scene, uv - step * 3) * 0.054054f;
        sum = sum + Read(scene, uv + step * 4) * 0.016216f;
        sum = sum + Read(scene, uv - step * 4) * 0.016216f;
        return Opaque(sum);
    }

    public static Color? WithBloom(TextureRef scene, TextureRef bloom, Vec2 uv) => Opaque(Read(scene, uv) + Read(bloom, uv) * BloomStrength);

    // Lines of ink where the depth or the normal changes from a pixel to the next one. `pixel` is the size of a pixel in uv.
    public static Color? Outline(TextureRef scene, TextureRef normals, TextureRef places, Vec2 pixel, Vec2 uv)
    {
        var color = Read(scene, uv);
        var depth = Gpu.Sample(places, uv).B;
        if (depth <= 0.0001f) return Opaque(color);
        var n = Direction(normals, uv).Normalize();

        var ofDepth = 0f;
        var ofNormal = 0f;
        for (var i = 0; i < 4; i++)
        {
            var next = uv + (i == 0 ? new Vec2(pixel.X, 0) : i == 1 ? new Vec2(-pixel.X, 0) : i == 2 ? new Vec2(0, pixel.Y) : new Vec2(0, -pixel.Y));
            var there = Gpu.Sample(places, next).B;
            if (there > 0.0001f) ofDepth += Math.Abs(there - depth);
            ofNormal += 1 - MathUtil.Saturate(Direction(normals, next).Normalize().Dot(n));
        }
        return Opaque(color.Lerp(Ink, MathUtil.Saturate(ofDepth * OutlineOfDepth + ofNormal * OutlineOfNormal)));
    }

    // The ripples flow along `flow`. Two of them, half a wave apart, fade into each other, so that the flow never jumps back.
    static Vec3 Ripple(TextureRef ripples, Vec2 at, Vec2 flow, float time)
    {
        var phase = Frac(time * 0.4f);
        var first = Direction(ripples, at + flow * phase * 0.4f);
        var second = Direction(ripples, at + flow * (phase - 1) * 0.4f);
        return first.Lerp(second, Math.Abs(phase * 2 - 1)).Normalize();
    }

    // What a ray from `start` along `direction` hits in the picture of the scene: it goes on step by step, and stops where it is a little behind
    // a surface. The color of the sky when it hits nothing.
    static Vec3 Mirrored(TextureRef scene, TextureRef places, Vec3 start, Vec3 direction, Vec2 lens)
    {
        var found = SkyTint;
        var isFound = false;
        var at = start;
        for (var i = 0; i < MirrorSteps; i++)
        {
            at = at + direction * MirrorStep;
            var uv = UvOf(at, Math.Max(at.Z, 0.001f), lens);
            var seen = uv.Clamp(Vec2.Zero, Vec2.Splat(1));
            var depth = Gpu.Sample(places, seen).B;
            var color = Read(scene, seen);
            var behind = at.Z - depth;
            if (!isFound && IsInside(uv) && at.Z > 0.05f && depth > 0.0001f && behind > 0.02f && behind < MirrorThickness)
            {
                found = color;
                isFound = true;
            }
        }
        return found;
    }

    // Water at the height `level` of the world, laid over the picture: where the ray of a pixel meets it before it meets the scene, the pixel shows
    // the water, with ripples that flow, the ground under it bent, foam at the shore, and the scene mirrored in it.
    public static Color? Water(TextureRef scene, TextureRef places, TextureRef flows, TextureRef ripples, Mat4 toWorld, float time, float level, Vec2 lens, Vec2 uv)
    {
        var color = Read(scene, uv);
        var at = Read(places, uv);
        if (at.Z <= 0.0001f) return Opaque(color);

        // The directions of the world, as the view has them
        var (east, up, north) = (new Vec3(toWorld.M00, toWorld.M01, toWorld.M02), new Vec3(toWorld.M10, toWorld.M11, toWorld.M12), new Vec3(toWorld.M20, toWorld.M21, toWorld.M22));
        var ray = at.Normalize();
        var rise = up.Dot(ray);
        if (Math.Abs(rise) < 1e-4f) return Opaque(color);
        var toWater = (level - toWorld.M13) / rise;
        var toScene = at.Length();
        if (toWater <= 0 || toWater >= toScene) return Opaque(color);

        var hit = ray * toWater;
        var onWater = new Vec2(east.Dot(hit) + toWorld.M03, north.Dot(hit) + toWorld.M23) * WaterTile;
        var flow = Gpu.Sample(flows, onWater);
        var ripple = Ripple(ripples, onWater, new Vec2(flow.R * 2 - 1, flow.G * 2 - 1), time);
        var n = (up.Normalize() + (east.Normalize() * ripple.X + north.Normalize() * ripple.Y) * 0.55f).Normalize();

        var under = Read(scene, uv + new Vec2(ripple.X, -ripple.Y) * 0.025f);
        var deep = toScene - toWater;
        var foam = MathUtil.Saturate(1 - deep / 0.22f) * MathUtil.Smoothstep(0, 0.04f, deep);
        var mirrored = Mirrored(scene, places, hit, ray.Reflect(n), lens);
        // Seen from the side, water mirrors more
        var glance = Math.Pow(1 - MathUtil.Saturate((-ray).Dot(n)), 4);
        var water = (under * 0.7f + WaterTint * 0.55f).Lerp(mirrored, MathUtil.Saturate(glance));
        return Opaque(water.Lerp(new Vec3(0.95f, 0.97f, 1), foam));
    }

    public static Color? Copy(TextureRef scene, Vec2 uv) => Opaque(Read(scene, uv));

    // Depth of field: the farther something is from the distance in focus, the more of the blurred picture it gets.
    public static Color? Focused(TextureRef scene, TextureRef blurred, TextureRef places, Vec2 uv)
    {
        var sharp = Read(scene, uv);
        var depth = Gpu.Sample(places, uv).B;
        if (depth <= 0.0001f) return Opaque(sharp);
        return Opaque(sharp.Lerp(Read(blurred, uv), Math.Min(Math.Abs(depth - Focus) / FocusRange, MostBlur)));
    }

    // Motion blur: `toBefore` tells where a place of the view was on the screen one frame ago, and the pixel is smeared along the way from there.
    public static Color? Smeared(TextureRef scene, TextureRef places, Mat4 toBefore, Vec2 uv)
    {
        var color = Read(scene, uv);
        var at = Read(places, uv);
        if (at.Z <= 0.0001f) return Opaque(color);

        var before = toBefore * Vec4.FromVec3(at, 1);
        if (Math.Abs(before.W) < 1e-5f) return Opaque(color);
        var uvBefore = new Vec2(before.X / before.W * 0.5f + 0.5f, 1 - (before.Y / before.W * 0.5f + 0.5f));
        var way = (uv - uvBefore) * MotionStrength;
        var length = way.Length();
        if (length > MotionMost) way = way * (MotionMost / length);
        if (length < 1e-5f) return Opaque(color);

        var sum = Vec3.Zero;
        for (var i = 0; i < MotionSamples; i++) sum = sum + Read(scene, uv + way * ((float)i / (MotionSamples - 1) - 0.5f));
        return Opaque(sum / MotionSamples);
    }

    // One effect of your choice: 1 fewer colors, 2 big pixels, 3 color fringes as wide as `fringe`, 4 sharper, 5 bright places grow, and 7 shows how
    // far away things are in a texture of places. Anything else leaves the picture as it is.
    public static Color? Toy(TextureRef scene, int mode, float fringe, Vec2 pixel, Vec2 uv)
    {
        var middle = Gpu.Sample(scene, uv);
        var color = Rgb(middle);
        switch (mode)
        {
            case 1:
                var levels = 5f;
                return Opaque(new Vec3(Math.Floor(color.X * levels), Math.Floor(color.Y * levels), Math.Floor(color.Z * levels)) / (levels - 1));
            case 2:
                var big = 96f;
                return Opaque(Read(scene, new Vec2(Math.Floor(uv.X * big) + 0.5f, Math.Floor(uv.Y * big) + 0.5f) / big));
            case 3:
                var outward = uv - Vec2.Splat(0.5f);
                return new Color(Gpu.Sample(scene, uv + outward * fringe).R, color.Y, Gpu.Sample(scene, uv - outward * fringe).B, 1);
            case 4:
                var around = Read(scene, uv + new Vec2(pixel.X, 0)) + Read(scene, uv + new Vec2(-pixel.X, 0)) + Read(scene, uv + new Vec2(0, pixel.Y)) + Read(scene, uv + new Vec2(0, -pixel.Y));
                return Opaque((color * 5 - around).Clamp(Vec3.Zero, Vec3.Splat(1)));
            case 5:
                var most = color;
                for (var y = -1; y <= 1; y++)
                {
                    for (var x = -1; x <= 1; x++) most = most.Max(Read(scene, uv + new Vec2(x * pixel.X, y * pixel.Y)));
                }
                return Opaque(most);
            case 7:
                return Opaque(Vec3.Splat(MathUtil.Saturate(middle.A / 14)));
            default:
                return Opaque(color);
        }
    }

    // What `table` makes of a color. The table has `TableSteps` squares side by side, one for each step of blue; in a square, red goes from left to
    // right and green from top to bottom.
    const float TableSteps = 16;

    static Vec3 Looked(TextureRef table, Vec3 color)
    {
        var c = color.Clamp(Vec3.Zero, Vec3.Splat(1));
        var blue = c.Z * (TableSteps - 1);
        var below = Math.Floor(blue);
        var above = Math.Min(below + 1, TableSteps - 1);
        var y = (c.Y * (TableSteps - 1) + 0.5f) / TableSteps;
        var first = Read(table, new Vec2((below * TableSteps + c.X * (TableSteps - 1) + 0.5f) / (TableSteps * TableSteps), y));
        var second = Read(table, new Vec2((above * TableSteps + c.X * (TableSteps - 1) + 0.5f) / (TableSteps * TableSteps), y));
        return first.Lerp(second, blue - below);
    }

    // The last step: the colors of the table, mixed in by `mix`, grain that changes with the time, and the gamma of the screen.
    public static Color? Graded(TextureRef scene, TextureRef table, float time, float grain, float mix, float gamma, Vec2 uv)
    {
        var color = Read(scene, uv);
        color = color.Lerp(Looked(table, color), MathUtil.Saturate(mix));
        color = color + Vec3.Splat((Chance(uv * new Vec2(1920, 1080) + Vec2.Splat(time * 37)) - 0.5f) * grain);
        var power = 1 / Math.Max(gamma, 0.001f);
        var shown = color.Clamp(Vec3.Zero, Vec3.Splat(1));
        return Opaque(new Vec3(Math.Pow(shown.X, power), Math.Pow(shown.Y, power), Math.Pow(shown.Z, power)));
    }
}
