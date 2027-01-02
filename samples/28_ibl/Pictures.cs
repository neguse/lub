// Textures that the GPU paints with functions of the game, and keeps until they would come out different: in the first frame of changed code, when a
// number that the function reads is another one, and when a texture that it reads was painted again.
// Gpu.Fill keeps its lists like this by itself. A texture that a pass paints has no version, so the game counts here.

using Lub;
using Lubx;

class Pictures
{
    // For each texture that was painted here, a number that stands for everything it was painted from
    Dictionary<TextureRef, int> paintedFrom = [];

    // A square picture
    public TextureRef Paint(string key, int size, GpuPixels<Vec2> pixel)
    {
        var texture = Assets.RenderTarget(key, size, size, GfxPixelFormat.Rgba16f);
        if (IsStillRight(texture, [pixel])) return texture;
        Fill.Paint(texture, pixel);
        return texture;
    }

    // A picture and smaller ones, each painted by the function for its level. The function gets a place in the area of the level (Levels.InPicture).
    public TextureRef PaintEach(string key, Levels sizes, Func<int, GpuPixels<Vec2>> pixelOf)
    {
        var texture = Assets.RenderTarget(key, sizes.TextureWidth(), sizes.TextureHeight(), GfxPixelFormat.Rgba16f);
        List<GpuPixels<Vec2>> pixels = [];
        for (var level = 0; level < sizes.Count; level++) pixels.Add(pixelOf(level));
        if (IsStillRight(texture, pixels)) return texture;
        for (var level = 0; level < sizes.Count; level++) Fill.Paint(texture, pixels[level], sizes.Area(level));
        return texture;
    }

    // A picture that a function paints, and smaller ones in which each texel is the mean of four of the one before.
    // `isAround` tells what comes beyond an edge: a picture of all directions goes on as Directions.Inside says, and others repeat.
    public TextureRef PaintShrunk(string key, Levels sizes, bool isAround, GpuPixels<Vec2> first)
    {
        var texture = Assets.RenderTarget(key, sizes.TextureWidth(), sizes.TextureHeight(), GfxPixelFormat.Rgba16f);
        if (IsStillRight(texture, [first])) return texture;
        // A pass can not read the texture that it paints, so each picture is made in a texture of its own. They go away when they are not used any more.
        List<TextureRef> made = [];
        for (var level = 0; level < sizes.Count; level++)
        {
            var one = Assets.RenderTarget($"{key} {level}", sizes.Width(level), sizes.Width(level), GfxPixelFormat.Rgba16f, GfxFilter.Linear, GfxWrap.Repeat);
            Fill.Paint(one, level == 0 ? first : Half(made[level - 1]));
            Fill.Paint(texture, WithBorder(one, sizes, level, isAround), sizes.Area(level));
            made.Add(one);
        }
        return texture;
    }

    // The middle of a texel is where four of the larger picture meet, and there the GPU gives their mean.
    static GpuPixels<Vec2> Half(TextureRef larger) => Gpu.Pixels<Vec2, Color>(at => Gpu.Sample(larger, at));

    static GpuPixels<Vec2> WithBorder(TextureRef one, Levels sizes, int level, bool isAround) => Gpu.Pixels<Vec2, Color>(
        at => Gpu.Sample(one, isAround ? Directions.Inside(sizes.InPicture(level, at)) : sizes.InPicture(level, at)));

    bool IsStillRight(TextureRef texture, List<GpuPixels<Vec2>> pixels)
    {
        var number = 0;
        foreach (var pixel in pixels)
        {
            foreach (var word in pixel.Code.Words) number = With(number, Bits.OfFloat(word));
            foreach (var read in pixel.Code.Bindings)
            {
                // Nothing tells here whether a list is another one, so what reads a list is painted in every frame.
                if (read.Value is not TextureRef other) return false;
                number = With(With(With(number, other.Id), other.Version), paintedFrom.GetOrNull(other) ?? 0);
            }
        }
        if (!App.JustLoaded() && paintedFrom.GetOrNull(texture) == number) return true;
        paintedFrom[texture] = number;
        return false;
    }

    static int With(int number, int more)
    {
        var mixed = (number ^ more) * -1640531527;
        return mixed ^ mixed >>> 15;
    }
}
