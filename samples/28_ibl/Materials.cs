// What the floor and the avocado are made of, as functions of a place in a square. The GPU makes pictures of them, with smaller ones of each, and a
// pixel far away reads the ones in which a texel is as large as the pixel.

using Lub;

// Normal has X and Y along the picture and Z out of the surface. In the smaller pictures it is the mean of many, and shorter the more they differ.
record struct Matter(Vec3 Color, float Roughness, Vec3 Normal, float Metallic);

// Its two textures: the color with the roughness, and the normal with the metallic
record struct Material(TextureRef Color, TextureRef Normal);

// How a pixel that covers many texels reads a picture.
// - Single: the four texels in its middle, as if there was only the first picture.
// - Levels: once from the two pictures that have texels as large as the longer side of what the pixel covers.
// - Along: up to 8 times along the longer side, from the pictures that suit the shorter one.
enum Reading { Single, Levels, Along }

static class Materials
{
    public static readonly Levels Sizes = new Levels(512, 9);

    const int MostReads = 8;

    // ---- To paint the pictures

    public static Color ColorOf(Matter matter) => new Color(matter.Color.X, matter.Color.Y, matter.Color.Z, matter.Roughness);

    public static Color NormalOf(Matter matter) => new Color(matter.Normal.X, matter.Normal.Y, matter.Normal.Z, matter.Metallic);

    // Polished stone in tiles, with lines of brass between them. The square has 4 x 4 tiles.
    public static Matter Floor(Vec2 uv)
    {
        var at = uv * 4;
        var (column, row) = ((int)at.X, (int)at.Y);
        var tone = Sky.Chance(column, row);
        var veins = Math.Abs(Sky.Rough(uv * 8 + new Vec2(column * 3, row * 5), 4096) - 0.47f);
        var stone = new Vec3(0.34f, 0.32f, 0.30f).Lerp(new Vec3(0.10f, 0.12f, 0.13f), (column + row) % 2 == 0 ? 0.15f * tone : 1 - 0.25f * tone);
        stone = stone.Lerp(new Vec3(0.60f, 0.56f, 0.50f), 0.6f * (1 - MathUtil.Smoothstep(0, 0.03f, veins)));
        // How far the next line is, of the width of a tile
        var (x, y) = (at.X - column - 0.5f, at.Y - row - 0.5f);
        var (fromSide, fromTop) = (0.5f - Math.Abs(x), 0.5f - Math.Abs(y));
        var line = 1 - MathUtil.Smoothstep(0.018f, 0.026f, Math.Min(fromSide, fromTop));
        // The edges of a tile are round
        var (leanX, leanY) = (1 - MathUtil.Smoothstep(0.026f, 0.05f, fromSide), 1 - MathUtil.Smoothstep(0.026f, 0.05f, fromTop));
        var normal = new Vec3(x < 0 ? -leanX : leanX, y < 0 ? -leanY : leanY, 2).Lerp(Vec3.Forward, line).Normalize();
        return new Matter(stone.Lerp(new Vec3(0.88f, 0.62f, 0.30f), line), MathUtil.Lerp(0.12f + 0.25f * tone, 0.3f, line), normal, line);
    }

    // The picture that the glTF file asks for, which is not with it: the skin on the left, the stone at the top right and the flesh below it.
    public static Matter Avocado(Vec2 uv)
    {
        var isStone = uv.X > 0.685f && uv.Y < 0.345f;
        var isFlesh = !isStone && uv.X > 0.692f - 0.5f * (uv.Y - 0.365f);
        if (isFlesh) return Bumpy(uv, 24, 0.15f, 0.42f, new Vec3(0.78f, 0.74f, 0.28f), new Vec3(0.62f, 0.66f, 0.16f));
        if (isStone) return Bumpy(uv, 12, 0.4f, 0.28f, new Vec3(0.30f, 0.13f, 0.05f), new Vec3(0.18f, 0.07f, 0.03f));
        return Bumpy(uv, 48, 1.6f, 0.36f, new Vec3(0.10f, 0.15f, 0.03f), new Vec3(0.03f, 0.05f, 0.015f));
    }

    // Bumps, `many` of them along the square. Between them the color is another one.
    static Matter Bumpy(Vec2 uv, int many, float high, float roughness, Vec3 color, Vec3 between)
    {
        var at = uv * many;
        var (here, right, down) = (Sky.Rough(at, 4096), Sky.Rough(at + new Vec2(0.05f, 0), 4096), Sky.Rough(at + new Vec2(0, 0.05f), 4096));
        var normal = new Vec3((here - right) * 20 * high, (here - down) * 20 * high, 1).Normalize();
        return new Matter(between.Lerp(color, MathUtil.Smoothstep(0.3f, 0.6f, here)), roughness, normal, 0);
    }

    // ---- For each pixel

    static float Frac(float x) => x - Math.Floor(x);

    // What the pixel shows. Every pixel asks its neighbors how far the next one is, so this is called before some go another way.
    public static Matter Read(Material material, Vec2 uv, Reading reading)
    {
        // From this pixel to the one on the right and the one below, in texels of the first picture
        var right = new Vec2(Gpu.Ddx(uv.X), Gpu.Ddx(uv.Y)) * Sizes.Size;
        var down = new Vec2(Gpu.Ddy(uv.X), Gpu.Ddy(uv.Y)) * Sizes.Size;
        var (longer, shorter) = (Math.Max(right.Length(), down.Length()), Math.Min(right.Length(), down.Length()));
        var way = right.LengthSq() > down.LengthSq() ? right : down;

        var reads = reading == Reading.Along ? (int)Math.Clamp(Math.Ceiling(longer / Math.Max(shorter, 1)), 1f, MostReads) : 1;
        var level = reading == Reading.Single ? 0 : Lighting.Log2(Math.Max(longer / reads, 1));
        var (color, normal) = (Color.Clear, Color.Clear);
        for (var i = 0; i < reads; i++)
        {
            var at = uv + way * (((i + 0.5f) / reads - 0.5f) / Sizes.Size);
            var inside = new Vec2(Frac(at.X), Frac(at.Y));
            color = Added(color, Sizes.Read(material.Color, inside, level));
            normal = Added(normal, Sizes.Read(material.Normal, inside, level));
        }
        return new Matter(Lighting.Rgb(color) / reads, color.A / reads, Lighting.Rgb(normal) / reads, normal.A / reads);
    }

    static Color Added(Color a, Color b) => new Color(a.R + b.R, a.G + b.G, a.B + b.B, a.A + b.A);
}
