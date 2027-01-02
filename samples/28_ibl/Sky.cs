// The surroundings: what light comes from each direction. It has no end at 1, and the sun is hundreds of times as bright as the sky next to it.

using Lub;

static class Sky
{
    static readonly Vec3 High = new Vec3(0.10f, 0.24f, 0.62f);
    static readonly Vec3 Low = new Vec3(0.95f, 0.62f, 0.42f);
    static readonly Vec3 Ground = new Vec3(0.13f, 0.11f, 0.10f);
    static readonly Vec3 Hills = new Vec3(0.10f, 0.13f, 0.17f);
    static readonly Vec3 Sun = new Vec3(300, 210, 130);

    // The cosine of the angle from the middle of the sun to its edge
    const float SunEdge = 0.9990f;

    public static Vec3 Light(Vec3 toward, Vec3 sun)
    {
        var hills = Hill(toward);
        if (toward.Y < hills) return toward.Y < 0 ? Ground.Lerp(Hills, MathUtil.Smoothstep(-0.25f, 0, toward.Y)) : Hills;

        var ofSun = MathUtil.Saturate(toward.Dot(sun));
        var clear = Low.Lerp(High, Math.Pow(toward.Y, 0.45f));
        clear += new Vec3(1.0f, 0.45f, 0.15f) * Math.Pow(ofSun, 12);
        var disc = MathUtil.Smoothstep(SunEdge - 0.0004f, SunEdge + 0.0004f, ofSun);
        var cloud = Cloud(toward);
        var lit = new Vec3(0.55f, 0.50f, 0.55f).Lerp(new Vec3(2.4f, 1.7f, 1.2f), Math.Pow(ofSun, 3));
        return (clear + Sun * disc).Lerp(lit, cloud);
    }

    // How high the hills stand in a direction
    static float Hill(Vec3 toward)
    {
        var along = Math.Atan2(toward.X, toward.Z) * (12 / Math.PI);
        // The way around the horizon is 24 long
        return 0.015f + 0.11f * Rough(new Vec2(along, 3), 24);
    }

    // Clouds are a flat layer, so the ones far away stand closer together
    static float Cloud(Vec3 toward)
    {
        var at = new Vec2(toward.X, toward.Z) / (toward.Y + 0.12f) * 1.7f;
        return MathUtil.Smoothstep(0.50f, 0.78f, Rough(at, 4096)) * MathUtil.Smoothstep(0.02f, 0.22f, toward.Y);
    }

    // Four layers of hills and valleys, each half as high and twice as fine as the one before. It starts again after `around`.
    public static float Rough(Vec2 at, int around)
    {
        var sum = 0f;
        var high = 0.5f;
        for (var i = 0; i < 4; i++)
        {
            sum += Smooth(at, around) * high;
            at *= 2;
            around *= 2;
            high *= 0.5f;
        }
        return sum;
    }

    static float Smooth(Vec2 at, int around)
    {
        var (left, top) = ((int)Math.Floor(at.X), (int)Math.Floor(at.Y));
        var x = MathUtil.Smoothstep(0, 1, at.X - left);
        var y = MathUtil.Smoothstep(0, 1, at.Y - top);
        return MathUtil.Lerp(
            MathUtil.Lerp(Chance(left, top, around), Chance(left + 1, top, around), x),
            MathUtil.Lerp(Chance(left, top + 1, around), Chance(left + 1, top + 1, around), x), y);
    }

    // A number from 0 to 1 that looks like chance, and is the same for the same place. `around` is a power of two times what makes it start again.
    public static float Chance(int x, int y, int around = 4096)
    {
        var n = (x % around + around) % around * 374761393 + (y % around + around) % around * 668265263;
        n = (n ^ n >>> 13) * 1274126177;
        return ((n ^ n >>> 16) & 0xffff) / 65535f;
    }
}
